#if SPT5
using System.Reflection;
using EFT.Interactive;
using EFT.InventoryLogic;
using Orbit.Core;
using SPTushonka.Reflection.Patching;

namespace Orbit.Patches;

// Mod-spawned containers can be outside LocationScene's baked list.
internal sealed class LateContainerInitPatch : ModulePatch
{
    internal static bool Ready { get; set; }

    protected override MethodBase GetTargetMethod() =>
        typeof(LootableContainer).GetMethod(nameof(LootableContainer.Init), new[] { typeof(ItemController) });

    [PatchPostfix]
    public static void Postfix(LootableContainer __instance) =>
        OrbitSingleton<OrbitManager>.Instance?.WaypointSystem?.TrackLateContainer(__instance);
}
#endif
