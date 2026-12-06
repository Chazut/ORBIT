using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using EFT;
using HarmonyLib;
using SPT.Reflection.Patching;

namespace Orbit.Patches;

// Filter eligibility before BigBrain starts a layer or runs its decision. Keep its priority
// ordering, transitions and custom wrappers (including those belonging to other mods) intact.
internal sealed class ManagedLayerSelectionPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
        => AccessTools.Method(AccessTools.TypeByName("DrakiaXYZ.BigBrain.Patches.BotBaseBrainUpdatePatch"), "PatchPrefix");

    [PatchTranspiler]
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

    private static bool IsManagedBrain(object strategy)
        => strategy is BaseBrain brain && BypassGate.IsManaged(brain._owner, brain)
            && (Plugin.TacticalHandoff.For(brain._owner.ProfileId) &
                (Orbit.Interop.HandoffCapabilities.Encounters | Orbit.Interop.HandoffCapabilities.Recovery)) != 0;

    private static bool ShouldUse(AICoreLayer<BotLogicDecision> layer, bool managed)
        => (!managed || layer.GetType().Assembly != typeof(BotOwner).Assembly
            || (!Plugin.TacticalHandoff.Standalone && (layer is AvoidDangerLayer || layer is BoarAvoidDangerLayer))) && layer.ShallUseNow();
}
