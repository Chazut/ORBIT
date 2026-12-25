#if SPT5
using System.Reflection;
using Comfort.Common;
using EFT;
using HarmonyLib;
using SPTushonka.Reflection.Patching;

namespace Orbit.Patches;

// BirdHold subscribes in its constructor, even when another layer handles combat.
// Its inventory event handoff assumes both targets still resolve in the live player list.
internal sealed class BirdEyeHoldTargetPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod() =>
        AccessTools.Method(typeof(BirdEyeHoldLayer), nameof(BirdEyeHoldLayer.OnGoalEnemyChanged));

    [PatchPrefix]
    public static bool Prefix(BirdEyeHoldLayer __instance)
    {
        var world = Singleton<GameWorld>.Instance;
        var memory = __instance._owner?.Memory;
        if (world == null || memory == null) return false;

        // A dead or extracted target can no longer be looked up for unsubscription.
        // Drop only the layer's stale reference. Keep the shared goal and its other listeners intact.
        var previous = __instance._lastEnemy;
        if (previous != null && !Resolves(world, previous)) __instance._lastEnemy = null;
        var next = memory.GoalEnemy;
        return next == null || Resolves(world, next);
    }

    private static bool Resolves(GameWorld world, EnemyInfo enemy) =>
        enemy.Person is { } player && world.GetAlivePlayerByRaidID(player.RaidId) != null;
}
#endif
