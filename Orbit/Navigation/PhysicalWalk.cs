using System.Collections.Generic;
using UnityEngine;

namespace Orbit.Navigation;

// Validate a short walk across a local gap in the baked mesh without adding a global link.
internal static class PhysicalWalk
{
    internal static int Mask => LayersMaskController.HighPolyWithTerrainMask | (1 << LayersMaskController.DoorLayer);

    internal static bool Ground(Vector3 seed, out Vector3 feet)
    {
        feet = default;
        if (!Physics.Raycast(seed + Vector3.up * .55f, Vector3.down, out var hit, 1.15f,
            LayersMaskController.HighPolyWithTerrainMask, QueryTriggerInteraction.Ignore)
            || hit.normal.y < .72f || DangerZones.IsInside(hit.point)) return false;
        feet = hit.point;
        return true;
    }

    // No long blind segments. Sample the floor, reject steps and voids, and
    // sweep the whole body against doors, walls and props along each segment.
    internal static bool Append(List<Vector3> corners, Vector3 goal)
    {
        var start = corners[corners.Count - 1];
        var span = goal - start;
        span.y = 0f;
        var count = Mathf.Max(1, Mathf.CeilToInt(span.magnitude / .6f));
        if (count > 65) return false;
        var from = start;
        for (var i = 1; i <= count; i++)
        {
            var sample = start + span * ((float)i / count);
            sample.y = from.y;
            if (!Ground(sample, out var to) || Mathf.Abs(to.y - from.y) > .32f) return false;
            var delta = to - from;
            if (delta.sqrMagnitude > .0001f && Physics.CapsuleCast(from + Vector3.up * .41f,
                from + Vector3.up * 1.47f, .235f, delta.normalized, out _, delta.magnitude, Mask,
                QueryTriggerInteraction.Ignore)) return false;
            if (i == count || Mathf.Abs(to.y - corners[corners.Count - 1].y) > .12f) corners.Add(to);
            from = to;
        }
        return true;
    }
}
