using System;
using Orbit.Navigation;
using UnityEngine;
using UnityEngine.AI;

namespace Orbit.Systems;

internal sealed class UnlockedDoorEntry
{
    internal enum Result { Working, Entered, Unavailable }
    private NavMeshPath _path;
    private Vector3 _orderedPoint;
    private float _orderedDistance;
    private bool _hasOrder;
    private int _attempts;
    private float _next;
    internal bool AlternateRoute;
    internal float ClosedSince = -1f;
    internal float PollAt;
    internal bool Entered { get; private set; }

    internal Result Tick(Vector3 feet, Vector3 center, Vector3 inward, Func<Vector3, bool> inside,
        float now, bool moving, Action<Vector3> walk, Func<Vector3, bool> cross,
        Vector3? surveyedStand = null, bool open = true)
    {
        var offset = feet - center;
        float depth = Vector3.Dot(offset, inward);
        // Near a portal acoustic boxes can overlap the corridor. Require the body
        // to be clearly across its plane there. An already entered building can wrap around it.
        bool nearDoor = offset.x * offset.x + offset.z * offset.z < 9f;
        if ((inside != null ? inside(feet) && (!nearDoor || depth >= .4f)
                            : Entered || nearDoor && depth >= .55f && Mathf.Abs(offset.y) < 2f))
        {
            Entered = true;
            _attempts = 0;
            return Result.Entered;
        }
        Entered = false;
        if (!open) return Result.Unavailable;
        if (now < _next) return Result.Working;
        var distance = Vector3.Distance(feet, _orderedPoint);
        if (_hasOrder && moving && distance > .5f && distance < _orderedDistance - .3f)
        {
            _orderedDistance = distance;
            _next = now + .75f;
            return Result.Working;
        }
        _hasOrder = false;
        if (_attempts >= 9) return Result.Unavailable;
        int variant = _attempts++ % 3;
        float lateral = variant == 0 ? 0f : variant == 1 ? .28f : -.28f;
        var axis = new Vector3(inward.z, 0, -inward.x);
        var sill = center + axis * lateral - Vector3.up;
        _next = now + 1f;
        if (!Stand(surveyedStand ?? sill + inward * 1.15f, center, inward, true, out var destination)
            || inside != null && !inside(destination)) return Result.Working;
        // Even a complete navmesh path can lead into the adjoining wall. After a
        // motionless direct order, return to the approach side of the actual doorway.
        if (cross(destination) || variant == 0 && Walk(feet, destination, walk))
            Track(feet, destination, now);
        else if (Stand(sill - inward * .9f, center, inward, false, out var approach)
            && (feet - approach).sqrMagnitude > .16f && Walk(feet, approach, walk))
            Track(feet, approach, now);
        else if (variant != 0 && Walk(feet, destination, walk))
            Track(feet, destination, now);
        return Result.Working;
    }

    private void Track(Vector3 feet, Vector3 target, float now)
    {
        _hasOrder = true;
        _orderedPoint = target;
        _orderedDistance = Vector3.Distance(feet, target);
        _next = now + 2f;
    }

    private static bool Stand(Vector3 seed, Vector3 center, Vector3 inward, bool farSide, out Vector3 feet)
    {
        bool hit = NavMesh.SamplePosition(seed, out var sample, .85f, NavMesh.AllAreas);
        feet = sample.position;
        float side = Vector3.Dot(feet - center, inward);
        return hit && Mathf.Abs(feet.y - seed.y) <= .8f && (farSide ? side > .45f : side < -.3f)
            && !DangerZones.IsInside(feet);
    }

    private bool Walk(Vector3 from, Vector3 to, Action<Vector3> issue)
    {
        _path ??= new NavMeshPath();
        if (!NavMesh.CalculatePath(from, to, NavMesh.AllAreas, _path)
            || _path.status != NavMeshPathStatus.PathComplete) return false;
        var corners = _path.corners;
        if (corners is not { Length: >= 2 } || (corners[0] - from).sqrMagnitude > .36f
            || (corners[corners.Length - 1] - to).sqrMagnitude > .25f) return false;
        issue(to);
        return true;
    }
}
