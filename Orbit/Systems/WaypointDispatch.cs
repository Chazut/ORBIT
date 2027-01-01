using System;
using System.Collections.Generic;
using Orbit.Entities;
using Orbit.Helpers;
using Orbit.Navigation;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Orbit.Systems;

public partial class WaypointSystem
{
    private readonly FrameSearchQueue _dispatchQueue = new();
    private readonly Dictionary<Entity, DispatchSearch> _dispatchSearches = new();
    private readonly List<Entity> _expiredDispatches = new();
    private bool _cachedDispatchPick;

    internal void ScheduleFrameSearch(IFrameSearch search) => _dispatchQueue.Add(search);
    internal void CancelFrameSearch(IFrameSearch search) => _dispatchQueue.Remove(search);
    internal void PumpFrameSearches() => _dispatchQueue.Pump(Time.frameCount);

    private sealed class DispatchSearch : IFrameSearch, IDisposable
    {
        internal readonly Squad Squad;
        internal readonly Agent Leader;
        internal readonly Vector3 RequestPosition, Origin;
        internal readonly Waypoint Previous, Objective;
        internal readonly bool Extract;
        internal readonly bool Investigation;
        internal readonly int MainState, FirstFrame;
        internal readonly SquadObjectiveState ObjectiveState;
        internal IEnumerator<Waypoint> Steps;
        internal Vector2Int? Cell;
        internal MainObjective Sweep;
        internal bool LocalPatrol;
        internal Waypoint Result;
        internal bool Done;
        internal float RequestedAt;
        internal int Queries, Slices;
        internal DispatchSearch(WaypointSystem owner, Entity entity, Vector3 position, Waypoint previous, bool investigation = false)
        {
            Squad = entity as Squad; Leader = Squad?.Leader;
            RequestPosition = position; Previous = previous; Origin = Leader?.Position ?? position;
            Objective = Squad?.Objective.Location; ObjectiveState = Squad?.Objective.Status ?? default;
            Extract = Squad?.ExtractRequested ?? false; MainState = MainSignature(Squad);
            RequestedAt = Time.time; FirstFrame = Time.frameCount;
            Investigation = investigation;
            Steps = (investigation ? owner.SearchInvestigation(this, entity, position)
                : owner.SearchNear(this, entity, position, previous)).GetEnumerator();
        }
        internal bool Valid => Time.time - RequestedAt < 3f && (Squad == null ||
#if SPT5
            Leader != null && Orbit.Helpers.Same.Ref(Leader, Squad.Leader) && !Leader.Bot.IsDead
            && Orbit.Helpers.Same.Ref(Objective, Squad.Objective.Location) && ObjectiveState == Squad.Objective.Status
#else
            Leader != null && ReferenceEquals(Leader, Squad.Leader) && !Leader.Bot.IsDead
            && ReferenceEquals(Objective, Squad.Objective.Location) && ObjectiveState == Squad.Objective.Status
#endif
            && Extract == Squad.ExtractRequested && MainState == MainSignature(Squad)
            && (Leader.Position - Origin).sqrMagnitude < 25f && !ObjectiveCombat(Squad));
        public bool Step()
        {
            if (!Valid) { Dispose(); return false; }
            using var timing = PerformanceJournal.Measure(TransitionPhase.WaypointSearch, "waypoint-search", Investigation ? "Investigation slice" : "RequestNear slice", Squad?.Id ?? -1);
            Slices++;
            try
            {
                if (Steps.MoveNext())
                {
                    Result = Steps.Current;
                    if (Result == null) return true;
                }
                Dispose();
                if (PerformanceJournal.Enabled && (Slices > 4 || Queries > 4))
                {
                    var detail = $"squad={Squad?.Id ?? -1} frames={Time.frameCount - FirstFrame + 1} slices={Slices} paths={Queries} result={Result?.Id ?? -1} investigation={Investigation}";
                    Log.Always("PERF WAYPOINT SEARCH: " + detail);
                    PerformanceJournal.Event("waypoint-search-complete", detail: detail);
                }
                return false;
            }
            catch { Dispose(); throw; }
        }
        public void Dispose() { Done = true; Steps?.Dispose(); Steps = null; }
    }

    private static int MainSignature(Squad squad)
    {
        var hash = 17;
        if (squad?.MainObjectives != null)
            foreach (var main in squad.MainObjectives)
                hash = unchecked(hash * 31 + (main.Completed ? 2 : main.AreaStartedAt > 0f && !main.AreaReturnDeferred ? 1 : 0));
        return hash;
    }

    internal bool DispatchPending(Entity entity) => _dispatchSearches.ContainsKey(entity);

    internal void CancelNoiseInvestigation(Squad squad)
    {
        if (_dispatchSearches.TryGetValue(squad, out var search) && search.Investigation)
            CancelDispatch(squad);
    }

    internal void RefreshLootEntry(Squad squad, Vector2Int cell)
    {
        // Discard searches started at a distant origin before clearing their cached failures.
        CancelDispatch(squad);
        squad.PendingDispatchCompletedCurrent = false;
        foreach (var member in squad.Members) CancelDispatch(member);
        ClearSquadUnreachabilityForCell(squad, cell);
    }

    private void CancelDispatch(Entity entity)
    {
        if (!_dispatchSearches.Remove(entity, out var search)) return;
        _dispatchQueue.Remove(search); search.Dispose();
    }

    private void PumpDispatchSearches()
    {
        PruneExfilSearches();
        PruneMemberAccess();
        _expiredDispatches.Clear();
        foreach (var entry in _dispatchSearches)
            if (!entry.Value.Valid) _expiredDispatches.Add(entry.Key);
        foreach (var entity in _expiredDispatches) CancelDispatch(entity);
        _dispatchQueue.Pump(Time.frameCount);
    }

    public Waypoint RequestNear(Entity entity, Vector3 worldPos, Waypoint previous)
        => RequestDispatch(entity, worldPos, previous, investigation: false);

    private Waypoint RequestDispatch(Entity entity, Vector3 worldPos, Waypoint previous, bool investigation)
    {
        if (_dispatchSearches.TryGetValue(entity, out var search)
#if SPT5
            && (!search.Valid || search.Investigation != investigation || !Orbit.Helpers.Same.Ref(search.Previous, previous)
#else
            && (!search.Valid || search.Investigation != investigation || !ReferenceEquals(search.Previous, previous)
#endif
                || (search.RequestPosition - worldPos).sqrMagnitude >= 25f))
        { CancelDispatch(entity); search = null; }
        if (search == null)
        {
            search = new DispatchSearch(this, entity, worldPos, previous, investigation);
            _dispatchSearches.Add(entity, search); _dispatchQueue.Add(search);
        }
        search.RequestedAt = Time.time;
        _dispatchQueue.Pump(Time.frameCount);
        if (!search.Done) return null;
        var result = search.Result;
        var cell = search.Cell;
        CancelDispatch(entity);
        if (result == null) return null;
        // Local patrols are private to the stranded Scav. They have no entry in the shared POI grid.
        if (search.LocalPatrol)
        {
            if (!CanPatrolLocally(search) || (search.Leader.Position - search.Origin).sqrMagnitude > 1f
                || DangerZones.IsInside(result.Position)) return null;
#if SPT5
            if (result.RecoveryPatrolFloor != null && !HasReachedZoneFloor(search.Squad, result, search.Leader.Position))
                return null;
#endif
            return CommitWaypoint(entity, WorldToCell(result.Position), result);
        }
        // Recheck live filters when consuming a result: loot, doors and claims may have changed
        // while another squad was being processed. No new path queries are allowed here.
        _cachedDispatchPick = true;
        try
        {
            result = search.Sweep != null ? FindSweepPoint(search.Squad, search.Sweep.CellCoords)
                : cell.HasValue ? PickFromCell(_cells[cell.Value.x, cell.Value.y], entity, cell.Value)
                : TryPickOwnKillCorpse(entity as Squad);
            if (result != null)
            {
                var assigned = cell.HasValue ? CommitWaypoint(entity, cell.Value, result) : result;
                if (assigned != null) return assigned;
            }
        }
        finally { _cachedDispatchPick = false; }
        // A stale result is a new search, not evidence that the squad is stranded.
        search = new DispatchSearch(this, entity, worldPos, previous, investigation);
        _dispatchSearches.Add(entity, search); _dispatchQueue.Add(search);
        return null;
    }

    private bool NeedsDispatchPath(Waypoint point, Squad squad)
        => RequiresReachabilityCheck(point.Category) && !IsSquadKnownReachable(squad, point.Id)
            && !IsSquadKnownUnreachable(squad, point.Id);

    private IEnumerable<Waypoint> PrepareOwnCorpses(Squad squad)
    {
        var corpses = new List<Waypoint>();
        var leaderCell = WorldToCell(squad.Leader.Position);
        foreach (var pair in _corpseKillerSquadId)
        {
            if (pair.Value != squad.Id || squad.CompletedPoiIds.Contains(pair.Key) || _claims.ContainsKey(pair.Key)
                || !_waypointCells.TryGetValue(pair.Key, out var cell)) continue;
            var delta = cell - leaderCell;
            if (Mathf.Abs(delta.x) > OwnKillCorpseMaxCellDistance || Mathf.Abs(delta.y) > OwnKillCorpseMaxCellDistance) continue;
            foreach (var point in _cells[cell.x, cell.y].Waypoints)
                if (point.Id == pair.Key && NeedsDispatchPath(point, squad)) { corpses.Add(point); break; }
        }
        foreach (var point in corpses)
        {
            yield return null;
            foreach (var step in PrepareDispatchPath(_dispatchSearches[squad], point, squad)) yield return step;
        }
    }

    /// <summary>
    /// Settles one candidate's reachability inside a dispatch search, one navmesh query per queue step
    /// (<see cref="FrameSearchQueue"/>: 4 steps and 2 ms per frame), so a chained long route
    /// (<see cref="PartialPathChain"/>) spreads over frames instead of running up to four queries in one step.
    /// Yields only nulls.
    /// </summary>
    private IEnumerable<Waypoint> PrepareDispatchPath(DispatchSearch search, Waypoint point, Squad squad)
    {
        if (!_waypointCells.ContainsKey(point.Id) || !NeedsDispatchPath(point, squad)
            || TryReachabilityWithoutPath(point, squad, null, null, out _, out var origin)) yield break;
        var chain = StartReachabilityPath(origin, point.Position, point.Name, squad.Id);
        search.Queries++;
        while (chain.Pending)
        {
            yield return null;
            ContinueReachabilityPath(ref chain, point.Name, squad.Id);
            search.Queries++;
        }
        ApplyReachability(point, squad, null, null, origin, chain);
    }

    private IEnumerable<Waypoint> SearchCell(DispatchSearch search, Entity entity, Vector2Int intended)
    {
        var coords = search.Sweep != null ? intended : ChooseAssignmentCell(entity, intended);
        var squad = entity as Squad;
        // Capture references, never hold an enumerator into a cell that runtime loot can mutate.
        var points = _cells[coords.x, coords.y].Waypoints.ToArray();
        for (var i = 0; i < points.Length; i++)
        {
            var point = points[i];
            if ((i & 31) == 0) yield return null;
            if (search.Sweep != null && !SweepPointOutstanding(squad, point)) continue;
            if (squad == null || !NeedsDispatchPath(point, squad) || _claims.ContainsKey(point.Id)
                || point.Category == WaypointCategory.Quest && !SquadOwnsQuest(squad, point)
                || !SquadCanUseWaypoint(squad, IsSquadPmc(squad), point)) continue;
            yield return null;
            foreach (var step in PrepareDispatchPath(search, point, squad)) yield return step;
        }
        _cachedDispatchPick = true;
        Waypoint pick;
        try { pick = search.Sweep != null ? FindSweepPoint(squad, coords) : PickFromCell(_cells[coords.x, coords.y], entity, coords); }
        finally { _cachedDispatchPick = false; }
        if (pick != null) { search.Cell = coords; yield return pick; }
    }

    private IEnumerable<Waypoint> SearchAfterLocalCells(DispatchSearch search, Entity entity)
    {
#if SPT5
        // A Scav confined to its area may still use the spawn zone's short patrol.
        // Apply the roaming restriction only to the map-wide search below.
        if (CanPatrolLocally(search))
        {
            // Keep the search bounded on a disconnected island. PatrolFailed
            // spaces out failed native route probes on subsequent dispatches.
            foreach (var point in SearchLocalPatrol(search)) yield return point;
            yield break;
        }

#endif
        if (FactionLocalOnly(entity))
        {
            if (LocalAreaExhausted(entity) && !IsSquadIslanded(entity) && entity is Squad squad)
            {
                var center = WorldToCell(squad.Leader.Position);
                if (IsValidCell(center))
                    foreach (var point in SearchOutward(search, entity, center)) yield return point;
            }
            yield break;
        }
        // Snapshot the round-robin order once; concurrent searches retain their own cursor.
        var cells = _validCellQueue.ToArray();
        if (_validCellQueue.Count > 0) _validCellQueue.Enqueue(_validCellQueue.Dequeue());
        foreach (var cell in cells)
            foreach (var point in SearchCell(search, entity, cell))
            { yield return point; if (point != null) yield break; }
    }

    /// <summary>
    /// The squad's own and neighbouring cells gave nothing <see cref="IslandedFailureThreshold"/> times in a
    /// row. A squad that may not roam the map (or is pinned) then looks outward once per pin cycle, rings 2 to
    /// <see cref="OutwardSearchMaxRing"/> nearest first, instead of idling: on Interchange five scav squads stood
    /// the whole raid next to cells whose only points were unreachable. The ring cap keeps a non-roaming squad
    /// near its area instead of sending it across the map. Success, a relocation or a 3 m move resets the counter.
    /// </summary>
    private static bool LocalAreaExhausted(Entity entity)
        => entity is Squad squad && squad.ConsecutiveDispatchFailures == IslandedFailureThreshold;

    private const int OutwardSearchMaxRing = 3;

    private IEnumerable<Waypoint> SearchOutward(DispatchSearch search, Entity entity, Vector2Int center)
    {
        Log.Info($"{entity} local area exhausted after {IslandedFailureThreshold} dispatch failures: searching outward from cell {center}");
        for (var ring = 2; ring <= OutwardSearchMaxRing; ring++)
            for (var dx = -ring; dx <= ring; dx++)
                for (var dy = -ring; dy <= ring; dy++)
                {
                    if (Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dy)) != ring) continue;
                    var coords = center + new Vector2Int(dx, dy);
                    if (!IsValidCell(coords) || !_cells[coords.x, coords.y].HasWaypoints) continue;
                    foreach (var point in SearchCell(search, entity, coords))
                    { yield return point; if (point != null) yield break; }
                }
    }
    private IEnumerable<Waypoint> SearchInvestigation(DispatchSearch search, Entity entity, Vector3 position)
    {
        var center = WorldToCell(position);
        if (!IsValidCell(center)) yield break;
        ReleaseAssignment(entity);
        for (var ring = 0; ring <= 1; ring++)
            for (var dx = -ring; dx <= ring; dx++)
                for (var dy = -ring; dy <= ring; dy++)
                {
                    if (ring == 1 && dx == 0 && dy == 0) continue;
                    var coords = center + new Vector2Int(dx, dy);
                    if (!IsValidCell(coords) || !_cells[coords.x, coords.y].HasWaypoints) continue;
                    foreach (var point in SearchCell(search, entity, coords))
                    { yield return point; if (point != null) yield break; }
                }
    }
    private IEnumerable<Waypoint> SearchNear(DispatchSearch search, Entity entity, Vector3 worldPos, Waypoint previous)
    {
        // Always try and return assignments first to avoid counting our own influence into the decision.
        ReleaseAssignment(entity);

        // Pre-scan: if this squad has any tagged own-kill Corpse waypoint still alive (not claimed, not
        // blacklisted, reachable), bee-line to it before the normal neighbour scan runs. The neighbour scan
        // returns the first cell that yields any pick, so a fresh Synthetic in a closer-to-prefDir neighbour
        // could beat an own- kill Corpse two cells away.
        if (entity is Squad squadForKill)
        {
            foreach (var point in PrepareOwnCorpses(squadForKill)) yield return point;
            _cachedDispatchPick = true;
            Waypoint killPick;
            try { killPick = TryPickOwnKillCorpse(squadForKill); }
            finally { _cachedDispatchPick = false; }
            if (killPick != null) { yield return killPick; yield break; }
        }

        search.Sweep = EngagedLootSweep(search.Squad);
        if (search.Sweep != null)
        {
            foreach (var point in SearchCell(search, entity, search.Sweep.CellCoords)) yield return point;
            yield break;
        }

        var requestCoords = WorldToCell(worldPos);

        if (!IsValidCell(requestCoords))
        {
            foreach (var point in SearchAfterLocalCells(search, entity)) yield return point;
            yield break;
        }

        // Closeness short-circuit: if the squad is currently in the anchor cell of any pending main
        // objective, pick from THIS cell instead of scanning neighbours. Without this, the inverse-distance
        // force pulls the squad into the anchor cell but the standard neighbour scan keeps picking waypoints
        // in surrounding cells, the squad orbits the objective without draining it.
        if (entity is Squad squadInAnchorCell
            && squadInAnchorCell.MainObjectives != null
            && IsCurrentCellAnchorOfPendingMain(squadInAnchorCell, requestCoords))
        {
            var localCellRef = _cells[requestCoords.x, requestCoords.y];
            if (localCellRef.HasWaypoints)
            {
                foreach (var point in SearchCell(search, entity, requestCoords))
                { yield return point; if (point != null) yield break; }
            }
            // No pick in the anchor cell (all claimed, all blacklisted, Quest reserved for a different squad)
            //, fall through.
        }

        // A stranded Scav can still leave an exhausted cell if an adjacent one
        // has a reachable objective. Only try a private patrol after that search.
        if (IsSquadIslanded(entity))
        {
            var currentCell = _cells[requestCoords.x, requestCoords.y];
            if (currentCell.HasWaypoints)
                foreach (var point in SearchCell(search, entity, requestCoords))
                { yield return point; if (point != null) yield break; }
            if (LocalAreaExhausted(entity))
                foreach (var point in SearchOutward(search, entity, requestCoords)) { yield return point; if (point != null) yield break; }
#if SPT5
            Log.Debug($"{entity} pinned to cell {requestCoords} but it has nothing left: widening to the neighbour scan");
#else
            if (CanPatrolLocally(search))
                foreach (var point in SearchLocalPatrol(search)) yield return point;
            yield break;
#endif
        }

        var questPull = Vector2.zero;
        if (_questScavs?.AppliesTo(entity as Squad) == true)
        {
            questPull = _questScavs.Pull(worldPos, out var inZoneColumn);
            if (inZoneColumn && _cells[requestCoords.x, requestCoords.y].HasWaypoints)
                foreach (var point in SearchCell(search, entity, requestCoords))
                {
                    if (point == null) yield return null;
                    else if (_questScavs.PatrolWeight(point) > 1f) { yield return point; yield break; }
                }
        }

        var previousCoords = previous == null ? requestCoords : WorldToCell(previous.Position);
        var neighbors = new List<Vector2Int>(8);

        // First pass: determine preferential direction
        for (var dx = -1; dx <= 1; dx++)
        {
            for (var dy = -1; dy <= 1; dy++)
            {
                if (dx == 0 && dy == 0) continue;

                var direction = new Vector2Int(dx, dy);
                var coords = requestCoords + direction;

                if (!IsValidCell(coords))
                    continue;

                var cell = _cells[coords.x, coords.y];

                if (!cell.HasWaypoints)
                    continue;

                neighbors.Add(direction);
            }
        }

        var advectionVector = _advectionField[requestCoords.x, requestCoords.y]
            + ScopedAttraction(entity as Squad, requestCoords) + questPull;
        var convergenceVector = _convergenceField[requestCoords.x, requestCoords.y];
        var randomization = Random.insideUnitCircle;
        randomization *= 0.5f;
        var momentumVector = (Vector2)(requestCoords - previousCoords);
        momentumVector.Normalize();
        momentumVector *= 0.5f;
        var homeVector = ComputeHomeAttraction(entity, requestCoords);
        var mainObjectiveVector = ComputeMainObjectiveAttraction(entity, requestCoords);

        var prefDirection = momentumVector + advectionVector + convergenceVector + randomization + homeVector + mainObjectiveVector;

        Log.Debug(
            $"Waypoint search from {requestCoords} direction: {prefDirection} mom: {momentumVector} adv: {advectionVector} conv: {convergenceVector} rand: {randomization} home: {homeVector} main: {mainObjectiveVector}"
        );

        if (neighbors.Count == 0 || prefDirection == Vector2.zero)
        {
            Log.Debug("Zero vector preferred direction, trying the current cell, and failing that the map-wide least congested cell");
            var currentCell = _cells[requestCoords.x, requestCoords.y];
            if (currentCell.HasWaypoints)
            {
                foreach (var point in SearchCell(search, entity, requestCoords))
                { yield return point; if (point != null) yield break; }
            }
            foreach (var point in SearchAfterLocalCells(search, entity)) yield return point;
            yield break;
        }

        prefDirection.Normalize();

        // Sort candidate neighbours by closeness to the preferred direction (lowest angle first). Iterating
        // in priority order lets us try the next-best neighbour when the first pick's waypoints are all
        // filtered, instead of jumping straight to RequestFar across the map.
        neighbors.Sort((a, b) =>
            Vector2.Angle(a, prefDirection).CompareTo(Vector2.Angle(b, prefDirection)));

        for (var i = 0; i < neighbors.Count; i++)
        {
            var neighbor = requestCoords + neighbors[i];
            foreach (var point in SearchCell(search, entity, neighbor))
            { yield return point; if (point != null) yield break; }
            // Every waypoint in this neighbour was filtered (unreachable from current leader nav position,
            // ineligible exfil, blacklisted), try the next-best neighbour before giving up on the local
            // area.
        }

        // Local area genuinely exhausted: also try the current cell itself (the neighbour-scan loop skipped
        // it), and only if that also fails do we escalate to the map-wide RequestFar.
        var localCellFinal = _cells[requestCoords.x, requestCoords.y];
        if (localCellFinal.HasWaypoints)
        {
            foreach (var point in SearchCell(search, entity, requestCoords))
            { yield return point; if (point != null) yield break; }
        }
        foreach (var point in SearchAfterLocalCells(search, entity)) yield return point;
    }


}
