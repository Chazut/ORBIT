using System.Collections.Generic;
using System.Diagnostics;
using Orbit.Helpers;
using Orbit.Navigation;
using UnityEngine;
using UnityEngine.AI;

namespace Orbit.Systems;

// Synthetic patrol points have to reach the walkable map. PopulateCell snaps a cell's grid onto the nearest
// navmesh, roofs and fenced-off patches included. On Interchange five scav squads in a row of east-side
// cells had nothing else around them; every bot that tested those points, from any position, got PathPartial
// and the squads never received an objective. A point is kept when it reaches one of the nearest player
// entry markers or exfils, or a point of the same cell that already did (one short query instead of a long
// chain per anchor: reaching a connected point is reaching its anchor).
public partial class WaypointSystem
{
    private const int AnchorCandidates = 3;
    private const float AnchorSnapRadius = 2f;
    private readonly List<Vector3> _connectivityAnchors = new();
    private readonly NavMeshPath _anchorPath = new();
    private readonly NavMeshPath _anchorLeg = new();
    private readonly int[] _nearestAnchors = new int[AnchorCandidates];
    private readonly float[] _nearestAnchorDistances = new float[AnchorCandidates];
    private int _syntheticDisconnected;
    private Vector3? _cellConnectedPoint;
    private int _anchorQueries;
    private Stopwatch _anchorWatch;

    private void CollectConnectivityAnchors()
    {
        var raw = new List<Vector3>();
        _spawnEntryPoints.CollectPositions(raw);
        for (var i = 0; i < _exfilPoints.Count; i++) raw.Add(_exfilPoints[i].Position);
        for (var i = 0; i < raw.Count; i++)
            if (NavMesh.SamplePosition(raw[i], out var hit, AnchorSnapRadius, NavMesh.AllAreas))
                _connectivityAnchors.Add(hit.position);
        _anchorWatch = new Stopwatch();
        if (_connectivityAnchors.Count == 0)
            Log.Warning("Synthetic waypoint check: no player entry or exfil on the navmesh; keeping every synthetic point unchecked");
    }

    private void LogConnectivitySummary()
    {
        if (_connectivityAnchors.Count == 0) return;
        Log.Info($"Synthetic waypoint check: dropped {_syntheticDisconnected} point(s) that reach none of their "
            + $"{AnchorCandidates} nearest anchors ({_connectivityAnchors.Count} player entries and exfils, "
            + $"{_anchorQueries} path queries, {_anchorWatch.Elapsed.TotalMilliseconds:F0} ms)");
    }

    private bool ReachesConnectivityAnchor(Vector3 point)
    {
        if (_connectivityAnchors.Count == 0) return true;
        _anchorWatch.Start();
        try
        {
            if (_cellConnectedPoint is { } connected)
            {
                _anchorQueries++;
                if (NavMesh.CalculatePath(point, connected, NavMesh.AllAreas, _anchorPath)
                    && _anchorPath.status == NavMeshPathStatus.PathComplete)
                {
                    var corners = _anchorPath.corners;
                    if (corners.Length > 0 && (corners[corners.Length - 1] - connected).sqrMagnitude <= 1f) return true;
                }
            }
            var count = 0;
            for (var i = 0; i < _connectivityAnchors.Count; i++)
            {
                var distance = (_connectivityAnchors[i] - point).sqrMagnitude;
                var slot = count < AnchorCandidates ? count++ : AnchorCandidates;
                if (slot == AnchorCandidates && distance >= _nearestAnchorDistances[AnchorCandidates - 1]) continue;
                if (slot == AnchorCandidates) slot--;
                while (slot > 0 && _nearestAnchorDistances[slot - 1] > distance)
                {
                    _nearestAnchorDistances[slot] = _nearestAnchorDistances[slot - 1];
                    _nearestAnchors[slot] = _nearestAnchors[slot - 1];
                    slot--;
                }
                _nearestAnchorDistances[slot] = distance;
                _nearestAnchors[slot] = i;
            }
            for (var i = 0; i < count; i++)
            {
                var found = PartialPathChain.Calculate(point, _connectivityAnchors[_nearestAnchors[i]], _anchorPath,
                    _anchorLeg, out var status, out _, out var queries);
                _anchorQueries += queries;
                if (found && status == NavMeshPathStatus.PathComplete)
                {
                    _cellConnectedPoint = point;
                    return true;
                }
            }
            _syntheticDisconnected++;
            return false;
        }
        finally
        {
            _anchorWatch.Stop();
        }
    }
}
