using UnityEngine;

namespace Orbit.Navigation;

internal static class LootProximity
{
    internal const float ArrivalRadius = 1f;
    internal const float NavSnapRadius = 4f;
    internal const float MaxHeight = 2.1f;

    internal static bool BeyondDoor(Vector3 threshold, Vector3 inward, Vector3 item)
    {
        var offset = item - threshold;
        return System.Math.Abs(offset.y) <= MaxHeight && offset.x * offset.x + offset.z * offset.z <= 36f
            && offset.x * inward.x + offset.z * inward.z > .1f;
    }

    internal static bool IsFallbackStand(Vector3 feet, Vector3 item)
    {
        var offset = item - feet;
        return System.Math.Abs(offset.y) <= MaxHeight && offset.x * offset.x + offset.z * offset.z <= 2.5f * 2.5f;
    }

    // Detect a bad waypoint projection before dispatch. A shelf above the
    // bot's feet should not consume the horizontal approach radius.
    internal static bool IsNearbyStand(Vector3 feet, Vector3 item)
    {
        var delta = item - feet;
        return delta.x * delta.x + delta.z * delta.z <= ArrivalRadius * ArrivalRadius
            && System.Math.Abs(delta.y) <= MaxHeight;
    }
}
