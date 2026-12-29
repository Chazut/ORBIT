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
/// One <see cref="Start"/> or <see cref="Continue"/> is one navmesh query, so a frame-budgeted search can run
/// one leg per step.
/// </summary>
internal struct PartialPathChain
{
    internal const int MaxQueries = 4;
    private const float MinAdvanceSqr = 1f;

    private Vector3 _to;
    /// <summary>False when the first query could not place the start on the navmesh.</summary>
    internal bool Found;
    /// <summary>Another leg may run (<see cref="Continue"/>).</summary>
    internal bool Pending;
    /// <summary>The last leg's status.</summary>
    internal NavMeshPathStatus Status;
    /// <summary>Every leg's corners in walking order.</summary>
    internal Vector3[] Corners;
    internal int Queries;

    internal void Start(Vector3 from, Vector3 to, NavMeshPath path)
    {
        _to = to;
        Queries = 1;
        Found = NavMesh.CalculatePath(from, to, NavMesh.AllAreas, path);
        if (!Found)
        {
            Status = NavMeshPathStatus.PathInvalid;
            Corners = Array.Empty<Vector3>();
            Pending = false;
            return;
        }
        Status = path.status;
        Corners = path.corners;
        Pending = CanContinue;
    }

    internal void Continue(NavMeshPath leg)
    {
        if (!Pending) return;
        Pending = false;
        var end = Corners[Corners.Length - 1];
        Queries++;
        if (!NavMesh.CalculatePath(end, _to, NavMesh.AllAreas, leg)) return;
        Vector3[] next = leg.corners;
        // A new query can snap to a different storey or island beside a closed door.
        // Never join it across a physical gap or accept a false arrival on another floor.
        if (next.Length == 0 || (next[0] - end).sqrMagnitude > .25f) return;
        if (leg.status == NavMeshPathStatus.PathComplete && (next[next.Length - 1] - _to).sqrMagnitude > 1f) return;
        if (next.Length < 2 || (next[next.Length - 1] - end).sqrMagnitude < MinAdvanceSqr) return;
        // The next leg starts at the previous end; keep that corner once.
        var merged = new Vector3[Corners.Length + next.Length - 1];
        Array.Copy(Corners, merged, Corners.Length);
        Array.Copy(next, 1, merged, Corners.Length, next.Length - 1);
        Corners = merged;
        Status = leg.status;
        Pending = CanContinue;
    }

    private readonly bool CanContinue
        => Status == NavMeshPathStatus.PathPartial && Corners.Length > 0 && Queries < MaxQueries;

    /// <summary>
    /// The whole chain in one call, for callers outside a frame-budgeted search. False when the first query fails.
    /// </summary>
    internal static bool Calculate(Vector3 from, Vector3 to, NavMeshPath path, NavMeshPath leg,
        out NavMeshPathStatus status, out Vector3[] corners, out int queries)
    {
        var chain = default(PartialPathChain);
        chain.Start(from, to, path);
        while (chain.Pending) chain.Continue(leg);
        status = chain.Status;
        corners = chain.Corners;
        queries = chain.Queries;
        return chain.Found;
    }
}
