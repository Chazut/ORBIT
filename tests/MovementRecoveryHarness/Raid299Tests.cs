using Orbit.Entities;
using Orbit.Systems;
using UnityEngine;
using UnityEngine.AI;

internal static class Raid299Tests
{
    private static Agent Bot(bool ghost = false)
    {
        var owner = new EFT.BotOwner(); owner.Mover = new() { _owner = owner };
        return new() { Bot = owner, Player = new() { Owner = owner }, IsActive = true, IsDormant = ghost };
    }

    private static void Reset()
    {
        Time.time = 0; Time.frameCount = 0; Log.Lines.Clear();
        Physics.Blocked = MovementSystem.SourceSafe = true;
        NavMesh.Sample = (p, r) => p; NavMesh.PathResult = null;
        NavMesh.PathStatus = NavMeshPathStatus.PathComplete; NavMesh.PathCalls = 0;
        BotGroundPlacement.Supported = p => true; Orbit.Navigation.DangerZones.Contains = p => false;
    }

    private static void Route(Agent bot, float destination = 100)
    {
        bot.Objective.Location ??= new();
        bot.Objective.Location.Position = new(destination, 0, 0);
        bot.Objective.Status = ObjectiveStatus.Moving;
        bot.Movement.Target = bot.Objective.Location.Position;
        bot.Movement.Path = new[] { bot.Position, bot.Movement.Target };
        bot.Movement.CurrentCorner = 1;
        bot.Movement.Status = MovementStatus.Moving;
    }

    private static void Walk(MovementSystem system, Agent bot, int frames = 30, bool backwards = false)
    {
        for (var i = 0; i < frames; i++)
        {
            Time.time += .1f; Time.frameCount++;
            bot.Bot.Position += new Vector3(backwards ? -.2f : .2f, 0, 0);
            system.Verify(bot);
        }
    }

    internal static void Run(Action<bool, string> check)
    {
        foreach (var ghost in new[] { false, true })
        {
            Reset(); var system = new MovementSystem(); var bot = Bot(ghost);
            bot.Objective.Location = null; bot.Objective.Status = ObjectiveStatus.None;
            bot.Squad.ConsecutiveDispatchFailures = 8;
            var external = Bot(); external.Bot.Position = new(100, 0, 100); external.Squad.Id = 2;
            system.SetAgents(new() { bot, external }); system._humanPlayers.Add(external.Player);
            // No objective on a connected mesh is a scheduling problem, not an island.
            for (var i = 0; i < 900; i++)
            {
                Time.time = i * .1f; Time.frameCount++;
                system.Idle(bot);
            }
            check(bot.Player.Teleports == 0 && NavMesh.PathCalls > 0, "Connected idle bots stay in place after null dispatches");

            // Now isolate each stationary landing while keeping the next candidate reachable.
            NavMesh.PathResult = (from, to) => (from - bot.Position).sqrMagnitude < .01f
                ? NavMeshPathStatus.PathPartial : NavMeshPathStatus.PathComplete;
            var times = new List<float>(); var previous = 0;
            for (var i = 0; i <= 6000; i++)
            {
                Time.time = 90f + i * .1f; Time.frameCount++;
                system.Idle(bot); system.SpawnTick(bot, new() { bot, external });
                if (bot.Player.Teleports > previous)
                {
                    times.Add(Time.time); previous = bot.Player.Teleports;
                    check(bot.Stuck.Recovery.Progress.Pending, "Gogi: every actual placement awaits travel confirmation");
                }
            }
            check(times.Count >= 3 && times.Count <= 6, "Gogi: persistent failure retries, with bounded frequency over ten minutes");
            check(times[1] - times[0] >= 60 && times[2] - times[1] >= 90, "idle and spawn share progressively longer backoff");
            check(!Log.Lines.Any(l => l.Contains("RESCUE VERIFY: confirmed")), "stationary Gogi is never declared recovered");
            check(Log.Lines.Any(l => l.Contains("retryIn=120s")), "repeated ineffective placements reach capped backoff");
            Console.WriteLine($"Gogi simulation ghost={ghost}: placement times {string.Join(", ", times.Select(t => t.ToString("F1")))} seconds");
        }

        foreach (var ghost in new[] { false, true })
        {
            Reset(); var system = new MovementSystem(); var bot = Bot(ghost);
            system.Rescue(bot, new(2, 0, 0));
            check(bot.Player.Teleports == 1 && bot.Stuck.Recovery.Progress.Pending, "placement is provisional in awake and Ghost modes");
            system.Rescue(bot, new(8, 0, 0));
            check(bot.Player.Teleports == 1, "a second rescue cannot bypass pending verification");
            Route(bot); Walk(system, bot);
            check(!bot.Stuck.Recovery.Progress.Tracking, "continuous objective travel and complete path confirm recovery");
            check(Log.Lines.Count(l => l.Contains("RESCUE VERIFY: confirmed")) == 1, "confirmation logs exactly once");
            check(NavMesh.PathCalls == 1, "confirmation needs only one bounded route query");
        }

        foreach (var scenario in new[] { "partial", "invalid", "teleports", "backwards", "objective-churn", "partial-endpoint" })
        {
            Reset(); var system = new MovementSystem(); var bot = Bot();
            system.Rescue(bot, new(2, 0, 0)); Route(bot, 10000);
            if (scenario == "partial") NavMesh.PathStatus = NavMeshPathStatus.PathPartial;
            if (scenario == "invalid") NavMesh.PathStatus = NavMeshPathStatus.PathInvalid;
            if (scenario == "partial-endpoint") bot.Movement.Path[1] = new(30, 0, 0);
            for (var i = 0; i < 320; i++)
            {
                Time.time += .1f;
                if (scenario == "objective-churn") bot.Objective.Location.Id++;
                bot.Bot.Position += new Vector3(scenario == "teleports" ? 6 : scenario == "backwards" ? -.2f : .2f, 0, 0);
                system.Verify(bot);
            }
            check(bot.Stuck.Recovery.Progress.Failures == 1, "reject false success: " + scenario);
            check(!Log.Lines.Any(l => l.Contains("RESCUE VERIFY: confirmed")), "no confirmation for " + scenario);
            check(NavMesh.PathCalls <= 7, "route checks remain throttled: " + scenario);
        }

        foreach (var mode in new[] { "inactive", "combat", "enemy", "loot", "finished", "extract", "door", "traversal" })
        {
            Reset(); var system = new MovementSystem(); var bot = Bot();
            system.Rescue(bot, new(2, 0, 0)); Route(bot);
            if (mode == "inactive") bot.IsActive = false;
            if (mode == "combat") bot.Bot.Memory.IsUnderFire = true;
            if (mode == "enemy") bot.Bot.Memory.GoalEnemy = new();
            if (mode == "loot") bot.Objective.Status = ObjectiveStatus.Looting;
            if (mode == "finished") bot.Objective.Status = ObjectiveStatus.Finished;
            if (mode == "extract") bot.Objective.Status = ObjectiveStatus.Extracting;
            if (mode == "door") bot.Movement.DoorInteractHoldUntil = 200;
            for (var i = 0; i < 1000; i++) { Time.time += .1f; bot.Bot.Position += new Vector3(.2f, 0, 0); system.Verify(bot, mode == "traversal"); }
            check(bot.Stuck.Recovery.Progress.Pending && bot.Stuck.Recovery.Progress.Failures == 0, "intentional pause never becomes failure: " + mode);
            check(!Log.Lines.Any(l => l.Contains("RESCUE VERIFY: confirmed")), "pause/native displacement is not objective progress: " + mode);
        }

        Reset();
        {
            var system = new MovementSystem(); var bot = Bot();
            system.Rescue(bot, new(2, 0, 0)); bot.Objective.Location = null;
            for (var i = 0; i < 320; i++) { Time.time += .1f; system.Verify(bot); }
            var progress = bot.Stuck.Recovery.Progress;
            check(progress.Failures == 1 && !progress.CanAttempt(Time.time), "no objective is an ineffective rescue");
            bot.Stuck.Recovery.Recovered(bot.Position); bot.Stuck.Recovery.Suspend();
            check(progress.Failures == 1 && !progress.CanAttempt(Time.time), "landing callbacks and native handoff cannot erase backoff");
            Route(bot); Walk(system, bot);
            check(progress.Failures == 0 && progress.CanAttempt(Time.time), "a natural resumption during cooldown clears failure history");
        }

        Reset();
        {
            var system = new MovementSystem(); var bot = Bot();
            system.Rescue(bot, new(2, 0, 0)); Route(bot, 500);
            bot.Objective.Location.Category = Orbit.Navigation.WaypointCategory.Exfil;
            bot.Movement.Target = new(40, 0, 0); bot.Movement.Path[1] = bot.Movement.Target;
            NavMesh.PathResult = (a, b) => b.x == 500 ? NavMeshPathStatus.PathPartial : NavMeshPathStatus.PathComplete;
            Walk(system, bot);
            check(!bot.Stuck.Recovery.Progress.Tracking && bot.Objective.Location.Position.x == 500, "complete extraction leg confirms travel without changing authorized exit");
        }

        Reset();
        {
            var system = new MovementSystem(); var bots = new List<Agent>();
            for (var i = 0; i < 64; i++)
            {
                var bot = Bot(); system.Rescue(bot, new(2, 0, 0)); Route(bot); bots.Add(bot);
            }
            for (var tick = 0; tick < 20; tick++)
            {
                Time.time += .1f;
                var before = NavMesh.PathCalls;
                foreach (var bot in bots) { bot.Bot.Position += new Vector3(.2f, 0, 0); system.Verify(bot); }
                check(NavMesh.PathCalls - before <= 32, "many simultaneous confirmations share the rescue query budget");
            }
            check(bots.All(b => !b.Stuck.Recovery.Progress.Tracking), "budget delays confirmations without losing them");
        }

        Reset();
        {
            var system = new MovementSystem(); var bot = Bot();
            system._humanPlayers.Add(Bot().Player); system._humanPlayers[0].Owner.Position = new(100, 0, 100);
            MovementSystem.SourceSafe = false; system.NearbyOnly(bot);
            check(bot.Player.Teleports == 0, "visible source still forbids teleport");
            MovementSystem.SourceSafe = true; Physics.Blocked = false;
            for (var i = 0; i < 10; i++) { Time.time += .25f; system.NearbyOnly(bot); }
            check(bot.Player.Teleports == 0, "visible destinations still forbid teleport");
        }
    }
}
