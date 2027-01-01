using System.Runtime.CompilerServices;
using EFT.Interactive;
using Orbit.Entities;
using UnityEngine;

namespace Orbit.Navigation;

internal static partial class InterchangeExitWalk
{
#if SPT5
    internal const string Car = "ex_interchange_pmc_auto";
    internal const string Room = "ex_interchange_pmc_saferoom";

#endif
    // Recorded 11SR room, south of the entrance plane at z=45.84.
    // The parking suitcase at z=46.59 and the shop upstairs are not in the room.
    internal static bool InRoom(Vector3 point) =>
        point.x >= -52.25f && point.x <= -42.7f && point.z >= 41f && point.z <= 45.62f
        && point.y >= 21f && point.y <= 23.6f;

    internal static bool Entered(Vector3 feet) => InRoom(feet) && feet.z <= 45.4f && feet.y <= 21.85f;

#if SPT5
    // The concrete floor (21.325 m) sits 1 cm below the 11SR trigger (21.335 m).
    // Check an ankle in the volume without expanding either horizontal edge.
    internal static bool InTrigger(Collider volume, Vector3 feet) =>
        Entered(feet) && ExfilArrival.BunkerContains(volume, feet + Vector3.up * .1f);
#endif
}

// ZB-013 is directly below the warehouse. A projected approach on the upper floor
// is never evidence that a bot entered the exit, even with no interior NavMesh.
internal static partial class Zb013Walk
{
    internal static bool Matches(string name) =>
        name is "EXFIL_ZONE_ZB013" or "EXFIL_ZB013" or "ex_customs_pmc_zb1013" or "ZB-013";

    internal const float Floor = -2.81f;
    internal static bool OnFloor(Vector3 feet) => Mathf.Abs(feet.y - Floor) <= .6f;

    // The trigger can start slightly above the floor. Keep the actual horizontal
    // boundary and check the lower body instead of widening it to an arrival radius.
    internal static bool InTrigger(Collider volume, Vector3 feet) => OnFloor(feet)
        && (ExfilArrival.BunkerContains(volume, feet + Vector3.up * .1f)
            || ExfilArrival.BunkerContains(volume, feet + Vector3.up * .8f));
}

/// <summary>Arrival checks shared by navigation and the car countdown. No scene scans or per-tick allocations.</summary>
internal static class ExfilArrival
{
    private sealed class Trigger(ExfiltrationPoint exfil)
    {
        public readonly Collider Collider = exfil.GetComponent<Collider>();
        public Bounds LastBounds;
        public bool HasBounds;
#if SPT5
        public System.Collections.Generic.List<Agent> RoomRiders;
        public float DepartedAt = -1f;
#endif
    }

#if SPT5
    private static readonly Orbit.Helpers.GameTable<ExfiltrationPoint, Trigger> Triggers = new();
#else
    private static readonly ConditionalWeakTable<ExfiltrationPoint, Trigger> Triggers = new();
#endif

    internal const string WoodsBunkerKey = "591afe0186f77431bd616a11";
    internal static bool RequiresOpenGate(Waypoint location) =>
        location?.Target is ExfiltrationPoint exit && (location.FactoryKeyedExit
            || string.Equals(exit.Settings?.Name, "ZB-014", System.StringComparison.OrdinalIgnoreCase));

    internal static Collider BunkerVolume(ExfiltrationPoint exit) =>
        Triggers.GetValue(exit, static point => new Trigger(point)).Collider;

    internal static bool BunkerContains(Collider volume, Vector3 feet) =>
        volume != null && volume.bounds.size.sqrMagnitude > .001f && volume.bounds.Contains(feet)
        && (volume.ClosestPoint(feet) - feet).sqrMagnitude <= .0001f;

    internal static bool IsSharedTimer(ExfiltrationPoint exfil) =>
        exfil?.Settings?.ExfiltrationType == EExfiltrationType.SharedTimer;

    internal static bool IsUnavailable(ExfiltrationPoint exfil) =>
        exfil.Status == EExfiltrationStatus.NotPresent
        || exfil.Status == EExfiltrationStatus.Hidden
        || exfil.Status == EExfiltrationStatus.AwaitsManualActivation;

#if SPT5
    private const float ApproachArrivalSqr = 1.5f * 1.5f;

    // Closing 11SR starts the game's timer before ORBIT begins its own wait.
    // The trigger is disabled before the native status change is delivered.
    internal static void BoardRoom(Agent member, ExfiltrationPoint exit)
    {
        if (!Triggers.TryGetValue(exit, out var trigger) || !trigger.HasBounds || trigger.DepartedAt >= 0f) return;
        var riders = trigger.RoomRiders ??= new();
        if (!riders.Contains(member)) riders.Add(member);
    }

    internal static void CaptureRoomDeparture(ExfiltrationPoint exit)
    {
        if (exit.Status != EExfiltrationStatus.NotPresent || !Triggers.TryGetValue(exit, out var trigger)
            || trigger.RoomRiders == null || trigger.DepartedAt >= 0f) return;
        trigger.DepartedAt = Time.time;
        for (var i = trigger.RoomRiders.Count - 1; i >= 0; i--)
            if (!WaitingInside(trigger.RoomRiders[i], exit, trigger))
                trigger.RoomRiders.RemoveAt(i);
    }

    private static bool WaitingInside(Agent member, ExfiltrationPoint exit, Trigger trigger) =>
        member.IsActive && member.Objective.Status == ObjectiveStatus.Extracting
        && member.Objective.Location?.Target == exit && InterchangeExitWalk.Entered(member.Position)
        && trigger.LastBounds.Contains(member.Position + Vector3.up * .1f);

    internal static bool CompletingRoom(Agent member, ExfiltrationPoint exit) =>
        exit.Status == EExfiltrationStatus.NotPresent && Triggers.TryGetValue(exit, out var trigger)
        && trigger.DepartedAt >= 0f && Time.time - trigger.DepartedAt <= 1f
        && trigger.RoomRiders.Contains(member) && WaitingInside(member, exit, trigger);

#endif
    internal static bool IsInside(Agent agent, Waypoint location)
    {
        if (location?.Target is not ExfiltrationPoint exfil) return false;
        var trigger = Triggers.GetValue(exfil, static point => new Trigger(point));
        var collider = trigger.Collider;
        if (Zb013Walk.Matches(location.Name))
            return exfil.Status == EExfiltrationStatus.RegularMode && location.ExfilGate != null
                && location.ExfilGate.DoorState == EDoorState.Open && Zb013Walk.InTrigger(collider, agent.Position);
#if SPT5
        // A door-side NavMesh sample or a missing collider never proves entry.
        if (location.Name == InterchangeExitWalk.Room)
        {
            if (!InterchangeExitWalk.InTrigger(collider, agent.Position)) return false;
            trigger.LastBounds = collider.bounds;
            trigger.HasBounds = true;
            return true;
        }
        if (location.Name == InterchangeExitWalk.Car && collider == null) return false;
#endif
        if (RequiresOpenGate(location))
        {
            var gate = location.ExfilGate;
            return exfil.Status == EExfiltrationStatus.RegularMode && gate != null
                && gate.DoorState == EDoorState.Open && BunkerContains(collider, agent.Position);
        }
        if (collider != null)
        {
            var bounds = collider.bounds;
            if (!IsUnavailable(exfil))
            {
                trigger.LastBounds = bounds;
                trigger.HasBounds = true;
            }
#if SPT5
            if (location.Name == InterchangeExitWalk.Car) return BunkerContains(collider, agent.Position);
            if (bounds.Contains(agent.Position)) return true;
            // Retain the approach fallback only for other conditional exits without an interior.
            return location.ExfilInteriorPosition == null && Orbit.Systems.MultiStepAccess.IsConditional(exfil)
                && (agent.Position - location.Position).sqrMagnitude <= ApproachArrivalSqr;
#else
            return bounds.Contains(agent.Position);
#endif
        }
        // Match navigation's trigger bounds. A missing collider still requires the normal 15m arrival radius.
        return (agent.Position - location.Position).sqrMagnitude <= 225f;
    }

    internal static float OutsideTriggerWait(Agent agent)
    {
        var objective = agent.Objective;
        if (objective.ExfilOutsideTriggerSince < 0f
            || (agent.Position - objective.ExfilOutsideTriggerLastPosition).sqrMagnitude > 1f)
        {
            objective.ExfilOutsideTriggerSince = Time.time;
            objective.ExfilOutsideTriggerLastPosition = agent.Position;
        }
        return Time.time - objective.ExfilOutsideTriggerSince;
    }

    // NotPresent disables the collider before OnStatusChanged fires. Use the last live
    // bounds with the bot's current position only for an already registered departure.
    internal static bool IsInsideDepartingCar(Agent agent, Waypoint location)
    {
        if (location?.Target is not ExfiltrationPoint exfil
            || !Triggers.TryGetValue(exfil, out var trigger)) return false;
        return trigger.Collider != null
            ? trigger.HasBounds && trigger.LastBounds.Contains(agent.Position)
            : (agent.Position - location.Position).sqrMagnitude <= 225f;
    }

    internal static void Abandon(Agent agent, Waypoint location, bool squadWide = true)
    {
        var squad = agent.Squad;
        if (squadWide && squad != null)
        {
            squad.CompletedPoiIds.Add(location.Id);
            squad.NearestExfilCached = null;
            squad.NearestExfilCachedAt = -999f;
            if (squad.Objective.Location?.Id == location.Id)
                squad.Objective.Location = null;
        }
        if (agent.SoloExtractTarget?.Id == location.Id)
            agent.SoloExtractTarget = null;
        agent.Objective.Location = null;
        agent.Objective.SplinterParent = null;
        agent.Objective.ArrivalPath = null;
        agent.Objective.ExfilOutsideTriggerSince = -1f;
        agent.Objective.DispatchTime = Time.time;
        agent.Objective.Status = ObjectiveStatus.None;
        // Preserve solo/squad extraction intent; the dispatcher selects another eligible exit.
    }
}
