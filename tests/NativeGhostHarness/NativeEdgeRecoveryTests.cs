using EFT;
using Orbit.Systems;
using UnityEngine;
using UnityEngine.AI;

internal static class NativeEdgeRecoveryTests
{
    private static void Advance()
    {
        Time.time += 0.1f;
        Time.deltaTime = 0.1f;
        Time.frameCount++;
    }

    private static BotOwner Hunter(NativeGhostSystem system)
    {
        var bot = new BotOwner();
        bot.Profile.Info.Settings.Role = WildSpawnType.pmcBot;
        bot.Brain.LastDecision = (BotLogicDecision)9002;
        bot.Brain.Agent._strategy = new BaseBrain { _owner = bot };
        bot.BotFollower.BossToFollow = new() { Position = new(24, 0, 0) };
        bot.Hunt = new()
        {
            botOwner = bot, active = true, shouldRegroup = true, isRegrouping = true,
            regroupPoint = new(24, 0, 0), NextRegroupPoint = new(24, 0, 0),
        };
        system.Add(bot);
        bot.gameObject.activeSelf = false;
        bot.Mover.GoToPoint(bot.Hunt.regroupPoint, true, 0.5f);
        return bot;
    }

    internal static void Run(Action<bool, string> check, Func<NativeGhostSystem> setup)
    {
        // A narrow safe landing exists by the failed segment. Metre-spaced radial jumps are
        // obstructed. The native route remains complete but its first step fails the edge check.
        var system = setup();
        var bot = Hunter(system);
        NavMesh.Edge = (a, b) => a.x < 0.15f && b.x > a.x;
        Physics.SweepTest = (a, b) => Vector3.Distance(a, b) >= 0.5f;
        var waiting = true;
        for (var i = 0; i < 900 && waiting; i++)
        {
            Advance();
            if (i % 30 == 0)
            {
                if (Vector3.Distance(bot.Position, bot.Hunt.regroupPoint) < 1f
                    || Vector3.Distance(bot.Position, bot.BotFollower.BossToFollow.Position) < 10f)
                    bot.Hunt.isRegrouping = false;
                bot.Mover.GoToPoint(bot.Hunt.regroupPoint, true, 0.5f);
                waiting = bot.Hunt.isRegrouping;
            }
            system.Move(bot);
        }
        check(!waiting && bot.Position.x > 14f, "fine safe landing releases native regroup after real Ghost movement");
        check(!bot.gameObject.activeSelf && system.WakeReason(bot) == null, "edge recovery stays Ghost");
        check(bot.Hunt.shouldRegroup && bot.Hunt.regroupPoint == new Vector3(24, 0, 0), "edge recovery preserves the author's goal and wait policy");
        check(Log.Messages.Any(x => x.Contains("probe=edge")), "targeted landing has a distinct diagnostic");

        // Raid 119: several small seams are crossed on one native order. The third blockage
        // is beyond the first rescue radius, but before the former eleven-metre reset threshold.
        system = setup(); bot = Hunter(system);
        NavMesh.Edge = (a, b) => new[] { 0f, 4.5f, 9f }.Any(x => a.x >= x && a.x < x + 0.15f && b.x > a.x);
        Physics.SweepTest = (a, b) => Vector3.Distance(a, b) >= 0.5f;
        for (var i = 0; i < 2400 && bot.Position.x < 20; i++) { Advance(); system.Move(bot); }
        check(bot.Position.x > 20f, "walking between nearby seams permits a fresh local recovery before eleven metres");
        check(!bot.gameObject.activeSelf && system.WakeReason(bot) == null, "successive seams stay Ghost");
        var recoveryCapture = Environment.GetEnvironmentVariable("ORBIT_RECOVERY_TEST_LOG");
        if (!string.IsNullOrEmpty(recoveryCapture)) File.AppendAllLines(recoveryCapture, Log.Messages);

        foreach (var hazard in new[] { "wall", "occupied", "danger", "bad-start" })
        {
            system = setup(); bot = Hunter(system);
            NavMesh.Edge = (a, b) => hazard == "bad-start" || a.x < 0.15f && b.x > a.x;
            Physics.SweepBlocked = hazard == "wall";
            Physics.CapsuleBlocked = hazard == "occupied";
            Orbit.Navigation.DangerZones.Inside = hazard == "danger";
            for (var i = 0; i < 900; i++) { Advance(); system.Move(bot); }
            check(bot.Position.sqrMagnitude == 0 && bot.Hunt.isRegrouping, "fine recovery cannot cross " + hazard);
            check(!bot.gameObject.activeSelf && system.WakeReason(bot) == null, "unsafe recovery leaves group asleep: " + hazard);
        }

        system = setup(); bot = Hunter(system);
        NavMesh.Edge = (a, b) => true;
        Physics.SweepBlocked = true;
        NavMesh.Queries = 0;
        for (var i = 0; i < 600; i++)
        {
            Advance();
            if (i % 30 == 0) bot.Mover.GoToPoint(bot.Hunt.regroupPoint, true, 0.5f);
            system.Move(bot);
        }
        check(NavMesh.Queries <= 18, "unchanged blocked route backs off despite repeated native orders");
        Console.WriteLine($"Repeated blocked route: {NavMesh.Queries} path queries in 60s, native order reissued every 3s.");
        check(Log.Messages.Any(x => x.Contains("reason=unchanged-point")), "regroup rejection identifies unchanged candidate");
        var capture = Environment.GetEnvironmentVariable("ORBIT_EDGE_TEST_LOG");
        if (!string.IsNullOrEmpty(capture)) File.AppendAllLines(capture, Log.Messages);
        var before = NavMesh.Queries;
        bot.Mover.GoToPoint(new(0, 0, 20), true, 0.5f);
        check(NavMesh.Queries > before, "a genuinely new goal bypasses old retry backoff");

        system = setup(); bot = Hunter(system);
        NavMesh.Edge = (a, b) => true;
        Physics.SweepBlocked = true;
        for (var i = 0; i < 600; i++) { Advance(); system.Move(bot); }
        NavMesh.Edge = null; Physics.SweepBlocked = false;
        for (var i = 0; i < 600 && bot.Position.x < 14; i++) { Advance(); system.Move(bot); }
        check(bot.Position.x > 14, "bounded backoff retries successfully after obstacle changes");

        // Fine landings must obey exactly the same safety gates as larger corrections.
        foreach (var hazard in new[] { "door", "human", "visible", "awake-bot", "sleeping-bot", "height", "far-sample", "nan" })
        {
            system = setup(); bot = Hunter(system);
            var doors = new DoorSystem();
            var nav = new NativeGhostNavigation(bot, doors);
            nav.Request(new(24, 0, 0), 0.5f);
            NavMesh.Edge = (a, b) => a.x < 0.15f && b.x > a.x;
            if (hazard == "door") doors.Doors = [new() { DoorState = EFT.Interactive.EDoorState.Locked,
                Collider = new() { bounds = new() { ContainsPoint = true } } }];
            if (hazard is "human" or "visible" or "awake-bot" or "sleeping-bot")
            {
                var other = new Player { IsAI = hazard.Contains("bot") };
                other.Transform.position = hazard == "visible" ? new(200, 0, 0) : new(0, 0, 1);
                other.PlayerBones.Head.Original.position = other.Transform.position + Vector3.up;
                other.gameObject.activeSelf = hazard != "sleeping-bot";
                Comfort.Common.Singleton<GameWorld>.Instance.AllAlivePlayersList.Add(other);
                if (hazard == "visible") Physics.Occluded = (a, b) => false;
            }
            NavMesh.Sampler = hazard switch
            {
                "height" => p => p + new Vector3(0, 2, 0),
                "far-sample" => p => new(20, 0, 0),
                "nan" => p => new(float.NaN, 0, 0),
                // In this fixture only short landings are valid; larger alternatives cannot
                // escape the nearby sleeping bot by jumping farther away.
                "sleeping-bot" => p => p.magnitude < 1f ? p : null,
                _ => null,
            };
            for (var i = 0; i < 700; i++)
            {
                Advance();
                if (bot.Mover.ActualPathController.HavePath)
                    nav.Blocked("navmesh-edge", new(0.1f, 0, 0), new(1, 0, 0));
                nav.Update();
            }
            check(bot.Position.sqrMagnitude == 0, "fine landing preserves safety: " + hazard);
            check(bot.Hunt.regroupPoint == new Vector3(24, 0, 0) && bot.Hunt.isRegrouping, "safety refusal keeps native regroup: " + hazard);
        }

        // The previously rejected fine candidate can be reconsidered after a physical obstacle
        // disappears, even if every coarse landing is still unsafe.
        system = setup(); bot = Hunter(system);
        NavMesh.Edge = (a, b) => a.x < 0.15f && b.x > a.x;
        Physics.SweepTest = (a, b) => Time.time < 30f || Vector3.Distance(a, b) >= 0.5f;
        for (var i = 0; i < 300; i++) { Advance(); system.Move(bot); }
        check(bot.Position.sqrMagnitude == 0, "dynamic obstacle blocks every early edge correction");
        for (var i = 0; i < 1800 && bot.Position.x < 14; i++) { Advance(); system.Move(bot); }
        check(bot.Position.x > 14, "fine candidate is retried after dynamic obstacle changes");

        system = setup(); bot = Hunter(system);
        var healthy = new NativeGhostNavigation(bot, new DoorSystem());
        healthy.Request(new(24, 0, 0), 0.5f);
        for (var i = 0; i < 20000; i++) healthy.Update();
        var queries = NavMesh.Queries;
        var allocated = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 10000; i++) { healthy.Update(); healthy.Walked(bot.Position, bot.Position); }
        allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
        Console.WriteLine($"Healthy native navigation: {allocated} bytes, {NavMesh.Queries - queries} queries for 10000 updates.");
        check(allocated == 0 && NavMesh.Queries == queries, "healthy route adds no allocations or path queries in 10000 updates");
    }
}
