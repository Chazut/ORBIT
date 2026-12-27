using EFT.Interactive;
using UnityEngine;
using UnityEngine.AI;

namespace Orbit.Navigation;

internal static class ExfilNavigation
{
    internal static bool IsBlacklisted(string mapId, string sceneName, string settingsName)
    {
#if SPT5
        // Factory's Courtyard Gate has a reachable approach about 17 m short of the exit.
        // The scene name is available before EFT loads the exit settings. Gate 0 is a different exit.
        const System.StringComparison ignoreCase = System.StringComparison.OrdinalIgnoreCase;
        if (string.Equals(mapId, "factory4_day", ignoreCase)
            || string.Equals(mapId, "factory4_night", ignoreCase)
            || string.Equals(mapId, "factory_event", ignoreCase))
            return string.Equals(sceneName, "exit_o", ignoreCase) || string.Equals(settingsName, "Gate_o", ignoreCase);
#endif
        return false;
    }

    // Loading-only fallback for triggers whose pivot/interior has no NavMesh. Keep
    // the nearest approach on the same level; runtime still checks route and entry.
#if SPT5
    // SPT 5.0 (1.3.5): the bot navmesh now stops ~20 m short of some map-edge exits (Interchange Emercom and
    // Railway, PMC and scav). Was 15 m. The bot walks to the mesh edge and GotoObjectiveAction's 15 s
    // outside-trigger fallback extracts it there, as it already did for any exit it could not step inside.
    // The car still needs a separate walk into its real trigger from this approach.
    private const float ApproachReach = 30f;

#endif
    internal static bool TryApproachPoint(ExfiltrationPoint exfil, out Vector3 position)
    {
        position = default;
        var collider = exfil.GetComponent<Collider>();
        if (collider == null || collider.bounds.size.sqrMagnitude < .001f) return false;
        var bounds = collider.bounds;
        var best = float.MaxValue;
#if SPT5
        // SPT 5.0 (1.3.5): map-edge exits have huge triggers whose bottom sits metres under the ground
        // (Lighthouse Coastal South Road ~27 m tall, Path to Shoreline ~49 m), so the base level found nothing
        // within its 2.5 m height window. Tall boxes get more levels, 3 m apart, lowest first; the scan stops at the
        // first level with any hit, so the lowest floor wins and short triggers keep their 25 probes.
        var levels = bounds.size.y > 3f ? 1 + Mathf.Min(12, Mathf.CeilToInt((bounds.size.y - 3.5f) / 3f)) : 1;
        for (var point = 0; point < 25 * levels; point++)
        {
            if (point > 0 && point % 25 == 0 && best < float.MaxValue) break;
#else
        for (var point = 0; point < 25; point++)
        {
#endif
            var probe = new Vector3(bounds.center.x + (point % 5 - 2) * bounds.extents.x * .5f,
#if SPT5
                Mathf.Min(bounds.min.y + Mathf.Min(.5f, bounds.extents.y) + point / 25 * 3f, bounds.max.y),
                bounds.center.z + (point / 5 % 5 - 2) * bounds.extents.z * .5f);
            if (!NavMesh.SamplePosition(probe, out var hit, ApproachReach, NavMesh.AllAreas)) continue;
#else
                bounds.min.y + Mathf.Min(.5f, bounds.extents.y),
                bounds.center.z + (point / 5 - 2) * bounds.extents.z * .5f);
            if (!NavMesh.SamplePosition(probe, out var hit, 15f, NavMesh.AllAreas)) continue;
#endif
            var edge = collider.ClosestPoint(hit.position);
            if (Mathf.Abs(hit.position.y - probe.y) > 2.5f || DangerZones.IsInside(hit.position)) continue;
            var distance = (hit.position - edge).sqrMagnitude;
#if SPT5
            if (distance > ApproachReach * ApproachReach || distance >= best) continue;
#else
            if (distance > 225f || distance >= best) continue;
#endif
            best = distance; position = hit.position;
        }
        return best < float.MaxValue;
    }

    // Only called while gathering exits, not per bot or per frame. Broad samples can pick the
    // roof above a bunker; every candidate here must belong to the actual trigger volume.
    internal static bool TryInteriorPoint(ExfiltrationPoint exfil, out Vector3 position)
    {
        position = default;
        var collider = exfil.GetComponent<Collider>();
        if (collider == null) return false;
        var bounds = collider.bounds;
        if (bounds.size.sqrMagnitude < 0.001f) return false;
#if SPT5
        // SPT 5.0 (1.3.5): many exit triggers are tall boxes sunk into the ground (Interchange Emercom: floor
        // ~5.5 m above the box's bottom; Lighthouse Coastal South Road), so the three base layers only probe
        // underground and the exit was dropped at load. Tall boxes get extra layers every 1.5 m up to the top,
        // still bottom-up, so the lowest surface inside the trigger (a bunker floor before its roof) wins.
        var extra = bounds.size.y > 3f ? Mathf.Min(16, Mathf.CeilToInt((bounds.size.y - 2.45f) / 1.5f)) : 0;
        for (var layer = 0; layer < 3 + extra; layer++)
#else
        for (var layer = 0; layer < 3; layer++)
#endif
        {
            var y = layer == 0 ? bounds.min.y + Mathf.Min(0.2f, bounds.extents.y)
#if SPT5
                : layer == 1 ? bounds.min.y + Mathf.Min(0.75f, bounds.extents.y)
                : layer == 2 ? Mathf.Min(bounds.center.y, bounds.min.y + 2.25f)
                : Mathf.Min(bounds.min.y + 2.25f + (layer - 2) * 1.5f, bounds.max.y - 0.2f);
#else
                : layer == 1 ? bounds.min.y + Mathf.Min(0.75f, bounds.extents.y) : bounds.center.y;
#endif
            for (var point = 0; point < 9; point++)
            {
                // Centre first, then a bounded grid away from the trigger's edges.
                var grid = point == 0 ? 4 : point <= 4 ? point - 1 : point;
                var x = grid % 3 - 1;
                var z = grid / 3 - 1;
                var probe = new Vector3(bounds.center.x + x * bounds.extents.x * 0.7f, y,
                    bounds.center.z + z * bounds.extents.z * 0.7f);
                if (!NavMesh.SamplePosition(probe, out var hit, 1f, NavMesh.AllAreas)) continue;
                if (!bounds.Contains(hit.position) || (collider.ClosestPoint(hit.position) - hit.position).sqrMagnitude > 0.0001f) continue;
                position = hit.position;
                return true;
            }
        }
        return false;
    }
}
