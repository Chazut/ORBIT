using System;using UnityEngine;using Orbit.Entities;using Orbit.Navigation;using Orbit.Systems;using EFT.Interactive;namespace Orbit.Tasks.Actions;class TravelProbe(MovementSystem movementSystem) {public List<Agent> ActiveEntities=new();
    private const float StuckEnRouteThresholdSeconds = 30f;
    private const float StuckEnRouteMoveDistSqr = 2f * 2f;
    private readonly System.Collections.Generic.Dictionary<int, (Objective objective, int locId, Vector3 lastPos, float lastMoveTime)> _stuckEnRouteTracker = new();

    public void Update()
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
                    var startDistSqr = (objective.Location.Position - agent.Position).sqrMagnitude;
                    var shouldSprint = ShouldSprintToObjective(agent, startDistSqr);
                    var destination = objective.Location.Category == WaypointCategory.Exfil
                        ? objective.Location.ExfilInteriorPosition ?? objective.Location.Position
                        : objective.Location.Position;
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

                    var distanceSqr = (objective.Location.Position - agent.Position).sqrMagnitude;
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
                             || !ReferenceEquals(t.objective, objective)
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
                        if (agent.Squad != null && !agent.Squad.CompletedPoiIds.Contains(objective.Location.Id))
                        {
                            agent.Squad.CompletedPoiIds.Add(objective.Location.Id);
                            QuestObjectiveRecovery.Retire(agent.Squad, objective.Location, "stalled approach");
                        }
                        objective.Status = ObjectiveStatus.Failed;
                        Log.Info($"{agent} stuck en-route to {objective.Location} for {StuckEnRouteThresholdSeconds:F0}s without advancing — blacklisted for {agent.Squad}, rerouting");
                        break;
                    }

break;
}
}
}
private static bool ShouldSprintToObjective(Agent a,float d)=>false;private static void TrackArrivalFailure(Agent a,Waypoint p){}
}