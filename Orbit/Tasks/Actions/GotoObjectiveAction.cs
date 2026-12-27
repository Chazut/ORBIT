using EFT.Interactive;
using Orbit.Entities;
using Orbit.Helpers;
using Orbit.Looting;
using Orbit.Navigation;
using Orbit.Systems;
using UnityEngine;

namespace Orbit.Tasks.Actions;

/// <summary>
/// Drives a bot from wherever they are to their currently-assigned
/// <see cref="Waypoint"/>. Owns the arrival logic: strict-radius gate
/// with line-of-sight check (no looting through walls), nav-snap rescue for the case where BSG's mover
/// stopped 1.5-2.5m off the exact point, status transition to Looting/Extracting/Finished, and per-agent
/// blacklist when the same POI keeps failing.
/// </summary>
public class GotoObjectiveAction(AgentData dataset, MovementSystem movementSystem, WaypointSystem waypointSystem, float hysteresis) : Task<Agent>(hysteresis)
{
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<Agent, ExfilApproach> _exfilApproaches = new();

    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<Agent, VoronLootApproach> _voronLoot = new();

    private void CancelVoronLoot(Agent agent)
    {
        if (!_voronLoot.TryGetValue(agent, out var route)) return;
        route.Cancel();
        _voronLoot.Remove(agent);
    }

    private bool TryStartVoronLoot(Agent agent)
    {
        var point = agent.Objective.Location;
        if (point.VoronLootDoor == null || VoronEntranceRoute.InLootRoom(agent.Position)
            || !VoronLootApproach.Allowed(agent, point.VoronLootDoor)) return false;
        CancelVoronLoot(agent);
        _voronLoot.Add(agent, new VoronLootApproach(agent, movementSystem, waypointSystem));
        _stuckEnRouteTracker.Remove(agent.Id);
        ClearLoSBlockedTracking(agent);
        agent.Objective.WallApproach = null;
        Log.Info($"VORON LOOT: {agent} point={point.Id} direct approach failed; looking for an entrance feet={agent.Position}");
        return true;
    }

    private void PauseExfilApproach(Agent agent)
    { if (_exfilApproaches.TryGetValue(agent, out var approach)) approach.Pause(); }

    private static bool QuestArrivalAllowed(Agent agent, Waypoint point, out string refusal)
    {
        if (!agent.QuestArrival.Check(agent.Position, point.Position, out refusal)) return false;
        if (point.Target is not TriggerWithId trigger) return true;
        var volume = trigger.GetComponent<Collider>();
        if (volume == null || QuestWaypointPlacement.Contains(volume, agent.Position)) return true;
        refusal = "outside quest trigger";
        return false;
    }

    private const float UtilityBase = 0.5f;
    private const float UtilityBoost = 0.15f;
    private const float UtilityBoostMaxDistSqr = 50f * 50f;

    // Sprint only when far enough that running is worth the awareness penalty. Within 50m of the objective we
    // walk: the bot's vision sensor updates more often when not sprinting, letting it spot enemies it would
    // otherwise blast past.
    private const float WalkApproachDistanceSqr = 50f * 50f;

    // BSG nav-snap arrival rescue. The bot's path consumes at the nearest navmesh node, which can sit
    // 1.5-2.5m off the exact Waypoint.Position. With the strict 1m POI arrival radius we'd otherwise time out
    // at
    // 1.0-2.5m without ever flipping to Looting. 4m is the upper bound
    // where the LoS check still makes sense.
    private const float NavSnapArrivalRadius = LootProximity.NavSnapRadius;
    private const float NavSnapArrivalRadiusSqr = NavSnapArrivalRadius * NavSnapArrivalRadius;

    /// <summary>
    /// Grace window after dispatch before any "stopped outside arrival radius" failure can fire. BSG's
    /// BotMover takes a frame or two to begin the new move; if the agent was Stopped (Guard / loot
    /// session / etc.) right before dispatch, our Status==Stopped check would fire immediately and
    /// register a fail count without the bot having moved at all. 2 s is generous enough to give BotMover
    /// time to start moving, conservative enough that a genuinely-failed path still fails quickly.
    /// </summary>
    private const float DispatchGraceSeconds = 2f;

    /// <summary>
    /// Seconds without meaningful movement within the loose exfil radius but outside the trigger
    /// before we force despawn from the current position. Movement renews the timer, allowing
    /// chances to descend a hatch / walk around the entry, but caps the worst case (without it a bot can
    /// sit at the exfil edge for minutes until SAIN combat takes over).
    /// </summary>
    private const float ExfilOutsideTriggerForceExtractSeconds = 15f;

    // Per-agent stuck watchdog on any navigation objective: barely-moving for this long blacklists the POI
    // and re-picks. Long enough that walking from across the map doesn't trip it.
    private const float StuckEnRouteThresholdSeconds = 30f;
    private const float StuckEnRouteMoveDistSqr = 2f * 2f;
    private readonly System.Collections.Generic.Dictionary<int, (Objective objective, int locId, Vector3 lastPos, float lastMoveTime)> _stuckEnRouteTracker = new();

    public override void UpdateScore(int ordinal)
    {
        var agents = dataset.Entities.Values;
        for (var i = 0; i < agents.Count; i++)
        {
            var agent = agents[i];
            var location = agent.Objective.Location;

            // Release control when the objective has terminated OR moved into a phase owned by another action
            // (LootContainerAction handles Looting, ExtractAction handles Extracting). Without these two
            // extra exclusions the nav-snap arrival rescue accepts arrival 1-4m off the POI, flips status to
            // Looting, but our distSqr is still > RadiusSqr — so utilityDecay clamps to 1.0 and our score
            // (0.65) + Hysteresis (0.15) =
            // 0.80 still beats LootContainerAction's 0.75. Bot then sits
            // frozen at Status=Looting until the loot watchdog times out
            // 25s later, producing a "bot stops at a point without an
            // objective" symptom.
            if (location == null || agent.Objective.Status is ObjectiveStatus.Failed
                                                          or ObjectiveStatus.Finished
                                                          or ObjectiveStatus.Looting
                                                          or ObjectiveStatus.Extracting)
            {
                CancelVoronLoot(agent);
                PauseExfilApproach(agent);
                _stuckEnRouteTracker.Remove(agent.Id);
                agent.TaskScores[ordinal] = 0;
                continue;
            }

            // Scoring still runs while SAIN owns the bot. Clear here as well as on deactivation:
            // an internal action may have displaced Goto before the later handover to SAIN.
            if (!agent.IsActive)
            {
                CancelVoronLoot(agent);
                _stuckEnRouteTracker.Remove(agent.Id);
                NoBackpackExfil.PauseRecovery(agent);
                PauseExfilApproach(agent);
            }

            // Keep navigation active until its arrival update validates the objective. A score that
            // decays to zero at the target can prevent that update or let cover steal the arrival.
            var distSqr = (location.Position - agent.Position).sqrMagnitude;

            var utilityBoostFactor = Mathf.InverseLerp(UtilityBoostMaxDistSqr, location.RadiusSqr, distSqr);
            agent.TaskScores[ordinal] = UtilityBase + utilityBoostFactor * UtilityBoost;
        }
    }

    public override void Update()
    {
        for (var i = 0; i < ActiveEntities.Count; i++)
        {
            var agent = ActiveEntities[i];
            var objective = agent.Objective;

            if (objective.Location == null) continue;

            // A simulated fight deliberately pins the body until its sound/combat window ends.
            // A casualty can be registered earlier. Keep its loot order, without charging that
            // imposed pause to the movement watchdog or starting an arrival/interaction.
            if (agent.IsDormant && agent.Squad != null && Time.time < agent.Squad.GhostFightUntil)
            {
                _stuckEnRouteTracker.Remove(agent.Id);
                continue;
            }

            // An escort resume or a pending move may predate another member's
            // loot result. Recheck before dispatch and while walking. Claims for
            // a live loot session and scripted room visits have their own owners.
            var point = objective.Location;
            if (objective.Status is ObjectiveStatus.None or ObjectiveStatus.Moving
                && point.Category is WaypointCategory.ContainerLoot or WaypointCategory.LooseLoot
                && point != objective.RoomLootTarget && agent.Squad is { } squad
                && (agent.ValueSkippedPoiIds.Contains(point.Id) || squad.CompletedPoiIds.Contains(point.Id)))
            {
                CancelVoronLoot(agent);
                waypointSystem.ReleaseClaim(point.Id, agent.Id);
                if (squad.Objective.Location?.Id == point.Id
                    && (squad.CompletedPoiIds.Contains(point.Id) || WaypointSystem.AllAliveMembersValueSkipped(squad, point.Id)))
                    squad.Objective.RepickRequested = true;
                if (objective.Status == ObjectiveStatus.Moving) MovementSystem.StopAtCorpse(agent);
                _stuckEnRouteTracker.Remove(agent.Id);
                ClearLoSBlockedTracking(agent);
                objective.Location = objective.SplinterParent = null;
                objective.ArrivalPath = null;
                objective.WallApproach = null;
                objective.Status = ObjectiveStatus.None;
                agent.Guard.CoverPoint = null;
                Log.Debug($"LOOT RETIRED: {agent} cancelled excluded destination {point}");
                continue;
            }

            if (objective.Location == objective.RoomLootTarget
                && waypointSystem.WaitForUnlockedDoorEntry(agent, movementSystem))
            {
                _stuckEnRouteTracker.Remove(agent.Id);
                continue;
            }

            if (_voronLoot.TryGetValue(agent, out var voron))
            {
                if (!voron.Owns(objective.Location) || objective.Status != ObjectiveStatus.Moving) CancelVoronLoot(agent);
                else
                {
                    var result = voron.Tick();
                    if (result == VoronLootApproach.Result.Working) continue;
                    CancelVoronLoot(agent);
                    if (result is VoronLootApproach.Result.Failed or VoronLootApproach.Result.Unavailable)
                    {
                        objective.Status = ObjectiveStatus.Failed;
                        if (result == VoronLootApproach.Result.Failed) TrackArrivalFailure(agent, objective.Location);
                        continue;
                    }
                    // The original waypoint may have snapped through a wall. Search reachable
                    // stands around its actual item, keeping the ordinary loot interaction.
                    objective.WallApproach = new WallLootApproachState(objective.Location)
                    { AllowedStand = VoronEntranceRoute.InLootRoom };
                    objective.DispatchTime = Time.time;
                }
            }

            if (objective.Location.Target is ExfiltrationPoint backpackExit && NoBackpackExfil.RequiresDrop(backpackExit))
            {
                if (!agent.IsActive || MovementSystem.IsTravelPaused(agent)) NoBackpackExfil.PauseRecovery(agent);
                else
                {
                    var preparation = NoBackpackExfil.Prepare(agent, objective.Location);
                    if (preparation == NoBackpackExfil.Preparation.Rejected)
                    { ExfilArrival.Abandon(agent, objective.Location); continue; }
                    if (ExtractAction.TryRecoverNoBackpack(agent)) continue;
                }
            }

#if SPT5
            // The operation has already walked the squad into 11SR. Do not
            // project the operator back onto a parking waypoint before departure.
            if (objective.Location.Category == WaypointCategory.Exfil
                && objective.Location.Name == InterchangeExitWalk.Room
                && objective.Status is ObjectiveStatus.None or ObjectiveStatus.Moving
                && ExfilArrival.IsInside(agent, objective.Location))
            {
                PauseExfilApproach(agent);
                objective.Status = ObjectiveStatus.Moving;
            }
            else
#endif
            if (objective.Location.Category == WaypointCategory.Exfil
                && objective.Status is ObjectiveStatus.None or ObjectiveStatus.Moving)
            {
                if (!_exfilApproaches.TryGetValue(agent, out var approach))
                {
                    approach = new ExfilApproach(agent, movementSystem, waypointSystem);
                    _exfilApproaches.Add(agent, approach);
                }
                if (approach.Tick(ShouldSprintToObjective(agent, (objective.Location.Position - agent.Position).sqrMagnitude)))
                { _stuckEnRouteTracker.Remove(agent.Id); continue; }
            }
            else PauseExfilApproach(agent);

            var body = objective.Location.Category == WaypointCategory.Corpse ? objective.Location.Target as Corpse : null;
            var goalPosition = body != null ? LootVisibility.BodyPosition(body) : objective.Location.Position;
            switch (objective.Status)
            {
                case ObjectiveStatus.None:
                    Log.Debug($"{agent} received new objective {agent.Objective.Location}, submitting move order");
                    // DispatchTime is stamped HERE, at the single funnel every dispatch passes through,
                    // not at the assignment sites — UpdateAgents' splinter branch stamped it but the
                    // anchor-first / own-kill / sweep paths didn't, so the arrival-failure grace window
                    // never applied to those dispatches — a re-dispatched anchor could otherwise rack up
                    // 3 "stopped outside" fails within a second, blacklisted before BSG even started moving.
                    objective.DispatchTime = Time.time;
                    objective.WallApproach = null;
                    objective.CorpseProbeIndex = 0;
                    objective.CorpseProbing = false;
                    objective.CorpseLootReachSqr = 0f;
                    objective.CorpseLastStand = null;
                    objective.CorpseApproachPosition = body != null ? goalPosition : null;
                    // Use the ordinary loot route unless projection put the waypoint
                    // outside the room or away from its item (e.g. back at the door).
                    if (objective.Location == objective.RoomLootTarget
                        && (objective.RoomLootStand?.Invoke(goalPosition) == false
                            || objective.Location.Target is InteractableObject item && item != null
                                && !LootProximity.IsNearbyStand(goalPosition, LootVisibility.ItemPosition(item))))
                    {
                        objective.WallApproach = WallLootApproach.CreateDetour(agent);
                        objective.WallApproach.DispatchSprint = false;
                        objective.Status = ObjectiveStatus.Moving;
                        goto case ObjectiveStatus.Moving;
                    }
                    if (objective.Location.VoronLootDoor != null && VoronEntranceRoute.InLootRoom(agent.Position)
                        && !VoronEntranceRoute.InLootRoom(goalPosition))
                    {
                        objective.WallApproach = new WallLootApproachState(objective.Location)
                        { AllowedStand = VoronEntranceRoute.InLootRoom };
                        objective.Status = ObjectiveStatus.Moving;
                        goto case ObjectiveStatus.Moving;
                    }
                    var startDistSqr = (goalPosition - agent.Position).sqrMagnitude;
                    var shouldSprint = ShouldSprintToObjective(agent, startDistSqr);
                    // A container's projected waypoint can be across a partition. Check the
                    // destination before ordering travel, including when changing drawers.
                    if (objective.Location.Category == WaypointCategory.ContainerLoot && !objective.Location.IsAirdrop
                        && objective.Location.Target is LootableContainer container && container != null
                        && (objective.Location.VoronLootDoor == null || VoronEntranceRoute.InLootRoom(agent.Position))
                        && IsLootableForAgent(agent, objective.Location)
                        && !LootVisibility.Check(goalPosition + Vector3.up, container, out var wall) && wall.collider != null)
                    {
                        LogBlockedLootApproach(agent, wall, "dispatch");
                        BeginWallDetour(agent, wall);
                        objective.WallApproach.DispatchSprint = shouldSprint;
                        objective.Status = ObjectiveStatus.Moving;
                        goto case ObjectiveStatus.Moving;
                    }
                    var destination = objective.Location.Category == WaypointCategory.Exfil
                        ? objective.Location.ExfilInteriorPosition ?? objective.Location.Position
                        : goalPosition;
                    movementSystem.MoveToByPath(agent, destination, sprint: shouldSprint, styledTravel: true);
                    objective.Status = ObjectiveStatus.Moving;
                    break;
                case ObjectiveStatus.Moving:
                    if (Time.time < agent.Movement.DoorInteractHoldUntil)
                    {
                        _stuckEnRouteTracker.Remove(agent.Id);
                        break;
                    }
                    if (agent.Movement.HasPath && objective.ArrivalPath != agent.Movement.Path)
                        objective.ArrivalPath = agent.Movement.Path;

                    var distanceSqr = (goalPosition - agent.Position).sqrMagnitude;
#if SPT5
                    if (objective.Location.Category == WaypointCategory.Exfil && objective.Location.InterchangeWalk
                        && ExfilArrival.IsInside(agent, objective.Location)) distanceSqr = 0f;
#endif
                    if (body != null && objective.CorpseApproachPosition is Vector3 previousBody
                        && (previousBody - goalPosition).sqrMagnitude > .4f * .4f && distanceSqr > CorpseApproach.PreferredSqr)
                    {
                        objective.Status = ObjectiveStatus.None;
                        break;
                    }
                    if (objective.Location.Category == WaypointCategory.Exfil && objective.Location.ExfilInteriorPosition is Vector3 insideTarget)
                        distanceSqr = Mathf.Min(distanceSqr, (insideTarget - agent.Position).sqrMagnitude);

                    // Stuck-en-route watchdog. Keys on actual position, NOT Movement.Status, so it catches a
                    // "Moving but not advancing" limbo at an off-navmesh loot spot where the Status-gated
                    // arrival-fail below never fires. Only accumulates while ORBIT drives the bot: when yielded
                    // to SAIN / vanilla the bot may sit still legitimately (combat, cover), so reset instead.
                    if (!agent.IsActive || MovementSystem.IsTravelPaused(agent))
                    {
                        _stuckEnRouteTracker.Remove(agent.Id);
                    }
                    else if (!_stuckEnRouteTracker.TryGetValue(agent.Id, out var t)
#if SPT5
                             || !Orbit.Helpers.Same.Ref(t.objective, objective)
#else
                             || !ReferenceEquals(t.objective, objective)
#endif
                             || t.locId != objective.Location.Id)
                    {
                        _stuckEnRouteTracker[agent.Id] = (objective, objective.Location.Id, agent.Position, Time.time);
                    }
                    else if ((agent.Position - t.lastPos).sqrMagnitude > StuckEnRouteMoveDistSqr)
                    {
                        _stuckEnRouteTracker[agent.Id] = (objective, t.locId, agent.Position, Time.time);
                    }
                    else if (Time.time - t.lastMoveTime > StuckEnRouteThresholdSeconds)
                    {
                        _stuckEnRouteTracker.Remove(agent.Id);
                        if (objective.Location.Category == WaypointCategory.Exfil)
                        {
                            if (NoBackpackExfil.RetainAfterDrop(agent, objective.Location)) break;
                            // Exfils get the 3-strike treatment instead of a one-shot blacklist: a
                            // partial-path trip legitimately stalls where the mesh ends, and conditions can
                            // change between tries. Keep an available foot exit while local recovery runs;
                            // the existing proximity fallback still handles a blocked final entrance.
                            objective.Status = ObjectiveStatus.Failed;
                            Log.Info($"{agent} stalled en-route to exfil {objective.Location} for {StuckEnRouteThresholdSeconds:F0}s — registering arrival strike");
                            TrackArrivalFailure(agent, objective.Location);
                            break;
                        }
                        if (body == null || distanceSqr > CorpseApproach.SearchRadiusSqr)
                        {
                            if (TryStartVoronLoot(agent)) break;
                            AbandonStalledObjective(agent);
                            break;
                        }
                        objective.CorpseProbing = true;
                    }

                    // Stop sprinting once inside the 50m "scan" radius so the bot has time to spot enemies on
                    // the final approach. Personality override: agents with sprint propensity ~1.0 (e.g.
                    // VeryAggressive GigaChad) keep sprinting all the way in.
                    var sprintPropensity = SprintGate.Propensity(agent);
                    if (agent.Movement.Sprint
                        && distanceSqr < WalkApproachDistanceSqr
                        && sprintPropensity < 0.999f)
                    {
                        MovementSystem.ResetGait(agent);
                    }

                    // Normal loot arrival and stopped nav-snap recovery use the same wall check.
                    // Exfil stuck timer hygiene: if the bot has walked OUT of the exfil radius (combat
                    // pulled them away, etc.) clear the outside-trigger timer so the next re-entry gets
                    // a fresh 15 s window. Only the Exfil category uses the timer; other categories' field
                    // stays at -1 forever.
                    if (objective.Location.Category == WaypointCategory.Exfil
                        && distanceSqr > objective.Location.RadiusSqr)
                    {
                        objective.ExfilOutsideTriggerSince = -1f;
                    }

                    var inRadius = false;
                    var arrivalRefusal = "distance";
                    RaycastHit arrivalHit = default;
                    bool corpseFallback = false;
                    var detour = objective.WallApproach;
                    if (detour != null && detour.Location != objective.Location)
                        objective.WallApproach = detour = null;
                    if (detour != null)
                    {
                        var result = detour.Tick(agent, movementSystem, waypointSystem);
                        if (result == WallLootApproach.Result.Exhausted)
                        {
                            if (TryStartVoronLoot(agent)) break;
                            Log.Debug($"LOOT WALL DETOUR: {agent} point={objective.Location.Id} exhausted accessible stands");
                            objective.Status = ObjectiveStatus.Failed;
                            TrackArrivalFailure(agent, objective.Location);
                            break;
                        }
                        if (result == WallLootApproach.Result.Moving) break;
                        inRadius = true;
                        corpseFallback = body != null && distanceSqr > CorpseApproach.PreferredSqr;
                        ClearLoSBlockedTracking(agent);
                    }
                    if (!inRadius && body != null && distanceSqr > CorpseApproach.PreferredSqr && distanceSqr <= CorpseApproach.SearchRadiusSqr
                        && (objective.CorpseProbing || agent.Movement.Status == MovementStatus.Failed
                            || agent.Movement.Status == MovementStatus.Stopped && Time.time - objective.DispatchTime > DispatchGraceSeconds))
                    {
                        if (!agent.IsActive || MovementSystem.IsTravelPaused(agent)) break;
                        objective.CorpseProbing = true;
                        if (objective.CorpseProbeIndex < CorpseApproach.Samples)
                        {
                            if (CorpseApproach.TryStand(objective.CorpseProbeIndex++, agent.Position, goalPosition,
                                    body, objective.CorpseLastStand, out var stand))
                            {
                                objective.CorpseLastStand = stand;
                                movementSystem.MoveToByPath(agent, stand, sprint: false);
                                objective.CorpseProbing = false;
                                objective.DispatchTime = Time.time;
                            }
                            break;
                        }
                        corpseFallback = distanceSqr <= CorpseApproach.LimitSqr;
                        if (!corpseFallback && IsLootableForAgent(agent, objective.Location)
                            && !HasArrivalLineOfSight(agent, objective.Location, out arrivalHit) && arrivalHit.collider != null)
                        {
                            BeginWallDetour(agent, arrivalHit);
                            break;
                        }
                    }
                    if (!inRadius && (corpseFallback || distanceSqr <= (body != null ? CorpseApproach.PreferredSqr : objective.Location.RadiusSqr)))
                    {
                        if (objective.Location.Category == WaypointCategory.Quest)
                        {
                            inRadius = QuestArrivalAllowed(agent, objective.Location, out arrivalRefusal);
                            if (inRadius) ClearLoSBlockedTracking(agent);
                            else if (TrackLoSBlocked(agent, objective.Location, arrivalRefusal)) continue;
                        }
                        else if (RequiresArrivalLoSCheck(objective.Location.Category) || (!agent.IsDormant && agent.Squad.CorpseEscort.IsEscortWaypoint(objective.Location)))
                        {
                            if (HasArrivalLineOfSight(agent, objective.Location, out arrivalHit))
                            {
                                inRadius = true;
                                ClearLoSBlockedTracking(agent);
                            }
                            else
                            {
                                if (objective.Location.IsAirdrop)
                                {
                                    if (agent.LoSBlockedPoiId != objective.Location.Id)
                                        LogAirdropArrival(agent, objective.Location, arrivalHit, false);
                                }
                                else if (agent.LoSBlockedPoiId != objective.Location.Id)
                                    LogBlockedLootApproach(agent, arrivalHit, "arrival");
                                arrivalRefusal = "line-of-sight";
                                if (arrivalHit.collider != null && IsLootableForAgent(agent, objective.Location))
                                {
                                    if (!TryStartVoronLoot(agent)) BeginWallDetour(agent, arrivalHit);
                                    break;
                                }
                                if (TrackLoSBlocked(agent, objective.Location)) continue;
                            }
                        }
                        else
                        {
                            inRadius = true;
                            ClearLoSBlockedTracking(agent);
                        }
                    }
                    else if (!inRadius && objective.Location.Category != WaypointCategory.Corpse
                             && (agent.Movement.Status == MovementStatus.Stopped || agent.Movement.Status == MovementStatus.Failed
                                 && IsLootableForAgent(agent, objective.Location))
                             && distanceSqr <= (agent.Squad.CorpseEscort.IsEscortWaypoint(objective.Location) ? 4f : NavSnapArrivalRadiusSqr)
                             && (RequiresArrivalLoSCheck(objective.Location.Category) || agent.Squad.CorpseEscort.IsEscortWaypoint(objective.Location)))
                    {
                        var arrivalClear = objective.Location.Category == WaypointCategory.Quest
                            ? QuestArrivalAllowed(agent, objective.Location, out arrivalRefusal)
                            : HasArrivalLineOfSight(agent, objective.Location, out arrivalHit);
                        if (arrivalClear && agent.Movement.Status == MovementStatus.Stopped)
                        {
                            Log.Debug($"{agent} BSG nav-snap arrival rescue: stopped {Mathf.Sqrt(distanceSqr):F1}m off {objective.Location}, approach clear, checking target floor");
                            inRadius = true;
                            ClearLoSBlockedTracking(agent);
                        }
                        else
                        {
                            if (arrivalHit.collider != null && IsLootableForAgent(agent, objective.Location))
                            {
                                if (!TryStartVoronLoot(agent)) BeginWallDetour(agent, arrivalHit);
                                break;
                            }
                            if (!arrivalClear && objective.Location.Category != WaypointCategory.Quest) arrivalRefusal = "line-of-sight";
                            ClearLoSBlockedTracking(agent);
                        }
                    }
                    else
                    {
                        ClearLoSBlockedTracking(agent);
                    }
                    if (inRadius && objective.Location.VoronLootDoor == null)
                    {
#if SPT5
                        // The generic four-metre nav-snap fallback can reach through
                        // the 11SR wall. Require a real indoor looting position.
                        if (objective.Location.InterchangeWalk
                            && objective.Location.Category is WaypointCategory.LooseLoot or WaypointCategory.ContainerLoot)
                        {
                            if (!InterchangeExitWalk.Entered(agent.Position)
                                || objective.Location.Target is not InteractableObject itemInRoom || itemInRoom == null
                                || !InterchangeExitWalk.InRoom(LootVisibility.ItemPosition(itemInRoom)))
                            { objective.Status = ObjectiveStatus.Failed; break; }
                            if (!LootProximity.IsNearbyStand(agent.Position, LootVisibility.ItemPosition(itemInRoom)))
                            {
                                if (agent.Movement.Status != MovementStatus.Moving) objective.Status = ObjectiveStatus.Failed;
                                break;
                            }
                        }
#endif
                        inRadius = objective.RoomLootTarget == objective.Location && objective.RoomLootStand != null
                            ? objective.RoomLootStand(agent.Position)
                            : waypointSystem.HasReachedObjectiveFloor(agent, objective.Location, agent.Position);
                        if (!inRadius) arrivalRefusal = "floor";
                    }
                    if (inRadius)
                    {
                        if (objective.Location.VoronLootDoor != null
                            && !VoronEntranceRoute.InLootRoom(agent.Position))
                        {
                            if (!TryStartVoronLoot(agent)) objective.Status = ObjectiveStatus.Failed;
                            break;
                        }
                        if (objective.StandBlocked(objective.Location, agent.Position, Time.time))
                        {
                            objective.WallApproach ??= WallLootApproach.CreateDetour(agent);
                            objective.WallApproach.RequireNewStand = true;
                            break;
                        }
                        agent.ArrivalFailures.Forget(objective.Location.Id);
                        // If this is a lootable POI and we can grab the claim, chain straight into Looting
                        // state. Otherwise (claim held, or non-lootable category) fall through to Finished —
                        // the squad waits here and another task can run.
                        if (IsLootableForAgent(agent, objective.Location))
                        {
                            if (waypointSystem.TryClaim(objective.Location.Id, agent.Id))
                            {
                                if (body != null)
                                {
                                    var distance = Mathf.Sqrt(distanceSqr);
                                    var reach = Mathf.Min(CorpseApproach.Limit, distance + .05f);
                                    objective.CorpseLootReachSqr = corpseFallback ? reach * reach : CorpseApproach.PreferredSqr;
                                    Log.Debug($"CORPSE LOOT REACH: {agent} point={objective.Location.Id} fallback={corpseFallback} distance={distance:F2}m");
                                }
                                if (objective.Location.IsAirdrop && !agent.IsDormant)
                                    LogAirdropArrival(agent, objective.Location, arrivalHit, true);
                                objective.Status = ObjectiveStatus.Looting;
                                // A route to our own feet can still produce lateral input after the
                                // NavMesh projects them to a nearby point. End corpse travel here.
#if SPT5
                                if (objective.Location.InterchangeWalk) MovementSystem.StopExfilApproach(agent);
                                else
#endif
                                if (body != null) MovementSystem.StopAtCorpse(agent);
                                else movementSystem.MoveToByPath(agent, agent.Position, sprint: false, urgency: MovementUrgency.Low);
                                Log.Debug($"{agent} arrived at lootable {objective.Location}, claim OK → Looting");
                            }
                            else
                            {
                                objective.Status = ObjectiveStatus.Finished;
                                Log.Debug($"{agent} arrived at {objective.Location}, claim DENIED, staying as backup");
                            }
                        }
                        else if (objective.Location.Category == WaypointCategory.Exfil
                                 && objective.Location.Target is ExfiltrationPoint exfil)
                        {
                            if (NoBackpackExfil.RequiresDrop(exfil))
                            {
                                var preparation = NoBackpackExfil.Prepare(agent, objective.Location);
                                if (preparation == NoBackpackExfil.Preparation.Rejected)
                                { ExfilArrival.Abandon(agent, objective.Location); break; }
                                // Keep the real approach active while waiting to reach the entrance or finish the throw.
                                if (preparation == NoBackpackExfil.Preparation.Waiting) break;
                            }
                            if (Orbit.Systems.MultiStepAccess.IsConditional(exfil)
                                && !Orbit.Systems.MultiStepAccess.ExitActive(exfil, agent))
                            { objective.Status = ObjectiveStatus.Failed; break; }
                            if (ExfilArrival.IsSharedTimer(exfil) && ExfilArrival.IsUnavailable(exfil))
                            {
                                Log.Info($"{agent} V-Ex {exfil.name} unavailable on arrival, selecting another exfil");
                                ExfilArrival.Abandon(agent, objective.Location);
                                break;
                            }
                            // The loose radius can include the surface above an underground exit.
                            // Keep walking to the interior target until arrival or a local fallback.
                            if (!ExfilArrival.IsInside(agent, objective.Location))
                            {
                                // The bunker approach owns both the gate and room legs and validates physical entry.
                                if (ExfilArrival.RequiresOpenGate(objective.Location)) break;
                                // Renew the local fallback while making progress, including downstairs.
                                // If the foot-exit approach stalls, still extract here without choosing
                                // another exit. Shared-timer cars keep their stricter arrival rules.
                                var firstWait = objective.ExfilOutsideTriggerSince < 0f;
                                var outsideWait = ExfilArrival.OutsideTriggerWait(agent);
                                if (firstWait)
                                {
                                    Log.Debug($"{agent} within {Mathf.Sqrt(distanceSqr):F1}m of {objective.Location} but outside the trigger collider (force-extract timer armed)");
                                }
                                else if (outsideWait >= ExfilOutsideTriggerForceExtractSeconds)
                                {
                                    if (NoBackpackExfil.RetainAfterDrop(agent, objective.Location)) break;
                                    if (Orbit.Systems.MultiStepAccess.IsConditional(exfil) || NoBackpackExfil.RequiresDrop(exfil))
                                    { objective.Status = ObjectiveStatus.Failed; break; }
                                    if (ExfilArrival.IsSharedTimer(exfil))
                                    {
                                        Log.Info($"{agent} V-Ex {exfil.name} trigger unreachable, selecting another exfil");
                                        ExfilArrival.Abandon(agent, objective.Location);
                                        break;
                                    }
                                    ActivateExfilForBot(exfil, agent);
                                    objective.Status = ObjectiveStatus.Extracting;
                                    objective.ExfilOutsideTriggerSince = -1f;
                                    Log.Info($"{agent} couldn't reach inside of {objective.Location} after {ExfilOutsideTriggerForceExtractSeconds:F0}s outside trigger — forcing extract from current position (exfil status={exfil.Status})");
                                    break;
                                }
                                break;
                            }
                            // Bot actually inside the trigger — reset the stuck timer if it was armed
                            // from a previous bounce-around-the-edge attempt.
                            objective.ExfilOutsideTriggerSince = -1f;
                            // Activate the exfil if still gated behind requirements (V-Ex / pay-to-leave),
                            // then hand off to ExtractAction which waits the countdown and despawns the bot.
                            ActivateExfilForBot(exfil, agent);
                            objective.Status = ObjectiveStatus.Extracting;
#if SPT5
                            if (objective.Location.InterchangeWalk || objective.Location.Name == InterchangeExitWalk.Room)
                                MovementSystem.StopExfilApproach(agent);
                            else
#endif
                            movementSystem.MoveToByPath(agent, agent.Position, sprint: false, urgency: MovementUrgency.Low);
                            Log.Info($"{agent} arrived at {objective.Location} → Extracting (exfil status={exfil.Status})");
                        }
                        else
                        {
                            objective.Status = ObjectiveStatus.Finished;
                            // Stamp the per-squad visit cooldown at MEMBER arrival too — AssignNewObjective
                            // only stamps squad-level synthetic anchors, so roam splinters never entered the
                            // cooldown map and the splinter picker could hand a just-patrolled point straight
                            // back to the squad.
                            if (objective.Location.Category == WaypointCategory.Synthetic && agent.Squad != null
                                && !agent.Squad.CorpseEscort.IsEscortWaypoint(objective.Location))
                                agent.Squad.RecentlyVisitedPoiCooldowns[objective.Location.Id] =
                                    Time.time + ServerConfig.MainObjectives.SyntheticVisitCooldownSeconds;
                            Log.Debug($"{agent} arrived at non-lootable {objective.Location} → Finished");
                        }
                        break;
                    }

                    if (agent.Movement.Status == MovementStatus.Failed
                        || objective.CorpseProbing && objective.CorpseProbeIndex >= CorpseApproach.Samples)
                    {
                        if (TryStartVoronLoot(agent)) break;
                        if (waypointSystem.DeferRefusedLoot(agent, objective.Location)) break;
                        // A refused ledge, a partial route and exhausted corpse probes can all end here.
                        objective.Status = ObjectiveStatus.Failed;
                        Log.Debug($"{agent} movement Failed en-route to {objective.Location} reason={(agent.Movement.Status == MovementStatus.Failed ? "route" : "corpse-probes")}");
                        TrackArrivalFailure(agent, objective.Location);
                    }
                    // Stuck-at-destination guard: BSG's BotMover reports Reached but our euclidean radius
                    // check above failed (bot stopped just outside the arrival radius). If the bot stays in
                    // this in-between state too long it would never advance — fail the agent objective so the
                    // wait-timer / re-dispatch path kicks in immediately. Grace window: skip the failure
                    // trigger if the agent was dispatched less than DispatchGraceSeconds ago — Movement.Status
                    // == Stopped lingers from a prior Guard or other paused state on the first tick after
                    // dispatch, and we'd otherwise fail arrival before the bot has even started moving toward
                    // the new POI (HARDcore on Customs: 3 frames from assignment to "failing arrival",
                    // triggering 3 fail counts in 0.7s and blacklisting the POI before the bot got 1 m closer).
                    else if (agent.Movement.Status == MovementStatus.Stopped
                             && Time.time - objective.DispatchTime > DispatchGraceSeconds)
                    {
                        if (TryStartVoronLoot(agent)) break;
                        objective.Status = ObjectiveStatus.Failed;
                        if (objective.Location.IsAirdrop && arrivalRefusal == "line-of-sight"
                            && agent.LoSBlockedPoiId != objective.Location.Id)
                            LogAirdropArrival(agent, objective.Location, arrivalHit, false);
                        Log.Debug($"{agent} stopped outside {objective.Location} arrival radius ({Mathf.Sqrt(distanceSqr):F1}m / {Mathf.Sqrt(objective.Location.RadiusSqr):F1}m), reason={arrivalRefusal} botY={agent.Position.y:F2} targetY={objective.Location.Position.y:F2}: failing objective to unblock re-dispatch");
                        TrackArrivalFailure(agent, objective.Location);
                    }

                    break;
                case ObjectiveStatus.Finished:
                case ObjectiveStatus.Failed:
                default:
                    break;
            }
        }
    }

    protected override void Deactivate(Agent entity)
    {
        CancelVoronLoot(entity);
        PauseExfilApproach(entity);
        // Preserve the same target's watchdog across internal action changes. A handover to SAIN
        // still clears it, so legitimate combat/cover time never counts as an ORBIT navigation stall.
        if (!entity.IsActive || entity.PatrolCare.Surgery.Requested || !dataset.Entities.Values.Contains(entity)
            || entity.Objective.Status is ObjectiveStatus.Finished or ObjectiveStatus.Failed
                                                       or ObjectiveStatus.Looting or ObjectiveStatus.Extracting)
            _stuckEnRouteTracker.Remove(entity.Id);

        if (entity.Objective.Status is ObjectiveStatus.Finished or ObjectiveStatus.Failed
                                    or ObjectiveStatus.Looting or ObjectiveStatus.Extracting)
            return;

        // Reset the status if the bot wasn't failed/finished — otherwise we won't resubmit the move order the
        // next time we're activated.
        entity.Objective.Status = ObjectiveStatus.None;
    }

    // Sprint-to-objective decision. Non-sprinting factions (scavs, Timmy) are filtered by SprintGate; PMCs
    // sprint when far and walk on the final approach, with the walk window shrinking as SprintPropensity
    // rises. Combat sprint is decided by SAIN.
    private static bool ShouldSprintToObjective(Agent agent, float startDistSqr)
    {
        if (!SprintGate.IsAllowedByFaction(agent)) return false;
        var propensity = SprintGate.Propensity(agent);
        if (propensity >= 0.999f) return true;
        var walkApproachScale = 1.5f - propensity;
        var effectiveWalkSqr = WalkApproachDistanceSqr * walkApproachScale * walkApproachScale;
        return startDistSqr > effectiveWalkSqr;
    }

    // Maximum time an agent is allowed to stand within the arrival radius of a Lootable/Quest POI with the
    // Physics raycast continuously blocked before we give up on that POI and blacklist it for the squad. Quest
    // mains in particular have no other timeout — the trotil-drop point sitting inside a wall would otherwise
    // pin the bot for the whole raid.
    private const float LoSBlockedTimeoutSeconds = 10f;

    // How close a committed extracter must be to the exfil for the 3-strike arrival failure to end in a
    // forced despawn rather than a blacklist. Matches the emergency-extract watchdog's proximity.
    private const float ExfilForceDespawnProximitySqr = 12f * 12f;

    /// <summary>
    /// Track how long this agent has been "within radius but LoS blocked" on the current POI. When that window
    /// exceeds <see cref="LoSBlockedTimeoutSeconds"/>, blacklist the POI for the squad and clear the agent's
    /// pinned target so the next dispatch tick picks a new one. Returns true when the blacklist fired and the
    /// caller should skip the rest of the current arrival-resolution branch.
    /// </summary>
    private static bool TrackLoSBlocked(Agent agent, Waypoint location, string reason = "line-of-sight")
    {
        if (agent == null || location == null || agent.Squad == null) return false;
        var locId = location.Id;
        if (agent.LoSBlockedPoiId != locId)
        {
            agent.LoSBlockedPoiId = locId;
            agent.LoSBlockedSinceTime = Time.time;
            return false;
        }
        if (Time.time - agent.LoSBlockedSinceTime < LoSBlockedTimeoutSeconds) return false;
        agent.Squad.CompletedPoiIds.Add(locId);
        QuestObjectiveRecovery.Retire(agent.Squad, location, "blocked arrival");
        if (agent.Squad.Objective.Location != null
            && agent.Squad.Objective.Location.Id == locId)
        {
            agent.Squad.Objective.Location = null;
        }
        agent.Objective.Location = null;
        agent.Objective.SplinterParent = null;
        agent.Objective.Status = ObjectiveStatus.None;
        Log.Info($"{agent} blacklisting {location} for {agent.Squad} after {LoSBlockedTimeoutSeconds:F0}s of blocked arrival (reason={reason}); cleared agent + squad target to force re-dispatch");
        ClearLoSBlockedTracking(agent);
        return true;
    }

    private static void AbandonStalledObjective(Agent agent)
    {
        var location = agent.Objective.Location;
        if (agent.Squad != null)
        {
            agent.Squad.CompletedPoiIds.Add(location.Id);
            QuestObjectiveRecovery.Retire(agent.Squad, location, "stalled approach");
            if (agent.Squad.Objective.Location?.Id == location.Id)
                agent.Squad.Objective.Location = null;
        }
        // A blacklist filters future picks, but a retained agent/squad target bypasses
        // selection and sends the bot straight back to the same blocked destination.
        agent.Objective.Location = null;
        agent.Objective.SplinterParent = null;
        agent.Objective.Status = ObjectiveStatus.None;
        agent.ArrivalFailures.Forget(location.Id);
        ClearLoSBlockedTracking(agent);
        Log.Info($"{agent} stuck en-route to {location} for {StuckEnRouteThresholdSeconds:F0}s without advancing: blacklisted for {agent.Squad}; cleared agent + matching squad target to force re-dispatch");
    }

    private static void ClearLoSBlockedTracking(Agent agent)
    {
        if (agent == null) return;
        agent.LoSBlockedPoiId = -1;
        agent.LoSBlockedSinceTime = -1f;
    }

    // Per-agent blacklist on repeated arrival failures for the same POI. The squad-level
    // ConsecutiveFailedDispatches only fires when ALL members fail at once; a single member stuck on an
    // unreachable splinter while squadmates loot fine never triggers it. Two failure modes feed in: "stopped
    // outside arrival radius" (navmesh sample lands 4m+ off) AND HardStuck "giving up" (bot jammed en-route).
    private void TrackArrivalFailure(Agent agent, Waypoint location)
    {
        if (location == null || agent?.Squad == null) return;
        var locId = location.Id;
        var distance = Vector3.Distance(agent.Position, location.Position);
        var strikes = agent.ArrivalFailures.Record(locId, distance, Time.time, out var progress);
        if (progress >= 20f)
            Log.Info($"{agent} stopped {distance:F0}m from {location}, {progress:F0}m closer than the previous attempt: progress, arrival strikes reset");
        if (strikes >= 3)
        {
            // Exfil special case: the squad has already committed to extracting (ExtractRequested set,
            // bee-line in progress). If the bot can't physically enter the trigger volume after 3
            // attempts (locked door, blocked hatch, nav path can't descend), force the despawn from
            // wherever the bot is standing rather than blacklisting + re-dispatching to a different
            // exfil — at that point the bot is essentially camping the entry, sending them off to
            // wander to another exfil halfway across the map is worse UX than just letting them leave.
            if (location.Category == WaypointCategory.Exfil
                && location.Target is ExfiltrationPoint exfil
                && (agent.Squad.ExtractRequested || agent.SoloExtractRequested))
            {
                // Force the despawn only near the exit. A distant local blockage says nothing about
                // whether the exit is reachable from a nearby NavMesh point.
                if (!ExfilArrival.RequiresOpenGate(location) && !ExfilArrival.IsSharedTimer(exfil)
                    && !Orbit.Systems.MultiStepAccess.IsConditional(exfil)
                    && !NoBackpackExfil.RequiresDrop(exfil)
                    && (agent.Position - location.Position).sqrMagnitude <= ExfilForceDespawnProximitySqr)
                {
                    ActivateExfilForBot(exfil, agent);
                    agent.Objective.Status = ObjectiveStatus.Extracting;
                    Log.Info($"{agent} couldn't reach inside of {location} after 3 attempts — forcing extract from current position ({agent.Position}, exfil status={exfil.Status})");
                    agent.ArrivalFailures.Forget(locId);
                    return;
                }
                if (!ExfilArrival.RequiresOpenGate(location) && exfil.Settings?.ExfiltrationType == EExfiltrationType.Individual
                    && !Orbit.Systems.MultiStepAccess.IsConditional(exfil)
                    && !NoBackpackExfil.RequiresDrop(exfil)
                    && exfil.Status != EExfiltrationStatus.NotPresent && exfil.Status != EExfiltrationStatus.Hidden)
                {
                    // Keep both solo and squad pins. The position-based watchdog survives these short
                    // retries and can relocate the bot onto a nearby path to this same exit.
                    agent.Objective.Status = ObjectiveStatus.None;
                    if (strikes == 3)
                        Log.Info($"{agent} exfil recovery: keeping {location} despite blocked approach ({distance:F0}m remaining), awaiting local unsticking");
                    return;
                }
                Log.Info($"{agent} still {Vector3.Distance(agent.Position, location.Position):F0}m short of {location} after 3 attempts — blacklisting this exfil for {agent.Squad}, re-scanning");
                // Fall through to the generic blacklist + pin-clearing below.
            }

            agent.Squad.CompletedPoiIds.Add(locId);
            QuestObjectiveRecovery.Retire(agent.Squad, location, "repeated arrival failures");
            if (location.Category == WaypointCategory.Exfil)
            {
                ExfilArrival.Abandon(agent, location);
                Log.Debug($"{agent} exfil recovery: cleared failed exit {location} and selection cache, extraction intent preserved");
            }
            // Adding to CompletedPoiIds only filters FUTURE picks; the current dispatch still has
            // agent.Objective.Location pinned at the bad POI (set by AssignNewObjective, by a follower
            // splinter pick, or by the loot routine's scavenge sweep which pins squad.Objective.Location at
            // the chain target for 60s). If we don't break both pins explicitly the bot oscillates Goto →
            // Failed → reset to None → Goto re-submits move order toward the same POI → fails again, every
            // ~1s, even though the blacklist is already armed.
            if (agent.Squad.Objective.Location != null
                && agent.Squad.Objective.Location.Id == locId)
            {
                agent.Squad.Objective.Location = null;
            }
            agent.Objective.Location = null;
            agent.Objective.SplinterParent = null;
            agent.Objective.Status = ObjectiveStatus.None;
            // Keep the existing door remediation informed when multiple destinations fail locally.
            movementSystem.RegisterPoiBlacklistAndMaybeCloseDoors(agent);
            Log.Info($"{agent} blacklisting {location} for {agent.Squad} after 3 arrival failures (cleared agent + squad target to force re-dispatch)");
            agent.ArrivalFailures.Forget(locId);
        }
    }

    // Register participants only for the supported SharedTimer car flow. Payment registration
    // subscribes to despawn and closes an empty queue, so it must never be used by a foot exit.
    private static void ActivateExfilForBot(ExfiltrationPoint exfil, Agent agent)
    {
        if (Orbit.Systems.MultiStepAccess.IsConditional(exfil) || NoBackpackExfil.RequiresDrop(exfil)) return;
        if (exfil.Settings?.ExfiltrationType != EExfiltrationType.SharedTimer)
        {
            if (exfil.Settings?.ExfiltrationType == EExfiltrationType.Manual
                && exfil.Status == EExfiltrationStatus.UncompleteRequirements)
            {
                Log.Info($"{agent} reached unsupported Manual exfil {exfil.name}, failing objective");
                agent.Objective.Status = ObjectiveStatus.Failed;
            }
            return;
        }
        try
        {
            // The string overload resolves the player without an IDissonancePlayer reference.
            Orbit.Api.OrbitExtractionEvents.Raise(exfil);
#if SPT5
            exfil.OnItemTransferred(agent.Bot.GetPlayer.PlayerId); // 4.1: profile id
#else
            exfil.OnItemTransferred(agent.Bot.GetPlayer.ProfileId);
#endif

            if (exfil.Status == EExfiltrationStatus.UncompleteRequirements)
                exfil.SetStatusLogged(EExfiltrationStatus.Countdown, "Orbit-Proceed-VEx");
        }
        catch (System.Exception e)
        {
            Log.Warning($"ActivateExfilForBot({exfil.name}) failed: {e.Message}");
        }
    }

    // Recheck physical access on arrival: a visible body can end up behind cover during approach.
    private static bool RequiresArrivalLoSCheck(WaypointCategory category)
        => category == WaypointCategory.ContainerLoot
            || category == WaypointCategory.LooseLoot
            || category == WaypointCategory.Corpse
            || category == WaypointCategory.Quest;

    private static bool HasArrivalLineOfSight(Agent agent, Waypoint point, out RaycastHit hit)
    {
        hit = default;
        var lookSensor = agent.Bot?.LookSensor;
        var head = lookSensor != null && !agent.IsDormant ? lookSensor.HeadPoint : agent.Position + Vector3.up;
        if (point.Category is WaypointCategory.ContainerLoot or WaypointCategory.LooseLoot or WaypointCategory.Corpse)
            return LootVisibility.Check(head, point.Target as InteractableObject, out hit);
        var direction = point.Position + Vector3.up * .1f - head;
        var dist = direction.magnitude;
        if (dist < 0.01f) return true; // basically on top of the POI
        var blocked = Physics.Raycast(head, direction / dist, out hit, dist, LayersMaskController.HighPolyWithTerrainMask, QueryTriggerInteraction.Ignore);
        return !blocked;
    }

    private static void BeginWallDetour(Agent agent, RaycastHit hit)
    {
        var objective = agent.Objective;
        objective.WallApproach = WallLootApproach.CreateDetour(agent);
        ClearLoSBlockedTracking(agent);
        Log.Debug($"LOOT WALL DETOUR: {agent} point={objective.Location.Id} reason=line-of-sight collider={hit.collider.name}");
    }

    private static void LogBlockedLootApproach(Agent agent, RaycastHit hit, string phase)
    {
        var point = agent.Objective.Location;
        Log.Debug($"LOOT APPROACH BLOCKED: {agent} point={point.Id} collider={hit.collider?.name ?? "none"} distance={hit.distance:F2} nav={point.Position} target={point.Target?.transform.position} phase={phase}");
    }

    private static void LogAirdropArrival(Agent agent, Waypoint point, RaycastHit hit, bool clear)
    {
        var container = point.Target as LootableContainer;
        var target = container != null ? LootVisibility.Target(container) : point.Position;
        Log.Debug($"AIRDROP ARRIVAL: {agent} point={point.Id} clear={clear} "
            + $"collider={hit.collider?.name ?? "none"} hitDistance={hit.distance:F2} "
            + $"bot={agent.Position} target={target} targetMissing={container == null}");
    }

    internal static bool IsLootableForAgent(Agent agent, Waypoint location)
    {
        if (location.Target == null) return false;
        var role = agent.Bot.Profile.Info.Settings.Role;
        return location.Category switch
        {
            WaypointCategory.ContainerLoot
            or WaypointCategory.LooseLoot
            or WaypointCategory.Corpse => (ServerConfig.Loot.LootingEnabled).IsBotEnabled(role),
            _ => false
        };
    }
}
