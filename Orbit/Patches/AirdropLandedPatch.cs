using System;
using System.Reflection;
using EFT.Airdrop;
using EFT.Interactive;
#if SPT5
using SPTushonka.Reflection.Patching;
#else
using SPT.Reflection.Patching;
#endif

namespace Orbit.Patches;

/// <summary>
/// Fires when an airdrop's landing animation completes — we surface the fresh LootableContainer so the
/// waypoint system can register it as a runtime POI mid-raid.
/// </summary>
public class AirdropLandedPatch : ModulePatch
{
    public static Action<LootableContainer> OnAirdropLanded;

    protected override MethodBase GetTargetMethod()
    {
        return typeof(ClientAirDrop).GetMethod(nameof(ClientAirDrop.PlayLandingSound));
    }

    [PatchPostfix]
    public static void Postfix(ClientAirDrop __instance)
    {
        var lootableContainer = __instance._syncObject.GetComponentInChildren<LootableContainer>();
        Orbit.Navigation.AirdropVisibility.Register(lootableContainer, __instance._syncObject.transform);
        OnAirdropLanded?.Invoke(lootableContainer);
    }
}
