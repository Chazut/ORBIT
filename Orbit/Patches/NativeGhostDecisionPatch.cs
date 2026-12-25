using System.Reflection;
using HarmonyLib;
using Orbit.Systems;
#if SPT5
using SPTushonka.Reflection.Patching;
#else
using SPT.Reflection.Patching;
#endif

namespace Orbit.Patches;

public class NativeGhostDecisionPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
        => AccessTools.Method(typeof(AICoreStrategy<BotLogicDecision>), "Update");

    [PatchPostfix]
    public static void Postfix(AICoreStrategy<BotLogicDecision> __instance,
#if SPT5
        ref Il2CppSystem.Nullable<AICoreActionResult<BotLogicDecision, CoreActionResultParams>> __result)
#else
        ref AICoreActionResult<BotLogicDecision, CoreActionResultParams>? __result)
#endif
    {
        NativeGhostSystem.RefreshPeacefulDecision(__instance, ref __result);
        NativeGhostSystem.GuardDecision(__instance, ref __result);
    }
}
