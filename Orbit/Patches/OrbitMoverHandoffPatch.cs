using System.Reflection;
using Comfort.Common;
using Orbit.Core;
using Orbit.Systems;
using UnityEngine;
#if SPT5
using SPTushonka.Reflection.Patching;
#else
using SPT.Reflection.Patching;
#endif

namespace Orbit.Patches;

// Guard the destination selection itself: skipping Teleport would still let SetPlayerToNavMesh
// feed the rejected destination into SetPosition and the next movement tick.
public class OrbitMoverHandoffFallbackPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
        => typeof(BotMover).GetMethod(nameof(BotMover.FindBetterPosition));

    internal static OrbitMovementRecovery Pending(BotMover mover)
    {
        var bot = mover?._owner;
        if (bot == null || bot.IsDead) return null;
#if SPT5
        var agent = OrbitSingleton<BotRoster>.Instance?.GetAgent(bot);
        return agent != null && Orbit.Helpers.Same.Ref(agent.Bot, bot) && !agent.IsActive && !agent.IsDormant
#else
        var agent = Singleton<BotRoster>.Instance?.GetAgent(bot);
        return agent != null && ReferenceEquals(agent.Bot, bot) && !agent.IsActive && !agent.IsDormant
#endif
            && agent.Stuck.Recovery.HandoffPending ? agent.Stuck.Recovery : null;
    }

    [PatchPrefix]
#if SPT5
    // SPT 5.0: 1.3.5 changed it to bool FindBetterPosition(Vector3 castPoint, out Vector3 betterPosition)
    // (4.1: Vector3 FindBetterPosition(Vector3)). Hand back the fallback as a found position.
    public static bool Prefix(BotMover __instance, ref bool __result, ref Vector3 betterPosition)
#else
    public static bool Prefix(BotMover __instance, ref Vector3 __result)
#endif
    {
        var recovery = Pending(__instance);
        if (recovery == null) return true;
#if SPT5
        betterPosition = recovery.HandoffFallback(__instance);
        __result = true;
#else
        __result = recovery.HandoffFallback(__instance);
#endif
        return false;
    }
}

public class OrbitMoverHandoffLinkedPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
        => typeof(BotMover).GetMethod(nameof(BotMover.SetPlayerToNavMesh));

    [PatchPostfix]
    public static void Postfix(BotMover __instance, EBotLinkResult __result)
        => OrbitMoverHandoffFallbackPatch.Pending(__instance)?.ConfirmNativeLink(__instance, __result);
}
