using System.Collections.Generic;
using EFT.Interactive;
using UnityEngine;
using static Orbit.Navigation.PhysicalWalk;

namespace Orbit.Navigation;

// Keep the verified 11SR walk private to the assigned bot. Never add a link
// across the locked door to the global mesh.
internal static partial class InterchangeExitWalk
{
    internal static readonly Vector3 Outside = new(-51.34f, 21.36f, 46.75f);
    internal static readonly Vector3 Inside = new(-51.22f, 21.33f, 44.48f);
    internal static bool MatchesDoor(WorldInteractiveObject door) =>
        door != null && door.Id == "Shopping_Mall_DesignStuff_00051"
        && (door.transform.position - Outside).sqrMagnitude <= 9f;

    internal static bool AtEntrance(Vector3 feet) => Mathf.Abs(feet.y - Outside.y) <= .6f
        && (feet - Outside).sqrMagnitude <= 36f;

    internal static bool TryRoomWalk(Vector3 from, Vector3 goal, Door door, out Vector3[] path)
    {
        path = null;
        if (door == null || door.DoorState != EDoorState.Open || (from - Outside).sqrMagnitude > 144f
            || Mathf.Abs(from.y - Outside.y) > .6f) return false;
        var entering = !Entered(from);
        var leaving = !Entered(goal);
        var corners = new List<Vector3>(6) { from };
        if (entering || leaving)
        {
            if (entering && leaving)
            {
                // Combat can hand control back mid-exit, just outside the room bounds.
                if ((goal - Outside).sqrMagnitude > .0001f || from.z < 45.4f || from.z > Outside.z
                    || Mathf.Abs(from.x - Outside.x) > .6f || !Append(corners, Outside)
                    || (corners[corners.Count - 1] - Outside).sqrMagnitude > .25f) return false;
                path = corners.ToArray();
                return true;
            }
            // A resumed operator can already be in the doorway.
            if (entering && (from.z > Outside.z || Mathf.Abs(from.x - Outside.x) > .3f)
                && !Append(corners, Outside)) return false;
            if (!Append(corners, Inside)) return false;
            if (leaving && !Append(corners, Outside)) return false;
        }
        if (!Append(corners, goal)) return false;
        var end = corners[corners.Count - 1];
        if (leaving ? (end - Outside).sqrMagnitude > .25f : !Entered(end)) return false;
        path = corners.ToArray();
        return true;
    }

#if SPT5
    internal static bool TryRoomGoal(Collider trigger, out Vector3 goal)
    {
        goal = default;
        if (trigger == null) return false;
        // The middle of the trigger is preferable to the first point past the door.
        var center = trigger.bounds.center;
        center.y = Inside.y;
        for (var i = 0; i < 6; i++)
        {
            var seed = i == 0 ? center : Inside + Vector3.right * ((i - 1) * 1.3f);
            if (!Entered(seed) || !Ground(seed, out var feet) || !InTrigger(trigger, feet)) continue;
            if (Physics.CheckCapsule(feet + Vector3.up * .4f, feet + Vector3.up * 1.45f,
                .25f, Mask, QueryTriggerInteraction.Ignore)) continue;
            goal = feet;
            return true;
        }
        return false;
    }

    internal static bool TryCarWalk(Vector3 approach, Collider trigger, out Vector3[] path)
    {
        path = null;
        if (trigger == null || trigger.bounds.size.sqrMagnitude < .001f) return false;
        var bounds = trigger.bounds;
        var center = bounds.center;
        // Try the road first, then either side of the parked vehicle.
        for (var i = 0; i < 9; i++)
        {
            var goal = center;
            goal.x += bounds.extents.x * .75f;
            goal.z += (i % 3 == 0 ? 0f : i % 3 == 1 ? .7f : -.7f) * bounds.extents.z;
            var corners = new List<Vector3>(12) { approach };
            if (i >= 3)
            {
                var bend = i < 6 ? new Vector3(approach.x, approach.y, goal.z)
                    : new Vector3((approach.x + goal.x) * .5f, approach.y, goal.z);
                if (!Append(corners, bend)) continue;
            }
            if (!Append(corners, goal) || !ExfilArrival.BunkerContains(trigger, corners[corners.Count - 1])) continue;
            path = corners.ToArray();
            return true;
        }
        return false;
    }
#endif
}
