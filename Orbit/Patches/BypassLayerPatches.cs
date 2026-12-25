using System.Reflection;
using Comfort.Common;
using EFT;
using HarmonyLib;
using Orbit.Core;
#if SPT5
using SPTushonka.Reflection.Patching;
#else
using SPT.Reflection.Patching;
#endif

namespace Orbit.Patches;

internal static class BypassGate
{
    internal static bool IsManaged(BotOwner bot, BaseBrain brain)
    {
#if SPT5
        if (bot == null || brain == null || !Orbit.Helpers.Same.Ref(brain, bot.Brain?.BaseBrain)) return false;
        var agent = OrbitSingleton<BotRoster>.Instance?.GetAgent(bot);
        return agent != null && Orbit.Helpers.Same.Ref(agent.Bot, bot) && Orbit.Helpers.Same.Ref(agent.ManagedBrain, brain)
#else
        if (bot == null || brain == null || !ReferenceEquals(brain, bot.Brain?.BaseBrain)) return false;
        var agent = Singleton<BotRoster>.Instance?.GetAgent(bot);
        return agent != null && ReferenceEquals(agent.Bot, bot) && ReferenceEquals(agent.ManagedBrain, brain)
#endif
            && !Api.OrbitBotControl.IsBotExcluded(bot);
    }

    public static bool ShouldBypassForOrbitBot(BaseLogicLayerSimple layer)
    {
#if SPT5
        var roster = OrbitSingleton<BotRoster>.Instance;
#else
        var roster = Singleton<BotRoster>.Instance;
#endif
        return roster != null && roster.IsOrbitActive(layer._owner);
    }
}

/// <summary>Disables BSG's AssaultEnemyFar for ORBIT bots — it overrides our cell dispatch at long range.</summary>
public class AssaultEnemyFarBypassPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(AssaultEnemyFarLayer), nameof(AssaultEnemyFarLayer.ShallUseNow));
    }

    [PatchPrefix]
    public static bool Patch(AssaultEnemyFarLayer __instance, ref bool __result)
    {
        if (!BypassGate.ShouldBypassForOrbitBot(__instance)) return true;
        __result = false;
        return false;
    }
}

/// <summary>Disables BSG's Exfiltration layer for ORBIT bots — ExtractAction handles exfil routing.</summary>
public class ExfilLayerBypassPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(ExfiltrationLayer), nameof(ExfiltrationLayer.ShallUseNow));
    }

    [PatchPrefix]
    public static bool Patch(ExfiltrationLayer __instance, ref bool __result)
    {
        var bot = __instance._owner;
        if (!BypassGate.IsManaged(bot, bot?.Brain?.BaseBrain)) return true;
        __result = false;
        return false;
    }
}

#if SPT5
/// <summary>
/// Disables BSG's LootPatrol for ORBIT bots. 4.1 strips the layer by name through BigBrain; 1.3.5 renamed it
/// ("LootPatrolExtended"), and BigBrain misses layers the game adds after the brain's Activate. Bots ORBIT does not
/// control keep the layer.
/// </summary>
public class LootPatrolBypassPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(LootPatrolLayer), nameof(LootPatrolLayer.ShallUseNow));
    }

    [PatchPrefix]
    public static bool Patch(LootPatrolLayer __instance, ref bool __result)
    {
        var bot = __instance._owner;
        if (!BypassGate.IsManaged(bot, bot?.Brain?.BaseBrain)) return true;
        __result = false;
        return false;
    }
}

#else
/// <summary>Disables BSG's PtrlBirdEye for ORBIT bots — it breaks Goons squad cohesion.</summary>
public class PtrlBirdEyeBypassPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(BirdEyePatrolLayer), nameof(BirdEyePatrolLayer.ShallUseNow));
    }

    [PatchPrefix]
    public static bool Patch(BirdEyePatrolLayer __instance, ref bool __result)
    {
        if (!BypassGate.ShouldBypassForOrbitBot(__instance)) return true;
        __result = false;
        return false;
    }
}
#endif
