using Orbit.Navigation;
using UnityEngine;

namespace Orbit.Systems;

internal static class ScavPatrol
{
    internal const string Tag = "LocalPatrol";
    internal const float MaxRouteLength = 60f;

    internal static bool WithinZone(Vector3 origin, Vector3 target)
    {
        var offset = target - origin;
        return Mathf.Abs(offset.y) <= 2f && offset.sqrMagnitude is >= 144f and <= 1600f;
    }

    internal static bool SafeRoute(Vector3 origin, Vector3 target, Vector3[] corners)
    {
        if (corners == null || corners.Length < 2 || (corners[0] - origin).sqrMagnitude > 2.25f
            || (corners[^1] - target).sqrMagnitude > 1f) return false;
        float distance = 0;
        for (int i = 1; i < corners.Length; i++)
        {
            var point = corners[i];
            var length = Vector3.Distance(point, corners[i - 1]);
            distance += length;
            if (distance > MaxRouteLength || Mathf.Abs(point.y - origin.y) > 2f || DangerZones.IsInside(point)) return false;
            for (float step = 2f; step < length; step += 2f)
                if (DangerZones.IsInside(Vector3.Lerp(corners[i - 1], point, step / length))) return false;
        }
        return true;
    }
}
