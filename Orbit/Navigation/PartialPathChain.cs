using System;
using UnityEngine;
using UnityEngine.AI;

namespace Orbit.Navigation;

/// <summary>
/// Reachability over long routes. Unity's <see cref="NavMesh.CalculatePath(Vector3, Vector3, int, NavMeshPath)"/>
/// gives up on a long route and reports <see cref="NavMeshPathStatus.PathPartial"/> for a connected target
/// (Interchange, raid 117: 399 to 104 partial while 399 to 306 and 306 to 104 are complete; a new query from the
/// partial path's last corner completes). A verdict therefore continues from the last corner while that corner
/// advances. A real gap (a locked door's carver, an island) stops the chain: the next query from the closest
/// reachable point ends where it started, so it costs one extra query and keeps that blocked end.
/// </summary>
internal static class PartialPathChain
{
    internal const int MaxQueries = 4;
    private const float MinAdvanceSqr = 1f;

    /// <summary>
    /// Paths <paramref name="from"/> to <paramref name="to"/> in <paramref name="path"/> and, while the result is
    /// partial and advancing, continues in <paramref name="leg"/>, at most <see cref="MaxQueries"/> queries in total
    /// (<paramref name="queries"/>, for callers with a query budget). False when the first query fails.
    /// <paramref name="corners"/> holds every leg's corners in walking order and <paramref name="status"/> the last
    /// leg's status.
    /// </summary>
    internal static bool Calculate(Vector3 from, Vector3 to, NavMeshPath path, NavMeshPath leg,
        out NavMeshPathStatus status, out Vector3[] corners, out int queries)
    {
        queries = 1;
        if (!NavMesh.CalculatePath(from, to, NavMesh.AllAreas, path))
        {
            status = NavMeshPathStatus.PathInvalid;
            corners = Array.Empty<Vector3>();
            return false;
        }
        status = path.status;
        corners = path.corners;
        while (status == NavMeshPathStatus.PathPartial && corners.Length > 0 && queries < MaxQueries)
        {
            var end = corners[corners.Length - 1];
            queries++;
            if (!NavMesh.CalculatePath(end, to, NavMesh.AllAreas, leg)) break;
            var next = leg.corners;
            if (next.Length < 2 || (next[next.Length - 1] - end).sqrMagnitude < MinAdvanceSqr) break;
            // The next leg starts at the previous end; keep that corner once.
            var merged = new Vector3[corners.Length + next.Length - 1];
            Array.Copy(corners, merged, corners.Length);
            Array.Copy(next, 1, merged, corners.Length, next.Length - 1);
            corners = merged;
            status = leg.status;
        }
        return true;
    }
}
