using System.Collections.Generic;
using Orbit.Entities;
using Orbit.Helpers;
using Orbit.Navigation;
using UnityEngine;
using UnityEngine.AI;

namespace Orbit.Systems;

// Shared by spawn and later travel recovery, so neither can skip an unfinished nearby search.
internal sealed class LocalEscapeSearch
{
#if SPT5
    internal bool Active, Complete, HasBest, HasWeak, WithoutObjective, LocalEdge, Repeat, BestOnward;
    internal Vector3 Origin, Best, Weak;
    internal float BestDistance, WeakDistance, LastUsed, CompletedAt;
    // References[0..StrongCount) are places a bot can be sent to (its objective, real waypoints); the rest are
    // other bodies (humans, another squad's bot), which can stand on a cut-off patch themselves.
    internal int Cursor, ReferenceCount, StrongCount;
    internal readonly Vector3[] References = new Vector3[5];
    internal void Reset() { Active = Complete = HasBest = HasWeak = WithoutObjective = LocalEdge = Repeat = BestOnward = false; Cursor = ReferenceCount = StrongCount = 0; }
#else
    internal bool Active, Complete, HasBest, WithoutObjective, LocalEdge;
    internal Vector3 Origin, Best;
    internal bool Repeat, BestOnward;
    internal float BestDistance, LastUsed, CompletedAt;
    internal int Cursor, ReferenceCount;
    internal readonly Vector3[] References = new Vector3[3];
    internal void Reset() { Active = Complete = HasBest = Repeat = BestOnward = false; Cursor = ReferenceCount = 0; }
#endif
}

public partial class MovementSystem
{
    private enum EscapeResult { Pending, Found, Exhausted }
    private List<Agent> _recoveryAgents;
    private float _escapeBudgetUntil;
    private int _escapeSamples, _escapePaths;
    private const int EscapeQueryBudget = 32;
    private const int EscapeCandidateCount = 160;

    private void BeginRescueVerification(Agent agent, string source, Vector3? repeatOrigin = null)
    {
        agent.Stuck.Recovery.Progress.Begin(agent.Position, Time.time, repeatOrigin);
        Log.Info($"{agent} RESCUE VERIFY: pending source={source} landing={agent.Position} failures={agent.Stuck.Recovery.Progress.Failures}");
    }

    private void ObserveRescueProgress(Agent agent, bool paused = false)
    {
        var progress = agent.Stuck.Recovery.Progress;
        if (!progress.Tracking) return;
        var objective = agent.Objective;
        var movement = agent.Movement;
        var goal = objective?.Location;
        var target = goal == null ? agent.Position : goal.ExfilInteriorPosition ?? goal.Position;
        // Extraction deliberately follows complete intermediate legs when the final exit
        // has no single complete path. Keep the selected exit and verify its current leg.
        if (goal?.Category == WaypointCategory.Exfil) target = movement.Target;
        paused |= !agent.IsActive || agent.Bot.Memory.IsUnderFire || agent.Bot.Memory.GoalEnemy != null
            || objective?.Status is ObjectiveStatus.Finished or ObjectiveStatus.Looting or ObjectiveStatus.Extracting
            || Time.time < movement.DoorInteractHoldUntil;
        var walking = !paused && goal != null && objective.Status == ObjectiveStatus.Moving
            && movement.Status == MovementStatus.Moving && movement.HasPath
            && (movement.Target - target).sqrMagnitude <= 2.25f
            && (movement.Path[movement.Path.Length - 1] - target).sqrMagnitude <= 2.25f;
        if (walking)
        {
            var corner = movement.Path[Mathf.Clamp(movement.CurrentCorner, 0, movement.Path.Length - 1)];
            walking = Vector3.Dot(agent.Position - progress.LastPosition, corner - progress.LastPosition) >= 0f;
        }
        progress.Observe(agent.Position, Time.time, !paused, walking, goal?.Id ?? -1, target);
        if (progress.Ready && Time.time >= progress.NextRouteCheck)
        {
            RefreshEscapeBudget();
            if (_escapePaths + PartialPathChain.MaxQueries <= EscapeQueryBudget)
            {
                progress.NextRouteCheck = Time.time + 5f;
                var complete = IsPathComplete(agent.Position, target);
                _escapePaths += _rescueQueries;
                if (complete)
                {
                    Log.Info($"{agent} RESCUE VERIFY: confirmed objective={goal.Id} target={target} travelled={progress.Distance:F1}m failures={progress.Failures}");
                    progress.Confirm();
                    return;
                }
                Log.Debug($"{agent} RESCUE VERIFY: route-rejected objective={goal.Id} target={target} path={_rescueStatus}");
            }
        }
        if (!paused && progress.Expired)
        {
            var delay = progress.Fail(Time.time);
            agent.Stuck.LocalEscape.Reset();
            CancelSpawnWaypointSearch(agent);
            ReplanOrphanedLoot(agent);
            Log.Info($"{agent} RESCUE VERIFY: no-progress objective={goal?.Id ?? -1} status={objective?.Status} travelled={progress.Distance:F1}m failures={progress.Failures} retryIn={delay:F0}s");
#if SPT5
            // Why a rescued bot still has nothing to do: the squad's dispatch state, from the bot's side.
            var squad = agent.Squad;
            if (squad != null)
                Log.Info($"{agent} RESCUE VERIFY: squad state {squad} leader={squad.Leader?.Bot?.Profile?.Nickname} leaderAsleep={squad.Leader?.IsDormant} "
                    + $"squadObjective={squad.Objective.Location?.Id ?? -1} dispatchFailures={squad.ConsecutiveDispatchFailures} "
                    + $"unreachable={_waypointSystem?.SquadUnreachableCount(squad) ?? -1} completed={squad.CompletedPoiIds.Count} "
                    + $"memberBlocks={agent.AccessRejectedPoiIds.Count} active={agent.IsActive}");
#endif
        }
    }

    // A failed guard walk after the last pickup has no personal waypoint
    // left to invalidate. Do not spend the original travel budget standing still.
    internal static void ReplanOrphanedLoot(Agent agent)
    {
        if (agent.Objective?.Location != null || agent.Objective?.Status != ObjectiveStatus.None
            || agent.UnlockedRooms != null || agent.SoloExtractRequested
            || agent.Squad is not { Size: 1, ExtractRequested: false } squad
            || squad.Objective.Location?.Category is not (WaypointCategory.ContainerLoot or WaypointCategory.LooseLoot)
            || agent.Bot.Memory.GoalEnemy != null || agent.Bot.Memory.IsUnderFire) return;
        agent.Guard.CoverPoint = null;
        squad.Objective.RepickRequested = true;
    }

    private void RefreshEscapeBudget()
    {
        if (Time.time < _escapeBudgetUntil) return;
        _escapeBudgetUntil = Time.time + .25f;
        _escapeSamples = _escapePaths = 0;
    }

    private void AddEscapeReference(LocalEscapeSearch search, Vector3 position, bool destination = false)
    {
        if (search.ReferenceCount == search.References.Length || !BotGroundPlacement.Finite(position)) return;
        if (!destination && (position - search.Origin).sqrMagnitude < 15f * 15f) return;
        if (!NavMesh.SamplePosition(position, out var hit, destination ? 2f : .75f, NavMesh.AllAreas)) return;
        for (var i = 0; i < search.ReferenceCount; i++)
            if ((hit.position - search.References[i]).sqrMagnitude < 4f) return;
        search.References[search.ReferenceCount++] = hit.position;
    }

    private void BeginEscapeSearch(Agent agent, Vector3? objective, bool localEdge)
    {
        var search = agent.Stuck.LocalEscape;
        search.Reset();
        search.Active = true;
        search.WithoutObjective = !objective.HasValue;
        search.Origin = agent.Position;
        // The objective remains useful when reachable, but it is not the only proof of an onward route.
        if (objective.HasValue) AddEscapeReference(search, objective.Value, true);
        search.LocalEdge = localEdge;
        search.Repeat = !localEdge && !agent.IsDormant && search.ReferenceCount > 0
            && agent.Stuck.Recovery.StalledAtLastLanding(search.Origin, StuckEscape.CooldownSeconds);
#if SPT5
        AddWaypointReferences(search);
        search.StrongCount = search.ReferenceCount;
#endif
        foreach (var human in _humanPlayers)
            if (human?.HealthController is { IsAlive: true }) AddEscapeReference(search, human.Position);
        // Use the nearest sampled external group as another reference. The human can itself be on
        // an isolated floor; failure to connect to that one point must not reject the whole road.
        Agent nearest = null;
        var distance = float.MaxValue;
        if (_recoveryAgents != null)
            foreach (var other in _recoveryAgents)
            {
                if (other == agent || other?.Player?.HealthController is not { IsAlive: true }
                    || agent.Squad != null && other.Squad == agent.Squad) continue;
                var d = (other.Position - search.Origin).sqrMagnitude;
                if (d < 225f || d >= distance) continue;
                nearest = other;
                distance = d;
            }
        if (nearest != null) AddEscapeReference(search, nearest.Position);
    }

#if SPT5
    // SPT 5.0 [2026-12-09]: a landing that only reaches another bot can be one more cut-off patch (Labs: bots hopped
    // 2-6 m again and again, never getting an objective). The two nearest waypoints 15-60 m away, on about the same
    // floor, are places the squad can actually be sent to; a landing that reaches one of them is preferred.
    private readonly List<Vector3> _escapeWaypointRefs = new(2);
    private void AddWaypointReferences(LocalEscapeSearch search)
    {
        // SPT 5.0 [2026-12-09, Interchange raid 36]: the two nearest waypoints can sit inside the same cut-off pocket
        // as the bot (parking zone 9: a 2 m hop "reached" them and the squad stayed walled in). Use waypoints 40-150 m
        // away, which lie beyond any such pocket; only when none exist fall back to the 15-60 m band.
        _escapeWaypointRefs.Clear();
        NearestWaypointPositions(search.Origin, _escapeWaypointRefs, 2, 40f, 150f);
        if (_escapeWaypointRefs.Count == 0) NearestWaypointPositions(search.Origin, _escapeWaypointRefs, 2);
        for (var i = 0; i < _escapeWaypointRefs.Count; i++) AddEscapeReference(search, _escapeWaypointRefs[i], true);
    }

#endif
    private bool ClearEscapeLanding(Agent agent, Vector3 point)
    {
        if (DangerZones.IsInside(point) || BotLandingGuard.IsRejected(agent.Bot, point)
#if SPT5
            || agent.Stuck.Recovery.RecentlyRescuedAt(point) || HopCrossesWall(agent.Position, point)
            || !IsRescueDestinationHidden(point)) return false;
#else
            || agent.Stuck.Recovery.RecentlyRescuedAt(point) || !IsRescueDestinationHidden(point)) return false;
#endif
        if (_recoveryAgents != null)
            foreach (var other in _recoveryAgents)
                if (other != agent && other?.Player?.HealthController is { IsAlive: true }
                    && (other.Position - point).sqrMagnitude < 1.5f * 1.5f) return false;
        return true;
#if SPT5
    }

    // SPT 5.0 [2026-12-08]: a short rescue hop must not pass through a wall, fence or gate. On Customs a bot jammed
    // in the open Old Gas gateway was hopped 2 m through it, and players watching the map saw bots teleport through
    // walls. Same-floor hops up to 9 m (the local escape's range) need a clear line at waist and chest height
    // through static geometry and doors. Longer rescues and floor changes are left as they were: a ray over that
    // distance or through a ceiling always hits something.
    private const float WallCheckRange = 9f;
    private static int RescueWallMask => LayersMaskController.LowPolyColliderLayerMask
        | LayersMaskController.HighPolyWithTerrainMask | (1 << LayersMaskController.DoorLayer);

    internal static bool HopCrossesWall(Vector3 from, Vector3 to)
    {
        float dx = to.x - from.x, dz = to.z - from.z;
        if (dx * dx + dz * dz > WallCheckRange * WallCheckRange || Mathf.Abs(to.y - from.y) > 1f) return false;
        return Physics.Linecast(from + Vector3.up * .9f, to + Vector3.up * .9f, RescueWallMask, QueryTriggerInteraction.Ignore)
            || Physics.Linecast(from + Vector3.up * 1.4f, to + Vector3.up * 1.4f, RescueWallMask, QueryTriggerInteraction.Ignore);
#endif
    }

    private EscapeResult TryNearbyEscape(Agent agent, Vector3? objective, out Vector3 destination, bool localEdge = false)
    {
        destination = default;
        if (!agent.Stuck.Recovery.Progress.CanAttempt(Time.time)) return EscapeResult.Pending;
        var search = agent.Stuck.LocalEscape;
        if (!search.Active || search.LocalEdge != localEdge || search.WithoutObjective != !objective.HasValue || (agent.Position - search.Origin).sqrMagnitude > 9f
            || search.Repeat && (agent.IsDormant || (objective.Value - search.References[0]).sqrMagnitude > 4f)
            || Time.time - search.LastUsed > 10f || search.Complete && Time.time - search.CompletedAt >= 5f)
        {
            BeginEscapeSearch(agent, objective, localEdge);
        }
        search.LastUsed = Time.time;
        if (search.Complete) return EscapeResult.Exhausted;
        if (search.ReferenceCount == 0)
        {
            search.Complete = true;
            search.CompletedAt = Time.time;
            return EscapeResult.Exhausted;
        }
        if (!TeleportSafe(agent, _humanPlayers)) return EscapeResult.Pending;
        RefreshEscapeBudget();
        // Before searching for a better landing, require evidence that the current
        // one cannot reach any external reference. Share the existing path budget.
        if (!objective.HasValue && search.Cursor == 0)
        {
            if (_escapePaths + search.ReferenceCount * PartialPathChain.MaxQueries > EscapeQueryBudget) return EscapeResult.Pending;
            for (int i = 0; i < search.ReferenceCount; i++)
            {
                var complete = IsPathComplete(agent.Position, search.References[i]);
                _escapePaths += _rescueQueries;
                if (!complete) continue;
                search.Complete = true;
                search.CompletedAt = Time.time;
                return EscapeResult.Exhausted;
            }
        }
        var sampled = 0;
        var rejectedSurface = 0;
        var rejectedSafety = 0;
        var rejectedRoute = 0;
        var rejectedGround = 0;
        // A ledge at the bot's feet warrants only the two closest rings on the same floor.
        int limit = localEdge ? 16 : EscapeCandidateCount;
        while (search.Cursor < limit && _escapeSamples < EscapeQueryBudget
            && _escapePaths + search.ReferenceCount * PartialPathChain.MaxQueries <= EscapeQueryBudget)
        {
            var index = search.Cursor++;
            var alternateFloor = index >= 32;
            var band = alternateFloor ? (index - 32) / 8 : index / 8;
            var radius = alternateFloor ? 2f + band / 4 * 2f : 2f + band * 2f;
            var vertical = !alternateFloor ? 0f : (band % 4) switch { 0 => -3f, 1 => 3f, 2 => -6f, _ => 6f };
            var angle = index % 8 * Mathf.PI / 4f;
            var candidate = search.Origin + new Vector3(Mathf.Cos(angle) * radius, vertical, Mathf.Sin(angle) * radius);
            _escapeSamples++;
            sampled++;
            if (!NavMesh.SamplePosition(candidate, out var hit, alternateFloor ? 1.75f : 1f, NavMesh.AllAreas))
                rejectedSurface++;
            else
            {
                var point = hit.position;
                var delta = point - search.Origin;
                var flat = delta.x * delta.x + delta.z * delta.z;
                var height = Mathf.Abs(delta.y);
                if (!BotGroundPlacement.Finite(point) || flat > 9f * 9f || flat < 1.5f * 1.5f
                    || localEdge && (flat > 16f || height > .6f)
                    || height > (alternateFloor ? 6.5f : 2f) || alternateFloor && height <= 2f)
                    rejectedSurface++;
                else if (!ClearEscapeLanding(agent, point)
                    || localEdge && Physics.Linecast(agent.Position + Vector3.up, point + Vector3.up,
                        out _, agent.Player.MovementContext.GroundMask)) rejectedSafety++;
                else
                {
#if SPT5
                    var connected = -1;
#else
                    var connected = false;
                    var onward = false;
#endif
                    for (var i = 0; i < search.ReferenceCount; i++)
                    {
#if SPT5
                        // A weak (body-only) landing is already held: only a strong reference can improve on it.
                        if (i >= search.StrongCount && search.HasWeak) break;
#endif
#if SPT5
                        var complete = IsPathCompleteForAgent(agent, point, search.References[i]);
                        _escapePaths += _rescueQueries;
                        if (complete) { connected = i; break; }
                    }
                    if (connected < 0) rejectedRoute++;
#else
                        var complete = IsPathComplete(point, search.References[i]);
                        _escapePaths += _rescueQueries;
                        if (complete
                            && (!localEdge || !agent.Stuck.Recovery.Avoid.Touches(_rescueCorners, out _)))
                        { connected = true; onward = search.Repeat && !alternateFloor && i == 0; break; }
                    }
                    if (!connected) rejectedRoute++;
#endif
                    else if (!BotGroundPlacement.TryResolve(agent.Player, point, out _, out _)) rejectedGround++;
                    else
                    {
#if SPT5
                        // Rank strong references first. When stuck again, prefer progress toward
                        // the original objective on the same floor within this ring.
                        var onward = search.Repeat && !alternateFloor && connected == 0;
#else
                        // Stay on the nearest safe ring. On a repeat prefer a complete route
                        // toward the goal over walking back from the far side of the obstruction.
#endif
                        var d = onward ? (search.References[0] - point).sqrMagnitude : delta.sqrMagnitude;
#if SPT5
                        if (connected < search.StrongCount)
                        {
#endif
                            if (!search.HasBest || (onward != search.BestOnward ? onward : d < search.BestDistance))
                            {
                                search.HasBest = true;
                                search.BestOnward = onward;
                                search.Best = point;
                                search.BestDistance = d;
                            }
                        }
#if SPT5
                        else if (!search.HasWeak || d < search.WeakDistance)
                        {
                            search.HasWeak = true;
                            search.Weak = point;
                            search.WeakDistance = d;
                        }
                    }
#endif
                }
            }
            // Finish the nearest safe ring before comparing its actual landings.
            if (search.Cursor % 8 == 0 && search.HasBest)
            {
                destination = search.Best;
#if SPT5
                Log.Info($"{agent} RESCUE LANDING: reaches a waypoint or the objective at {destination} strongRefs={search.StrongCount}/{search.ReferenceCount}");
#endif
                return EscapeResult.Found;
            }
        }
        if (search.Cursor >= limit)
        {
            search.Complete = true;
            search.CompletedAt = Time.time;
#if SPT5
            // No landing reaches a place the bot can be sent to: fall back to one that reaches another body,
            // as before. Only once, so the next search starts from scratch.
            if (search.HasWeak)
            {
                search.HasWeak = false;
                destination = search.Weak;
                Log.Info($"{agent} RESCUE LANDING: weak (reaches only another body, no waypoint) at {destination} strongRefs={search.StrongCount}/{search.ReferenceCount}");
                return EscapeResult.Found;
            }
#endif
        }
        if (sampled > 0)
            Log.Debug($"{agent} local escape search: next={search.Cursor}/{EscapeCandidateCount} sampled={sampled} surface={rejectedSurface} safety={rejectedSafety} route={rejectedRoute} ground={rejectedGround} complete={search.Complete}");
        return search.Complete ? EscapeResult.Exhausted : EscapeResult.Pending;
    }

    private bool CompleteNearbyEscape(Agent agent, Vector3 destination, bool resume = true)
    {
        if (!agent.Stuck.Recovery.Progress.CanAttempt(Time.time)) return false;
        if (!TeleportSafe(agent, _humanPlayers) || !ClearEscapeLanding(agent, destination))
        { agent.Stuck.LocalEscape.Reset(); return false; }
        var from = agent.Position;
        var alternateFloor = Mathf.Abs(destination.y - from.y) > 2f;
        var repeat = agent.Stuck.LocalEscape.Repeat && !alternateFloor;
        if (!BotLandingGuard.TryPlace(agent.Bot, destination, alternateFloor ? "local-floor-escape" : "local-escape",
                () => ResumeGroundPlacement(agent), validateGround: true))
        { agent.Stuck.LocalEscape.Reset(); return false; }
        agent.Stuck.Recovery.RecordLocalRescue(from, agent.Position);
        BeginRescueVerification(agent, "local-escape", repeat ? from : null);
        if (agent.Squad != null)
        {
            agent.Squad.NextDispatchAttemptAt = 0f;
            if (resume) _waypointSystem?.ClearSquadUnreachability(agent.Squad);
        }
        ResetAfterRescue(agent, resume);
        Log.Info($"{agent} local escape rescue: teleported {Vector3.Distance(from, agent.Position):F1}m from={from} to={agent.Position} alternateFloor={alternateFloor}");
        return true;
    }

    /// <summary>
    /// The verified escape for a body that stands still after the soft-stuck jump (<see cref="StuckEscape"/>):
    /// puts it on a certified spot at most <see cref="StuckEscape.MaxMetres"/> away. The write is checked at once
    /// and again <see cref="StuckEscape.VerifySeconds"/> later (<see cref="VerifyStuckEscape"/>), because an undo
    /// comes after the write frame; a failed write rejects its landing and the next candidate is tried, up to
    /// <see cref="StuckEscape.MaxTries"/> writes. One episode per <see cref="StuckEscape.CooldownSeconds"/> per
    /// bot. Needs a grounded body that no native jump, vault or climb owns. No human gate: the hop is a body
    /// length or so, not a blink across the map.
    /// </summary>
    private bool TryStuckEscape(Agent agent, float stillSeconds)
    {
        var soft = agent.Stuck.Soft;
        var player = agent.Player;
        if (Time.time < soft.NextEscapeAt || !agent.IsActive || agent.Bot == null || agent.Bot.IsDead
            || player.MovementContext?.IsGrounded != true || IsNativeTraversal(player)) return false;
        // A short hop has its own cooldown but must not bypass a pending
        // recovery or its backoff when the bot walks into the same trap.
        var progress = agent.Stuck.Recovery.Progress;
        if (!progress.CanAttempt(Time.time) && progress.InRepeatArea(agent.Position)) return false;
        soft.NextEscapeAt = Time.time + StuckEscape.CooldownSeconds;
        soft.EscapeTries = 0;
        return PlaceStuckEscape(agent, stillSeconds);
    }

    private bool PlaceStuckEscape(Agent agent, float stillSeconds)
    {
        var soft = agent.Stuck.Soft;
        soft.EscapeCheckAt = -1f;
        while (soft.EscapeTries < StuckEscape.MaxTries)
        {
            var from = agent.Position;
            if (!StuckEscape.TryChoose(agent.Bot, agent.Movement.Target, out var surface, out _))
            {
                Log.Warning($"{agent} STUCK ESCAPE: no landing within {StuckEscape.MaxMetres:F1}m position={from} still={stillSeconds:F1}s try={soft.EscapeTries + 1}");
                return false;
            }
            if (!BotLandingGuard.TryPlace(agent.Bot, surface, "stuck-escape", () => ResumeGroundPlacement(agent), true, out var landing))
            {
                Log.Warning($"{agent} STUCK ESCAPE: placement refused surface={surface} position={from}");
                return false;
            }
            soft.EscapeTries++;
            if (StuckEscapeUndone(agent, from, landing))
            {
                BotLandingGuard.Reject(agent.Bot, landing);
                Log.Warning($"{agent} STUCK ESCAPE: write did not take landing={landing} now={agent.Position} from={from} try={soft.EscapeTries}");
                continue;
            }
            agent.Stuck.Recovery.RecordLocalRescue(from, agent.Position);
            ResetAfterRescue(agent);
            soft.EscapeFrom = from;
            soft.EscapeLanding = landing;
            soft.EscapeCheckAt = Time.time + StuckEscape.VerifySeconds;
            Log.Info($"{agent} STUCK ESCAPE: moved {Vector3.Distance(from, agent.Position):F2}m from={from} to={agent.Position} still={stillSeconds:F1}s try={soft.EscapeTries}");
            return true;
        }
        return false;
    }

    /// <summary>True when the body is not where the write put it and is back at the start (flat, <see cref="StuckEscape.UndoneMetres"/>).</summary>
    private static bool StuckEscapeUndone(Agent agent, Vector3 from, Vector3 landing)
    {
        var position = agent.Position;
        var offX = position.x - landing.x;
        var offZ = position.z - landing.z;
        var backX = position.x - from.x;
        var backZ = position.z - from.z;
        var tolerance = StuckEscape.UndoneMetres * StuckEscape.UndoneMetres;
        return offX * offX + offZ * offZ > tolerance && backX * backX + backZ * backZ <= tolerance;
    }

    /// <summary>
    /// The delayed check of a stuck-escape write: a body back at the start did not keep the move, so its landing
    /// is rejected and the next candidate is tried. A body that left the landing on its own (the route resumed
    /// after the write) is not undone. A check that comes later than <see cref="StuckEscape.VerifyStaleSeconds"/>
    /// (the bot was not updated) is dropped.
    /// </summary>
    private void VerifyStuckEscape(Agent agent)
    {
        var soft = agent.Stuck.Soft;
        var late = Time.time - soft.EscapeCheckAt;
        soft.EscapeCheckAt = -1f;
        if (late > StuckEscape.VerifyStaleSeconds || !agent.IsActive || agent.Bot == null || agent.Bot.IsDead
            || agent.Player.MovementContext?.IsGrounded != true || IsNativeTraversal(agent.Player)) return;
        if (!StuckEscapeUndone(agent, soft.EscapeFrom, soft.EscapeLanding)) return;
        BotLandingGuard.Reject(agent.Bot, soft.EscapeLanding);
        Log.Warning($"{agent} STUCK ESCAPE: write undone landing={soft.EscapeLanding} now={agent.Position} from={soft.EscapeFrom} try={soft.EscapeTries}");
        PlaceStuckEscape(agent, 0f);
    }
}
