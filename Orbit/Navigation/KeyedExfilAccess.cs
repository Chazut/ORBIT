using System.Collections.Generic;
using EFT.Interactive;
using Orbit.Entities;
using Orbit.Helpers;
using UnityEngine;

namespace Orbit.Navigation;

internal static class KeyedExfilAccess
{
    internal const float FactoryChance = .10f;
    private const string FactoryEmergencyKey = "5448ba0b4bdc2d02308b456c";

    // Match the native exit to its own door. An office on another floor uses the same key.
    internal static void BindFactoryGate(Waypoint point, IReadOnlyDictionary<string, Door> doors)
    {
        var doorId = (point.Target as ExfiltrationPoint)?.Settings?.Name switch
        {
            "Cellars" => "door_Factory_Rework_Basement_00006",
            "Gate m" => "door_Factory_Rework_Areas_00006",
            _ => null
        };
        if (doorId == null) return;
        point.FactoryKeyedExit = true;
        point.ExfilGate = doors.TryGetValue(doorId, out var door) && door != null && door.KeyId == FactoryEmergencyKey
            ? door : null;
    }

    internal static bool Applies(Waypoint point) => ExfilArrival.RequiresOpenGate(point);

    internal static bool Available(Waypoint point) =>
        point.ExfilGate != null && point.Target is ExfiltrationPoint { Status: EExfiltrationStatus.RegularMode };

    internal static bool Accepted(Squad squad, Agent solo) =>
        (solo == null ? squad.KeyedExfilChoice : solo.SoloKeyedExfilChoice) == true;

    internal static bool Choose(Squad squad, Agent solo, Waypoint point, bool? pmc)
    {
        if (pmc != true || !Available(point)) return false;
        ref var choice = ref (solo == null ? ref squad.KeyedExfilChoice : ref solo.SoloKeyedExfilChoice);
        if (choice.HasValue) return choice.Value;
        var chance = squad.Personality?.LockedDoorUnlockProba ?? Sain.PersonalityFallback.LockedDoorUnlockProba;
        if (point.FactoryKeyedExit) chance = System.Math.Min(chance, FactoryChance);
        choice = chance >= 1f || chance > 0f && UnityEngine.Random.value < chance;
        var source = point.FactoryKeyedExit ? "FACTORY EXFIL" : "WOODS BUNKER";
        Log.Info($"{source}: {squad} solo={solo?.Id} choice={(choice.Value ? "accept" : "skip")} chance={chance:P0} gate={point.ExfilGate.DoorState}");
        return choice.Value;
    }

    // A closed gate must be reachable from the public side even while its NavMesh cut is active.
    // Once open, target the real volume even if its interior mesh could not be sampled at map load.
    internal static Vector3 Destination(Waypoint point)
    {
        if (Applies(point))
        {
            if (point.ExfilGate != null && point.ExfilGate.DoorState != EDoorState.Open)
            {
                if (point.ExfilGateApproach.HasValue) return point.ExfilGateApproach.Value;
                var hinge = point.ExfilGate.transform.position;
                if (point.ExfilGate.DoorState is not (EDoorState.Locked or EDoorState.Shut)) return hinge;
                var volume = ExfilArrival.BunkerVolume((ExfiltrationPoint)point.Target);
                var room = volume != null ? volume.bounds.center : point.ExfilInteriorPosition ?? point.Position;
                // EFT returns the caller's Y and chooses the handle side from the caller's XZ.
                // Use a probe outside the room at bunker height, even when the PMC is still on the surface.
                var outside = new Vector3(2f * hinge.x - room.x, point.ExfilInteriorPosition?.y ?? hinge.y,
                    2f * hinge.z - room.z);
                var standing = point.ExfilGate.GetInteractionPosition(outside);
                point.ExfilGateApproach = standing;
                return standing;
            }
            if (!point.ExfilInteriorPosition.HasValue && ExfilArrival.BunkerVolume((ExfiltrationPoint)point.Target) is { } roomVolume)
                return roomVolume.bounds.center;
        }
        return point.ExfilInteriorPosition ?? point.Position;
    }
}
