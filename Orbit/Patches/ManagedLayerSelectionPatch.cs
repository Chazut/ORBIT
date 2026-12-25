using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using EFT;
using HarmonyLib;
#if SPT5
using SPTushonka.Reflection.Patching;
#else
using SPT.Reflection.Patching;
#endif

namespace Orbit.Patches;

// Filter eligibility before BigBrain starts a layer or runs its decision. Keep its priority
// ordering, transitions and custom wrappers (including those belonging to other mods) intact.
#if SPT5
// SPT 5.0 port: SPTushonka's ModulePatch has no transpilers, so this is patched with Harmony directly.
// The target is BigBrain's managed prefix, so a transpiler still works here (unlike on game methods).
internal static class ManagedLayerSelectionPatch
{
    internal static void Enable()
    {
        // Official BigBrain 2.x leaves the game's layer selection (AICoreStrategy.Update) alone, so there is
        // no BigBrain prefix to transpile: ORBIT selects layers itself for the bots it manages.
        var bigBrainPrefix = typeof(DrakiaXYZ.BigBrain.Brains.BrainManager)
            .Assembly.GetType("DrakiaXYZ.BigBrain.Patches.BotBaseBrainUpdatePatch");
        if (bigBrainPrefix == null)
        {
            new ManagedLayerSelectionDirectPatch().Enable();
            return;
        }
        var target = AccessTools.Method(bigBrainPrefix, "PatchPrefix")
            ?? throw new MissingMethodException("BigBrain BotBaseBrainUpdatePatch.PatchPrefix");
        new Harmony("orbit.managed-layer-selection").Patch(target,
            transpiler: new HarmonyMethod(typeof(ManagedLayerSelectionPatch), nameof(Transpile)));
    }

#else
internal sealed class ManagedLayerSelectionPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
        => AccessTools.Method(AccessTools.TypeByName("DrakiaXYZ.BigBrain.Patches.BotBaseBrainUpdatePatch"), "PatchPrefix");

    [PatchTranspiler]
#endif
    public static IEnumerable<CodeInstruction> Transpile(IEnumerable<CodeInstruction> instructions, ILGenerator generator)
    {
        var code = instructions.ToList();
        var poll = AccessTools.Method(typeof(AICoreLayer<BotLogicDecision>), nameof(AICoreLayer<BotLogicDecision>.ShallUseNow));
        int index = code.FindIndex(i => i.Calls(poll));
        if (index < 0 || code.FindIndex(index + 1, i => i.Calls(poll)) >= 0)
            throw new InvalidOperationException("Could not identify BigBrain's layer eligibility check");

        var managed = generator.DeclareLocal(typeof(bool));
        var original = code[index];
        var load = new CodeInstruction(OpCodes.Ldloc, managed).MoveLabelsFrom(original).MoveBlocksFrom(original);
        code[index] = CodeInstruction.Call(typeof(ManagedLayerSelectionPatch), nameof(ShouldUse));
        code.Insert(index, load);
        // The first argument to BigBrain's static prefix is the strategy being evaluated.
        code.InsertRange(0, new[] {
            new CodeInstruction(OpCodes.Ldarg_0),
            CodeInstruction.Call(typeof(ManagedLayerSelectionPatch), nameof(IsManagedBrain)),
            new CodeInstruction(OpCodes.Stloc, managed)
        });
        return code;
    }

#if SPT5
    internal static bool IsManagedBrain(object strategy)
#else
    private static bool IsManagedBrain(object strategy)
#endif
        => strategy is BaseBrain brain && BypassGate.IsManaged(brain._owner, brain)
            && (Plugin.TacticalHandoff.For(brain._owner.ProfileId) &
                (Orbit.Interop.HandoffCapabilities.Encounters | Orbit.Interop.HandoffCapabilities.Recovery)) != 0;

#if SPT5
    internal static bool ShouldUse(AICoreLayer<BotLogicDecision> layer, bool managed)
#else
    private static bool ShouldUse(AICoreLayer<BotLogicDecision> layer, bool managed)
#endif
        => (!managed || layer.GetType().Assembly != typeof(BotOwner).Assembly
#if SPT5
            || (!Plugin.TacticalHandoff.Standalone && (layer.TryCast<AvoidDangerLayer>() != null || layer.TryCast<BoarAvoidDangerLayer>() != null))) && layer.ShallUseNow();
}

/// <summary>
/// Official BigBrain 2.x: layer selection is the game's own AICoreStrategy.Update. For brains ORBIT manages,
/// this prefix runs the same priority walk BigBrain 1.x did, with ORBIT's eligibility filter; every other
/// brain runs the game's code. Layer start/stop stays with BigBrain, which listens to OnLayerChangedTo.
/// </summary>
public class ManagedLayerSelectionDirectPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
        => AccessTools.DeclaredMethod(typeof(AICoreStrategy<BotLogicDecision>),
            nameof(AICoreStrategy<BotLogicDecision>.Update),
            new[] { typeof(AICoreActionResult<BotLogicDecision, CoreActionResultParams>) });

    [PatchPrefix]
    public static bool Prefix(AICoreStrategy<BotLogicDecision> __instance,
        AICoreActionResult<BotLogicDecision, CoreActionResultParams> prevResult,
        ref Il2CppSystem.Nullable<AICoreActionResult<BotLogicDecision, CoreActionResultParams>> __result)
    {
        if (!ManagedLayerSelectionPatch.IsManagedBrain(__instance)) return true;
        var layers = __instance._activeLayers;
        if (layers != null)
        {
            var current = __instance.CurLayer;
            for (int i = 0; i < layers.Count; i++)
            {
                var layer = layers[i];
                if (!ManagedLayerSelectionPatch.ShouldUse(layer, true)) continue;
                if (current == null || layer.Pointer != current.Pointer)
                {
                    __instance.CurLayer = layer;
                    __instance.OnLayerChangedToField?.Invoke(layer);
                }
                __result = layer.Update(new Il2CppSystem.Nullable<AICoreActionResult<BotLogicDecision, CoreActionResultParams>>(prevResult));
                return false;
            }
        }
        __result = new Il2CppSystem.Nullable<AICoreActionResult<BotLogicDecision, CoreActionResultParams>>();
        return false;
    }
}
#else
            || (!Plugin.TacticalHandoff.Standalone && (layer is AvoidDangerLayer || layer is BoarAvoidDangerLayer))) && layer.ShallUseNow();
}
#endif
