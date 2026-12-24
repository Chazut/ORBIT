using System;
using EFT.Interactive;
using Orbit.Entities;
using Orbit.Looting;
using Orbit.Navigation;
using Orbit.Systems;
using Orbit.Tasks.Actions;
using UnityEngine;
using UnityEngine.AI;

internal static class CorpseRecoveryTests
{
    private sealed class Search
    {
        internal readonly Agent Agent = new() { Id = 17, Squad = new() };
        internal readonly Corpse Body = new();
        internal readonly Waypoint Point;
        internal readonly WaypointSystem Points = new();
        internal readonly MovementSystem Movement = new();
        internal readonly LootContainerAction Action;
        internal OrbitLootHandler Handler => Agent.LootHandler;

        internal Search(bool dormant)
        {
            Time.time = 10f;
            Agent.IsDormant = dormant;
            Agent.Squad.Members.Add(Agent);
            Point = new(1000105, WaypointCategory.Corpse, "Blade_xiaobao", new(4,0,0),
                CorpseApproach.PreferredSqr, new(), new(), Body);
            Agent.Objective.Location = Agent.Squad.Objective.Location = Point;
            Agent.Objective.Status = ObjectiveStatus.Looting;
            Agent.Objective.CorpseLootReachSqr = CorpseApproach.PreferredSqr;
            Agent.Position = new(dormant ? .30f : .83f, 0, 0);
            Points.Track(Point);
            Points.TryClaim(Point.Id, Agent.Id);
            var data = new AgentData();
            data.Entities.Values.Add(Agent);
            Action = new(data, Points, 0, Movement);
            Action.Activate(Agent);
            Action.Update();
        }

        internal void Interrupt(float distance, bool took)
        {
            bool waking = Agent.IsDormant;
            Handler.Stats.LastItemsTaken = took;
            Handler.LastSessionFailed = true;
            Handler.LastSessionRetryable = Handler.NeedsAwakeInventory = Agent.IsDormant;
            Handler.LastSessionCorpseOutOfReach = !Agent.IsDormant;
            Handler.LootTaskRunning = false;
            Action.Update();
            Agent.IsDormant = Handler.NeedsAwakeInventory = false;
            Agent.Position = new(distance,0,0);
            Time.time += 2.1f;
            Action.Update();
            if (waking) Action.Update();
        }
    }

    internal static void Run(Action<bool,string> check)
    {
        foreach (float distance in new[] { .874f, 1.28f, 1.77f, 1.22f })
        {
            bool wake = distance == 1.77f || distance == 1.22f;
            var s = new Search(wake);
            s.Interrupt(distance, took: wake);
            if (!wake)
            {
                check(!s.Agent.Movement.Prone && !s.Agent.Player.MovementContext.IsInPronePose && s.Movement.Moves == 0,
                    "caCake exits prone before moving");
                s.Action.Update();
            }
            check(s.Movement.Moves == 1 && s.Movement.Destination.sqrMagnitude == 0,
                "one step to the live pelvis, independent of the original waypoint");
            check(s.Handler.Starts == 1 && s.Handler.HoldAwakeForInventory && s.Points.Claimed(s.Point)
                && !s.Agent.Squad.CompletedPoiIds.Contains(s.Point.Id), "no premature transfer, blacklist or claim release");
            s.Agent.Position = new(.88f,0,0);
            s.Action.Update();
            check(s.Handler.Starts == 1 && s.Movement.Moves == 1 && s.Agent.Movement.HasPath,
                "the retry cannot extend the approved reach");
            s.Agent.Position = new(.78f,0,0);
            s.Action.Update();
            check(s.Handler.Starts == 2 && s.Handler.LootTaskRunning && !s.Handler.DormantMode
                && !s.Agent.Movement.HasPath && !s.Agent.Movement.Prone && s.Agent.Movement.Pose == 0
                && s.Agent.Bot.Mover.ProneAttempts == (wake ? 0 : 2), "stop and resume crouched on the same body");
            s.Handler.LootTaskRunning = false;
            s.Action.Update();
            check(!s.Points.Claimed(s.Point) && !s.Handler.HoldAwakeForInventory && s.Agent.Objective.Status == ObjectiveStatus.Finished
                && s.Agent.Movement.Pose == 1, "final cleanup releases the claim, pose and wake protection");
            if (wake) check(s.Agent.Squad.CompletedPoiIds.Contains(s.Point.Id), "keep the items taken before the physical backpack operation");
        }
        {
            var s = new Search(false);
            s.Interrupt(.88f, took: false);
            s.Agent.Position = new(.80f,0,0);
            s.Action.Update();
            check(s.Movement.Moves == 0 && s.Handler.Starts == 2, "crouching alone can restore reach");
            s.Interrupt(1.28f, took: true);
            check(s.Handler.Starts == 2 && s.Agent.Objective.Status == ObjectiveStatus.Failed
                && !s.Handler.HoldAwakeForInventory, "a second displacement never starts another recovery");
        }
        foreach (string reason in new[] { "combat", "lost-claim", "timeout", "wrong-floor", "wall", "room", "removed", "superseded" })
        {
            var s = new Search(true);
            s.Interrupt(1.77f, took: true);
            switch (reason)
            {
                case "combat": s.Agent.Bot.Memory.IsUnderFire = true; break;
                case "lost-claim": s.Points.ReleaseClaim(s.Point.Id,s.Agent.Id); s.Points.TryClaim(s.Point.Id,77); break;
                case "timeout": Time.time += 6.1f; break;
                case "wrong-floor": s.Points.WrongFloor = true; break;
                case "wall": LootVisibility.Blocked = true; break;
                case "room": s.Agent.Objective.RoomLootTarget = s.Point; s.Agent.Objective.RoomLootStand = _ => false; break;
                case "removed": s.Body.Destroyed = true; break;
                case "superseded": s.Agent.Movement.PathRevision++; break;
            }
            if (reason != "superseded") s.Agent.Position = new(.72f,0,0);
            s.Action.Update();
            LootVisibility.Blocked = false;
            check(s.Handler.Starts == 1 && !s.Handler.HoldAwakeForInventory && s.Agent.Objective.Status != ObjectiveStatus.Looting,
                $"stop without a second transaction on {reason}");
            check(s.Agent.Movement.HasPath == (reason == "superseded"), $"release only our own route on {reason}");
            check(s.Points.Claimed(s.Point) == (reason == "lost-claim"), $"release only our own claim on {reason}");
            if (reason == "lost-claim") check(!s.Agent.Squad.CompletedPoiIds.Contains(s.Point.Id),
                "a lost reservation does not mark the corpse as complete");
        }
        {
            var previous = NavMesh.Path;
            NavMesh.Path = (a,b) => (NavMeshPathStatus.PathPartial, new[] {a,b});
            var s = new Search(true);
            s.Interrupt(1.22f, took: true);
            for (int i=0; i<30; ++i) s.Action.Update();
            NavMesh.Path = previous;
            check(s.Movement.Moves == 0 && s.Handler.Starts == 1 && !s.Points.Claimed(s.Point),
                "exhausting the finite probe list releases an unreachable target");
        }
        {
            var previous = NavMesh.Path;
            NavMesh.Path = (a,b) => (NavMeshPathStatus.PathComplete, new[] { a, new Vector3(1,0,1.5f), b });
            var s = new Search(true);
            s.Agent.Objective.RoomLootTarget = s.Point;
            s.Agent.Objective.RoomLootStand = feet => feet.z < 1;
            s.Interrupt(1.22f, took: true);
            for (int i=0; i<30; ++i) s.Action.Update();
            NavMesh.Path = previous;
            check(s.Movement.Moves == 0 && s.Handler.Starts == 1 && !s.Points.Claimed(s.Point),
                "a complete route cannot leave the room and return to the corpse");
        }
        {
            var s = new Search(true);
            s.Interrupt(.86f, took: true);
            check(s.Movement.Moves == 0 && s.Handler.Starts == 2 && s.Agent.Movement.Prone,
                "a wake within the original settling tolerance keeps the usual posture");
        }
        {
            var s = new Search(true);
            s.Interrupt(3.1f, took: true);
            check(s.Movement.Moves == 0 && s.Handler.Starts == 1 && !s.Points.Claimed(s.Point),
                "a large displacement cannot turn recovery into a new trip");
        }
        {
            var s = new Search(true);
            s.Handler.TransferPending = true;
            s.Interrupt(1.22f, took: true);
            check(s.Movement.Moves == 0 && s.Handler.Starts == 1 && s.Handler.HoldAwakeForInventory,
                "no approach or restart during an inventory transaction");
            s.Handler.TransferPending = false;
            s.Action.Update();
            s.Action.Update();
            check(s.Movement.Moves == 1 && s.Handler.Starts == 1, "perform the same range check once hands are free");
        }
    }
}
