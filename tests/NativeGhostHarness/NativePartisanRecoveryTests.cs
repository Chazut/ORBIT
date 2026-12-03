using EFT;
using Orbit.Systems;
using UnityEngine;
using UnityEngine.AI;

internal static class NativePartisanRecoveryTests
{
    private static void Advance(float seconds = 0.1f)
    {
        Time.time += seconds;
        Time.deltaTime = 0.1f;
        Time.frameCount++;
    }

    private static BotOwner Partisan(NativeGhostSystem system)
    {
        var bot = new BotOwner();
        bot.Profile.Info.Settings.Role = WildSpawnType.bossPartisan;
        bot.Boss.BossLogic = new BossPartisan();
        var layer = new PartisanPlantingTargetManyLayer { _owner = bot };
        bot.Brain.Agent._strategy = new BaseBrain { _owner = bot, CurLayerInfo = layer };
        bot.Brain.LastDecision = layer.GetDecision().Action;
        NavMesh.Planner = (from, to) => to == bot.Covers.Point.Position
            ? (NavMeshPathStatus.PathInvalid, []) : (NavMeshPathStatus.PathComplete, [from, to]);
        system.Add(bot);
        bot.gameObject.activeSelf = false;
        bot.Mover.GoToPoint(bot.Memory.CurCustomCoverPoint);
        return bot;
    }

    internal static void Run(Action<bool, string> check, Func<NativeGhostSystem> setup)
    {
        var system = setup();
        var bot = Partisan(system);
        var layer = (PartisanPlantingTargetManyLayer)bot.Brain.BaseBrain.CurLayerInfo;
        var badCover = bot.Memory.CurCustomCoverPoint;
        var mine = bot.MinesData.Active;
        check(layer.EndGoToCoverPointTactical().Reason == "continue", "native Partizan waits indefinitely for unreachable cover");
        var selectedMineRoute = false;
        for (var i = 0; i < 1000 && bot.Position.x < 18; i++)
        {
            Advance();
            system.Move(bot);
            if (NativeGhostSystem.ScheduleBrain(bot.Brain.Agent, out var skip) && !skip
                && bot.Brain.LastDecision == BotLogicDecision.goToCoverPointTactical
                && layer.EndGoToCoverPointTactical().Reason != "continue")
            {
                check(Time.time >= 45f, "invalid cover is retained for the recovery window");
                AICoreActionResult<BotLogicDecision, CoreActionResultParams>? next = layer.GetDecision();
                NativeGhostSystem.GuardDecision(bot.Brain.BaseBrain, ref next);
                check(next?.Action == BotLogicDecision.goToPointTactical, "original Partizan decision skips visited bad cover and selects mine approach");
                bot.Brain.LastDecision = next.Value.Action;
                bot.Mover.GoToPoint(bot.GoToSomePointData.Point, true, 0.5f);
                selectedMineRoute = true;
            }
        }
        check(selectedMineRoute && bot.Position.x > 18, "Partizan leaves invalid cover loop and walks native mine route in Ghost");
        check(layer._cachePoints.Contains(badCover) && ReferenceEquals(bot.MinesData.Active, mine), "visited cover history and active mine preserved");
        check(!bot.MinesData.Planting && !bot.gameObject.activeSelf && system.WakeReason(bot) == null, "cover recovery neither plants nor wakes");
        check(Log.Messages.Count(m => m.Contains("partisan cover retry:")) == 1, "one diagnostic per invalid cover release");
        var capture = Environment.GetEnvironmentVariable("ORBIT_RECOVERY_TEST_LOG");
        if (!string.IsNullOrEmpty(capture)) File.AppendAllLines(capture, Log.Messages);

        foreach (var guard in new[] { "awake", "dead", "inactive", "other-role", "other-layer", "combat-decision", "pin", "pause",
            "cover-replaced", "cache-replaced", "unvisited", "different-order", "in-cover", "under-fire", "visible-enemy", "near-enemy",
            "planting", "prewarm", "reload", "path-repaired", "partial-path", "has-path", "budget" })
        {
            system = setup(); bot = Partisan(system);
            layer = (PartisanPlantingTargetManyLayer)bot.Brain.BaseBrain.CurLayerInfo;
            badCover = bot.Memory.CurCustomCoverPoint;
            Physics.CapsuleBlocked = true;
            var nav = new NativeGhostNavigation(bot, new DoorSystem());
            nav.Request(badCover.Position, 0.5f);
            for (var i = 0; i < 460; i++) { Advance(); nav.Update(); }
            check(nav.PersistentlyInvalid, "fixture has persistent invalid cover: " + guard);
            switch (guard)
            {
                case "awake": bot.gameObject.activeSelf = true; break;
                case "dead": bot.IsDead = true; break;
                case "inactive": bot.BotState = (EBotState)99; break;
                case "other-role": bot.Profile.Info.Settings.Role = WildSpawnType.assault; break;
                case "other-layer": bot.Brain.BaseBrain.CurLayerInfo = new PartisanFightLayer(); break;
                case "combat-decision": bot.Brain.LastDecision = BotLogicDecision.shootFromPlace; break;
                case "pin": system.Pin(bot, 100); break;
                case "pause": bot.Mover.Pause = true; bot.Mover.RemainPause = 100; break;
                case "cover-replaced": bot.Memory.CurCustomCoverPoint = new() { Position=badCover.Position }; break;
                case "cache-replaced": layer._cachePoint = new() { Position=badCover.Position }; break;
                case "unvisited": layer._cachePoints.Clear(); break;
                case "different-order": badCover.Position = new(99,0,0); break;
                case "in-cover": bot.Memory.IsInCover = true; break;
                case "under-fire": bot.Memory.IsUnderFire = true; break;
                case "visible-enemy": bot.Memory.GoalEnemy = new() { IsVisible=true }; break;
                case "near-enemy": bot.Memory.GoalEnemy = new(); break;
                case "planting": bot.MinesData.Planting = true; break;
                case "prewarm": ((BossPartisan)bot.Boss.BossLogic)._listOfPrewarms.Add(new()); break;
                case "reload": bot.WeaponManager.Reload.Reloading = true; break;
                case "path-repaired": NavMesh.Planner = null; break;
                case "partial-path": NavMesh.Planner = (a,b) => (NavMeshPathStatus.PathPartial, [a, b]); break;
                case "has-path": bot.Mover.ActualPathController.SetPath(bot, default, new(15,0,0)); break;
                case "budget": for (var i=0; i<4; i++) NativeGhostNavigation.TakeQuery(); break;
            }
            var cache = layer._cachePoint;
            var current = bot.Memory.CurCustomCoverPoint;
            check(!NativeGhostPartisan.ReleaseInvalidCover(bot, nav), "cover retry respects " + guard);
            check(ReferenceEquals(cache, layer._cachePoint) && ReferenceEquals(current, bot.Memory.CurCustomCoverPoint),
                "cover retry preserves native state: " + guard);
            if (guard == "path-repaired")
            {
                var queries = NavMesh.Queries;
                for (var i = 0; i < 20; i++) NativeGhostPartisan.ReleaseInvalidCover(bot, nav);
                check(NavMesh.Queries == queries, "repaired path is not rechecked every brain tick");
                Advance(); nav.Update();
                check(bot.Mover.ActualPathController.HavePath, "repaired path resumes without waiting out old backoff");
            }
        }

        // Distant tracking memory is compatible with peaceful mine approach, unlike combat.
        system = setup(); bot = Partisan(system);
        var retry = new NativeGhostNavigation(bot, new DoorSystem());
        retry.Request(bot.Memory.CurCustomCoverPoint.Position, 0.5f);
        Physics.CapsuleBlocked = true;
        for (var i = 0; i < 460; i++) { Advance(); retry.Update(); }
        bot.Memory.GoalEnemy = new() { CurrPosition = new(300,0,0) };
        bot.Memory.GoalEnemy.Person.Transform.position = new(300,0,0);
        var memory = bot.Memory.GoalEnemy;
        check(NativeGhostPartisan.ReleaseInvalidCover(bot, retry), "distant native quarry memory allows cover retry");
        check(ReferenceEquals(memory, bot.Memory.GoalEnemy), "cover retry never clears enemy memory");

        system = setup(); bot = Partisan(system);
        Physics.CapsuleBlocked = true;
        retry = new NativeGhostNavigation(bot, new DoorSystem());
        NavMesh.Queries = 0;
        for (var i = 0; i < 1200; i++)
        {
            Advance();
            retry.Request(bot.Covers.Point.Position, 0.5f);
        }
        check(NavMesh.Queries <= 18, "unchanged invalid path backs off even if reissued every frame");
        Console.WriteLine($"Invalid native path: {NavMesh.Queries} queries in 120s.");
        var before = NavMesh.Queries;
        retry.Request(new(20,0,0), 0.5f);
        check(NavMesh.Queries > before, "new native goal bypasses invalid path backoff");
        for (var i=0; i<20000; i++) NativeGhostPartisan.ReleaseInvalidCover(bot, retry);
        before = NavMesh.Queries;
        var allocated = GC.GetAllocatedBytesForCurrentThread();
        for (var i=0; i<10000; i++) NativeGhostPartisan.ReleaseInvalidCover(bot, retry);
        allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
        check(allocated == 0 && NavMesh.Queries == before, "healthy Partizan recovery guard adds no allocation or query in 10000 calls");
        Console.WriteLine($"Healthy Partizan recovery guard: {allocated} bytes, {NavMesh.Queries - before} queries for 10000 calls.");
    }
}
