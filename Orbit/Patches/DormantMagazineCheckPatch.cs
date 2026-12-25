#if SPT5
using System;
using System.Reflection;
using EFT;
using HarmonyLib;
using Orbit.Systems;
using SPTushonka.Reflection.Patching;

namespace Orbit.Patches;

// Vanilla patrol can request another magazine check while the body is asleep.
// Return the normal refusal at the request boundary so no animation timer starts.
internal sealed class DormantMagazineCheckPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod() =>
        AccessTools.Method(typeof(Player.FirearmController), nameof(Player.FirearmController.CheckAmmo), Type.EmptyTypes);

    [PatchPrefix]
    public static bool Prefix(Player.FirearmController __instance, ref bool __result)
    {
        var player = __instance._player;
        if (player == null || !player.IsAI || !DormancySystem.IsDormantProfile(player.ProfileId)) return true;
        __result = false;
        return false;
    }
}
#endif
