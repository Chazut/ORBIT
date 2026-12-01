using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using System.Runtime.Serialization;
using HarmonyLib;

internal class Program
{
    // Load the game's assemblies only after the standalone runner can resolve their dependencies.
    static int Main(string[] args)
    {
        var directories = args.Skip(2).ToArray();
        AppDomain.CurrentDomain.AssemblyResolve += (sender, request) =>
        {
            var file = new AssemblyName(request.Name).Name + ".dll";
            foreach (var directory in directories)
            {
                var path = Path.Combine(directory, file);
                if (File.Exists(path)) return Assembly.LoadFrom(path);
            }
            return null;
        };
        Run(args[0], args[1]);
        return 0;
    }

    class ProbeLayer : ExfiltrationLayer
    {
        public bool Eligible;
        public ProbeLayer() : base(null, 0) { }
        public override bool ShallUseNow() => Eligible;
    }

    static T WithoutScene<T>() => (T)FormatterServices.GetUninitializedObject(typeof(T));
    static void Check(bool success, string message)
    {
        if (!success) throw new Exception(message);
        Console.WriteLine("PASS " + message);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static void Run(string bigBrainPath, string orbitPath)
    {
        var bigBrain = Assembly.LoadFrom(bigBrainPath);
        var target = bigBrain.GetType("DrakiaXYZ.BigBrain.Patches.BotBaseBrainUpdatePatch", true).GetMethod("PatchPrefix");
        var patch = Assembly.LoadFrom(orbitPath).GetType("Orbit.Patches.ManagedLayerSelectionPatch", true);
        var transform = patch.GetMethod("Transpile");
        var managed = AccessTools.Method(patch, "IsManagedBrain");
        var shouldUse = AccessTools.Method(patch, "ShouldUse");
        var poll = AccessTools.Method(typeof(AICoreLayer<BotLogicDecision>), "ShallUseNow");
        var original = PatchProcessor.GetOriginalInstructions(target, out ILGenerator generator);
        Check(original.Count(i => i.Calls(poll)) == 1, "installed BigBrain has one layer eligibility call site");
        var output = ((IEnumerable<CodeInstruction>)transform.Invoke(null, new object[] { original, generator })).ToList();
        Check(output.Count(i => i.Calls(managed)) == 1 && output.Count(i => i.Calls(shouldUse)) == 1
            && !output.Any(i => i.Calls(poll)), "one ownership lookup per update covers every layer poll");

        var harmony = new Harmony("tests.orbit.managed-handoff");
        try
        {
            Check(harmony.Patch(target, transpiler: new HarmonyMethod(transform)) != null, "Harmony compiles the installed BigBrain selector with ORBIT");
            var gate = (Func<AICoreLayer<BotLogicDecision>, bool, bool>)Delegate.CreateDelegate(
                typeof(Func<AICoreLayer<BotLogicDecision>, bool, bool>), shouldUse);
            var native = WithoutScene<ExfiltrationLayer>();
            var post = WithoutScene<ProbeLayer>();
            var combat = WithoutScene<ProbeLayer>();
            var orbit = WithoutScene<ProbeLayer>();
            orbit.Eligible = true;
            var layers = new AICoreLayer<BotLogicDecision>[] { native, post, combat, orbit };
            // This native patrol layer is always eligible, including outside a Unity scene.
            var patrol = WithoutScene<PatrolStayAtPositionLayer>();
            Check(gate(patrol, false) && !gate(patrol, true), "only unmanaged bots retain native patrol eligibility");
            Check(!gate(native, true), "BulletM and ThiccChad99 F118164/F121479: managed bots reject the same extraction");
            Check(layers.First(x => gate(x, true)) == orbit, "BulletM F123985: ORBIT can resume on the same poll");
            combat.Eligible = true;
            Check(layers.First(x => gate(x, true)) == combat, "SAIN combat can preempt ORBIT");
            post.Eligible = true;
            Check(layers.First(x => gate(x, true)) == post, "COMET post-combat can take its turn");
            Check(!(bool)managed.Invoke(null, new object[] { null }), "unknown strategy is unmanaged");
        }
        finally { harmony.UnpatchSelf(); }
    }
}
