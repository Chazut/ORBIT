using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Orbit;
using Orbit.Interop;
using Orbit.Patches;
using SPTushonka.Reflection.Patching;
using Layer = AICoreLayer<BotLogicDecision>;
using Result = AICoreActionResult<BotLogicDecision, CoreActionResultParams>;

internal static class Program
{
    static int checks;
    static void Check(bool success, string message)
    {
        if (!success) throw new Exception(message);
        checks++;
    }

    static void CheckInstalledApi()
    {
        using var brain = Mono.Cecil.ModuleDefinition.ReadModule(OrbitTestPaths.Spt("BepInEx/plugins/DrakiaXYZ-BigBrain.dll"));
        using var game = Mono.Cecil.ModuleDefinition.ReadModule(OrbitTestPaths.Spt("BepInEx/interop/Assembly-CSharp.dll"));
        Check(brain.GetType("DrakiaXYZ.BigBrain.Brains.BrainManager") != null &&
            brain.GetType("DrakiaXYZ.BigBrain.Patches.BotAgentUpdatePatch") == null,
            "This regression targets BigBrain's direct agent update path");
        Check(brain.GetType("DrakiaXYZ.BigBrain.Patches.BotBaseBrainUpdatePatch") == null,
            "This regression targets BigBrain's direct selection path");
        var wrapper = brain.GetType("DrakiaXYZ.BigBrain.Internal.CustomLayerWrapper");
        Check(wrapper.Methods.Any(m => m.Name == "ShallUseNow" && !m.IsStatic && m.Parameters.Count == 0
            && m.ReturnType.FullName == "System.Boolean"), "BigBrain custom layer eligibility");
        var strategy = game.GetType(typeof(AICoreStrategy<>).FullName);
        var update = strategy.Methods.Single(m => m.Name == "Update" && m.Parameters.Count == 1 && !m.IsStatic);
        Check(update.Parameters[0].Name == "prevResult"
            && update.Parameters[0].ParameterType.FullName == "AICoreActionResult`2<T,CoreActionResultParams>"
            && update.ReturnType.FullName == "Il2CppSystem.Nullable`1<AICoreActionResult`2<T,CoreActionResultParams>>",
            "AICoreStrategy.Update binding changed");
        Check(strategy.Properties.Any(p => p.Name == "CurLayer" && p.SetMethod?.IsPublic == true)
            && strategy.Properties.Any(p => p.Name == "OnLayerChangedToField" && p.GetMethod?.IsPublic == true)
            && strategy.Properties.Any(p => p.Name == "_activeLayers" && p.GetMethod?.IsPublic == true),
            "Native layer selection API changed");
    }

    // The fallback transpiler still supports the earlier BigBrain selector. Its
    // managed call site can be exercised without installing a second BigBrain.
    [MethodImpl(MethodImplOptions.NoInlining)]
    static Layer LegacySelector(BaseBrain brain)
    {
        foreach (var layer in brain._activeLayers)
            if (layer.ShallUseNow()) return layer;
        return null;
    }

    static void Main()
    {
        CheckInstalledApi();
        var target = AccessTools.Method(typeof(Program), nameof(LegacySelector));
        var poll = AccessTools.Method(typeof(Layer), nameof(Layer.ShallUseNow));
        var managed = AccessTools.Method(typeof(ManagedLayerSelectionPatch), "IsManagedBrain");
        var shouldUse = AccessTools.Method(typeof(ManagedLayerSelectionPatch), "ShouldUse");
        var original = PatchProcessor.GetOriginalInstructions(target, out ILGenerator generator);
        Check(original.Count(i => i.Calls(poll)) == 1, "one fallback layer eligibility call site");
        var output = ManagedLayerSelectionPatch.Transpile(original, generator).ToList();
        Check(output.Count(i => i.Calls(managed)) == 1 && output.Count(i => i.Calls(shouldUse)) == 1
            && !output.Any(i => i.Calls(poll)), "one ownership lookup covers every layer poll");

        // A custom layer comes from a different assembly than the native ones.
        var module = AssemblyBuilder.DefineDynamicAssembly(new AssemblyName("TestModLayers"), AssemblyBuilderAccess.Run)
            .DefineDynamicModule("Custom");
        var type = module.DefineType("CustomLayer", TypeAttributes.Public, typeof(Layer)).CreateType();
        Layer Custom(BotLogicDecision decision, bool eligible = false)
        {
            var layer = (Layer)Activator.CreateInstance(type);
            layer.Action = decision;
            layer.Eligible = eligible;
            return layer;
        }
        var native = new ExfiltrationLayer();
        var patrol = new PatrolStayAtPositionLayer();
        var post = Custom(BotLogicDecision.PostCombat);
        var combat = Custom(BotLogicDecision.Combat);
        var orbit = Custom(BotLogicDecision.Orbit, true);
        var brain = new BaseBrain { _activeLayers = [native, post, combat, orbit], CurLayer = native };
        BypassGate.Owned = brain;
        Check(ManagedLayerSelectionPatch.ShouldUse(patrol, false) && !ManagedLayerSelectionPatch.ShouldUse(patrol, true),
            "only unmanaged bots retain native patrol eligibility");
        Check(!ManagedLayerSelectionPatch.ShouldUse(native, true), "managed bots reject native extraction");
        Check(!ManagedLayerSelectionPatch.IsManagedBrain(null), "unknown strategy is unmanaged");

        var harmony = new Harmony("tests.orbit.managed-handoff");
        try
        {
            var transform = AccessTools.Method(typeof(ManagedLayerSelectionPatch), "Transpile");
            Check(harmony.Patch(target, transpiler: new HarmonyMethod(transform)) != null, "Harmony compiles fallback selector");
            Check(LegacySelector(brain) == orbit, "fallback resumes ORBIT on the same poll");
            combat.Eligible = true;
            Check(LegacySelector(brain) == combat, "SAIN combat preempts ORBIT");
            post.Eligible = true;
            Check(LegacySelector(brain) == post, "COMET post-combat can take its turn");
        }
        finally { harmony.UnpatchSelf(); }

        MethodBase bound = null;
        ModulePatch.OnEnable = patch => bound = patch.TargetForTests();
        ManagedLayerSelectionPatch.Enable();
        Check(bound?.Name == "Update" && bound.DeclaringType == typeof(AICoreStrategy<BotLogicDecision>),
            "BigBrain 2.x enables direct selection");
        var changes = new List<Layer>();
        brain.OnLayerChangedToField = layer => changes.Add(layer);
        Result? result = null;
        bool Native(BaseBrain current) => ManagedLayerSelectionDirectPatch.Prefix(current, new Result(BotLogicDecision.Previous), ref result);
        Check(Native(new BaseBrain()), "unowned brain retains the native update");
        Plugin.TacticalHandoff.Capabilities = HandoffCapabilities.Treatment;
        Check(Native(brain), "medical capability alone cannot take control");
        Plugin.TacticalHandoff.Capabilities = HandoffCapabilities.Encounters;
        combat.Eligible = post.Eligible = false;
        Check(!Native(brain) && brain.CurLayer == orbit && result?.Action == BotLogicDecision.Orbit,
            "direct selector hands off from extraction to ORBIT");
        Check(!Native(brain) && changes.SequenceEqual(new[] { orbit }) && orbit.Updates == 2,
            "no duplicate layer change on stable selection");
        combat.Eligible = true;
        Check(!Native(brain) && result?.Action == BotLogicDecision.Combat, "direct combat priority");
        post.Eligible = true;
        Check(!Native(brain) && result?.Action == BotLogicDecision.PostCombat && changes.SequenceEqual(new[] { orbit, combat, post }),
            "direct post-combat priority");
        Check(native.Polls == 0 && native.Updates == 0, "native extraction was never started or polled");
        Plugin.TacticalHandoff.Capabilities = HandoffCapabilities.Recovery;
        var danger = new AvoidDangerLayer { Action = BotLogicDecision.Danger };
        brain._activeLayers = [native, danger];
        Check(!Native(brain) && result?.Action == BotLogicDecision.Danger, "SAIN danger avoidance remains available");
        Plugin.TacticalHandoff.Standalone = true;
        Check(!Native(brain) && result == null, "standalone mode rejects native danger and clears stale results");
        Console.WriteLine($"PASS {checks} layer handoff checks (SPT 5 API, production direct selector and managed fallback on doubles)");
    }
}
