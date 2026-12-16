using System.Reflection;
using System.Runtime.CompilerServices;
using EFT.Vehicle;
using HarmonyLib;
using Orbit.Systems;
using SPT.Reflection.Patching;
using UnityEngine;

namespace Orbit.Patches;

// Suppress only the proximity vote. The layer still checks every other danger
// and its native continuation query sees exactly the same BTR decision.
public sealed class ParkedBtrPatch : ModulePatch
{
    private static readonly ConditionalWeakTable<BTRVehicle, BtrStopWatch> Stops = new();

    protected override MethodBase GetTargetMethod()
        => AccessTools.Method(typeof(BotBewareBTR), nameof(BotBewareBTR.ShallRunAway));

    // Sample independently of the 40 m vote. A bot can step out of range
    // and back in without the parked vehicle having moved at all.
    internal static void ObserveVehicle()
    {
        var controller = BtrController.Instance;
        var vehicle = controller == null ? null : controller.BtrVehicle;
        if (vehicle == null) return;
        Stops.GetValue(vehicle, static _ => new BtrStopWatch()).Parked(vehicle.transform.position, Time.time,
            vehicle.BtrState is EBtrState.Stop or EBtrState.StopPaid, float.MaxValue);
    }

    [PatchPostfix]
    public static void Postfix(BotBewareBTR __instance, ref bool __result)
    {
        if (!__result) return;
        var owner = __instance._owner;
        if (owner == null || !BypassGate.IsManaged(owner, owner.Brain?.BaseBrain)) return;
        var controller = BtrController.Instance;
        var vehicle = controller == null ? null : controller.BtrVehicle;
        if (vehicle == null) return;
        var position = vehicle.transform.position;
        bool parked = Stops.GetValue(vehicle, static _ => new BtrStopWatch()).Parked(position, Time.time,
            vehicle.BtrState is EBtrState.Stop or EBtrState.StopPaid, (owner.Position - position).sqrMagnitude);
        if (parked && owner.Memory != null && !owner.Memory.IsUnderFire) __result = false;
    }
}
