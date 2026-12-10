using UnityEngine;

namespace Orbit.Navigation;

internal static class LootProximity
{
    internal const float ArrivalRadius = 1f;
    internal const float MaxHeight = 2.1f;

    // Measure against the item or container, not its projected waypoint. A shelf
    // above the bot's feet should not consume the horizontal approach radius.
    internal static bool WithinReach(Vector3 feet, Vector3 item)
    {
        var delta = item - feet;
        return delta.x * delta.x + delta.z * delta.z <= ArrivalRadius * ArrivalRadius
            && System.Math.Abs(delta.y) <= MaxHeight;
    }
}
