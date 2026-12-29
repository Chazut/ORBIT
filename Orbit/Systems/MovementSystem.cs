using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using EFT;
using EFT.Interactive;
using Orbit.Entities;
using Orbit.Helpers;
using Orbit.Navigation;
using UnityEngine;
using UnityEngine.AI;

namespace Orbit.Systems;

/// <summary>
/// Per-frame movement engine. Owns the queue of pending navmesh path jobs, the corner-following +
/// path-deviation steering, door handling, sprint gating, and the two-stage stuck-detection / remediation
/// pipeline (soft = vault/jump, hard = re-path then teleport).
/// </summary>
public partial class MovementSystem
{
    private const float TargetEps = 1.5f;
    private const float TargetEpsSqr = TargetEps * TargetEps;
    private const float CornerWalkEpsSqr = 0.35f * 0.35f;
    private const float CornerSprintEpsSqr = 0.6f * 0.6f;
    private const int RetryLimit = 10;

    private readonly NavJobExecutor _navJobExecutor;
    private readonly Queue<(Agent Agent, NavJob Job, int Revision)> _moveJobs;
    private readonly StuckRemediation _stuckRemediation;
    private readonly List<Player> _humanPlayers;
    private readonly WaypointSystem _waypointSystem;
    private readonly DoorSystem _doorSystem;
    internal OldGasRailGate RailGate;
    private readonly NavMeshPath _rescuePath = new();
    private readonly NavMeshPath _rescueLegPath = new();
    private NavMeshPathStatus _rescueStatus;
    private int _rescueQueries;
    private Vector3[] _rescueCorners;
    private readonly List<Waypoint> _wpScratch = new();

    public MovementSystem(NavJobExecutor navJobExecutor, List<Player> humanPlayers, WaypointSystem waypointSystem, DoorSystem doorSystem)
    {
        _doorSystem = doorSystem;
        _navJobExecutor = navJobExecutor;
        _moveJobs = new Queue<(Agent, NavJob, int)>(20);
        _stuckRemediation = new StuckRemediation(this, humanPlayers);
        _humanPlayers = humanPlayers;
        _waypointSystem = waypointSystem;
        _waypointSystem.OpenRushDoor = OpenObjectiveDoor;
        _waypointSystem.CrossOpenDoor = TryCrossOpenDoor;
        _waypointSystem.WalkPhysical = TryWalkPhysical;
#if SPT5
        _waypointSystem.WalkSaferoom = TryWalkInterchange;
#endif
        _waypointSystem.TrySniperRelocation = TryEnterSniperPost;
        _waypointSystem.TrySniperTransit = TryRecordedSniperTransit;
        _travelWorld = new TravelRouteWorld(waypointSystem);
        _navJobExecutor.TravelPlanner = new TravelRoutePlanner(_travelWorld);
    }

    public void Update(List<Agent> liveAgents)
    {
        RailGate?.Update(Time.time);
        _recoveryAgents = liveAgents;
        PruneSpawnWaypointSearches();
        using (MeasureMovement(TransitionPhase.MovementDoorWatch, "door watches"))
            TickDoorOpenWatches();
        using (MeasureMovement(TransitionPhase.MovementPendingDoors, "pending Ghost doors"))
#if SPT5
        {
#endif
            TickGhostPendingDoors();
#if SPT5
            TickGhostDoorCarveChecks();
        }
#endif

        using (MeasureMovement(TransitionPhase.MovementJobs, "path jobs"))
            ProcessMoveJobs();

        for (var i = 0; i < liveAgents.Count; i++)
        {
            var agent = liveAgents[i];
            if (agent.IsDormant) agent.GrenadeInterruptions = null;
            agent.Movement.SquadTravel.PreparedFrame = -1;
            using var timing = MeasureMovement(TransitionPhase.MovementAgent,
                !agent.IsActive ? "inactive" : agent.IsDormant ? "ghost" : "awake", agent);

            if (!agent.IsActive)
            {
#if SPT5
                agent.Movement.JumpWatch.LastTime = -1f;
#endif
                agent.Movement.Spacing.Cancel();
                agent.Movement.DoorRecovery.Reset();
                agent.Stuck.TravelProgress.Reset();
                ObserveRescueProgress(agent, paused: true);
                agent.Movement.Failures.Reset();
                agent.Stuck.IdleRescueSince = -1f;
                agent.Stuck.IdleRescueIntent = false;
                agent.Stuck.LocalEscape.Reset();
                agent.Stuck.Recovery.Suspend();
                ResetPath(agent);
                continue;
            }

            if (!agent.IsDormant && agent.PatrolCare.Surgery.Holding)
            {
                ObserveRescueProgress(agent, paused: true);
                agent.Stuck.Recovery.Suspend();
                agent.Stuck.TravelProgress.Reset();
                StopAwakeInput(agent, "patrol-surgery");
                continue;
            }
#if SPT5
            if (!agent.IsDormant) WatchJump(agent);
            else agent.Movement.JumpWatch.LastTime = -1f;
#endif

            if (HoldForAirborneMotion(agent))
            {
                ObserveRescueProgress(agent, paused: true);
                ObserveAwakeRecovery(agent, CanRecoverAirborneFall(agent.Player));
                continue;
            }
            if (agent.GrenadeInterruptions?.Waiting(agent.Movement.PathRevision, Time.time) == true)
            {
                // A deliberate wait for a route must not arm an island rescue.
                ObserveRescueProgress(agent, paused: true);
                agent.Stuck.IdleRescueSince = -1f;
                agent.Stuck.IdleRescueIntent = false;
                agent.Stuck.Recovery.Suspend();
                agent.Stuck.TravelProgress.Reset();
                StopAwakeInput(agent, "grenade-detour");
                continue;
            }
            if (HoldForDoorRecovery(agent)) continue;
            if (HoldForTravelObservation(agent)) { ObserveRescueProgress(agent, paused: true); continue; }
            if (agent.SniperReturn?.Tick(this, _waypointSystem) == true) { ObserveRescueProgress(agent, paused: true); continue; }

            // Optional roof movement never invokes island, jump or teleport recovery.
            // The sniper planner abandons a blocked reposition and keeps the camp clock.
            if (agent.Squad?.Rush?.Sniper?.IsPostShift(agent) == true)
            {
                ObserveRescueProgress(agent, paused: true);
                agent.Stuck.Recovery.Suspend();
                if (agent.IsDormant)
                { if (DormancySystem.GhostMovementEnabled) GhostFollowPath(agent); }
                else UpdateMovement(agent);
                continue;
            }

            // Dormant body: the GameObject is disabled, so the mover / doors / stuck machinery below has
            // nothing to drive. The ghost follower advances the transform along the planned path instead
            // (world keeps moving); everything else waits for the wake resync in DormancySystem.
            if (agent.IsDormant)
            {
                agent.Stuck.TravelProgress.Reset();
                agent.Stuck.Recovery.Suspend();
                // Pinned while a simulated ghost fight plays out: nobody walks their route mid-firefight.
                if (agent.Squad != null && Time.time < agent.Squad.GhostFightUntil)
                {
                    ObserveRescueProgress(agent, paused: true);
                    agent.Stuck.IdleRescueSince = -1f;
                    agent.Stuck.IdleRescueIntent = false;
                    agent.Stuck.LocalEscape.Reset();
                    continue;
                }
                // The island rescues run for sleepers too. A ghost that spawned on a disconnected chunk only
                // ever gets PathPartial (Unity paths to the closest point of its island, never PathInvalid),
                // so the invalid-path streak rescue never fires; a bot that fell asleep within seconds of
                // spawning used to sit in that room for the whole raid (Streets, Gipphe). Both rescues move
                // the body through Player.Teleport, which the wake resync already uses on inactive bodies.
                ObserveRescueProgress(agent, paused: !DormancySystem.GhostMovementEnabled);
                using (MeasureMovement(TransitionPhase.MovementIdleRescue, "idle rescue", agent))
                    TryIdleIslandRescue(agent);
                using (MeasureMovement(TransitionPhase.MovementSpawnRescue, "spawn rescue", agent))
                    TrySpawnIslandRescue(agent, liveAgents);
                if (DormancySystem.GhostMovementEnabled)
                {
                    using var ghostTiming = MeasureMovement(TransitionPhase.MovementGhost, "Ghost path follow", agent);
                    GhostFollowPath(agent);
                }
                continue;
            }

            if (TryMakeRoom(agent, liveAgents))
            {
                ObserveRescueProgress(agent, paused: true);
                continue;
            }
            ObserveAwakeRecovery(agent);
            ObserveRescueProgress(agent);

            // Runs before UpdateMovement: an islanded bot has no path, so UpdateMovement early-returns and the
            // stuck remediation never sees it.
            using (MeasureMovement(TransitionPhase.MovementIdleRescue, "idle rescue", agent))
                TryIdleIslandRescue(agent);
            using (MeasureMovement(TransitionPhase.MovementSpawnRescue, "spawn rescue", agent))
                TrySpawnIslandRescue(agent, liveAgents);

            using (MeasureMovement(TransitionPhase.MovementAwake, "awake movement", agent))
                UpdateMovement(agent);
        }
    }

    private static bool TryMakeRoom(Agent agent, List<Agent> bodies)
    {
        var spacing = agent.Movement.Spacing;
        var now = Time.time;
        if (!spacing.Due(now)) return false;
        if (!BodySpacing.CanYield(agent) || agent.Bot.Memory.IsUnderFire || agent.Bot.Memory.GoalEnemy?.IsVisible == true
            || agent.GrenadeInterruptions?.Armed(now) == true || now < agent.Movement.DoorInteractHoldUntil
            || agent.Movement.Travel?.Paused == true || agent.LootHandler?.LootTaskRunning == true
            || agent.Squad?.Rush?.Sniper?.IsPostShift(agent) == true || GhostBodyTransition.Busy(agent.Player))
        {
            spacing.Defer(now);
            return false;
        }
        if (!spacing.TryStep(agent, bodies, now, out var direction)) return false;
        var player = agent.Player;
        if (BotGroundPlacement.IsLedgeAhead(player, direction, LedgeLookahead, out _, out _))
        {
            spacing.Cancel();
            return false;
        }
        if (player.Physical.Sprinting) player.EnableSprint(false);
        agent.Bot.Mover.SetTargetMoveSpeed(.65f);
        player.CharacterController.SetSteerDirection(direction);
        player.Move(CalcMoveDirection(direction, player.Rotation));
        agent.Movement.AwakeMotion.Remember(agent, direction);
        return true;
    }

    private static PerformanceJournal.WorkScope MeasureMovement(TransitionPhase phase, string operation, Agent agent = null)
        => PerformanceJournal.Enabled
            ? PerformanceJournal.Measure(phase, "movement-operation", operation,
                agent?.Squad?.Id ?? -1, agent == null ? null : (agent.Movement.DiagnosticProfileId ??= agent.Bot?.Profile?.Id))
            : default;

    private void ProcessMoveJobs()
    {
        if (_moveJobs.Count > 0)
        {
            var pendingCount = _moveJobs.Count;
            for (var i = 0; i < pendingCount; i++)
            {
                var (agent, job, revision) = _moveJobs.Dequeue();

                if (!agent.IsActive) continue;
                if (revision != agent.Movement.PathRevision)
                {
                    Log.Debug($"{agent} path job discarded: obsolete revision={revision} current={agent.Movement.PathRevision} ready={job.IsReady} origin={job.Origin} target={job.Target}");
                    continue;
                }

                if (!job.IsReady)
                {
                    _moveJobs.Enqueue((agent, job, revision));
                    continue;
                }

                using var timing = MeasureMovement(TransitionPhase.MovementJob, "apply path job", agent);
                if (agent.Squad?.Rush?.Sniper?.AllowPostShiftPath(agent, job.Target, job.Path, job.Status) == false)
                {
                    ResetPath(agent, MovementStatus.Failed);
                    agent.Objective.Status = ObjectiveStatus.Failed;
                    continue;
                }
                if (!ResolveGrenadeRoute(agent, job, revision))
                {
                    _moveJobs.Enqueue((agent, job, revision));
                    continue;
                }
                // After the grenade detour: the avoided-edge check judges the corners the bot will actually walk.
                if (!AvoidRescuedEdges(agent, job, out var defer))
                {
                    if (defer) _moveJobs.Enqueue((agent, job, revision));
                    continue;
                }
                StartMovement(agent, job);
                TrackGhostPathInvalid(agent, job);
            }
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsMovementTargetCurrent(Agent agent, Vector3 destination)
        => (agent.Movement.Target - destination).sqrMagnitude <= TargetEpsSqr;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void ResetGait(
        Agent agent, float pose = 1f, float speed = 1f, bool prone = false, bool sprint = false, MovementUrgency urgency = MovementUrgency.Medium)
    {
        agent.Movement.Pose = pose;
        agent.Movement.Speed = speed;
        agent.Movement.Prone = prone;
        agent.Movement.Sprint = sprint;
        agent.Movement.Urgency = urgency;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void MoveToByPath(
        Agent agent, Vector3 destination, float pose = 1f, float speed = 1f, bool prone = false, bool sprint = false,
        MovementUrgency urgency = MovementUrgency.Medium, bool styledTravel = false)
    {
        if (NavMesh.SamplePosition(destination, out var hit, TargetEps, NavMesh.AllAreas))
            destination = hit.position;

        // Set the target up-front so callers' "is the target current?" checks see the new value immediately.
        agent.Movement.Target = destination;
        // Origin recovery can use a corner of the previous path. Scheduling supersedes older jobs;
        // clearing the path afterwards must retain the new request's revision.
        ScheduleMoveJob(agent, destination, styledTravel);
        ResetPath(agent, MovementStatus.Moving, invalidatePending: false);
        ResetGait(agent, pose, speed, prone, sprint, urgency);
        agent.Movement.Retry = 0;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void MoveToDirect(Agent agent, Vector3 destination)
        => throw new NotImplementedException();

    // The baked Shoreline mesh can end on each side of an open power station doorway.
    // Walk this short threshold only when its floor and the entire body passage are clear.
    private bool TryCrossOpenDoor(Agent agent, Door door, Vector3 inside)
    {
        var from = agent.Position;
        var delta = inside - from;
        if (door == null || door.DoorState != EDoorState.Open || delta.sqrMagnitude > 10.24f
            || Mathf.Abs(delta.y) > .65f || (door.transform.position - from).sqrMagnitude > 6.25f)
            return false;
        var mask = LayersMaskController.HighPolyWithTerrainMask | (1 << LayersMaskController.DoorLayer);
        if (Physics.CapsuleCast(from + Vector3.up * .4f, from + Vector3.up * 1.45f, .24f,
            delta.normalized, out _, delta.magnitude, mask, QueryTriggerInteraction.Ignore)) return false;
        for (int i = 0; i <= 4; i++)
        {
            var point = from + delta * (i * .25f);
            if (DangerZones.IsInside(point) || !Physics.Raycast(point + Vector3.up * .55f, Vector3.down,
                out var hit, 1.05f, LayersMaskController.HighPolyWithTerrainMask, QueryTriggerInteraction.Ignore)
                || hit.normal.y < .65f) return false;
        }
        return TryFollowPreparedPath(agent, inside, new[] { from, inside }, false);
    }

    // The caller verified the supplied route. Join its first corner from the actual
    // arrival position. Special movement orders still
    // use the normal job pipeline, including grenade detours and sniper path restrictions.
#if SPT5
    internal bool TryWalkInterchange(Agent agent, Vector3[] corners) => TryWalkPhysical(agent, corners);
#endif
    internal bool TryWalkPhysical(Agent agent, Vector3[] corners)
    {
        if (corners == null || corners.Length < 2 || (corners[0] - agent.Position).sqrMagnitude > .01f) return false;
        return TryFollowPreparedPath(agent, corners[corners.Length - 1], corners, false, true);
    }

    internal bool TryFollowPreparedPath(Agent agent, Vector3 destination, Vector3[] corners, bool sprint, bool physicalOrigin = false)
    {
        if (corners == null || corners.Length < 2 || (corners[0] - agent.Position).sqrMagnitude > 9f
            || (corners[corners.Length - 1] - destination).sqrMagnitude > 1f
            || agent.GrenadeInterruptions?.Armed(Time.time) == true || agent.Squad?.Rush?.Sniper?.IsPostShift(agent) == true
            || agent.Stuck.Recovery.Avoid.Active && agent.Stuck.Recovery.Avoid.Touches(corners, out _)
#if SPT5
            || !physicalOrigin && NavMeshCompat.Raycast(agent.Position, corners[0], out _, NavMesh.AllAreas))
#else
            || !physicalOrigin && NavMesh.Raycast(agent.Position, corners[0], out _, NavMesh.AllAreas))
#endif
            return false;

        var job = new NavJob(corners[0], destination) { Path = corners, Status = NavMeshPathStatus.PathComplete };
        StartMovement(agent, job, continuing: true);
        if (job.Status == NavMeshPathStatus.PathInvalid) return false;
        agent.Movement.PathRevision++;
        agent.Movement.Retry = 0;
        ResetGait(agent, sprint: sprint);
        return true;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void RetryShortPath(Agent agent, Vector3 end)
    {
        var movement = agent.Movement;
        if (!movement.Failures.SameTruncatedEnd(end, movement.Target))
        {
            MoveRetry(agent, movement.Target);
            return;
        }
        Log.Debug($"{agent} truncated path repeated: end={end} target={movement.Target} ghost={agent.IsDormant}");
        FailStalledRoute(agent);
    }

    private static void FailStalledRoute(Agent agent)
    {
        var position = agent.Position;
        var failures = agent.Movement.Failures;
        failures.FailedRoute(position);
        ResetPath(agent, MovementStatus.Failed);
        if (!failures.RepeatedFailures(position)) return;
        // A fresh objective can reset the ordinary idle timer every few frames.
        // Keep the existing safe, paced search across those objective changes.
        var stuck = agent.Stuck;
        stuck.IdleRescueAnchor = position;
        stuck.IdleRescueSince = Time.time - IdleRescueThresholdSeconds;
        stuck.IdleRescueLastObservedAt = Time.time;
        stuck.IdleRescueIntent = true;
    }

    private void MoveRetry(Agent agent, Vector3 destination)
    {
        // Replanning is still travel. Stopped made GotoObjectiveAction fail the
        // objective while its asynchronous replacement path was still queued.
        if (agent.Movement.Retry >= RetryLimit)
        {
            Log.Debug($"{agent} movement failed due to exhausting the retry limits");
            FailStalledRoute(agent);
            return;
        }

        ResetPath(agent, MovementStatus.Moving);
        ScheduleMoveJob(agent, destination);
        agent.Movement.Retry++;
        Log.Debug($"MOVEMENT RETRY: {agent} action=queued retry={agent.Movement.Retry} revision={agent.Movement.PathRevision} target={destination} status={agent.Movement.Status}");
    }

    private void ScheduleMoveJob(Agent agent, Vector3 destination, bool styledTravel = false)
    {
        var origin = agent.Position;

        if (NavMesh.SamplePosition(origin, out var hit, TargetEps, NavMesh.AllAreas))
        {
            origin = hit.position;
        }
        else if (agent.IsDormant && agent.Squad?.Rush?.Sniper?.IsPostShift(agent) != true)
        {
            // A mid-segment ghost can sit metres off the mesh (straight-line interpolation between
            // corners on sloped terrain). An off-mesh origin makes every new path PathInvalid, and the
            // squad wedges forever: Failed, guard-in-place, re-dispatch, invalid again (raid-3 test:
            // svbtext / nooky). Sample wide, else snap the body to the nearest known-on-mesh corner.
            if (NavMesh.SamplePosition(origin, out hit, 3f, NavMesh.AllAreas))
            {
                origin = hit.position;
                agent.Player.Transform.position = origin;
            }
            else if (agent.Movement.HasPath)
            {
                var corner = Mathf.Clamp(agent.Movement.CurrentCorner, 0, agent.Movement.Path.Length - 1);
                origin = agent.Movement.Path[corner];
                agent.Player.Transform.position = origin;
                Log.Debug($"{agent} ghost re-path from off-mesh — snapped to corner {origin}");
            }
        }

        var job = _navJobExecutor.Submit(origin, destination);
        var revision = ++agent.Movement.PathRevision;
        if (styledTravel && agent.Squad?.Rush?.Sniper?.IsPostShift(agent) != true)
            job.Travel = CreateTravel(agent, destination, revision);
        _moveJobs.Enqueue((agent, job, revision));
    }

    private const int GhostInvalidPathRescueStreak = 3;

    /// <summary>
    /// A ghost parked on a navmesh patch cut off by the danger-zone carvers (or on an islanded chunk) gets
    /// PathInvalid on every request, and the awake-bot rescues never see it: the hard-stuck machine needs a
    /// path to time out, and the idle-island watchdog re-arms every time the action flips to guard-in-place
    /// (Woods raid: AdeknieJadek, 15 minutes of Failed / guard / Failed). Three invalid paths in a row from
    /// the same spot: move the inactive body to a connected point, the same way the island rescues do.
    /// </summary>
    private void TrackGhostPathInvalid(Agent agent, NavJob job)
    {
        if (!agent.IsDormant) return;
        var stuck = agent.Stuck;
        if (job.Status != NavMeshPathStatus.PathInvalid)
        {
            stuck.GhostInvalidPathStreak = 0;
            return;
        }
        if (++stuck.GhostInvalidPathStreak < GhostInvalidPathRescueStreak) return;
        stuck.GhostInvalidPathStreak = 0;
        if (!stuck.Recovery.ProbeDue(agent.Position)) return;
        var from = agent.Position;
        var nearby = TryNearbyEscape(agent, job.Target, out var localDest);
        if (nearby == EscapeResult.Pending) return;
#if SPT5
        if (nearby == EscapeResult.Found) { LogStuckProbe(agent, "ghost-path-invalid"); CompleteNearbyEscape(agent, localDest); return; }
#else
        if (nearby == EscapeResult.Found) { CompleteNearbyEscape(agent, localDest); return; }
#endif
        if (RescueTeleportToConnectedPoint(agent, job.Target) || RescueTeleportNearSquadmate(agent))
            Log.Info($"{agent} ghost rescue: {GhostInvalidPathRescueStreak} invalid paths in a row from {from}, body moved to a connected navmesh point");
        else
            Log.Warning($"{agent} ghost rescue: {GhostInvalidPathRescueStreak} invalid paths in a row from {from} and no rescue point found");
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void StartMovement(Agent agent, NavJob job, bool continuing = false)
    {
        if (job.Status != NavMeshPathStatus.PathInvalid && DirectionalMineSafety.Blocks(agent.Position, job.Path, out _))
            job.Status = NavMeshPathStatus.PathInvalid;
        if (job.Status == NavMeshPathStatus.PathInvalid)
        {
            if (continuing) return;
            agent.Movement.Failures.FailedRoute(agent.Position);
            Log.Debug($"{agent} movement failed due to an invalid path");
            agent.Movement.Target = job.Target;
            ResetPath(agent, MovementStatus.Failed);
            return;
        }

#if SPT5
        AssignPath(agent.Movement, job, agent);
#else
        AssignPath(agent.Movement, job);
#endif

        // A dormant bot's BotMover sleeps with the GameObject — leave it alone, the wake resync restores
        // the Stop+Pause state before the mover runs again.
        if (!agent.IsDormant && !(continuing && agent.Bot.Mover.Pause))
        {
            agent.Bot.Mover.Stop();
            agent.Bot.Mover.Pause = true;
        }
    }

    // Ghost gait, aligned on what awake bots actually do. Measured on RaidReview position data (4 raids,
    // moving samples only): a full-speed walk clusters at 2.5-3.0 m/s (scav median 2.74), a sprint at
    // 5.0-5.5 m/s (PMC p90-p97 5.3-5.4). The old flat 1.9 m/s made every ghost a third slower than a
    // walking bot and erased the personalities: a GigaChad ghost travelled like a Timmy.
    private const float GhostWalkSpeed = 2.8f;
    private const float GhostSprintSpeed = 5.3f;
    private const float GhostCrouchSpeedMul = 0.5f;
    private const float GhostSprintBurstSeconds = 14f;   // stamina stand-in: a sleeper's Physical does not tick
    private const float GhostSprintRecoverSeconds = 10f; // time to refill a fully drained burst
    private const float GhostIndoorCheckInterval = 1f;
    private const float GhostRoofCheckHeight = 12f;

    /// <summary>Speed of the ghost follower this frame. The gait INTENT is the live one: the actions keep
    /// setting movement.Sprint / Speed / Pose for a sleeper exactly as for an awake bot (scavs and Timmies
    /// never sprint, PMCs sprint when far and walk the final approach, a GigaChad sprints all the way).</summary>
    private float GhostSpeed(Agent agent)
    {
        var movement = agent.Movement;
        var crouched = movement.Pose < 0.5f;
        var sprinting = GhostUpdateSprint(agent, WantsTravelSprint(agent, movement.Sprint) && !crouched);
        if (sprinting) return GhostSprintSpeed;
        var speed = GhostWalkSpeed * Mathf.Clamp(movement.Speed, 0.1f, 1f);
        return crouched ? speed * GhostCrouchSpeedMul : speed;
    }

    // Same gates as CanSprint for a live body, with stand-ins for what an inactive body cannot report: the
    // environment id is frozen at sleep time (a throttled roof ray replaces it: no running indoors) and the
    // stamina does not tick (a burst / recovery budget replaces it). Twisty paths are walked, as awake.
    private bool GhostUpdateSprint(Agent agent, bool wantsSprint)
    {
        var movement = agent.Movement;
        var allowed = wantsSprint && !movement.GhostExhausted;
        if (allowed)
        {
            if (Time.time >= movement.NextGhostIndoorCheck)
            {
                movement.NextGhostIndoorCheck = Time.time + GhostIndoorCheckInterval;
                movement.GhostIndoors = Physics.Raycast(agent.Position + Vector3.up * 1.6f, Vector3.up,
                    GhostRoofCheckHeight, TeleportVisLayerMask.value);
            }
            if (movement.GhostIndoors) allowed = false;
        }
        if (allowed)
        {
            var jitterLimit = movement.Urgency switch
            {
                MovementUrgency.High => 45f,
                MovementUrgency.Low => 20f,
                _ => 30f
            };
            if (PathHelper.CalculatePathAngleJitter(movement.Path, movement.CurrentCorner, 10f) >= jitterLimit) allowed = false;
        }

        if (allowed)
        {
            movement.GhostStamina -= Time.deltaTime;
            if (movement.GhostStamina <= 0f)
            {
                movement.GhostStamina = 0f;
                movement.GhostExhausted = true; // walk until most of the burst is back
            }
            return true;
        }

        movement.GhostStamina = Mathf.Min(GhostSprintBurstSeconds,
            movement.GhostStamina + Time.deltaTime * GhostSprintBurstSeconds / GhostSprintRecoverSeconds);
        if (movement.GhostExhausted && movement.GhostStamina >= GhostSprintBurstSeconds * 0.6f)
            movement.GhostExhausted = false;
        return false;
    }

    /// <summary>
    /// Path-following for a dormant bot: the disabled GameObject's transform is still drivable, so advance
    /// it along the computed navmesh corners at walking speed. No steering, no stuck machinery (a ghost
    /// can't wedge). Doors on the heading are unlocked / opened world-side by <see cref="GhostHandleDoors"/>
    /// so the ghost leaves the map in the state a live walk would (nobody is within sight range by
    /// construction, so no hands animation is needed). Completion mirrors UpdateMovement's last-corner
    /// branch so the action layer sees the same Stopped/retry outcomes it would from a live walk.
    /// </summary>
    private void GhostFollowPath(Agent agent)
    {
        var movement = agent.Movement;
        if (Time.time < movement.DoorInteractHoldUntil) return;
        if (!movement.HasPath || movement.Status != MovementStatus.Moving)
            return;

        var transform = agent.Player.Transform;
        var pos = transform.position;
        var step = GhostSpeed(agent) * Time.deltaTime;
        if (HoldAtRailGate(agent, ref step)) return;

        var corner = movement.Path[movement.CurrentCorner];
        var toCorner = corner - pos;
        var dist = toCorner.magnitude;

        // Consume whole corners while the step is large enough (also covers tiny corner spacing).
        while (dist <= step && movement.CurrentCorner + 1 < movement.Path.Length)
        {
            pos = corner;
            step -= dist;
            movement.CurrentCorner++;
            corner = movement.Path[movement.CurrentCorner];
            toCorner = corner - pos;
            dist = toCorner.magnitude;
        }

        if (dist <= step)
        {
            if ((movement.Target - corner).sqrMagnitude > TargetEpsSqr)
            {
                RetryShortPath(agent, corner);
                return;
            }
            transform.position = corner;
            Log.Debug($"{agent} ghost movement destination reached");
            ResetPath(agent);
            return;
        }

        // Do not pile the whole sleeping squad onto one disconnected boundary.
        // Ordinary arrivals, including shared objectives, keep their original radius.
        if (dist < 2f && movement.CurrentCorner + 1 == movement.Path.Length &&
            (movement.Target - corner).sqrMagnitude > TargetEpsSqr && agent.Squad != null)
            foreach (var mate in agent.Squad.Members)
                if (mate != agent && mate.IsDormant && (mate.Position - corner).sqrMagnitude < 1f)
                {
                    RetryShortPath(agent,corner);
                    return;
                }
        var next = pos + toCorner * (step / dist);
        var grounded = Orbit.Navigation.GhostPathHeight.Project(next, Time.time, Time.frameCount, ref movement.NextGhostHeightCheck);
        if (Mathf.Abs(grounded.y - next.y) >= .3f && Time.time >= movement.NextGhostHeightLog)
        {
            movement.NextGhostHeightLog = Time.time + 5f;
            Log.Debug($"GHOST PATH HEIGHT: {agent} from={next} to={grounded} localSurface=True");
        }
        next = grounded;
        if (Orbit.Navigation.DangerZones.IsInside(next))
        {
            SkipGhostDangerSegment(agent, movement, next);
            return;
        }
        GhostHandleDoors(agent, pos, toCorner / dist);
        transform.position = next;
    }

    // The carvers keep paths out of minefields and sniper zones, but the trigger volumes are wider than the
    // carve boxes and a corner-to-corner segment can still clip one. BSG's AvoidDanger layer then hijacks the
    // sleeper (it cannot run, the body is inactive) and the ghost freezes for good. Jump ahead to the first
    // corner clear of every zone instead; nobody is within sight range of a ghost by construction.
    private void SkipGhostDangerSegment(Agent agent, Movement movement, Vector3 blocked)
    {
        for (var i = movement.CurrentCorner; i < movement.Path.Length; i++)
        {
            var corner = movement.Path[i];
            if (Orbit.Navigation.DangerZones.IsInside(corner)) continue;
            Log.Debug($"{agent} ghost walk clipped a danger zone at {blocked}: jumped {Vector3.Distance(agent.Position, corner):F0}m to corner {i}");
            agent.Player.Transform.position = corner;
            movement.CurrentCorner = Mathf.Min(i + 1, movement.Path.Length - 1);
            return;
        }
        Log.Debug($"{agent} ghost walk: every remaining corner sits in a danger zone, dropping the path");
        ResetPath(agent, MovementStatus.Failed);
    }

    // Sleeping bodies cannot drive doors. Search nearby candidates through a two-second spatial cache,
    // then check only that short list along the route. Door-owned unlock/open coroutines keep running.
    private const float GhostDoorCheckInterval = 0.25f;
    private const float GhostDoorScanRadiusSqr = 3f * 3f;
    private const float GhostDoorLookahead = 2.5f;
    private const float GhostDoorBoundsPadding = 0.25f;
    private const float GhostUnlockTimeoutSeconds = 4f;
    private const float GhostOpenTimeoutSeconds = 3f;      // swing never started (leaf angle unchanged)
    private const float GhostSwingTimeoutSeconds = 10f;    // swing started but never settled to Open
    private const float GhostSwingAngleEpsilon = 1f;       // degrees: leaf moved => BSG's coroutine is running

    private enum GhostDoorStage { AwaitUnlock, AwaitOpen }

    private struct GhostPendingDoor
    {
        public Door Door;
        public Agent Agent;
        public float Deadline;
        public GhostDoorStage Stage;
        public float StartAngle;
        public ulong DoorRevision;
    }

    private readonly List<GhostPendingDoor> _ghostPendingDoors = new();

    private void GhostHandleDoors(Agent agent, Vector3 pos, Vector3 dir)
    {
        if (_doorSystem == null) return;
        if (!(dir.sqrMagnitude > 0.5f)) return; // degenerate step (paused frame): no heading to scan along
        var movement = agent.Movement;
        if (Time.time < movement.NextGhostDoorCheck) return;
        movement.NextGhostDoorCheck = Time.time + GhostDoorCheckInterval;

        using var timing = MeasureMovement(TransitionPhase.MovementGhostDoors, "Ghost door check", agent);
        var doors = movement.GhostDoors.Get(_doorSystem, pos);
        var ray = new Ray(pos, dir);
        for (var i = 0; i < doors.Count; i++)
        {
            var door = doors[i];
            if (door == null) continue;
            var state = door.DoorState;
            if (state != EDoorState.Locked && state != EDoorState.Shut) continue; // open or mid-swing: passable
            if ((door.transform.position - pos).sqrMagnitude > GhostDoorScanRadiusSqr) continue;
            var collider = door.Collider;
            if (collider == null) continue;
            // "Crossing" = the leaf's bounds sit on the ghost's heading within a short lookahead (or the ghost is
            // already inside them). Doors merely brushed past in a corridor are left alone.
            var bounds = collider.bounds;
            bounds.Expand(GhostDoorBoundsPadding);
            if (!bounds.Contains(pos) && !(bounds.IntersectRay(ray, out var hitDist) && hitDist <= GhostDoorLookahead)) continue;
            if (!door.enabled || !door.Operatable || OperationInteraction.IsOwned(door)) continue;
            if (IsGhostDoorPending(door)) continue;

            if (state == EDoorState.Locked) GhostUnlockDoor(agent, door);
            else GhostOpenDoor(agent, door, "on its route", respectCooldown: true);
        }
    }

    private bool IsGhostDoorPending(Door door)
    {
        for (var i = 0; i < _ghostPendingDoors.Count; i++)
            if (_ghostPendingDoors[i].Door == door) return true;
        return false;
    }

    private void GhostUnlockDoor(Agent agent, Door door)
    {
        var doorId = door.GetInstanceID();
        // Same gate as the live walker: only PMCs carry keys, and only a door ORBIT routed the squad behind
        // (force-unlock granted at pick time / carver opened) may be unlocked. Anything else stays locked and the
        // ghost phases through as before.
        var role = agent.Bot?.Profile?.Info?.Settings?.Role;
#if SPT5
        if (!role.HasValue || !role.Value.IsPMC() || PadlockBridge.IsPadlocked(door)) return;
#else
        if (!role.HasValue || !role.Value.IsPMC()) return;
#endif
        if (!((agent.Squad != null && agent.Squad.ForceUnlockDoorIds.Contains(doorId)) || DoorNavMesh.IsCarverOpened(doorId))) return;
        if (_doorInteractCooldown.TryGetValue(doorId, out var last) && Time.time - last < DoorInteractCooldownSeconds) return;
        try
        {
            door.Unlock(); // latch coroutine on the door object: DoorState flips to Shut once the lock handle finishes
            Orbit.Api.OrbitDoorEvents.Raise(door, Orbit.Api.OrbitDoorEvents.Operation.Unlock);
            _waypointSystem?.RegisterUnlockedRoom(agent, door);
        }
        catch (Exception e)
        {
            Log.Debug($"{agent} ghost unlock on {door.Id} threw (non-fatal): {e.Message}");
            return;
        }
        _doorInteractCooldown[doorId] = Time.time;
        _ghostPendingDoors.Add(new GhostPendingDoor { Door = door, Agent = agent, Deadline = Time.time + GhostUnlockTimeoutSeconds, Stage = GhostDoorStage.AwaitUnlock, DoorRevision = Orbit.Api.OrbitDoorEvents.Revision(door) });
        Log.Info($"{agent} ghost unlocked door {door.Id} on its route (no key animation, body asleep)");
    }

    private void GhostOpenDoor(Agent agent, Door door, string why, bool respectCooldown)
    {
        var doorId = door.GetInstanceID();
        if (door.DoorState != EDoorState.Shut) return;
        if (respectCooldown && _doorInteractCooldown.TryGetValue(doorId, out var last) && Time.time - last < DoorInteractCooldownSeconds) return;
        try
        {
            // The door drives its own swing (leaf animation + open sound) and settles to Open by itself; a
            // bot-driven interaction never finalises but this is the door's own routine, not the bot's.
            door.Open();
        }
        catch (Exception e)
        {
            Log.Debug($"{agent} ghost open on {door.Id} threw ({e.Message}), snapping the leaf open");
            SnapDoorOpen(door);
        }
        _doorInteractCooldown[doorId] = Time.time;
        _ghostPendingDoors.Add(new GhostPendingDoor { Door = door, Agent = agent, Deadline = Time.time + GhostOpenTimeoutSeconds, Stage = GhostDoorStage.AwaitOpen, StartAngle = door.CurrentAngle, DoorRevision = Orbit.Api.OrbitDoorEvents.Revision(door) });
        Orbit.Api.OrbitDoorEvents.Raise(door, Orbit.Api.OrbitDoorEvents.Operation.Open);
        Log.Info($"{agent} ghost opened door {door.Id} {why}");
    }

    /// <summary>Same settle as the DoorWatch finaliser: state, leaf angle, interaction-result event.</summary>
    private static void SnapDoorOpen(Door door)
    {
        try
        {
            var targetAngle = Orbit.Api.OrbitDoorPose.TargetAngle(door);
            door.DoorState = EDoorState.Open;
            door.CurrentAngle = targetAngle;
            EFT.GlobalEvents.GlobalEventsController.CreateEvent<EFT.GlobalEvents.InteractiveObjectInteractionResultEvent>()
                .Invoke(door, EDoorState.Open);
            Orbit.Api.OrbitDoorEvents.Raise(door, Orbit.Api.OrbitDoorEvents.Operation.Finalize);
        }
        catch (Exception e)
        {
            Log.Debug($"ghost door snap-open on {door.Id} failed: {e.Message}");
        }
    }

    private void TickGhostPendingDoors()
    {
        if (_ghostPendingDoors.Count == 0) return;
        var now = Time.time;
        for (var i = _ghostPendingDoors.Count - 1; i >= 0; i--)
        {
            var pending = _ghostPendingDoors[i];
            var door = pending.Door;
            if (door == null || pending.DoorRevision != Orbit.Api.OrbitDoorEvents.Revision(door))
            {
                _ghostPendingDoors.RemoveAt(i);
                continue;
            }
            var state = door.DoorState;
            switch (pending.Stage)
            {
                case GhostDoorStage.AwaitUnlock:
                    if (state == EDoorState.Shut)
                    {
                        // Latch released: swing it open right away (no cooldown, this is our own sequence).
                        _ghostPendingDoors.RemoveAt(i);
                        GhostOpenDoor(pending.Agent, door, "after unlocking it", respectCooldown: false);
                    }
                    else if (state == EDoorState.Open || (state == EDoorState.Interacting && now > pending.Deadline))
                    {
                        _ghostPendingDoors.RemoveAt(i); // someone else opened it, or a swing is already running
                    }
                    else if (now > pending.Deadline)
                    {
                        Log.Debug($"{pending.Agent} ghost unlock on door {door.Id}: still {state} after {GhostUnlockTimeoutSeconds:F0}s, giving up");
                        _ghostPendingDoors.RemoveAt(i);
                    }
                    break;
                case GhostDoorStage.AwaitOpen:
                    if (state == EDoorState.Open)
                    {
                        Log.Debug($"{pending.Agent} ghost door {door.Id} swung open (BSG animation settled)");
                        _ghostPendingDoors.RemoveAt(i);
#if SPT5
                        QueueGhostDoorCarveCheck(pending.Agent, door);
#endif
                    }
                    else if (Mathf.Abs(Mathf.DeltaAngle(door.CurrentAngle, pending.StartAngle)) > GhostSwingAngleEpsilon)
                    {
                        // Leaf is moving: BSG's swing coroutine owns the door (DoorState flips to Open only at its
                        // end). Wait for it, snap only if it hangs.
                        if (now > pending.Deadline + GhostSwingTimeoutSeconds)
                        {
                            Log.Debug($"{pending.Agent} ghost open on door {door.Id}: swing started but state still {state} after {GhostOpenTimeoutSeconds + GhostSwingTimeoutSeconds:F0}s, snapping open");
                            SnapDoorOpen(door);
                            _ghostPendingDoors.RemoveAt(i);
#if SPT5
                            QueueGhostDoorCarveCheck(pending.Agent, door);
#endif
                        }
                    }
                    else if (now > pending.Deadline)
                    {
                        // Leaf never moved: Open() was refused by BSG's interaction gate. Settle it by hand.
                        Log.Debug($"{pending.Agent} ghost open on door {door.Id}: swing never started, state {state} after {GhostOpenTimeoutSeconds:F0}s, snapping open");
                        SnapDoorOpen(door);
                        _ghostPendingDoors.RemoveAt(i);
#if SPT5
                        QueueGhostDoorCarveCheck(pending.Agent, door);
#endif
                    }
                    break;
            }
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void UpdateMovement(Agent agent)
    {
        if (HoldForAirborneMotion(agent)) return;
        var bot = agent.Bot;
        var player = agent.Player;
        var movement = agent.Movement;

        // Pose must be updated even if we aren't moving.
        var poseDelta = movement.Pose - player.PoseLevel;
        if (Math.Abs(poseDelta) > 1e-2)
            bot.SetPose(movement.Pose);

        if (bot.BotLay.IsLay != movement.Prone)
        {
            if (movement.Prone) bot.BotLay.TryLay();
            else bot.BotLay.GetUp(true);
        }

        if (!movement.HasPath || movement.Status == MovementStatus.Failed || movement.Status == MovementStatus.Stopped)
        {
            StopAwakeInput(agent, "no-route");
            return;
        }

        if (movement.VoxelUpdatePacing.Allowed())
            bot.AIData.SetPosToVoxel(agent.Position);

        var moveSpeedMult = 1f;

        float awakeStep = float.PositiveInfinity;
        if (HoldAtRailGate(agent, ref awakeStep)) return;

        // Door handling
        var doorsNearby = HandleDoors(agent);
#if SPT5
        if (doorsNearby && !(movement.IsHeldCorner(movement.CurrentCorner)
            && RailGate?.WalkThroughOpening(agent.Position) == true))
#else
        if (doorsNearby)
#endif
            moveSpeedMult = 0.25f;

        // While a door interaction is in flight, the open animation only plays if the bot stops pushing
        // forward through the doorway — the interact state is silently cancelled by movement input, the
        // door stays stuck in Interacting and the bot phantom-walks. Back off toward the previous path
        // corner for the animation window instead of advancing. Observed in testing: at full walking
        // speed the door never finishes opening and the bot phases through; the only passes that opened
        // it were the ones where the bot happened to slow down.
        if (HoldForDoorRecovery(agent)) return;
        if ((doorsNearby || agent.Stuck.TravelProgress.DoorStepUntil > 0f) && TryWalkAroundDoor(agent))
            return;

        // Speed
        var movementSpeed = movement.Speed * moveSpeedMult;
        var speedDelta = movementSpeed - player.Speed;
        if (Math.Abs(speedDelta) > 1e-8)
            bot.Mover.SetTargetMoveSpeed(movementSpeed);

        // Path handling
        // Read the native body transform once for this steering pass. Recovery
        // below may replace the route or move the body, so take a fresh sample then.
        var position = agent.Position;
        var moveVector = movement.Path[movement.CurrentCorner] - position;
        var nextCornerIndex = movement.CurrentCorner + 1;
        var hasNextCorner = nextCornerIndex < movement.Path.Length;

        if (hasNextCorner)
        {
            var cornerReached = false;
            // ORBIT drives Player directly; the paused native mover's sprint flag can be stale.
            var cornerReachedEps = player.Physical.Sprinting ? CornerSprintEpsSqr : CornerWalkEpsSqr;
            var moveVectorSqrMag = moveVector.sqrMagnitude;

#if SPT5
            // A clear navmesh ray can still clip the jamb. Inside the normal reach radius,
            // require lateral alignment with the next leg while allowing forward travel on slopes.
            if (movement.IsHeldCorner(movement.CurrentCorner))
            {
                var leg = movement.Path[nextCornerIndex] - movement.Path[movement.CurrentCorner];
                var lateral = moveVector.x * leg.z - moveVector.z * leg.x;
                var lengthSqr = leg.x * leg.x + leg.z * leg.z;
                cornerReached = moveVectorSqrMag <= cornerReachedEps
                    && (lengthSqr < .0001f || lateral * lateral <= .1f * .1f * lengthSqr);
            }
            else
#endif
            if (moveVectorSqrMag <= cornerReachedEps)
            {
                cornerReached = true;
            }
            else if (moveVectorSqrMag < 1f)
            {
                var nextCorner = movement.Path[nextCornerIndex];
#if SPT5
                if (!NavMeshCompat.Raycast(position, nextCorner, out _, NavMesh.AllAreas))
#else
                if (!NavMesh.Raycast(position, nextCorner, out _, NavMesh.AllAreas))
#endif
                    cornerReached = true;
            }

            if (cornerReached)
            {
                movement.CurrentCorner = nextCornerIndex;
                moveVector = movement.Path[movement.CurrentCorner] - position;
            }
        }
        else
        {
            // Last corner reached: maybe the path doesn't go all the way to the target (navmesh truncation,
            // dynamic geometry). Retry if we're still too far from the actual destination.
            var objective = agent.Objective;
            // A short approach after waking keeps the corpse claim and the Looting status.
            bool preciseArrival = agent.PatrolCare.Surgery.Requested
                || agent.Squad?.Rush?.OwnsRoomWalk(agent) == true || Zb013Walk.OwnsWalk(agent)
#if SPT5
                || objective?.Location?.InterchangeWalk == true
#endif
                || objective?.Status is ObjectiveStatus.Moving or ObjectiveStatus.Looting
                    && objective.Location?.Category == WaypointCategory.Corpse
                || objective?.Status == ObjectiveStatus.Moving && objective.WallApproach?.Stand != null;
            // The broad stop radius can end a loot trip a few steps below a landing. Keep walking
            // to the final path corner until level with it. Leave horizontal reach and sight to the loot action.
            if (objective?.Status == ObjectiveStatus.Moving
                && objective.Location?.Category is WaypointCategory.LooseLoot or WaypointCategory.ContainerLoot
                && Mathf.Abs(moveVector.y) > 0.35f)
                preciseArrival = true;
            var stopRadiusSqr = preciseArrival ? CornerWalkEpsSqr : TargetEpsSqr;
            if ((movement.Path[movement.CurrentCorner] - agent.Player.Position).sqrMagnitude <= stopRadiusSqr)
            {
                if ((movement.Target - movement.Path[movement.CurrentCorner]).sqrMagnitude > TargetEpsSqr)
                {
                    RetryShortPath(agent, movement.Path[movement.CurrentCorner]);
                    return;
                }

                Log.Debug($"{agent} movement destination reached");
                agent.Stuck.Hard.RescueStreak = 0;
                // Don't reset the target — it hasn't changed, we just reached it.
                ResetPath(agent);
                return;
            }
        }

        // Calculate a 2D path deviation so the spring pull-back doesn't drag the bot backwards on uneven
        // terrain.
        var agentPos2d = new Vector2(position.x, position.z);
        var closestPointOnPath = PathHelper.ClosestPointOnLine(
            movement.Path[Math.Max(0, movement.CurrentCorner - 1)].ToVector2(),
            movement.Path[movement.CurrentCorner].ToVector2(),
            agentPos2d
        );

        // Spring force pulling the bot back to the path if they've veered off.
        var pathDeviationSpring = (closestPointOnPath - agentPos2d).ToVector3();

        // Walking input is planar. Normalizing a small rise in 3D first
        // throttles the stick as the feet bob near a corner. Keep vertical
        // distance for arrival, large climbs and the ledge checks.
        if (Mathf.Abs(moveVector.y) <= .45f) moveVector.y = 0f;
        moveVector.Normalize();
        moveVector += pathDeviationSpring;
        moveVector.Normalize();

        var revision = movement.PathRevision;
        if (agent.Squad?.Rush?.Sniper?.IsPostShift(agent) != true && _stuckRemediation.Update(agent))
        {
            // Only a recovery tick can have issued a jump, replaced the route or moved the body here.
            if (HoldForAirborneMotion(agent)) return;
            var recovered = agent.Position;
            if (movement.Path == null || movement.PathRevision != revision
                || (recovered - position).sqrMagnitude > .04f)
            { StopAwakeInput(agent, "recovery-route-changed"); return; }
            position = recovered;
        }

        // Decide after advancing corners and computing steering, so the old corner does not
        // request sprint while the body needs to turn toward the next segment.
        var wantsSprint = !agent.PatrolCare.OwnsTreatment && WantsTravelSprint(agent, movement.Sprint);
        var canSprint = wantsSprint && CanSprint(agent);
        moveVector = SquadTravel.Steer(agent, moveVector, doorsNearby, canSprint);
        var moveDir = CalcMoveDirection(moveVector, player.Rotation);
        var headingDot = moveDir.normalized.y;
        var distanceSqr = (movement.Target - position).sqrMagnitude;
        var physical = player.Physical;
        var sprinting = physical.Sprinting;
        var nativeCanSprint = physical.CanSprint;
        var shouldSprint = movement.SprintControl.Evaluate(wantsSprint,
            canSprint && (sprinting || nativeCanSprint) && !doorsNearby,
            sprinting, distanceSqr, headingDot, Time.time,
            detectStutter: nativeCanSprint && player.MovementContext.CanWalk
                && player.PoseLevel >= .99f && movement.Pose >= .99f && !movement.Prone
                && !bot.Memory.IsUnderFire && bot.Memory.GoalEnemy == null
                && player.CurrentManagedState?.Name is EPlayerState.Run or EPlayerState.Sprint);
        // Check the direction and speed that this tick will actually apply, including squad steering.
        if (BotGroundPlacement.IsLedgeAhead(player, moveVector,
                shouldSprint ? LedgeLookaheadSprint : LedgeLookahead, out var ledge, out var ledgeReason,
                movement.Path[movement.CurrentCorner]))
        {
            RefuseLedge(agent, ledge, ledgeReason);
            return;
        }

        if (movement.SprintControl.Stutter.Triggered)
            Log.Debug($"SPRINT RECOVERY: {agent} action=walk bursts={SprintStutterGuard.BurstLimit} "
                + $"windowSeconds={SprintStutterGuard.WindowSeconds:F1} "
                + $"lastSprintSeconds={movement.SprintControl.Stutter.LastSprintSeconds:F3} "
                + $"walkSeconds={SprintStutterGuard.WalkSeconds:F1} "
                + $"activation={movement.SprintControl.Stutter.Activations} "
                + $"state={player.CurrentManagedState?.Name ?? EPlayerState.None} "
                + $"grounded={player.MovementContext.IsGrounded} headingDot={headingDot:F2} "
                + $"distanceSqr={distanceSqr:F1} objective={agent.Objective.Location}");
        if (movement.SprintControl.ReportLoop)
            Log.Debug($"SPRINT LOOP: {agent} reason={movement.SprintControl.Reason} requested={wantsSprint} "
                + $"physical={sprinting} headingDot={headingDot:F2} distanceSqr={distanceSqr:F1} "
                + $"indoors={bot.AIData.EnvironmentId != 0} look={agent.Look.Target != null} "
                + $"nativeAllowed={nativeCanSprint} grounded={player.MovementContext?.IsGrounded == true} "
                + $"state={player.CurrentManagedState?.Name ?? EPlayerState.None} "
                + $"groundEpisodes={movement.AwakeMotion.GroundEpisodes} nativeDrops={movement.AwakeMotion.NativeDrops} "
                + $"objective={agent.Objective.Location}");
        if (sprinting != shouldSprint)
        {
            Log.Debug($"{agent} sprint transition: {sprinting}->{shouldSprint} "
                + $"reason={movement.SprintControl.Reason} headingDot={headingDot:F2} distanceSqr={distanceSqr:F1}");
            if (!shouldSprint) movement.AwakeMotion.TraceStop(agent, movement.SprintControl.Reason.ToString());
            player.EnableSprint(shouldSprint);
        }

        player.CharacterController.SetSteerDirection(moveVector);
        player.Move(moveDir);
        movement.AwakeMotion.Remember(agent, moveVector);
        bot.AimingManager.CurrentAiming.Move(player.Speed);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector2 CalcMoveDirection(Vector3 direction, Vector2 rotation)
    {
        var vector = Quaternion.Euler(0f, 0f, rotation.x) * new Vector2(direction.x, direction.z);
        return new Vector2(vector.x, vector.y);
    }

    /// <summary>
    /// Step back toward the previous path corner at low speed while a door interaction plays out.
    /// Backing off (rather than just standing) also clears the bot out of the swing arc for doors
    /// that open toward them. When already at/near the hold point, no movement input is issued this
    /// tick — the bot simply stands and lets the animation finish.
    /// </summary>
    private static void HoldForDoorInteraction(Agent agent)
    {
        if (HoldForAirborneMotion(agent)) return;
        agent.Movement.AwakeMotion.ClearInput();
        agent.Movement.SprintControl.Suspend();
        var movement = agent.Movement;
        var player = agent.Player;
        if (player == null) return;

        var holdTarget = movement.HasPath
            ? movement.Path[Math.Max(0, movement.CurrentCorner - 1)]
            : agent.Position;
        var backVector = holdTarget - agent.Position;
        backVector.y = 0f;
        if (backVector.sqrMagnitude < 0.09f)
        {
            StopAwakeInput(agent);
            return;
        }

        backVector.Normalize();
        agent.Bot.Mover.SetTargetMoveSpeed(DoorHoldMoveSpeed);
        player.CharacterController.SetSteerDirection(backVector);
        player.Move(CalcMoveDirection(backVector, player.Rotation));
    }

    private const float DoorHoldMoveSpeed = 0.33f;

    /// <summary>
    /// How long path-following backs off after firing a door interaction. Covers the push-open
    /// animation (~1 s) plus margin for pull-open doors whose swing takes slightly longer.
    /// </summary>
    private const float DoorInteractHoldSeconds = 1.25f;

    // Tighter than the generic 3 m door gate so the key animation plays at the door leaf, not metres back.
    private const float DoorKeyUnlockMaxDistanceSqr = 1.6f * 1.6f;

    /// <summary>
    /// Tracks every OpenDoor / force-unlock interaction we've initiated. After
    /// <see cref="DoorWatchTimeoutSeconds"/> we poll the door's actual state — if it never reached Open AND
    /// the bot has walked past the door anyway, we log a `PHANTOM-WALKED` warning. Pure diagnostic, no
    /// behaviour change; lets us audit the door-phasing class of bug from a single raid log instead of
    /// freecaming bots in real time.
    /// </summary>
    private readonly Dictionary<long, DoorOpenWatch> _pendingDoorOpens = new();

    private struct DoorOpenWatch
    {
        public Agent Agent;
        public Door Door;
        public float RequestedAtTime;
        public Vector3 DoorPos;
        public float InitDistance;
        public string Kind;
        public ulong DoorRevision;
    }

    private const float DoorWatchTimeoutSeconds = 3f;
    private const float DoorWatchMinPhaseDistance = 2f;

    private static long DoorWatchKey(int agentId, int doorInstanceId)
        => ((long)agentId << 32) | (uint)doorInstanceId;

    private void StartDoorWatch(Agent agent, Door door, string kind)
    {
        var key = DoorWatchKey(agent.Id, door.GetInstanceID());
        var doorPos = door.transform.position;
        var initDist = Vector3.Distance(agent.Position, doorPos);
        _pendingDoorOpens[key] = new DoorOpenWatch
        {
            Agent = agent,
            Door = door,
            RequestedAtTime = Time.time,
            DoorPos = doorPos,
            InitDistance = initDist,
            Kind = kind,
            DoorRevision = Orbit.Api.OrbitDoorEvents.Revision(door),
        };
        Log.Info($"DoorWatch: {agent} initiated {kind} on door Id={door.Id} (state={door.DoorState}, dist={initDist:F1}m)");
    }

    private readonly List<long> _doorWatchRemoveBuffer = new();

    internal void PrepareGhostDoorHandoff(Agent agent)
    {
        foreach (var watch in _pendingDoorOpens.Values)
        {
            if (watch.Agent != agent || watch.Door == null) continue;
            // The body animation is already complete (sleep gate). DoorWatch runs outside the body
            // and still owns local finalisation. Retain its remaining hold while asleep.
            agent.Movement.DoorInteractHoldUntil = Mathf.Max(agent.Movement.DoorInteractHoldUntil,
                watch.RequestedAtTime + DoorWatchTimeoutSeconds);
            Log.Info($"{agent} door handoff to Ghost: id={watch.Door.Id} existing interaction retained");
        }
    }

    private void TickDoorOpenWatches()
    {
        if (_pendingDoorOpens.Count == 0) return;
        var now = Time.time;
        _doorWatchRemoveBuffer.Clear();
        foreach (var kv in _pendingDoorOpens)
        {
            var watch = kv.Value;
            if (watch.Door == null || watch.Agent == null
                || watch.DoorRevision != Orbit.Api.OrbitDoorEvents.Revision(watch.Door))
            {
                _doorWatchRemoveBuffer.Add(kv.Key);
                continue;
            }

            var state = watch.Door.DoorState;
            var elapsed = now - watch.RequestedAtTime;
            if (elapsed < DoorWatchTimeoutSeconds) continue;

            var currentDist = Vector3.Distance(watch.Agent.Position, watch.DoorPos);
            // Only a genuine phase-through: the bot moved past the door AND it's still CLOSED. Without the
            // state gate this false-fired every raid on legitimate opens (door reached Open/Interacting and the
            // bot simply walked through it).
            if (currentDist > watch.InitDistance && currentDist >= DoorWatchMinPhaseDistance
                && state != EDoorState.Open && state != EDoorState.Interacting)
            {
                Log.Warning($"DoorWatch: {watch.Agent} PHANTOM-WALKED through door Id={watch.Door.Id} — requested {watch.Kind} {elapsed:F1}s ago, state still={state}, agent moved from {watch.InitDistance:F1}m → {currentDist:F1}m (past the door)");
            }
            else
            {
                Log.Debug($"DoorWatch: {watch.Agent} watch timeout on door Id={watch.Door.Id} after {elapsed:F1}s, state={state}, dist {watch.InitDistance:F1}m → {currentDist:F1}m — interaction may have failed but bot didn't pass through");
            }

            // Bot-driven interactions never finalize the BSG door state: the animation plays and the door is
            // visually open, but DoorState stays Interacting forever (the completion callback is tied to
            // player-side animation events bots don't emit). Finalize it to Open so the leaf STAYS open instead
            // of snapping shut 3 s after the bot walked through. We used to settle it to Shut to re-arm
            // HandleDoors against phase-through through an Interacting-skipped door, but per-door collision now
            // blocks that regardless of state, so leaving it open is both safe and what a just-opened door
            // should do.
            if (state == EDoorState.Interacting)
            {
                try
                {
                    SnapDoorState(watch.Door, EDoorState.Open);
                    Log.Debug($"DoorWatch: finalized door Id={watch.Door.Id} Interacting → Open after {watch.Kind} window (bot interactions never finalize door state) — leaf snapped open");
                }
                catch (System.Exception e)
                {
                    Log.Debug($"DoorWatch: failed to finalize door Id={watch.Door.Id}: {e.Message}");
                }
            }
            FinishWatchedDoorInteraction(watch.Agent, watch.Door);
#if SPT5
            AlignAfterOpening(watch.Agent, watch.Door);
#endif
            _doorWatchRemoveBuffer.Add(kv.Key);
        }
        for (var i = 0; i < _doorWatchRemoveBuffer.Count; i++) _pendingDoorOpens.Remove(_doorWatchRemoveBuffer[i]);
    }

    private bool HandleDoors(Agent agent)
    {
        var currentVoxel = agent.Bot.VoxelesPersonalData.CurVoxel;

        if (currentVoxel == null) return false;

        if (currentVoxel.DoorLinks.Count == 0)
            return false;

        var foundDoors = false;

        for (var i = 0; i < currentVoxel.DoorLinks.Count; i++)
        {
            var doorLink = currentVoxel.DoorLinks[i];
            var door = doorLink.Door;

            if ((door.transform.position - agent.Position).sqrMagnitude > 9f)
                continue;

            foundDoors = true;

            // Also reject doors mid-animation (state=Interacting) — the door is already opening / closing
            // and BSG silently no-ops a second ExecuteInteraction call against an in-flight transition. The
            // DoorWatch diagnostic on Woods saw 3/3 interactions hit doors already in the Interacting
            // state, all 3 watch-timeouts at 3s with state still=Interacting. InteractingPlayer is NOT a guard: the game
            // never clears it, so a Shut door a player once used keeps a user for the rest of the raid. A door is
            // busy only while Interacting (IsHeldByPlayer tells a live user from a leaf nobody operates) or while a
            // multistep OperationInteraction owns it (its unlock runs on a Locked door, so the state alone does not show it).
            if (door.DoorState == EDoorState.Interacting)
                TrackInteractingLeaf(agent, door);

            if (!(door.enabled && door.Operatable && !OperationInteraction.IsOwned(door)
                  && door.DoorState != EDoorState.Open && door.DoorState != EDoorState.Interacting))
            {
                LogDoorSkip(agent, door, DoorStateSkipReason(agent, door));
                continue;
            }

            // Only open doors the bot is actively heading toward — distance + forward-cone check.
            // Without this gate, every bot in a hallway would pop every door they brush past just because
            // the door is within voxel range. See IsBotApproachingDoor for the rationale (the old
            // segment-intersection test missed ~80 % of doors in practice).
            // A soft-stuck bot pressed against a shut leaf on its path opens it without needing speed: the forward
            // test can't see a door the bot is wedged on (observed: 221 s against a double-door leaf).
            if (!IsBotApproachingDoor(agent, doorLink) && !WantsPassDoor(agent, doorLink) && !IsStuckAgainstDoor(agent, doorLink))
            {
                if (IsNearOrStuckAtDoor(agent, door)) LogDoorSkip(agent, door, "not-approaching");
                continue;
            }

            // Locked doors: only PMCs may attempt to unlock. Scavs/bosses/ raiders don't carry door keys in
            // their loadouts, and even if ExecuteInteraction silently fails without a key, letting every bot poll the
            // interaction wastes ticks and produces unrealistic behaviour. Real unlock still gated by key
            // inventory inside BSG's ExecuteInteraction.
            if (door.DoorState == EDoorState.Locked)
            {
#if SPT5
                // SPT 5.0 port: padlocked doors are Pathing Fixes' (unlocked when a bot reaches the padlock side).
                if (PadlockBridge.IsPadlocked(door))
                {
                    LogDoorSkip(agent, door, "padlocked");
                    continue;
                }
#endif
                var role = agent.Bot?.Profile?.Info?.Settings?.Role;
                if (!role.HasValue || !role.Value.IsPMC())
                {
                    LogDoorSkip(agent, door, "locked-non-pmc");
                    continue;
                }

                if ((door.transform.position - agent.Position).sqrMagnitude > DoorKeyUnlockMaxDistanceSqr)
                {
                    LogDoorSkip(agent, door, "locked-key-distance");
                    continue;
                }

                // Unlock for ANY PMC at a carver-opened door, not only the granting squad: the carver is shared
                // per door, so another bot would otherwise phase through the still-locked leaf (bots ignore door
                // colliders). Door.Unlock() flips it to Shut on the next coroutine yield so the following tick
                // takes the normal OpenDoor branch.
                var doorIdForUnlock = door.GetInstanceID();
                if ((agent.Squad != null && agent.Squad.ForceUnlockDoorIds.Contains(doorIdForUnlock))
                    || Orbit.Helpers.DoorNavMesh.IsCarverOpened(doorIdForUnlock))
                {
                    if (_doorInteractCooldown.TryGetValue(doorIdForUnlock, out var lastUnlockTime)
                        && Time.time - lastUnlockTime < DoorInteractCooldownSeconds)
                    {
                        continue; // already unlocking this door, wait for animation
                    }
                    // BSG silently drops a sprinting / proned / ADS'd bot's interaction; prep like OpenDoor.
                    try
                    {
                        var unlockBot = agent.Bot;
                        unlockBot.Sprint(false);
                        unlockBot.SetPose(1f);
                        unlockBot.Mover?.SetTargetMoveSpeed(1f);
                    }
                    catch (System.Exception prepEx)
                    {
                        Log.Debug($"{agent} unlock prep on {door.Id} threw (non-fatal): {prepEx.Message}");
                    }

                    // Don't route through Door.Interact(Unlock): it casts to KeyInteractionResultClass, which
                    // dereferences a real KeyComponent, so a keyless bot NREs inside ExecuteInteraction. Replicate
                    // ExecuteDoorInteraction by hand: read interaction params WHILE still Locked (resolves
                    // AnimationId to the DoorKeyOpen gesture from the locked state), unlock the latch directly,
                    // then drive the hands animation via SetInteractInHands.
                    try
                    {
                        var keyAnim = door.GetInteractionParameters(agent.Position);
                        door.LockForInteraction();
                        if (door.DoorState == EDoorState.Locked)
                            door.Unlock();
                        if (!door.interactWithoutAnimation)
                            agent.Player.MovementContext.SetInteractInHands((EInteraction)keyAnim.AnimationId);
                    }
                    catch (System.Exception unlockEx)
                    {
                        Log.Debug($"{agent} key-unlock on {door.Id} threw (non-fatal), flooring to direct Unlock: {unlockEx.Message}");
                        if (door.DoorState == EDoorState.Locked) door.Unlock();
                    }
                    _doorInteractCooldown[doorIdForUnlock] = Time.time;
                    // Hold through the whole unlock + open. Without it the bot phantom-walks the still-shut leaf:
                    // the carver is open (navmesh passes) and ORBIT ignores door<->bot collision. Bridge the
                    // interact cooldown so OpenDoor finishes the open before we release path-following.
                    agent.Movement.DoorInteractHoldUntil = Time.time + DoorInteractCooldownSeconds + DoorInteractHoldSeconds;
                    Log.Debug($"{agent} unlocked {door.Id} on arrival (was Locked, ORBIT carver-opened) — holding {DoorInteractCooldownSeconds + DoorInteractHoldSeconds:F1}s for unlock+open, no phase-through");
                    Orbit.Api.OrbitDoorEvents.Raise(door, Orbit.Api.OrbitDoorEvents.Operation.Unlock);
                    _waypointSystem?.RegisterUnlockedRoom(agent, door);
                    StartDoorWatch(agent, door, "Unlock");
                    continue; // next tick: door is Shut → normal Open path runs
                }
                LogDoorSkip(agent, door, "locked-not-granted");
                continue;
            }

            if (OpenDoor(agent, door))
                StartDoorWatch(agent, door, "Open");
            else if (!(_doorInteractCooldown.TryGetValue(door.GetInstanceID(), out var openedAt) && Time.time - openedAt < DoorInteractCooldownSeconds))
                LogDoorSkip(agent, door, "open-refused");
        }

        return foundDoors;
    }

#if SPT5
    private static void AlignAfterOpening(Agent agent, Door door)
    {
        if (door.DoorState != EDoorState.Open || !agent.IsActive || agent.IsDormant || agent.Player == null
            || agent.Bot == null || agent.Bot.IsDead || agent.Bot.Memory.IsUnderFire
            || agent.Bot.Memory.GoalEnemy != null || agent.Bot.Medecine.Using) return;

        var movement = agent.Movement;
        if (movement.Status != MovementStatus.Moving || !movement.HasPath
            || !DoorwayCentring.TryAlignOpenedDoor(door, agent.Position, movement.Path, movement.CurrentCorner,
                movement.HeldCorners, out var route, out var held)) return;
        movement.Path = route;
        movement.HeldCorners = held;
        movement.CurrentCorner = 1;
        Log.Debug($"DOORWAY REALIGN: {agent} door={door.Id} entry={route[1]:F2} centre={route[2]:F2}");
    }

    private bool TryRealignAtRailGate(Agent agent)
    {
        var movement = agent.Movement;
        if (RailGate == null || agent.IsDormant || movement.RailGateRealigned
            || !RailGate.TryRealign(agent.Position, movement.Path, movement.CurrentCorner)
            || !FollowGateSteer(agent, movement.Target)) return false;
        // Keep this across path resets and new orders until the bot has actually left the gate.
        movement.RailGateRealigned = true;
        Log.Info($"RAIL GATE REALIGN: {agent} from={agent.Position} approach={RailGate.SteerCorners[1]} exit={RailGate.SteerCorners[2]}");
        return true;
    }

    private bool FollowGateSteer(Agent agent, Vector3 target)
    {
        if (!TryFollowPreparedPath(agent, target, RailGate.SteerCorners, false)) return false;
        if (!agent.IsDormant)
            agent.Movement.HeldCorners |= RailGate.HeldSteerCorners(agent.Movement.Path);
        return true;
    }

#endif
    private bool HoldAtRailGate(Agent agent, ref float step)
    {
        if (RailGate == null) return false;
#if SPT5
        if (agent.Movement.RailGateRealigned && RailGate.LeftApproach(agent.Position))
            agent.Movement.RailGateRealigned = false;
#endif
        var action = RailGate.Approach(agent.Position, agent.Movement.Path, agent.Movement.CurrentCorner,
            Time.time, ref step);
        if (action == RailGateAction.Walk) return false;
#if SPT5
        if (action == RailGateAction.Steer)
        {
            var corners = RailGate.SteerCorners;
            if (!FollowGateSteer(agent, corners[corners.Length - 1])) return false;
            Log.Info($"RAIL GATE STEER: {agent} through the middle via {corners[corners.Length > 2 ? 1 : 0]} {corners[corners.Length > 3 ? 2 : 1]}");
            return true;
        }
#endif
#if SPT5
        if (action == RailGateAction.Wait) agent.Stuck.TravelProgress.Reset();
#endif
        StopAwakeInput(agent, "old-gas-rail-gate");
        // A linked gate can remain on the replacement path even after the door
        // refuses to open. Retry once, then let the task pick a different route.
        if (action == RailGateAction.Detour) RetryShortPath(agent, agent.Position);
        else
        {
            ObserveRescueProgress(agent, paused: true);
            if (action == RailGateAction.Open && OpenObjectiveDoor(agent, RailGate.Door)) RailGate.OpeningStarted();
        }
        return true;
    }

    internal bool OpenObjectiveDoor(Agent agent, Door door)
    {
        if (door == null || !door.Operatable || door.DoorState != EDoorState.Shut
            || OperationInteraction.IsOwned(door)) return false;
        if (agent.IsDormant)
        {
            if (IsGhostDoorPending(door)) return false;
            GhostOpenDoor(agent, door, "for objective", respectCooldown: true);
            return IsGhostDoorPending(door);
        }
        if (!OpenDoor(agent, door)) return false;
        StartDoorWatch(agent, door, "RushOpen");
        return true;
    }

    /// <summary>
    /// Reset the player's "can use prop" state machine, ask BSG to construct a validated InteractionResult
    /// via <see cref="Door.Interact"/> (checks the bot's hands, posture and movement state),
    /// then fire ExecuteInteraction with that result. The
    /// previous implementation built an InteractionResult by hand — BSG silently no-op'd when the missing
    /// internal fields were stale, which manifested as our PHANTOM-WALK signature on Customs dorm doors
    /// (148 interactions initiated, 0 logged successfully opened, 7 phantom-walks).
    /// DoorSystem alone owns the collision policy as the door changes state.
    /// </summary>
    private bool OpenDoor(Agent agent, Door door)
    {
        var player = agent.Player;
        if (player == null) return false;
        // Per-door cooldown: HandleDoors runs every frame, but BSG's ExecuteInteraction takes a few frames to
        // transition the door from Shut → Interacting → Open. If we re-fire ExecuteInteraction each frame in
        // that window, BSG silently no-ops the duplicate calls and the door may never finish opening
        // (observed: re-firing ExecuteInteraction every frame produced well over a hundred calls in a row with
        // zero confirmed transitions to Open). 1.5 s is enough to cover the open / unlock animation window
        // and matches SAIN's _doorInteractionEndTime.
        var doorId = door.GetInstanceID();
        if (_doorInteractCooldown.TryGetValue(doorId, out var lastTime)
            && Time.time - lastTime < DoorInteractCooldownSeconds)
        {
            return false;
        }
        if (_doorSystem.OpenRecentlyRefused(doorId, agent.Id, agent.Position)) return false;
        try
        {
            // BSG won't play the door open animation unless the bot is in the right movement state at
            // the moment ExecuteInteraction fires — a sprinting / proning / ADS'd bot's interaction is silently
            // dropped, ExecuteInteraction returns successfully but visually nothing happens. The bot then walks
            // through the collider (which we ignore for the duration) and phantom-walks. Prepare the
            // bot exactly like the vanilla door interact flow: stand, no prone, no sprint, no ADS,
            // target pose 1 (standing), normal walking speed.
            var botOwner = agent.Bot;
            try
            {
                botOwner.Sprint(false);
                botOwner.SetPose(1f);
                botOwner.Mover?.SetTargetMoveSpeed(1f);
            }
            catch (System.Exception prepEx)
            {
                Log.Debug($"{agent} OpenDoor prep on {door.Id} threw (non-fatal): {prepEx.Message}");
            }

            player.MovementContext.ResetCanUsePropState();
            var gstruct = Door.Interact(player, EInteractionType.Open);
            if (!gstruct.Succeeded)
            {
                _doorSystem.RecordOpenRefusal(doorId, agent.Id, agent.Position);
                Log.Debug($"{agent} OpenDoor on {door.Id}: Door.Interact returned non-success, movement interaction rejected: {gstruct.Error}");
                return false;
            }
            player.ExecuteInteraction(door, gstruct.Value);
            Orbit.Api.OrbitDoorEvents.Raise(door, Orbit.Api.OrbitDoorEvents.Operation.Open);
            // Do not enlist the door in native temporary collision cleanup. It would
            // restore the collision after the animation, undoing DoorSystem's policy.
            // Freeze forward path-following for the animation window — movement input cancels the
            // interact state and the door never completes Interacting → Open (see UpdateMovement).
            agent.Movement.DoorInteractHoldUntil = Time.time + DoorInteractHoldSeconds;
            _doorInteractCooldown[doorId] = Time.time;
            // Remember the door so the stuck remediation can close it later if the bot's nav gets
            // wedged on a swing-arc-into-corridor pattern. Cap the list at MaxRecentOpenedDoors so it
            // doesn't grow unbounded over a long raid.
            var list = agent.RecentOpenedDoors;
            list.Remove(door); // dedup if reopened
            list.Add(door);
            if (list.Count > MaxRecentOpenedDoors) list.RemoveAt(0);
            return true;
        }
        catch (System.Exception e)
        {
            _doorSystem.RecordOpenRefusal(doorId, agent.Id, agent.Position);
            Log.Warning($"{agent} OpenDoor on {door.Id} threw: {e}");
            return false;
        }
    }

    private readonly Dictionary<int, float> _doorInteractCooldown = new();
    private const float DoorInteractCooldownSeconds = 1.5f;

    private const int MaxRecentOpenedDoors = 10;

    /// <summary>
    /// Min XZ distance between the agent and a door before we consider the door "behind" the agent and
    /// safe to close without slamming into them. 4 m is enough that an agent looting in a small room
    /// doesn't auto-close the door they just walked through.
    /// </summary>
    private const float CloseDoorBehindMinDistance = 4f;

    /// <summary>
    /// Max XZ distance between the agent and a door before we stop considering it relevant to the
    /// current stuck. A door 100 m behind cannot possibly be the cause of the bot's nav-wedge right now,
    /// closing it is pure noise. 30 m is a comfortable upper bound for "still nearby on the same
    /// section of the map".
    /// </summary>
    private const float CloseDoorBehindMaxDistance = 30f;

    /// <summary>
    /// Window (in seconds) over which we count distinct per-agent blacklist firings to detect the
    /// "rapid POI churn" pattern. A bot can blacklist one POI, switch to another, then blacklist that
    /// one too a few seconds later — different POIs, so the per-POI 3-fail counter never catches the
    /// across-POI switching. Tracking distinct fires in a sliding window does.
    /// </summary>
    private const float RapidChurnWindowSeconds = 10f;

    /// <summary>
    /// Number of distinct blacklist firings in <see cref="RapidChurnWindowSeconds"/> that triggers the
    /// door-close remediation. 3 fires in 10 s ≈ 1 every 3 s, well above the baseline rate of healthy
    /// play (~1 blacklist per 30-60 s). 2 was too sensitive — a single unlucky POI placement followed
    /// by a sweep-chain miss would tip it. 3 confirms the bot is genuinely churning, not just having
    /// one bad streak.
    /// </summary>
    private const int RapidChurnThreshold = 3;

    /// <summary>
    /// Record a per-agent POI blacklist firing and, if the bot has just crossed the rapid-churn
    /// threshold, fire the close-doors-behind remediation. Called from both the 3-fail arrival
    /// blacklist (GotoObjectiveAction.TrackArrivalFailure) and the Guard-on-loot-POI watchdog
    /// (GuardAction.Update) — either signal counts toward the same window.
    /// </summary>
    public void RegisterPoiBlacklistAndMaybeCloseDoors(Agent agent)
    {
        var times = agent?.RecentPoiBlacklistTimes;
        if (times == null) return;
        var now = Time.time;
        var cutoff = now - RapidChurnWindowSeconds;
        // Drop expired entries
        for (var i = times.Count - 1; i >= 0; i--)
            if (times[i] < cutoff) times.RemoveAt(i);
        times.Add(now);
        if (times.Count >= RapidChurnThreshold)
        {
            Log.Debug($"{agent} hit rapid POI churn threshold ({times.Count} blacklists in {RapidChurnWindowSeconds:F0}s) — closing doors behind to free paths");
            CloseRecentDoorsBehindAgent(agent);
            times.Clear(); // don't immediately re-trigger; the next fire restarts the window
        }
    }

    /// <summary>
    /// Fired by the stuck remediation paths (hard-stuck recalculate, per-agent 3-fail blacklist) when
    /// the bot has trouble pathing. Closes any still-Open doors the agent personally opened and that
    /// they've now walked away from — swing-arc geometry from one of those doors is the prime suspect
    /// for wedging the bot's nav, and a recalculated path through a clean cross-section often succeeds.
    /// Cheap: only walks the agent's own opened-doors list, only fires under explicit stuck signals.
    /// </summary>
    /// <param name="includeNear">Hard recovery may close doors inside the normal 4 m range,
    /// but the 2 m occupied-door guard always applies, including other bots and players.</param>
    public void CloseRecentDoorsBehindAgent(Agent agent, bool includeNear = false)
    {
        var list = agent?.RecentOpenedDoors;
        if (list == null || list.Count == 0) return;
        var player = agent.Player;
        if (player == null) return;
        var agentPos = agent.Position;
        var closed = 0;
        for (var i = list.Count - 1; i >= 0; i--)
        {
            var door = list[i];
            if (door == null || !door.enabled || !door.Operatable)
            {
                list.RemoveAt(i);
                continue;
            }
            // Mid-animation: let the DoorWatch settle the state first, retry on the next fire.
            if (door.DoorState == EDoorState.Interacting) continue;
            if (door.DoorState != EDoorState.Open)
            {
                list.RemoveAt(i);
                continue;
            }
            if (IsDoorOccupied(agent, door, out var occupant))
            {
                if (Time.time >= agent.Movement.NextDoorCloseGuardLog)
                {
                    agent.Movement.NextDoorCloseGuardLog = Time.time + 5f;
                    Log.Debug($"DOOR CLOSE: {agent} door={door.Id} action=deferred reason=occupied occupant={occupant} includeNear={includeNear}");
                }
                continue;
            }
            var dist = XzDistance(agentPos, door.transform.position);
            if (!includeNear && dist < CloseDoorBehindMinDistance) continue;
            if (dist > CloseDoorBehindMaxDistance)
            {
                // Door is far away — can't possibly be causing the current stuck. Drop it from the
                // tracking list so the next fire doesn't waste cycles on it.
                list.RemoveAt(i);
                continue;
            }
            try
            {
                // The watch now finalizes opens. Never force a shut/locked door back
                // open just because it remains in this agent's recent-door list.
                player.MovementContext.ResetCanUsePropState();
                var gstruct = Door.Interact(player, EInteractionType.Close);
                if (gstruct.Succeeded)
                {
                    player.ExecuteInteraction(door, gstruct.Value);
                    door.DoorState = EDoorState.Shut;
                    _doorInteractCooldown[door.GetInstanceID()] = Time.time;
                    closed++;
                    var wedge = dist < CloseDoorBehindMinDistance ? " — wedged in doorway" : "";
                    Log.Debug($"{agent} closed previously-opened door {door.Id} (stuck remediation, dist {dist:F1}m{wedge})");
                }
                else
                {
                    door.DoorState = EDoorState.Shut;
                }
                Orbit.Api.OrbitDoorEvents.Raise(door, Orbit.Api.OrbitDoorEvents.Operation.Close);
            }
            catch (System.Exception e)
            {
                Log.Debug($"{agent} CloseRecentDoorsBehindAgent on {door.Id} threw: {e.Message}");
            }
            list.RemoveAt(i);
        }
        if (closed > 0)
            Log.Info($"{agent} closed {closed} previously-opened door(s) on stuck signal to free the path");
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float XzDistance(Vector3 a, Vector3 b)
    {
        var dx = a.x - b.x;
        var dz = a.z - b.z;
        return Mathf.Sqrt(dx * dx + dz * dz);
    }

    // Cap how far ahead we look on the path when deciding whether the bot is actually walking through this
    // door. 5 segments comfortably covers the next ~10-15m which is well past the 3m proximity gate above,
    // while keeping the per-tick cost bounded.
    private const int PathCrossLookaheadSegments = 5;

    /// <summary>
    /// True if the bot's forward ray crosses the doorway threshold — distance ≤ 3 m to door center AND
    /// the bot's forward direction (path next-corner or velocity) sweeps through the doorway frame
    /// segment (Open1 ↔ Open2, the doorway with the leaf shut, projected onto XZ). Replaces the previous segment-intersection
    /// test against pre-computed path segments: that test failed when the path was stale or short, and
    /// missed bots driven by BSG nav directly (Movement.Path null). In practice the old test let bots
    /// walk through most doors while only registering a couple of DoorWatch entries.
    ///
    /// Why forward-ray instead of cone-around-door-position: a cone catches doors that are slightly to
    /// the side (bot walking down a narrow corridor with doors on the wall would pop them all). The
    /// threshold-segment intersection only fires when the bot's IMMEDIATE forward path crosses the
    /// doorway line — bot walking parallel to a wall doesn't trigger, bot turning to enter a doorway
    /// does.
    /// </summary>
    private static bool IsBotApproachingDoor(Agent agent, NavMeshDoorLink doorLink)
    {
        var door = doorLink.Door;
        if (door == null) return false;

        var agentPos = agent.Position;
        var doorPos = door.transform.position;
        var dx = doorPos.x - agentPos.x;
        var dz = doorPos.z - agentPos.z;
        var distSqr = dx * dx + dz * dz;
        if (distSqr > 9f) return false; // > 3 m XZ — out of reach for this tick

        // Every test here is projected onto XZ, so a door on the floor above/below reads as adjacent. A
        // same-floor approach stays within ~1 m of the door pivot in Y; reject anything past 1.5 m.
        const float VerticalReachMeters = 1.5f;
        if (Mathf.Abs(doorPos.y - agentPos.y) > VerticalReachMeters) return false;

        // Bot's forward direction — prefer the path's next-corner direction, fall back to live
        // velocity for bots whose nav is driven by BSG directly.
        var forward = PathHeading(agent, agentPos);
        if (forward.sqrMagnitude < 0.04f)
        {
            forward = agent.Player?.Velocity ?? Vector3.zero;
        }
        forward.y = 0f;
        if (forward.sqrMagnitude < 0.04f) return false; // not moving meaningfully

        forward.Normalize();

        // Forward ray endpoint — far enough ahead to span any door at < 3 m distance even when the
        // bot is approaching diagonally.
        const float ForwardRayLength = 3.5f;
        var rayEnd = new Vector3(
            agentPos.x + forward.x * ForwardRayLength,
            agentPos.y,
            agentPos.z + forward.z * ForwardRayLength);

        // Crosses the doorway threshold segment (Open1 ↔ Open2: the doorway with the leaf shut; Close1 ↔ Close2_Normal is the
        // swung-open leaf) projected onto XZ. HandleDoors only reaches this for doors that are not Open or Interacting.
        if (PathHelper.Segments2dIntersectXZ(agentPos, rayEnd, doorLink.Open1, doorLink.Open2))
            return true;

        // Fallback: ray the door's own collider. The threshold segment is a thin line at the frame's
        // base — an off-axis approach can have the forward ray pass over the panel without crossing
        // that segment in XZ (observed: bots phased through doors reached diagonally, with zero
        // DoorWatch entries). "About to physically touch the door panel" is approach evidence
        // regardless of angle, and Collider.Raycast tests just this one collider, not the scene.
        var doorCollider = door.Collider;
        if (doorCollider != null)
        {
            var ray = new Ray(agentPos + Vector3.up, forward);
            if (doorCollider.Raycast(ray, out _, DoorColliderRayLength))
                return true;
        }
        return false;
    }

    /// <summary>
    /// XZ vector to the first path corner at least 0.2 m from the bot, or zero. Corners at/near the bot don't give
    /// a heading: a fresh path starts with corner 0 = the bot's own position (AssignPath resets CurrentCorner to 0
    /// and HandleDoors runs before corner advancement), so a bot re-pathed every tick never had a forward vector.
    /// </summary>
    private static Vector3 PathHeading(Agent agent, Vector3 agentPos)
    {
        var movement = agent.Movement;
        if (!movement.HasPath || movement.Path == null) return Vector3.zero;
        for (var c = movement.CurrentCorner; c < movement.Path.Length; c++)
        {
            var toCorner = movement.Path[c] - agentPos;
            toCorner.y = 0f;
            if (toCorner.sqrMagnitude >= 0.04f) return toCorner;
        }
        return Vector3.zero;
    }

    private const float StuckDoorReachSqr = 1.25f * 1.25f;
    private const float StuckTimerStaleSeconds = 0.2f; // soft-stuck gap that drops the timer

    private const float DoorColliderRayLength = 1.5f;

    internal static void StopSniperPostShift(Agent agent) => ResetPath(agent);
    internal static void StopExfilApproach(Agent agent) => ResetPath(agent);

    internal static void StopForPatrolSurgery(Agent agent) => ResetPath(agent);

    internal static void StopAtCorpse(Agent agent)
    {
        agent.Movement.Target = agent.Position;
        agent.Movement.Sprint = false;
        ResetPath(agent);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void ResetPath(Agent agent, MovementStatus status = MovementStatus.Stopped, bool invalidatePending = true)
    {
        StopAwakeInput(agent);
        EndTravelObservation(agent);
        agent.Movement.SquadTravel.Suspend();
        agent.Movement.Travel = null;
        // A queued result belongs to the old route even if the executor finishes after this reset.
        if (invalidatePending) agent.Movement.PathRevision++;
        // Explicitly DON'T reset the target — it hasn't changed. Only the path is supposed to be deleted.
        agent.Movement.Path = null;
#if SPT5
        agent.Movement.HeldCorners = 0;
#endif
        agent.Movement.Status = status;
        agent.Movement.CurrentCorner = 0;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
#if SPT5
    private static void AssignPath(Movement movement, NavJob job, Agent agent)
#else
    private static void AssignPath(Movement movement, NavJob job)
#endif
    {
        movement.SprintControl.Stutter.Reset();
        movement.Target = job.Target;
#if SPT5
        // Narrow open doorways: route through the middle of the clear gap on held corners (DoorwayCentring).
        movement.Path = DoorwayCentring.Apply(job.Path, agent?.ToString(), out movement.HeldCorners);
#else
        movement.Path = job.Path;
#endif
        movement.Status = MovementStatus.Moving;
        movement.CurrentCorner = 0;
        movement.Travel = job.Travel?.Result == null ? null : new TravelMotion
        {
            Request = job.Travel, ExposedSprint = UnityEngine.Random.value < job.Travel.Style.ExposedSprintChance
        };
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool CanSprint(Agent agent)
    {
        var angleJitterLimit = agent.Movement.Urgency switch
        {
            MovementUrgency.High => 45f,
            MovementUrgency.Medium => 30f,
            MovementUrgency.Low => 20f,
            _ => 30f
        };

        // Avoid inspecting every corner when a cheaper sprint gate already failed.
        return agent.Look.Target == null && agent.Bot.AIData.EnvironmentId == 0
            && agent.Player.MovementContext.CanSprint
            && PathHelper.CalculatePathAngleJitter(agent.Movement.Path, agent.Movement.CurrentCorner, 10f) < angleJitterLimit;
    }

    // ── Teleport safety (shared by hard-stuck teleport + idle-island rescue) ──────────────────────────

    private static readonly LayerMask TeleportVisLayerMask = 0b0000_00000_0000_0001_1000_0000_0000;

    private static readonly EBodyPartColliderType[] TeleportVisBodyParts =
    {
        EBodyPartColliderType.HeadCommon,
        EBodyPartColliderType.Pelvis,
        EBodyPartColliderType.LeftForearm,
        EBodyPartColliderType.RightForearm,
        EBodyPartColliderType.LeftCalf,
        EBodyPartColliderType.RightCalf
    };

    // Safe to teleport only when no live human is within 10 m and none has line of sight to any tracked body
    // part — a player watching a bot blink across the map is the worst-case visual regression.
    private static bool TeleportSafe(Agent agent, List<Player> humanPlayers)
    {
#if SPT5
        // A failed physical approach must give up, never jump a door or the road.
        if (agent.Objective?.Location?.InterchangeWalk == true) return false;
#endif
        if (agent.Squad?.Rush?.OwnsRoomWalk(agent) == true || Zb013Walk.OwnsWalk(agent)) return false;
        var recovery = agent.Stuck.Recovery;
        if (recovery.TeleportCheckDeferred) return false;
        var agentPos = agent.Position;
        for (var i = 0; i < humanPlayers.Count; i++)
        {
            var player = humanPlayers[i];
            if (player?.HealthController is not { IsAlive: true }) continue;

            if ((player.Position - agentPos).sqrMagnitude <= 100f)
            {
                recovery.DeferUnsafeTeleport();
                Log.Debug($"{agent} teleport proximity check failed: {player.Profile.Nickname} too close");
                return false;
            }

            var humanHeadPos = player.PlayerBones.Head.Original.position;
            var agentBodyParts = agent.Player.PlayerBones.BodyPartCollidersDictionary;
            for (var j = 0; j < TeleportVisBodyParts.Length; j++)
            {
                var bodyPart = agentBodyParts[TeleportVisBodyParts[j]];
                // Linecast true == view blocked == body part not visible.
                if (Physics.Linecast(humanHeadPos, bodyPart.transform.position, out _, TeleportVisLayerMask.value)) continue;
                recovery.DeferUnsafeTeleport();
                Log.Debug($"{agent} teleport vis check failed: {player.Profile.Nickname} can see {bodyPart.BodyPartColliderType}");
                return false;
            }
        }
        return true;
    }

    // ── Idle-island rescue ────────────────────────────────────────────────────────────────────────────
    // A bot on a navmesh chunk disconnected from the map can never path to its objective and the stuck
    // remediation never sees it (UpdateMovement early-returns with no path). This watchdog runs regardless of
    // path state: a bot far from its objective that hasn't moved for a window gets one teleport to the nearest
    // navmesh point connected to that objective. Recent rescue areas are avoided on subsequent attempts.

    private const float IdleRescueNoMoveRadiusSqr = 3f * 3f;
    private const float IdleRescueThresholdSeconds = 25f;
    private static readonly float[] IdleRescueRingRadii = { 4f, 8f, 16f, 28f, 45f };

    // ── Spawn-island rescue thresholds ──
    private const float SpawnIslandGraceSeconds = 30f;             // parked near spawn this long before probing
    private const float SpawnIslandMoveRadiusSqr = 20f * 20f;      // got >this from spawn => not islanded, stop
    private const float SpawnIslandMinReferenceDistSqr = 15f * 15f; // ignore reference agents basically on top of us
    private const float SpawnIslandBotSafetyRadiusSqr = 5f * 5f;   // keep the TP destination clear of players/bots
    private const float SpawnIslandWaypointSearchRadius = 80f;     // look this far from the bot for an externally connected waypoint

    private void TryIdleIslandRescue(Agent agent)
    {
        var stuck = agent.Stuck;
        if (!stuck.Recovery.Progress.CanAttempt(Time.time)) return;
        // Observe the body every active tick, independently of which failing objective is selected.
        // A gap in these observations means combat, a Ghost fight or inactive control, not travel time.
        if (stuck.IdleRescueLastObservedAt < 0f || Time.time - stuck.IdleRescueLastObservedAt > 2f)
        {
            stuck.IdleRescueSince = -1f;
            stuck.IdleRescueIntent = false;
            stuck.LocalEscape.Reset();
        }
        stuck.IdleRescueLastObservedAt = Time.time;
        var objective = agent.Objective;
        // A rejected approach can already have released its waypoint. Use the last
        // blocked destination as a connectivity reference only, never reassign it.
        if (stuck.Recovery.TryBlockedStart(agent.Position, out var blockedTarget)
            && agent.IsActive && !agent.IsDormant && !agent.Movement.HasPath
            && agent.Movement.Status != MovementStatus.Moving
            && objective?.Status is not (ObjectiveStatus.Finished or ObjectiveStatus.Looting or ObjectiveStatus.Extracting)
            && !agent.Bot.Memory.IsUnderFire && agent.Bot.Memory.GoalEnemy == null
            && agent.GrenadeInterruptions?.Armed(Time.time) != true
            && agent.Player.MovementContext?.IsGrounded == true
            && stuck.Recovery.ProbeDue(agent.Position))
        {
            if (TryNearbyEscape(agent, blockedTarget, out var step, localEdge: true) == EscapeResult.Found)
                CompleteNearbyEscape(agent, step);
            return;
        }
        // A failed dispatch only warrants a connectivity check. A missing objective
        // must never by itself trigger a relocation or reuse a previous escape plan.
        bool missing = objective?.Location == null;
#if SPT5
        // SPT 5.0 [2026-12-17, Sandbox overnight raid]: a bot boxed in at its own avoided place (AVOID PINNED) has every
        // new objective refused and cleared at once, so it mostly shows no objective while its squad's dispatches still
        // succeed. The gates below then wiped the armed intent every cycle and the rescue never ran (a PMC stood 4+ min
        // at a Ground Zero stair top). A recent pin at this same spot keeps the intent alive.
        bool pinned = stuck.AvoidPinnedAt >= 0f && Time.time - stuck.AvoidPinnedAt < 20f
            && stuck.IdleRescueSince >= 0f && (agent.Position - stuck.IdleRescueAnchor).sqrMagnitude <= IdleRescueNoMoveRadiusSqr;
#endif
        if (objective?.Status is ObjectiveStatus.Finished or ObjectiveStatus.Looting or ObjectiveStatus.Extracting
#if SPT5
            || missing && !pinned && !(agent.Squad?.ConsecutiveDispatchFailures >= 3))
#else
            || missing && !(agent.Squad?.ConsecutiveDispatchFailures >= 3))
#endif
        {
            stuck.IdleRescueSince = -1f;
            stuck.IdleRescueIntent = false;
            stuck.LocalEscape.Reset();
            return;
        }
#if SPT5
        if (missing && !pinned && stuck.IdleRescueIntent)
#else
        if (missing && stuck.IdleRescueIntent)
#endif
        {
            stuck.IdleRescueIntent = false;
            stuck.IdleRescueSince = -1f;
            stuck.LocalEscape.Reset();
        }
        // The spawn watchdog has already exhausted the same targetless local search.
        if (missing && Time.time < stuck.SpawnIslandNextProbeAt) return;
        if (!missing && objective.Status == ObjectiveStatus.Moving) stuck.IdleRescueIntent = true;
#if SPT5
        if (!missing && !stuck.IdleRescueIntent && !pinned) return;
#else
        if (!missing && !stuck.IdleRescueIntent) return;
#endif
        var pos = agent.Position;
        if (stuck.IdleRescueSince < 0f || (pos - stuck.IdleRescueAnchor).sqrMagnitude > IdleRescueNoMoveRadiusSqr)
        {
            stuck.IdleRescueAnchor = pos;
            stuck.IdleRescueSince = Time.time;
            stuck.LocalEscape.Reset();
            return;
        }
        var threshold = agent.Movement.Failures.RepeatedFailures(pos) ? 8f : IdleRescueThresholdSeconds;
        if (Time.time - stuck.IdleRescueSince < threshold || !stuck.Recovery.ProbeDue(pos)) return;

        Vector3? target = missing ? null : KeyedExfilAccess.Destination(objective.Location);
#if SPT5
        // SPT 5.0 [2026-12-09, Interchange raid 36]: a squad that has simply run out of objectives also sets the intent
        // (dispatch failures), and was hopped 2 m five times for nothing. A body whose spot already reaches a waypoint
        // 40-150 m away is not stranded: a hop cannot help it. Wait for the next probe instead.
        if (OriginReachesFarWaypoint(agent))
        {
            stuck.IdleRescueSince = Time.time;
            stuck.IdleRescueAnchor = pos;
            stuck.LocalEscape.Reset();
            return;
        }
#endif
        var nearby = TryNearbyEscape(agent, target, out var landing);
        if (nearby == EscapeResult.Pending) return;
        if (nearby == EscapeResult.Found)
        {
#if SPT5
            LogStuckProbe(agent, "idle-island");
#endif
            CompleteNearbyEscape(agent, landing);
            return;
        }
        // All nearby same-floor and supported adjacent-floor candidates were checked before the
        // older, wider same-floor search is allowed to run. No target is abandoned by either path.
        if (target.HasValue && !RescueTeleportToConnectedPoint(agent, target.Value)) RescueTeleportNearSquadmate(agent);
        stuck.IdleRescueSince = Time.time;
        stuck.IdleRescueAnchor = agent.Position;
    }

    private bool TryLocalRescuePoint(Agent agent, Vector3 candidate, out Vector3 point)
    {
        point = default;
        if (!OrbitMovementRecovery.TrySample(candidate, out point)
            || (point - agent.Position).sqrMagnitude > 45f * 45f
            || Mathf.Abs(point.y - agent.Position.y) > 2f
            || agent.Stuck.Recovery.RecentlyRescuedAt(point)
#if SPT5
            || HopCrossesWall(agent.Position, point)
#endif
            || !BotLandingGuard.Accepts(agent.Bot, point)) return false;
        // A hidden source does not guarantee a hidden destination, especially across a wall.
        return IsRescueDestinationHidden(point);
    }

    private bool IsRescueDestinationHidden(Vector3 point)
    {
        foreach (var human in _humanPlayers)
        {
            if (human?.HealthController is not { IsAlive: true }) continue;
            if ((human.Position - point).sqrMagnitude <= 100f) return false;
            var head = human.PlayerBones.Head.Original.position;
            for (var height = 0.3f; height <= 1.8f; height += 0.6f)
                if (!Physics.Linecast(head, point + Vector3.up * height, out _, TeleportVisLayerMask.value)) return false;
        }
        return true;
    }

    private bool CompleteLocalRescue(Agent agent, Vector3 point)
    {
        if (!agent.Stuck.Recovery.Progress.CanAttempt(Time.time)) return false;
        var from = agent.Position;
        if (!BotLandingGuard.TryPlace(agent.Bot, point, "local-rescue", () => ResumeGroundPlacement(agent))) return false;
        agent.Stuck.Recovery.RecordLocalRescue(from, agent.Position);
        BeginRescueVerification(agent, "local-rescue");
        ResetAfterRescue(agent);
        return true;
    }

    internal void ResumeGroundPlacement(Agent agent)
    {
        if (agent.Bot == null || agent.Bot.IsDead) return;
        agent.Stuck.Recovery.Recovered(agent.Position);
        ResetAfterRescue(agent);
    }

    private void ResetAfterRescue(Agent agent, bool resume = true)
    {
        // A relocation lifts the dispatch backoff so the squad re-plans at once. The islanded pin itself is
        // released by AssignNewObjective once the leader is 3 m from the failure place (raid 117, nine idle
        // scavs); keeping the failure count lets still-stranded squadmates run their own idle rescue.
        if (agent.Squad != null) agent.Squad.NextDispatchAttemptAt = 0f;
        CancelSpawnWaypointSearch(agent);
        agent.Movement.Failures.Reset();
        ResetPath(agent);
        agent.Movement.Retry = 0;
        agent.Movement.DoorInteractHoldUntil = -1f;
        agent.Movement.NextGhostDoorCheck = 0f;
        agent.Stuck.Soft.Reset();
        agent.Stuck.Hard.Status = HardStuckStatus.None;
        agent.Stuck.Hard.Timer = 0f;
        agent.Stuck.Hard.AverageSpeed.Reset();
        agent.Stuck.Hard.PositionHistory.Reset();
        agent.Stuck.GhostInvalidPathStreak = 0;
        agent.Stuck.IdleRescueAnchor = agent.Position;
        agent.Stuck.IdleRescueSince = -1f;
        agent.Stuck.IdleRescueLastObservedAt = -1f;
        agent.Stuck.IdleRescueIntent = false;
        agent.Stuck.LocalEscape.Reset();
#if SPT5
        // SPT 5.0 [2026-12-09]: route verdicts taken from the old spot must not outlive the hop (see
        // MemberWaypointRejections.ClearAfterRescue). A leader's spot also decides the squad's reachability verdicts.
        var cleared = agent.AccessRejectedPoiIds.ClearAfterRescue();
        if (cleared > 0) Log.Info($"{agent} RESCUE ROUTES: cleared {cleared} route block(s) taken from the old spot");
        if (resume && agent.Squad?.Leader == agent) _waypointSystem?.ClearSquadUnreachability(agent.Squad);
#endif
        if (resume) ResumeAfterRescue(agent);
    }

    private void ResumeAfterRescue(Agent agent)
    {
        var objective = agent.Objective;
        if (!agent.IsActive || objective?.Location == null
            || objective.Status is not (ObjectiveStatus.Moving or ObjectiveStatus.Failed or ObjectiveStatus.None)) return;
        agent.ArrivalFailures.Forget(objective.Location.Id);
        objective.Status = ObjectiveStatus.Moving;
        objective.ArrivalPath = null;
        var movement = agent.Movement;
        var destination = objective.Location.Category == WaypointCategory.Exfil
            ? KeyedExfilAccess.Destination(objective.Location)
            : objective.Location.Position;
        MoveToByPath(agent, destination, movement.Pose, movement.Speed,
            movement.Prone, movement.Sprint, movement.Urgency);
        Log.Debug($"{agent} movement recovery: new route from landing={agent.Position} target={destination} revision={movement.PathRevision}");
    }

    /// <summary>
    /// Teleports the body back to its last supported NavMesh anchor. <paramref name="trigger"/> is what
    /// <see cref="OrbitMovementRecovery.ObserveSupport"/>, the below-anchor check or the 2 s rule for a body
    /// that stands off the NavMesh without physical support reported. An airborne trigger skips the combat,
    /// hands, probe-budget and human-visibility gates, but only while the anchor is the place the body walked
    /// from a moment ago (within <see cref="FastReturnMetres"/> of where it left the ground and at most
    /// <see cref="FastReturnSeconds"/> old); a farther or older anchor goes through the gated path like any
    /// other return. A return is bounded: at most three per 30 s, then the bot rests for 60 s and the
    /// abandoned place is avoided. A body that is not where it was put (the landing certified but the teleport
    /// undone) fails the return: the probe backs off and the landing is rejected.
    /// </summary>
    private void TryReturnToValidatedAnchor(Agent agent, string trigger)
    {
        var recovery = agent.Stuck.Recovery;
        var context = agent.Player.MovementContext;
        if (context == null) return;
        var airborne = trigger == OrbitMovementRecovery.TriggerUnsupportedFall
            || trigger == OrbitMovementRecovery.TriggerFreefall;
        // A fall ignores the 60 s return rest (it begins 1-10 s before a body that keeps walking off an edge
        // falls, and a fall with no return never ends) but has its own cap: three fall returns per rest window,
        // then the body is left to BotLandingGuard's local recovery until the window ends.
        if (airborne)
        {
            if (!recovery.FallReturnsAllowed)
            {
                if (recovery.ShouldReportFallSuspended())
                    Log.Warning($"{agent} movement recovery: fall returns suspended after {OrbitMovementRecovery.FallWindowMax} returns within {OrbitMovementRecovery.FallWindowSeconds:F0} s trigger={trigger} position={agent.Position} edge={recovery.AbandonedPoint(trigger)}");
                return;
            }
            if (!recovery.FallAttemptDue()) return;
        }
        else if (!recovery.ReturnsAllowed) return;
        var reason = recovery.TryReturnPoint(out var point);
        // No usable anchor (a successful return and every hand-off wipe it): fall back to where the body last
        // stood grounded, else to its last physically supported NavMesh point, before giving up.
        var viaFallback = reason != null;
        var fallbackAt = 0f;
        if (viaFallback)
        {
            var fallback = recovery.TryFallbackPoint(agent.Bot, trigger, agent.Position, out point, out fallbackAt);
            if (fallback != null)
            {
                ReportAnchorReturnBlocked(agent, trigger, reason, fallback);
                return;
            }
        }
        var edge = recovery.AbandonedPoint(trigger);
        var fast = airborne && (viaFallback
            ? OrbitMovementRecovery.Within(point, fallbackAt, edge, FastReturnMetres, FastReturnSeconds)
            : recovery.AnchorWithin(edge, FastReturnMetres, FastReturnSeconds));
        if (!fast)
        {
            if (agent.Bot.Memory.IsUnderFire || agent.Bot.Memory.GoalEnemy != null)
            {
                ReportAnchorReturnBlocked(agent, trigger, "combat");
                return;
            }
            if (GhostBodyTransition.Busy(agent.Player))
            {
                ReportAnchorReturnBlocked(agent, trigger, "hands-busy");
                return;
            }
            if (!recovery.ProbeDue(agent.Position)) return;
            if (!TeleportSafe(agent, _humanPlayers))
            {
                ReportAnchorReturnBlocked(agent, trigger, "human-near-or-watching");
                return;
            }
            if (!IsRescueDestinationHidden(point))
            {
                ReportAnchorReturnBlocked(agent, trigger, "destination-visible");
                return;
            }
            recovery.BeginProbe(agent.Position);
        }
        var from = agent.Position;
        var grounded = context.IsGrounded;
        var freefall = context.FreefallTime;
        if (!BotLandingGuard.TryRecover(agent.Bot, point, viaFallback ? "fallback-return" : "anchor-return", () => ResumeGroundPlacement(agent), out var landing))
        {
            if (!fast) recovery.ProbeFailed();
            ReportAnchorReturnBlocked(agent, trigger, "placement-rejected");
            return;
        }
        var capped = recovery.CountReturn();
        if (airborne) recovery.CountFallReturn();
        var observed = agent.Position;
        var offX = observed.x - landing.x;
        var offZ = observed.z - landing.z;
        if (offX * offX + offZ * offZ > ReturnTolerance * ReturnTolerance)
        {
            recovery.ReturnFailed(observed, landing);
            BotLandingGuard.Reject(agent.Bot, landing);
            if (capped) recovery.Avoid.Add(edge);
            if (recovery.ShouldReportBail("no-effect"))
                Log.Warning($"{agent} movement recovery: anchor return had no effect trigger={trigger} from={from} intended={landing} now={observed} source={(viaFallback ? "fallback" : "anchor")}");
            if (capped) ReportReturnsSuspended(agent, trigger);
            return;
        }
        recovery.Recovered(observed);
        // Keep where the body actually landed (placement can pick a nearby point instead of the anchor) as
        // the next return point, instead of waiting for a new supported interval.
        if (OrbitMovementRecovery.TrySample(observed, out var landed) && !BotLandingGuard.IsRejected(agent.Bot, landed))
            recovery.SeedAnchor(landed);
        // Only a fall proves the NavMesh over-promises at that edge. A body standing off the mesh may simply
        // have been pushed, so its first off-mesh sample says nothing about the route, until the same episode
        // returns the body again and again.
        if (airborne || capped) recovery.Avoid.Add(edge);
        ResetAfterRescue(agent);
        Log.Warning($"{agent} movement recovery: returned to validated NavMesh anchor trigger={trigger} from={from} to={observed} surface={point} "
            + $"edge={edge} fast={fast} source={(viaFallback ? "fallback" : "anchor")} grounded={grounded} freefall={freefall:F2}s");
        if (capped) ReportReturnsSuspended(agent, trigger);
    }

    private const float ReturnTolerance = 1.5f;

    /// <summary>The episode line: the bot did three anchor returns within 30 s and now rests from them for 60 s.</summary>
    private static void ReportReturnsSuspended(Agent agent, string trigger)
        => Log.Warning($"{agent} movement recovery: anchor returns suspended for 60 s after 3 returns within 30 s trigger={trigger} position={agent.Position} "
            + $"edge={agent.Stuck.Recovery.AbandonedPoint(trigger)}");

    private const float FastReturnMetres = 8f;
    private const float FastReturnSeconds = 5f;

    /// <summary>One line per episode (a few distinct reasons at most): why a wanted anchor return did not happen.</summary>
    private static void ReportAnchorReturnBlocked(Agent agent, string trigger, string reason, string fallback = null)
    {
        var recovery = agent.Stuck.Recovery;
        if (!recovery.ShouldReportBail(fallback ?? reason)) return;
        var context = agent.Player.MovementContext;
        Log.Warning($"{agent} movement recovery: anchor return blocked trigger={trigger} reason={reason}{(fallback != null ? " fallback=" + fallback : "")} position={agent.Position} "
            + $"anchor={(recovery.HasAnchor ? recovery.Anchor.ToString("F2") : "none")} grounded={context?.IsGrounded} freefall={context?.FreefallTime:F2}s");
    }

    private bool RescueTeleportToConnectedPoint(Agent agent, Vector3 objectivePos, int startRing = 0)
    {
        if (!agent.Stuck.Recovery.Progress.CanAttempt(Time.time)) return false;
        if (!TeleportSafe(agent, _humanPlayers)) return false;

        var pos = agent.Position;
        if (!agent.Stuck.Recovery.BeginProbe(pos)) return false;
        for (var ri = startRing; ri < IdleRescueRingRadii.Length; ri++)
        {
            var r = IdleRescueRingRadii[ri];
            for (var a = 0; a < 8; a++)
            {
                var ang = a * (Mathf.PI * 2f / 8f);
                var candidate = pos + new Vector3(Mathf.Cos(ang) * r, 0f, Mathf.Sin(ang) * r);
                if (!NavMesh.SamplePosition(candidate, out var hit, 2f, NavMesh.AllAreas)) continue;
                if (!TryLocalRescuePoint(agent, hit.position, out var point)) continue;
                // Require a point CONNECTED to the objective; SamplePosition alone could snap back onto the island.
#if SPT5
                // Connected means by a route the body can walk: not through a place this bot already failed at.
                if (!IsPathCompleteForAgent(agent, point, objectivePos)) continue;
#else
                if (!IsPathComplete(point, objectivePos)) continue;
#endif

                if (!CompleteLocalRescue(agent, point)) continue;
                var dest = agent.Position;
                Log.Info($"{agent} idle-island rescue: teleported {Vector3.Distance(pos, dest):F0}m to a navmesh point connected to its objective, bounded local rescue from={pos} to={dest}");
                return true;
            }
        }
        agent.Stuck.Recovery.ProbeFailed();
        Log.Debug($"{agent} idle-island rescue: no connected navmesh point within {IdleRescueRingRadii[^1]:F0}m; backing off before another local search");
        return false;
    }

    // Fallback when no objective-connected point exists: a live squadmate reached its own objective, so its
    // position is usable navmesh — enough to get the bot off a dead chunk.
    private bool RescueTeleportNearSquadmate(Agent agent)
    {
        if (!agent.Stuck.Recovery.Progress.CanAttempt(Time.time)) return false;
        var squad = agent.Squad;
        if (squad?.Members == null) return false;
        if (!TeleportSafe(agent, _humanPlayers)) return false;

        var pos = agent.Position;
        const float minDistSqr = 3f * 3f; // skip a mate on top of us
        Agent best = null;
        var bestDistSqr = float.MaxValue;
        var bestDest = Vector3.zero;
        for (var i = 0; i < squad.Members.Count; i++)
        {
            var m = squad.Members[i];
            if (m == null || m == agent) continue;
            if (m.Player?.HealthController is not { IsAlive: true }) continue;
            var d = (m.Position - pos).sqrMagnitude;
            if (d < minDistSqr || d >= bestDistSqr) continue;
            if (!NavMesh.SamplePosition(m.Position, out var hit, 3f, NavMesh.AllAreas)) continue;
            if (!TryLocalRescuePoint(agent, hit.position, out var point)) continue;
            best = m;
            bestDistSqr = d;
            bestDest = point;
        }
        if (best == null) return false;

        if (!CompleteLocalRescue(agent, bestDest)) return false;
        Log.Info($"{agent} idle-island rescue: no objective-connected point, teleported {Vector3.Distance(pos, bestDest):F0}m next to squadmate {best} instead (off the stuck chunk), bounded local rescue from={pos} to={agent.Position}");
        return true;
    }

    // ── Spawn-island rescue ────────────────────────────────────────────────────────────────────────────
    // One-shot teleport for a bot that SPAWNED on a disconnected navmesh chunk. The idle-island rescue can't
    // catch this: the bot still "arrives" at its few on-island waypoints, so it never reads as stranded-far.
    // Detect directly (parked near spawn past a grace window AND can't path to any other live agent, since the
    // rest sit on the main mesh), then teleport once onto the main mesh, clear of humans and bots.
    // Disconnection probes back off between attempts. The distant candidate search runs in
    // the shared frame queue, without repeating the disconnection probe while it is pending.
    // Retries continue throughout the raid as doors, players and reference bots can change.
    private static float SpawnIslandRetryDelay(int attempts)
        => attempts < 10 ? 3f : attempts < 20 ? 5f : 10f;

    private void TrySpawnIslandRescue(Agent agent, List<Agent> liveAgents)
    {
        var stuck = agent.Stuck;
        if (!stuck.Recovery.Progress.CanAttempt(Time.time)) { CancelSpawnWaypointSearch(agent); return; }
        if (stuck.SpawnIslandRescued) { CancelSpawnWaypointSearch(agent); return; } // one-shot; also set once the bot proves it can reach the map

        var pos = agent.Position;
        if (stuck.SpawnProgress.Observe(pos, Time.time))
        {
            // Stairs can make nearby candidates valid again without ever leaving the spawn radius.
            CancelSpawnWaypointSearch(agent);
            stuck.SpawnIslandWaypointCursor = 0;
            stuck.SpawnIslandAttempts = 0;
            stuck.SpawnIslandNextProbeAt = 0f;
            stuck.SpawnIslandDisconnectedSince = -1f;
        }
        if (stuck.SpawnIslandSeenAt <= 0f)
        {
            stuck.SpawnIslandPos = pos;
            stuck.SpawnIslandSeenAt = Time.time;
            return;
        }

        // Moved away from spawn => not islanded.
        if ((pos - stuck.SpawnIslandPos).sqrMagnitude > SpawnIslandMoveRadiusSqr)
        {
            stuck.SpawnIslandRescued = true;
            CancelSpawnWaypointSearch(agent);
            return;
        }

        if (Time.time - stuck.SpawnIslandSeenAt < SpawnIslandGraceSeconds) return;
        // A short patrol can end inside the spawn radius. Let the Scav finish
        // guarding the point without treating that deliberate pause as a stall.
        if (agent.Objective.Status is ObjectiveStatus.Looting or ObjectiveStatus.Extracting
            || agent.Objective is { Status: ObjectiveStatus.Finished, Location: { Category: WaypointCategory.Synthetic, Name: ScavPatrol.Tag } patrol }
                && (patrol.Position - pos).sqrMagnitude <= patrol.RadiusSqr)
        {
            stuck.SpawnIslandDisconnectedSince = -1f;
            CancelSpawnWaypointSearch(agent);
            return;
        }
        if (!stuck.SpawnProgress.Stalled(Time.time)) { CancelSpawnWaypointSearch(agent); return; }
        if (Time.time < stuck.SpawnIslandNextProbeAt) return; // scheduled backoff after a failed attempt

        if (_spawnWaypointSearches.ContainsKey(agent))
        {
            ContinueSpawnWaypointRescue(agent, liveAgents);
            return;
        }

        // Continue a budgeted nearby search without repeating every cross-map disconnection probe.
        // Once it exhausts, refresh those references before permitting the distant fallback.
        if (stuck.LocalEscape.Active && !stuck.LocalEscape.Complete
            && (pos - stuck.LocalEscape.Origin).sqrMagnitude <= 9f
            && Time.time - stuck.LocalEscape.LastUsed <= 10f && ContinueSpawnEscape(agent)) return;
        // Never relocate before the entire snapshot has failed, even if the
        // only reachable bot is checked last. Spend at most one path per frame.
        if (!stuck.SpawnProgress.ProbeComplete(agent, liveAgents, SpawnIslandMinReferenceDistSqr,
            _rescuePath, out var connected)) return;
        PerfMonitor.SpawnIslandProbes++;
        if (connected)
        {
            stuck.SpawnIslandRescued = true;
            return;
        }

        if (!stuck.SpawnProgress.HadReference)
        {
            stuck.SpawnIslandDisconnectedSince = -1f;
            // No usable far reference right now (transient — bots die/spawn): retry at the current cadence
            // without consuming an attempt.
            stuck.SpawnIslandNextProbeAt = Time.time + SpawnIslandRetryDelay(stuck.SpawnIslandAttempts);
            return;
        }

        if (stuck.SpawnIslandDisconnectedSince < 0f) stuck.SpawnIslandDisconnectedSince = Time.time;
        if (Time.time - stuck.SpawnIslandDisconnectedSince < 6f)
        {
            stuck.SpawnIslandNextProbeAt = Time.time + 3f;
            return;
        }
#if SPT5
        // SPT 5.0 [2026-12-09, Interchange raid 37]: the far reference is another bot, which can itself stand on a cut-off
        // patch (or past a door that just shut): a leader whose own spot reached a waypoint 41 m away was hopped and then
        // failed its rescue check. A spot that reaches a waypoint 40-150 m away is not an island.
        if (OriginReachesFarWaypoint(agent))
        {
            stuck.SpawnIslandRescued = true;
            stuck.SpawnIslandDisconnectedSince = -1f;
            return;
        }
#endif

        if (!TeleportSafe(agent, _humanPlayers))
        {
            // A human currently sees the bot (or stands too close) — transient too: retry at cadence instead
            // of re-running the whole probe every frame until the player looks away.
            stuck.SpawnIslandNextProbeAt = Time.time + SpawnIslandRetryDelay(stuck.SpawnIslandAttempts);
            return;
        }
        if (ContinueSpawnEscape(agent)) return;
        ContinueSpawnWaypointRescue(agent, liveAgents);
    }

    // How long the squad idles before its first post-relocation dispatch, giving BSG time to re-anchor the
    // teleported bots on the navmesh.
    private const float PostIslandRescueCooldownSeconds = 5f;

    private bool ContinueSpawnEscape(Agent agent)
    {
        var goal = agent.Objective?.Location;
        Vector3? target = goal == null ? null : KeyedExfilAccess.Destination(goal);
        var nearby = TryNearbyEscape(agent, target, out var localDest);
        if (nearby == EscapeResult.Exhausted) return false;
        var stuck = agent.Stuck;
        if (nearby == EscapeResult.Pending) stuck.SpawnIslandNextProbeAt = Time.time + .25f;
#if SPT5
        else if (LogStuckProbe(agent, "spawn-island") && CompleteNearbyEscape(agent, localDest, resume: false))
#else
        else if (CompleteNearbyEscape(agent, localDest, resume: false))
#endif
        {
            stuck.SpawnIslandRescued = true;
            RefreshSquadAfterIslandRescue(agent, localDest);
        }
        else stuck.SpawnIslandNextProbeAt = Time.time + 3f;
        return true;
    }

    // An islanded squad "maps" the raid from its disconnected chunk before the rescue fires: every
    // reachability verdict lands in the per-squad unreachable cache as PathPartial, quest mains are all
    // rejected from the island spawn position, and the current objective points at an island POI. Without
    // this refresh the squad deadlocks after the teleport — PickFromCell keeps serving the poisoned cache
    // and re-picks the island's own looted POI forever while every member idles in Guard.
    private void RefreshSquadAfterIslandRescue(Agent agent, Vector3 dest)
    {
        var squad = agent.Squad;
        if (squad == null) { ResumeAfterRescue(agent); return; }

        // A relocation repairs the approach to an already selected exit, it does not replace that exit.
        if (squad.ExtractRequested || agent.SoloExtractRequested)
        {
            _waypointSystem.ClearSquadUnreachability(squad);
            ResumeAfterRescue(agent);
            return;
        }

        // Drop the agent's own (island) objective, same as RescueInterceptPatch after a BSG rescue.
        agent.Objective.Status = ObjectiveStatus.Failed;

        if (squad.SpawnIslandRelocated) return; // whole squads teleport within the same frame — refresh once
        squad.SpawnIslandRelocated = true;

        squad.SpawnPosition = dest;
        _waypointSystem.ClearSquadUnreachability(squad);
        _waypointSystem.QueueMainObjectives(squad);

        var squadObj = squad.Objective;
        squadObj.LocationPrevious = null;
        squadObj.Location = null;
        squadObj.Status = SquadObjectiveState.Wait;
        squadObj.StartTime = Time.time;
        squadObj.Duration = PostIslandRescueCooldownSeconds;
        squadObj.DurationAdjusted = false;
        Log.Info($"{squad} spawn-island relocation: spawn pos re-anchored, mains re-rolled, objective reset (re-dispatch in {PostIslandRescueCooldownSeconds:F0}s)");
    }

    // Search a stable batch of nearby POIs against multiple sampled external references.
    private bool TryFindReachableWaypoint(Agent agent, List<Agent> liveAgents, Vector3 fromPos,
        float maxRadius, out Vector3 dest, out bool pending)
    {
        dest = default;
        pending = false;
        if (!_spawnWaypointSearches.TryGetValue(agent, out var search))
        {
            var cells = _waypointSystem.Cells;
            var w = cells.GetLength(0);
            var h = cells.GetLength(1);
            var center = _waypointSystem.WorldToCell(fromPos);
            var range = Mathf.CeilToInt(maxRadius / _waypointSystem.CellSize);
            var maxRadSqr = maxRadius * maxRadius;
            _wpScratch.Clear();
            for (var dx = -range; dx <= range; dx++)
            for (var dy = -range; dy <= range; dy++)
            {
                var cx = center.x + dx;
                var cy = center.y + dy;
                if (cx < 0 || cy < 0 || cx >= w || cy >= h) continue;
                var wps = cells[cx, cy].Waypoints;
                for (var k = 0; k < wps.Count; k++)
                {
                    var wp = wps[k];
                    if ((wp.Position - fromPos).sqrMagnitude <= maxRadSqr) _wpScratch.Add(wp);
                }
            }
            // Keep ordering stable while the bot shuffles on its island. Each retry advances past the
            // previous batch, so farther usable POIs are not starved by the same 40 nearest failures.
            var spawn = agent.Stuck.SpawnIslandPos;
            _wpScratch.Sort((x, y) =>
            {
                var distanceOrder = (x.Position - spawn).sqrMagnitude.CompareTo((y.Position - spawn).sqrMagnitude);
                return distanceOrder != 0 ? distanceOrder : x.Id.CompareTo(y.Id);
            });
            search = new SpawnWaypointSearch(this, agent, liveAgents, _wpScratch, maxRadius);
            _spawnWaypointSearches.Add(agent, search);
            _waypointSystem.ScheduleFrameSearch(search);
        }
        if (!search.Valid) { CancelSpawnWaypointSearch(agent); return false; }
        _waypointSystem.PumpFrameSearches();
        if (!search.Done) { pending = true; return false; }
        CancelSpawnWaypointSearch(agent);
        if (!search.Found || !search.Valid || !search.ReferenceStillValid) return false;
        dest = search.Destination;
        return true;
    }

    // A connection test follows a long route past Unity's search limit (PartialPathChain).
    private bool IsPathComplete(Vector3 from, Vector3 to)
    {
        if (!PartialPathChain.Calculate(from, to, _rescuePath, _rescueLegPath, out _rescueStatus, out _rescueCorners, out _rescueQueries)) return false;
        return _rescueStatus == NavMeshPathStatus.PathComplete;
    }
#if SPT5

    // SPT 5.0 [2026-12-06, Customs raid]: a bot went through swamp into a ditch pocket on the patched navmesh at
    // (-50, -16, 84). The only NavMesh way out crossed an edge it could not walk through. Every rescue landing
    // inside the pocket still read as connected to its exfil through that edge, so the rescue kept placing it
    // there (stuck about 85 s until the raid ended). A landing whose route crosses one of the bot's own avoided
    // places (an abandoned edge, a refused ledge) is not a way out.
    private bool IsPathCompleteForAgent(Agent agent, Vector3 from, Vector3 to)
        => IsPathComplete(from, to) && !agent.Stuck.Recovery.Avoid.Touches(_rescueCorners, out _);
#endif

    private bool IsClearOfPlayersAndBots(Vector3 dest, Agent self, List<Agent> liveAgents)
    {
        for (var i = 0; i < _humanPlayers.Count; i++)
        {
            var p = _humanPlayers[i];
            if (p?.HealthController is { IsAlive: true } && (p.Position - dest).sqrMagnitude < SpawnIslandBotSafetyRadiusSqr)
                return false;
        }
        for (var i = 0; i < liveAgents.Count; i++)
        {
            var other = liveAgents[i];
            if (other == null || other == self) continue;
            if (other.Player?.HealthController is { IsAlive: true } && (other.Position - dest).sqrMagnitude < SpawnIslandBotSafetyRadiusSqr)
                return false;
        }
        return true;
    }

    private class StuckRemediation(MovementSystem movementSystem, List<Player> humanPlayers)
    {
        private readonly SoftStuckRemediation _softRemediation = new(movementSystem, StuckTimerStaleSeconds);
        private readonly HardStuckRemediation _hardRemediation = new(movementSystem, humanPlayers, 0.2f);

        public bool Update(Agent agent)
        {
            if (agent.Stuck.Pacing.Blocked()) return false;
            if (movementSystem.CheckTravelProgress(agent)) return true;
            _softRemediation.Update(agent);
            _hardRemediation.Update(agent);
            return true;
        }
    }

    private class SoftStuckRemediation(MovementSystem movementSystem, float staleThreshold)
    {
        private const float SpeedThreshold = 3.5f / 2f; // half the moveSpeed-adjusted expected distance
        private const float VaultAttemptDelay = 1.5f;
        private const float JumpAttemptDelay = 1.5f + VaultAttemptDelay;
        private const float FailedDelay = 3f + JumpAttemptDelay;

        public void Update(Agent agent)
        {
            var stuck = agent.Stuck.Soft;
            if (stuck.EscapeCheckAt >= 0f && Time.time >= stuck.EscapeCheckAt) movementSystem.VerifyStuckEscape(agent);

            var deltaTime = Time.time - stuck.LastUpdate;
            stuck.LastUpdate = Time.time;

            var currentPos = agent.Position;
            var lastPos = stuck.LastPosition;
            stuck.LastPosition = currentPos;

            // Asymmetric speed buffering:
            //   - currentSpeed ≤ lastSpeed: use currentSpeed (don't
            // over-estimate expected distance during a slowdown).
            //   - currentSpeed > lastSpeed: EWMA with alpha=0.9 (gives
            // the agent a frame or two to actually build distance).
            var currentSpeed = agent.Player.MovementContext.CharacterMovementSpeed;
            var moveSpeed = currentSpeed <= stuck.LastSpeed ? currentSpeed : 0.9f * stuck.LastSpeed + 0.1f * currentSpeed;
            stuck.LastSpeed = moveSpeed;

            if (moveSpeed <= 0.01)
            {
                stuck.DoorWindow = 0f;
                stuck.Reset();
                return;
            }

            if (deltaTime > staleThreshold)
            {
                stuck.DoorWindow = 0f;
                stuck.Reset();
                return;
            }

            var expectedSpeed = SpeedThreshold * moveSpeed;
            var stuckThreshold = expectedSpeed * deltaTime;

            var moveVector = currentPos - lastPos;
            // Ignore vertical axis (filter out jumps).
            moveVector.y = 0f;

            var distanceMoved = moveVector.magnitude;
            if (distanceMoved > stuckThreshold)
            {
                stuck.DoorWindow = Mathf.Max(0f, stuck.DoorWindow - StuckDoorWindowDecay * deltaTime);
                stuck.Reset();
                return;
            }

            stuck.DoorWindow = Mathf.Min(StuckDoorWindowCap, stuck.DoorWindow + deltaTime);
            stuck.Timer += deltaTime;
            var flat = currentPos - stuck.StillOrigin;
            flat.y = 0f;
            if (stuck.StillSince < 0f || flat.sqrMagnitude > StuckEscape.StillMetres * StuckEscape.StillMetres)
            {
                stuck.StillSince = Time.time;
                stuck.StillOrigin = currentPos;
            }

            switch (stuck.Status)
            {
                // Vault and jump only from a grounded body: from one in the air they start a second,
                // uncontrolled fall (Customs, jumps at the pit floor). IsGrounded rather than the strict
                // HasSupport gap, which stairs and rubble can miss.
                case SoftStuckStatus.None when stuck.Timer >= VaultAttemptDelay && agent.Player.MovementContext?.IsGrounded == true:
                    stuck.Status = SoftStuckStatus.Vaulting;
                    if (agent.Stuck.TravelProgress.TryAssist())
                    {
                        agent.Movement.AwakeMotion.TraceRecovery(agent, "vault-request", stuck.Timer, distanceMoved, stuckThreshold);
                        Log.Debug($"{agent} is stuck, attempting to vault.");
                        agent.Player.MovementContext?.TryVaulting();
                    }
                    break;
                case SoftStuckStatus.Vaulting when stuck.Timer >= JumpAttemptDelay && agent.Player.MovementContext?.IsGrounded == true:
                    stuck.Status = SoftStuckStatus.Jumping;
                    if (agent.Stuck.TravelProgress.TryAssist())
                    {
                        agent.Movement.AwakeMotion.TraceRecovery(agent, "jump-request", stuck.Timer, distanceMoved, stuckThreshold);
                        stuck.StillSince = Time.time;
                        stuck.StillOrigin = currentPos;
                        Log.Debug($"{agent} is stuck, attempting to jump.");
                        agent.Movement.AwakeMotion.Jump.Request(agent);
                        agent.Player.MovementContext?.TryJump();
                    }
                    break;
                case SoftStuckStatus.Jumping when stuck.Timer >= FailedDelay:
                    agent.Movement.AwakeMotion.TraceRecovery(agent, "failed", stuck.Timer, distanceMoved, stuckThreshold);
                    stuck.Status = SoftStuckStatus.Failed;
                    break;
                case SoftStuckStatus.Failed:
                default:
                    break;
            }

            // Jump attempts that end with the body exactly where it was: put it on certified ground a step away.
            if (stuck.Status is SoftStuckStatus.Jumping or SoftStuckStatus.Failed
                && Time.time - stuck.StillSince >= StuckEscape.StillSeconds)
                movementSystem.TryStuckEscape(agent, Time.time - stuck.StillSince);
        }
    }

    private class HardStuckRemediation(MovementSystem movementSystem, List<Player> humanPlayers, float staleThreshold)
    {
        private const float StuckRadiusSqr = 3f * 3f;

        private const float PathRetryDelay = 5f;
        private const float TeleportDelay = 5f + PathRetryDelay;
        private const float FailedDelay = 5f + TeleportDelay;

        public void Update(Agent agent)
        {
            // If the bot stays within a radius of its position 5 s ago for extended periods of time, treat as
            // stuck. Radius is modulated by the bot's target velocity (deliberate slow movement shouldn't
            // false-positive).
            var stuck = agent.Stuck.Hard;

            stuck.PositionHistory.Update(agent.Position);
            stuck.AverageSpeed.Update(agent.Player.MovementContext.CharacterMovementSpeed);

            var deltaTime = Time.time - stuck.LastUpdate;
            stuck.LastUpdate = Time.time;

            if (deltaTime > staleThreshold)
            {
                Reset(stuck);
                return;
            }

            var averageSpeed = stuck.AverageSpeed.Value;
            var currentSpeed = agent.Player.MovementContext.CharacterMovementSpeed;
            // Movespeed is 0-1.
            var moveSpeed = currentSpeed <= averageSpeed ? currentSpeed : averageSpeed;

            if (moveSpeed <= 0.01 && stuck.Status != HardStuckStatus.None)
            {
                Reset(stuck);
                return;
            }

            // If the bot moved more than the radius × moveSpeed from its oldest position, treat as not-stuck
            // and reset.
            var moveDistanceSqr = stuck.PositionHistory.GetDistanceSqr();
            var stuckThresholdSqr = StuckRadiusSqr * moveSpeed;

            if (moveDistanceSqr > stuckThresholdSqr)
            {
                Reset(stuck);
                return;
            }

            stuck.Timer += deltaTime;

            switch (stuck.Status)
            {
                case HardStuckStatus.None when stuck.Timer >= PathRetryDelay:
                    Log.Debug($"{agent} is hard stuck, attempting to recalculate path.");
                    stuck.Status = HardStuckStatus.Retrying;
                    // Swing-arc geometry is a common cause of HardStuck indoors; close any doors this bot opened
                    // before re-pathing. includeNear because a pinned bot is usually wedged on the door next to it.
                    movementSystem.CloseRecentDoorsBehindAgent(agent, includeNear: true);
                    movementSystem.MoveRetry(agent, agent.Movement.Target);
                    break;
                case HardStuckStatus.Retrying when stuck.Timer >= TeleportDelay:
                    Log.Debug($"{agent} is hard stuck, attempting to teleport.");
                    stuck.Status = HardStuckStatus.Teleport;
                    AttemptTeleport(agent);
                    break;
                case HardStuckStatus.Teleport when stuck.Timer >= FailedDelay:
                    Log.Debug($"{agent} is hard stuck, giving up.");
                    stuck.Status = HardStuckStatus.Failed;
                    FailStalledRoute(agent);
                    break;
                case HardStuckStatus.Failed:
                default:
                    break;
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static void Reset(HardStuck stuck)
        {
            if (stuck.Status == HardStuckStatus.None)
            {
                stuck.Timer = 0f;
                return;
            }

            stuck.AverageSpeed.Reset();
            stuck.PositionHistory.Reset();
            stuck.Status = HardStuckStatus.None;
            stuck.Timer = 0f;
        }

        private void AttemptTeleport(Agent agent)
        {
            if (!TeleportSafe(agent, humanPlayers) || !agent.Stuck.Recovery.ProbeDue(agent.Position)) return;

            var objLoc = agent.Objective?.Location;
            Vector3? target = objLoc == null ? null : KeyedExfilAccess.Destination(objLoc);
            var nearby = movementSystem.TryNearbyEscape(agent, target, out var localDest);
            if (nearby == EscapeResult.Pending) return;
#if SPT5
            if (nearby == EscapeResult.Found) { movementSystem.LogStuckProbe(agent, "hard-stuck"); movementSystem.CompleteNearbyEscape(agent, localDest); return; }
#else
            if (nearby == EscapeResult.Found) { movementSystem.CompleteNearbyEscape(agent, localDest); return; }
#endif

            // Escalate on re-stick: teleporting again from ~the same spot means the bot re-wedged, so jump to a
            // farther rescue ring instead of dropping it a few metres away to re-stick.
            var stuck = agent.Stuck.Hard;
            var pos = agent.Position;
            const float reStuckRadiusSqr = 10f * 10f;
            stuck.TeleportCount = stuck.TeleportCount > 0 && (pos - stuck.LastTeleportPos).sqrMagnitude < reStuckRadiusSqr
                ? stuck.TeleportCount + 1
                : 1;
            stuck.LastTeleportPos = pos;
            if (++stuck.RescueStreak % 3 == 0) ReportRescueLoop(agent, stuck.RescueStreak);
            var startRing = stuck.TeleportCount <= 1 ? 0 : stuck.TeleportCount == 2 ? 2 : 3; // rings {4,8,16,28,45}

            // Prefer an unsticking teleport (objective-connected point, else a squadmate); path-corner is last resort.
            if (target.HasValue && movementSystem.RescueTeleportToConnectedPoint(agent, target.Value, startRing)) return;
            if (movementSystem.RescueTeleportNearSquadmate(agent)) return;

            var path = agent.Movement.Path;
            var corner = agent.Movement.CurrentCorner;
            if (path == null || corner < 0 || corner >= path.Length
                || !movementSystem.TryLocalRescuePoint(agent, path[corner], out var teleportPos)
                || !movementSystem.CompleteLocalRescue(agent, teleportPos)) return;
            Log.Debug($"{agent} teleporting to {teleportPos} (validated local path-corner fallback)");
        }

        // Three rescues in a row without the bot reaching anything on its own is not geometry any more,
        // it is the body refusing to move (Customs raid: FantaSipper, 30 teleports in a row after waking
        // with a meds animation frozen in flight). Dump the movement state and undo the known cause.
        private static void ReportRescueLoop(Agent agent, int streak)
        {
            var bot = agent.Bot;
            var player = agent.Player;
            string state = "?", hands = "?", meds = "?", ctx = "?";
            try { state = player.CurrentManagedState?.GetType().Name ?? "null"; } catch { }
            try { hands = player.HandsController?.GetType().Name ?? "null"; } catch { }
            try { meds = bot?.Medecine == null ? "null" : $"using={bot.Medecine.Using} firstAid={bot.Medecine.FirstAid?.Have2Do} surgery={bot.Medecine.SurgicalKit?.HaveWork}"; } catch { }
            try
            {
                var mc = player.MovementContext;
                ctx = $"grounded={mc.IsGrounded} freefall={mc.FreefallTime:F1}s pose={mc.PoseLevel:F2} speed={mc.CharacterMovementSpeed:F2} botState={bot?.BotState}";
            }
            catch { }
            Log.Warning($"{agent} {streak} stuck rescues in a row without walking: state={state} hands={hands} meds=[{meds}] {ctx}");
            if (bot?.Medecine is { Using: true })
            {
                Log.Warning($"{agent} meds state is stuck, taking the main weapon back in hands");
                try { bot.WeaponManager?.Selector?.TakeMainWeapon(); } catch { }
            }
        }
    }
}
