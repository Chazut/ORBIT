using System.Reflection;
using Comfort.Common;
using EFT;
using EFT.InventoryLogic;
using Orbit.Core;
#if SPT5
using SPTushonka.Reflection.Patching;
#else
using SPT.Reflection.Patching;
#endif

namespace Orbit.Patches;

/// <summary>
/// Fires whenever any Player (human OR bot) picks up an item. We use this to prune the matching LooseLoot
/// waypoint from WaypointSystem so other bots don't path to an empty spot. Covers three cases the dispatcher
/// can't see on its own:
///   1. Human player grabs a loose item.
///   2. Another mod (or vanilla AI) moves an item out of the world.
///   3. A bot loots via our pipeline — the hook still fires, but
/// RemoveLooseLootByItemId is idempotent so the duplicate is cheap.
/// Not covered: Fika's ObservedPlayer overrides OnItemAddedOrRemoved with an empty body, so an item taken by
/// another player in a co-op raid never reaches this hook. <see cref="LootItemKilledPatch"/> catches those
/// from the world-object side.
/// </summary>
public class InventoryChangePatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
    {
        return typeof(Player).GetMethod(nameof(Player.OnItemAddedOrRemoved), BindingFlags.Instance | BindingFlags.Public);
    }

    [PatchPostfix]
    public static void Postfix(Item item, bool added)
    {
        if (!added || item == null) return;

#if SPT5
        var manager = OrbitSingleton<OrbitManager>.Instance;
#else
        var manager = Singleton<OrbitManager>.Instance;
#endif
        if (manager?.WaypointSystem == null) return;

        manager.WaypointSystem.RemoveLooseLootByItemId(item.Id);
    }
}
