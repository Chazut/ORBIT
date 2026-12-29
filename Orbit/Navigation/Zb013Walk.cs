using System.Collections.Generic;
using EFT.Interactive;
using Orbit.Entities;
using UnityEngine;

namespace Orbit.Navigation;

internal static partial class Zb013Walk
{
    // Recorded basement route on Customs. The door opens onto an unmeshed corridor
    // on some builds. The NavMesh, including the floor above it, stays untouched.
    internal static readonly Vector3 Outside = new(199.32f, Floor, -145.25f);
    private static readonly Vector3 Inside = new(199.86f, Floor, -147.37f);

    private static bool InCorridor(Vector3 point) => OnFloor(point)
        && point.z <= Outside.z && point.z >= -157f && point.x >= 198f && point.x <= 204f;

    internal static bool CanStart(Vector3 feet, Waypoint exit) =>
        OnFloor(feet) && ((feet - exit.Position).sqrMagnitude <= 4f || InCorridor(feet));

    internal static bool OwnsWalk(Agent agent)
    {
        var objective = agent.Objective;
        var exit = objective?.Location;
        if (exit == null || !Matches(exit.Name) || exit.ExfilInteriorPosition.HasValue
            || !CanStart(agent.Position, exit)) return false;
        return objective.Status == ObjectiveStatus.Extracting
            || objective.Status == ObjectiveStatus.Moving && agent.Movement.Status == MovementStatus.Moving
            && InCorridor(agent.Movement.Target) && agent.Movement.Target.z < Inside.z;
    }

    internal static bool TryWalk(Vector3 feet, Waypoint exit, out Vector3[] path)
    {
        path = null;
        if (!CanStart(feet, exit) || exit.ExfilGate == null || exit.ExfilGate.DoorState != EDoorState.Open
            || exit.Target is not ExfiltrationPoint exfil || exfil.Status != EExfiltrationStatus.RegularMode)
            return false;
        var trigger = ExfilArrival.BunkerVolume(exfil);
        if (trigger == null) return false;
        var goal = trigger.bounds.center;
        goal.y = Floor;
        if (!InCorridor(goal) || !InTrigger(trigger, goal)) return false;
        var corners = new List<Vector3>(6) { feet };
        // A bot resuming after combat may already be past one or both thresholds.
        if ((feet.z > Outside.z || feet.z > -145.9f && Mathf.Abs(feet.x - Outside.x) > .14f)
            && !PhysicalWalk.Append(corners, Outside)) return false;
        if (feet.z > Inside.z && !PhysicalWalk.Append(corners, Inside)) return false;
        if (!PhysicalWalk.Append(corners, goal) || !InTrigger(trigger, corners[corners.Count - 1])) return false;
        path = corners.ToArray();
        return true;
    }
}
