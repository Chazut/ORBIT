using EFT;
using Orbit.Systems;
using UnityEngine;
using UnityEngine.AI;

internal static class HuntProgressTests
{
    private static BotOwner Hunter(NativeGhostSystem system)
    {
        var bot = new BotOwner();
        bot.Profile.Info.Settings.Role = (WildSpawnType)1170;
        bot.Brain.LastDecision = (BotLogicDecision)9001;
        bot.Brain.Agent._strategy = new BaseBrain { _owner = bot };
        bot.Hunt = new() { botOwner = bot, active = true };
        system.Add(bot);
        bot.gameObject.activeSelf = false;
        return bot;
    }

    private static void Tick(NativeGhostSystem system, BotOwner bot)
    {
        Time.deltaTime = .1f;
        Time.time += .1f;
        Time.frameCount++;
        system.Move(bot);
    }

    internal static void Run(Action<bool, string> check, Func<NativeGhostSystem> setup)
    {
        new Orbit.Patches.NativeGhostMoveOrderPatch().Enable();
        // Raid267: far-away hunt destinations change while the leader cannot take the first step.
        foreach (var failure in new[] { "edge", "invalid", "partial" })
        {
            var system = setup(); var bot = Hunter(system);
            Physics.SweepBlocked = true;
            if (failure == "edge") NavMesh.Edge = (a, b) => true;
            else NavMesh.Planner = (a, b) => failure == "invalid"
                ? (NavMeshPathStatus.PathInvalid, []) : (NavMeshPathStatus.PathPartial, [a, a]);
            for (var i = 0; i < 950 && system.WakeReason(bot) == null; i++)
            {
                if (i % 150 == 0)
                {
                    AICoreActionResult<BotLogicDecision, CoreActionResultParams>? next = new()
                    { Action = (BotLogicDecision)(i % 300 == 0 ? 9001 : 9002) };
                    NativeGhostSystem.GuardDecision(bot.Brain.Agent._strategy, ref next);
                    bot.Mover.GoToPoint(new(200, 0, 10 + i), true, .5f);
                }
                Tick(system, bot);
                if (i < 850) check(system.WakeReason(bot) == null, "local recovery gets time before physical fallback: " + failure);
            }
            check(system.WakeReason(bot)?.Contains("hunt movement stalled") == true, "changing goals cannot hide stationary hunt: " + failure);
            check(bot.Position == default && bot.Mover.ActualPathController.Completions == 0, "no teleport or fake arrival: " + failure);
            check(bot.Hunt.active && bot.Brain.LastDecision.HasValue, "native hunt retained for physical recovery: " + failure);
            var capture = Environment.GetEnvironmentVariable("ORBIT_HUNT_TEST_LOG");
            if (!string.IsNullOrEmpty(capture)) File.AppendAllLines(capture, Log.Messages);
        }

        foreach (var wait in new[] { "pause", "fight", "no-order", "guard", "speed-zero" })
        {
            var system = setup(); var bot = Hunter(system);
            NavMesh.Edge = (a, b) => true; Physics.SweepBlocked = true;
            bot.Mover.GoToPoint(new(200, 0, 0), true, .5f);
            for (var i = 0; i < 500; i++) Tick(system, bot);
            if (wait == "pause") { bot.Mover.Pause = true; bot.Mover.RemainPause = 500; }
            if (wait == "fight") system.Pin(bot, Time.time + 500);
            if (wait == "no-order") NativeGhostSystem.CancelMoveOrder(bot.Mover);
            if (wait == "speed-zero") { bot.Mover.Sprinting = false; bot.Mover.DestMoveSpeed = 0; }
            if (wait == "guard")
            {
                AICoreActionResult<BotLogicDecision, CoreActionResultParams>? next = new() { Action = (BotLogicDecision)9003 };
                NativeGhostSystem.GuardDecision(bot.Brain.Agent._strategy, ref next);
                bot.Mover.GoToPoint(new(200, 0, 1), true, .5f);
            }
            for (var i = 0; i < 2000; i++) Tick(system, bot);
            check(system.WakeReason(bot) == null, "legitimate wait does not consume stuck budget: " + wait);
            bot.Mover.Pause = false; bot.Mover.RemainPause = 0; bot.Mover.DestMoveSpeed = 1;
            system.Pin(bot, 0);
            AICoreActionResult<BotLogicDecision, CoreActionResultParams>? resume = new() { Action = (BotLogicDecision)9001 };
            NativeGhostSystem.GuardDecision(bot.Brain.Agent._strategy, ref resume);
            bot.Mover.GoToPoint(new(200, 0, 2), true, .5f);
            for (var i = 0; i < 450; i++) Tick(system, bot);
            check(system.WakeReason(bot)?.Contains("hunt movement stalled") == true, "stalled travel resumes its budget: " + wait);
        }

        {
            var system = setup(); var bot = Hunter(system);
            for (var i = 0; i < 2400; i++)
            {
                if (i % 150 == 0) bot.Mover.GoToPoint(new(500, 0, 10 + i / 150), true, .5f);
                Tick(system, bot);
            }
            check(bot.Position.x > 100 && system.WakeReason(bot) == null, "moving hunter can follow changing goals indefinitely");
        }

        {
            var system = setup(); var bot = Hunter(system);
            NavMesh.Edge = (a, b) => Time.time < 40f; Physics.SweepBlocked = true;
            bot.Mover.GoToPoint(new(200, 0, 0), true, .5f);
            for (var i = 0; i < 1600; i++) Tick(system, bot);
            check(bot.Position.x > 10 && system.WakeReason(bot) == null, "real walking after temporary obstruction cancels fallback");
        }

        foreach (var progress in new[] { "none", "offset-only", "offset-and-return", "walk", "healthy" })
        {
            setup();
            var tracker = new NativeGhostHuntProgress(default);
            var position = default(Vector3);
            var expired = false;
            for (var i = 0; i < 1000; i++)
            {
                Time.time += .1f; Time.deltaTime = .1f;
                expired |= tracker.Update(true, progress != "healthy");
                if (progress == "offset-only") position += new Vector3(.1f, 0, 0);
                if (progress == "offset-and-return")
                {
                    // Rescue moves away; validated walking returns to the same obstruction.
                    tracker.Walked(new(1, 0, 0), default);
                }
                if (progress == "walk")
                {
                    var next = position + new Vector3(.15f, 0, 0);
                    tracker.Walked(position, next); position = next;
                }
            }
            check(expired == (progress is "none" or "offset-only" or "offset-and-return"), "only genuine progress resets hunt watchdog: " + progress);
        }

        {
            setup(); var tracker = new NativeGhostHuntProgress(default);
            for (var i = 0; i < 800; i++) { Time.time += .1f; tracker.Update(true, true); }
            tracker.Suspend();
            Time.time += 500;
            check(!tracker.Update(true, true), "suspension never bills elapsed idle time");
            for (var i = 0; i < 105; i++) { Time.time += .1f; tracker.Update(true, true); }
            Time.time += .1f;
            check(tracker.Update(true, true), "suspension retains failed travel budget");
        }

        {
            setup();
            var doors = new DoorSystem();
            var system = new NativeGhostSystem(doors); var bot = Hunter(system);
            NavMesh.Edge = (a, b) => true; Physics.SweepBlocked = true;
            bot.Mover.GoToPoint(new(200, 0, 0), true, .5f);
            for (var i = 0; i < 860; i++) Tick(system, bot);
            var door = new EFT.Interactive.Door { DoorState = EFT.Interactive.EDoorState.Shut };
            doors.Doors = [door];
            check(NativeGhostSystem.HandleDoorOperation(bot.DoorOpener, door, false, out var waiting) && waiting, "native door wait starts");
            for (var i = 0; i < 100; i++) Tick(system, bot);
            check(system.WakeReason(bot) == null, "opening a door does not exhaust almost-used hunt budget");
            door.DoorState = EFT.Interactive.EDoorState.Open; door.CurrentAngle = 90;
            for (var i = 0; i < 60; i++) Tick(system, bot);
            check(system.WakeReason(bot)?.Contains("hunt movement stalled") == true, "hunt budget resumes after door opens");
        }

        {
            var system = setup(); var bot = Hunter(system);
            NavMesh.Edge = (a, b) => true; Physics.SweepBlocked = true;
            bot.Mover.GoToPoint(new(200, 0, 0), true, .5f);
            for (var i = 0; i < 500; i++) Tick(system, bot);
            check(system.Investigate([bot], new(150, 0, 0)), "native hearing detour starts");
            for (var i = 0; i < 800; i++) Tick(system, bot);
            check(system.IsInvestigating(bot) && system.WakeReason(bot) == null, "hearing detour does not consume native hunt budget");
            for (var i = 0; i < 550; i++) Tick(system, bot);
            check(!system.IsInvestigating(bot) && system.WakeReason(bot)?.Contains("hunt movement stalled") == true,
                "native hunt resumes its stalled budget after failed hearing detour");
        }

        {
            setup(); var tracker = new NativeGhostHuntProgress(default);
            for (var i = 0; i < 1000; i++) tracker.Update(true, false);
            var before = GC.GetAllocatedBytesForCurrentThread(); var queries = NavMesh.Queries;
            for (var i = 0; i < 10000; i++) { tracker.Update(true, false); tracker.Walked(default, default); }
            check(before == GC.GetAllocatedBytesForCurrentThread() && queries == NavMesh.Queries,
                "hunt watchdog allocates nothing and issues no navigation queries per tick");
        }
    }
}
