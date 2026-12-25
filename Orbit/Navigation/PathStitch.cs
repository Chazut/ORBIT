#if SPT5
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace Orbit.Navigation;

/// <summary>
/// Recovers long routes that Unity's NavMesh.CalculatePath gives up on. On a long, winding route
/// the forward search runs out of nodes and returns PathPartial, ending short of the goal (Reserve
/// D-2: the end sits straight above the bunker), while the same route searched backwards, and
/// each shorter leg of it, comes back complete. When a forward path is partial this searches the
/// reverse route, takes stepping stones from its corners and checks every forward leg. Only a
/// chain of complete forward legs is accepted, so a one-way drop or link never gets walked the
/// wrong way. Anything that fails keeps the original partial verdict.
/// </summary>
internal static class PathStitch
{
    /// <summary>Endpoint tolerance, the same 1 m the reachability check uses.</summary>
    internal const float EndTolerance = 1f;
    /// <summary>Most legs tried. Budget: 1 reverse query + at most 2+3+4 leg queries.</summary>
    internal const int MaxLegs = 4;

    internal static int Attempts;
    internal static int Stitched;

    private static NavMeshPath _scratch;

    /// <summary>
    /// <paramref name="status"/>/<paramref name="corners"/> are the forward result. Returns true with
    /// a complete stitched route only when the forward path was partial and every leg is complete.
    /// </summary>
    internal static bool TryStitch(Vector3 origin, Vector3 target, NavMeshPathStatus status, Vector3[] corners,
        out Vector3[] stitched)
    {
        stitched = null;
        if (status != NavMeshPathStatus.PathPartial || corners == null || corners.Length == 0) return false;
        if (Near(corners[corners.Length - 1], target)) return false;
        Attempts++;
        _scratch ??= new NavMeshPath();

        if (!Query(target, origin, out var back) || back.Length < 2) return false;
        if (!Near(back[0], target) || !Near(back[back.Length - 1], origin)) return false;

        // Origin-to-target order with cumulative lengths.
        var n = back.Length;
        var route = new Vector3[n];
        for (int i = 0; i < n; i++) route[i] = back[n - 1 - i];
        if (n < 3) return false; // no interior corner to step on
        var along = new float[n];
        for (int i = 1; i < n; i++) along[i] = along[i - 1] + Vector3.Distance(route[i - 1], route[i]);
        var total = along[n - 1];
        if (total <= 0f) return false;

        var relays = new List<int>(MaxLegs);
        for (int legs = 2; legs <= MaxLegs; legs++)
        {
            PickRelays(along, legs, relays);
            if (relays.Count == 0) continue;
            if (TryLegs(origin, target, route, relays, out stitched))
            {
                Stitched++;
                if (Stitched <= 30)
                    Log.Info($"Path stitched: {origin} -> {target} in {relays.Count + 1} legs ({stitched.Length} corners); {Stitched}/{Attempts} partial paths recovered");
                return true;
            }
        }
        return false;
    }

    /// <summary>Interior corner indexes nearest to each 1/legs share of the route length, strictly increasing.</summary>
    internal static void PickRelays(float[] along, int legs, List<int> relays)
    {
        relays.Clear();
        var n = along.Length;
        var total = along[n - 1];
        var last = 0;
        for (int k = 1; k < legs; k++)
        {
            var goal = total * k / legs;
            int best = -1;
            float bestGap = float.MaxValue;
            for (int i = last + 1; i < n - 1; i++)
            {
                var gap = Mathf.Abs(along[i] - goal);
                if (gap < bestGap) { bestGap = gap; best = i; }
            }
            if (best < 0) break;
            relays.Add(best);
            last = best;
        }
    }

    private static bool TryLegs(Vector3 origin, Vector3 target, Vector3[] route, List<int> relays, out Vector3[] stitched)
    {
        stitched = null;
        var all = new List<Vector3>();
        var from = origin;
        for (int leg = 0; leg <= relays.Count; leg++)
        {
            var to = leg < relays.Count ? route[relays[leg]] : target;
            if (!Query(from, to, out var part) || part.Length == 0) return false;
            if (!Near(part[part.Length - 1], to)) return false;
            for (int i = all.Count == 0 ? 0 : 1; i < part.Length; i++) all.Add(part[i]);
            from = to;
        }
        stitched = all.ToArray();
        return true;
    }

    private static bool Query(Vector3 from, Vector3 to, out Vector3[] corners)
    {
        corners = null;
        if (!NavMesh.CalculatePath(from, to, NavMesh.AllAreas, _scratch)) return false;
        if (_scratch.status != NavMeshPathStatus.PathComplete) return false;
        corners = _scratch.corners;
        return corners != null;
    }

    private static bool Near(Vector3 a, Vector3 b) => (a - b).sqrMagnitude <= EndTolerance * EndTolerance;
}
#endif
