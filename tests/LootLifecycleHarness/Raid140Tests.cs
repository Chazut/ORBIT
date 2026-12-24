using System;
using Orbit.Entities;
using Orbit.Looting;
using Orbit.Navigation;
using Orbit.Systems;
using Orbit.Tasks.Actions;
using EFT.Interactive;
using UnityEngine;

static class Raid140Tests
{
    internal static void Run(Action<bool,string> check)
    {
        foreach (var ghost in new[] { false, true })
        foreach (var cancelled in new[] { false, true })
        foreach (var gained in new[] { 0f, 195782f })
        {
            Time.time = 610.775f;
            var agent = new Agent { Id = 12, IsDormant = ghost, Squad = new Squad() };
            agent.Squad.Members.Add(agent);
            var body = new Waypoint(1000029, WaypointCategory.Corpse, "corpseBot22",
                new Vector3(8.2658f,27.0865f,-42.0347f), 1, new(), new(), new LootableContainer());
            agent.Objective.Location = body;
            agent.Objective.Status = ObjectiveStatus.Looting;
            agent.Squad.Objective.Location = body;
            var waypoints = new WaypointSystem();
            waypoints.Track(body);
            waypoints.TryClaim(body.Id, agent.Id);
            var data = new AgentData();
            data.Entities.Values.Add(agent);
            var action = new LootContainerAction(data, waypoints, .1f);
            action.Activate(agent);
            action.Update();
            var handler = agent.Player.gameObject.GetComponent<OrbitLootHandler>();
            check(handler.Starts == 1, "initial loot order starts once");

            // Several action frames occur between squad strategy ticks. A real session stays active.
            for (var frame = 0; frame < 30; frame++) action.Update();
            check(handler.Starts == 1 && handler.LootTaskRunning, "in-flight loot is preserved");
            handler.Stats.TotalGained = gained;
            handler.LastSessionCancelled = cancelled;
            handler.LootTaskRunning = false;
            action.Update();
            var completed = agent.Objective.Status;
            check(completed == (cancelled && gained == 0 ? ObjectiveStatus.Failed : ObjectiveStatus.Finished),
                "completion retains actual loot outcome");
            check(!waypoints.Claimed(body), "finished session releases claim");

            // Keep the old action active, exactly as the scheduler does when all other scores are zero.
            for (var frame = 0; frame < 30; frame++)
            {
                Time.time += 1f / 60f;
                action.UpdateScore(0);
                action.Update();
            }
            check(handler.Starts == 1 && !handler.LootTaskRunning,
                "raid140: completed corpse must not restart before next strategy tick");
            check(agent.Objective.Status == completed, "completion remains visible to dispatch");
            check(agent.IsDormant == ghost, "loot completion does not change Ghost state");

            // A replacement travel order cannot be mistaken for permission to loot immediately.
            var next = new Waypoint(1000030, WaypointCategory.Corpse, "next corpse",
                new Vector3(20,27,0), 1, new(), new(), new LootableContainer());
            agent.Objective.Location = next;
            foreach (var status in new[] { ObjectiveStatus.None, ObjectiveStatus.Moving, ObjectiveStatus.Extracting })
            {
                agent.Objective.Status = status;
                action.Update();
                check(handler.Starts == 1, "travel/extract order cannot restart stale loot action");
            }
            waypoints.Track(next);
            waypoints.TryClaim(next.Id, agent.Id);
            agent.Objective.Status = ObjectiveStatus.Looting;
            action.Update();
            check(handler.Starts == 2 && handler.LootTaskRunning, "fresh loot order starts the next corpse");
            agent.Bot.Memory.HaveEnemy = true;
            action.Update();
            check(handler.Stops == 1 && !handler.LootTaskRunning, "combat still interrupts the new session");
        }
    }
}
