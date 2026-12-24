using EFT;
using Orbit.Systems;
using UnityEngine;
using UnityEngine.AI;

internal static class NativeOrderControllerTests
{
    private static void Advance() { Time.time += .1f; Time.deltaTime = .1f; Time.frameCount++; }
    private static BotOwner Sleep(NativeGhostSystem system)
    {
        var bot = new BotOwner();
        bot.Profile.Info.Settings.Role = WildSpawnType.assault;
        bot.Brain.LastDecision = BotLogicDecision.simplePatrol;
        bot.Brain.Agent._strategy = new BaseBrain { _owner = bot };
        system.Add(bot); bot.gameObject.activeSelf = false;
        return bot;
    }

    internal static void Run(Action<bool, string> check, Func<NativeGhostSystem> setup)
    {
        foreach (var kind in new[] { "point", "cover", "way", "zigzag", "mixed" })
        {
            var system = setup(); var bot = Sleep(system);
            var target = new Vector3(5.4f, 0, 0);
            NavMesh.Edge = (a, b) => a.x < .15f && b.x > a.x;
            Physics.SweepTest = (a, b) => Vector3.Distance(a, b) >= .5f;
            for (var i = 0; i < 1200; i++)
            {
                Advance();
                if (i % 26 == 0)
                {
                    var order = kind == "mixed" ? (i % 52 == 0 ? "way" : "point") : kind;
                    switch (order)
                    {
                        case "point": bot.Mover.GoToPoint(target, false, .5f); break;
                        case "cover": bot.Mover.GoToPoint(new CustomNavigationPoint { Position = target }, false, false); break;
                        case "way": bot.Mover.GoToByWay([bot.Position, target], .5f); break;
                        case "zigzag": BotRun.CalcPathToMoveZigZagAndGo(target, bot, EZigZAgType.allSteps); break;
                    }
                }
                system.Move(bot);
            }
            Console.WriteLine($"Repeated {kind}: position={bot.Position.x:F2}, rescues={Log.Messages.Count(x => x.Contains("relocated in Ghost"))}");
            check(bot.Position.x > 4.9f, "raid121 repeated " + kind + " cannot starve local recovery");
            check(!bot.gameObject.activeSelf && system.WakeReason(bot) == null, "repeated " + kind + " stays Ghost");
        }

        // Replacing a path with a stale first corner could send an already moving bot back.
        {
            var system = setup(); var bot = Sleep(system);
            var target = new Vector3(20, 0, 0);
            bot.Mover.GoToByWay([bot.Position, new(5, 0, 0), target], .5f);
            for (var i = 0; i < 50; i++) { Advance(); system.Move(bot); }
            var path = bot.Mover.ActualPathController.CurPath;
            var position = bot.Position;
            var queries = NavMesh.Queries;
            bot.Mover.GoToByWay([default, new(5, 0, 0), target], .2f);
            check(ReferenceEquals(path, bot.Mover.ActualPathController.CurPath), "same goal preserves exact path and corner cursor");
            check(NavMesh.Queries == queries, "healthy duplicate does not recalculate");
            Advance(); system.Move(bot);
            check(bot.Position.x > position.x, "stale way refresh cannot make a walking bot backtrack");
            check(bot.Mover.ActualPathController.ReachDist <= .2f, "reach updates apply without replacing path");
            bot.Mover.GoToByWay([bot.Position, new(0, 0, 20)], .5f);
            check(!ReferenceEquals(path, bot.Mover.ActualPathController.CurPath), "genuinely changed waypoint goal replaces path");
        }

        foreach (var kind in new[] { "point", "way", "zigzag", "mixed-radius" })
        {
            var system = setup(); var bot = Sleep(system);
            var target = new Vector3(20, 0, 0);
            NavMesh.Planner = (a, b) => (NavMeshPathStatus.PathInvalid, []);
            NavMesh.Edge = (a, b) => true;
            Physics.SweepBlocked = true;
            for (var i = 0; i < 1100; i++)
            {
                Advance();
                if (i % 26 == 0)
                {
                    if (kind == "way") bot.Mover.GoToByWay([bot.Position, target], .5f);
                    else if (kind == "zigzag") BotRun.CalcPathToMoveZigZagAndGo(target, bot, EZigZAgType.allSteps);
                    else bot.Mover.GoToPoint(target, false, kind == "mixed-radius" && i % 52 == 0 ? .2f : .5f);
                }
                system.Move(bot);
            }
            check(Log.Messages.Count(x => x.Contains("native order failed:")) == 1, "bounded failure for repeated " + kind);
            check(NavMesh.Queries <= 15, "bounded path queries for repeated " + kind);
            var queries = NavMesh.Queries;
            for (var i = 0; i < 100; i++)
            {
                Advance();
                bot.Mover.GoToByWay([bot.Position, target], .5f);
                check(bot.Mover.GoToPoint(target, false, .5f) == NavMeshPathStatus.PathInvalid,
                    "failure is returned to native callers despite way refresh: " + kind);
                system.Move(bot);
            }
            check(NavMesh.Queries == queries && bot.Position == default, "failed goal remains quiet without false arrival: " + kind);
            NavMesh.Edge = null; Physics.SweepBlocked = false; NavMesh.Planner = null;
            for (var i = 0; i < 500; i++) { Advance(); system.Move(bot); }
            check(bot.Position.x > 4, "retained failed goal retries after geometry changes: " + kind);
            check(system.WakeReason(bot) == null, "failure never fabricates a wake: " + kind);
        }

        foreach (var mode in new[] { "fight", "pause" })
        {
            var system = setup(); var bot = Sleep(system);
            NavMesh.Planner = (a, b) => (NavMeshPathStatus.PathInvalid, []);
            Physics.SweepBlocked = true;
            bot.Mover.GoToPoint(new(20, 0, 0), false, .5f);
            if (mode == "fight") system.Pin(bot, 250);
            else { bot.Mover.Pause = true; bot.Mover.RemainPause = 250; }
            for (var i = 0; i < 2000; i++)
            {
                Advance(); bot.Mover.GoToByWay([default, new(20, 0, 0)], .5f); system.Move(bot);
            }
            check(!Log.Messages.Any(x => x.Contains("native order failed:")), "suspended time cannot fail order: " + mode);
            check(bot.Position == default && NavMesh.Queries == 1, "suspended order has no movement or retries: " + mode);
        }
        TestPatrolFailure(check, setup);
    }

    private static void Patrol(BotOwner bot)
    {
        var patrol = bot.PatrollingData;
        patrol.Status = PatrolStatus.go;
        patrol.CurTargetPoint = new(20, 0, 0);
        patrol.CurPatrolPoint = new() { Position = patrol.CurTargetPoint, TargetPoint = new() { Position = patrol.CurTargetPoint } };
        patrol.PointControl.Way.PatrolType = PatrolType.patrolling;
        patrol.PatrolMove = new PatrolMoveSimple(bot);
        patrol.PointChooser = new PatrolPointChooserByData { Alternative = new() { TargetPoint = new() { Position = new(0, 0, 20) } } };
        patrol.PointControl.OnSetTarget = next =>
        {
            patrol.CurTargetPoint = next.Position;
            patrol.CurPatrolPoint = new() { Position = next.Position, TargetPoint = next.TargetPoint };
            bot.Mover.GoToPoint(next.Position, false, .5f);
        };
    }

    private static void TestPatrolFailure(Action<bool, string> check, Func<NativeGhostSystem> setup)
    {
        {
            var system = setup(); var bot = Sleep(system); Patrol(bot);
            Physics.SweepBlocked = true;
            NavMesh.Edge = (a, b) => b.x > a.x;
            for (var i = 0; i < 1100; i++)
            {
                Advance();
                if (i % 26 == 0) BotRun.CalcPathToMoveZigZagAndGo(bot.PatrollingData.CurTargetPoint, bot, EZigZAgType.allSteps);
                system.Move(bot);
            }
            Console.WriteLine($"Patrol retry: choices={bot.PatrollingData.PointChooser.Selections}, sets={bot.PatrollingData.PointControl.SetTargets}, position={bot.Position}, wake={system.WakeReason(bot)}");
            Console.WriteLine(string.Join("\n", Log.Messages.Where(x => x.Contains("failed:") || x.Contains("patrol retry") || x.Contains("fallback") || x.Contains("route status"))));
            check(bot.PatrollingData.PointChooser.Selections == 1 && bot.PatrollingData.PointControl.SetTargets == 1,
                "blocked leader requests one replacement from its own patrol chooser");
            check(bot.Position.z > 5 && bot.Position.x == 0, "leader physically follows new reachable native point");
            check(bot.PatrollingData.Arrivals == 0 && bot.PatrollingData._comeTime == 0, "replacement never fabricates arrival or stay timers");
            check(system.WakeReason(bot) == null, "leader handoff stays Ghost");
        }

        foreach (var guard in new[] { "stay", "pause-status", "reserved", "follower", "sniper", "custom-move", "custom-chooser",
            "enemy", "under-fire", "fight", "pause", "dead", "awake", "other-order", "other-decision", "arrived", "budget",
            "same", "no-point", "nan", "partial", "wrong-end", "blocked-start", "danger", "owned", "not-free", "small-point", "valid" })
        {
            var system = setup(); var bot = Sleep(system); Patrol(bot);
            var nav = new NativeGhostNavigation(bot, new DoorSystem());
            NavMesh.Planner = (a, b) => (NavMeshPathStatus.PathInvalid, []);
            Physics.SweepBlocked = true;
            nav.Request(bot.PatrollingData.CurTargetPoint, .5f);
            for (var i = 0; i < 1000; i++) { Advance(); nav.Update(); }
            check(nav.Failed, "failed fixture: " + guard);
            NavMesh.Planner = null;
            var chooser = bot.PatrollingData.PointChooser;
            var decision = "simplePatrol";
            switch (guard)
            {
                case "stay": bot.PatrollingData.Status = PatrolStatus.stay; break;
                case "pause-status": bot.PatrollingData.Status = PatrolStatus.pause; break;
                case "reserved": bot.PatrollingData.PointControl.Way.PatrolType = PatrolType.reserved; break;
                case "follower": bot.BotFollower.BossToFollow = new(); break;
                case "sniper": bot.Profile.Info.Settings.Role = WildSpawnType.marksman; break;
                case "custom-move": bot.PatrollingData.PatrolMove = new object(); break;
                case "custom-chooser": bot.PatrollingData.PointChooser = new PatrolPointChooserFollower(); break;
                case "enemy": bot.Memory.GoalEnemy = new(); break;
                case "under-fire": bot.Memory.IsUnderFire = true; break;
                case "fight": system.Pin(bot, 500); break;
                case "pause": bot.Mover.Pause = true; bot.Mover.RemainPause = 500; break;
                case "dead": bot.IsDead = true; break;
                case "awake": bot.gameObject.activeSelf = true; break;
                case "other-order": bot.PatrollingData.CurTargetPoint = new(30, 0, 0); break;
                case "other-decision": decision = "holdPosition"; break;
                case "arrived": bot.GetPlayer.Transform.position = bot.PatrollingData.CurTargetPoint; break;
                case "budget": for (var i = 0; i < 4; i++) NativeGhostNavigation.TakeQuery(); break;
                case "same": chooser.Alternative.TargetPoint.Position = bot.PatrollingData.CurTargetPoint; break;
                case "no-point": chooser.Alternative = null; break;
                case "nan": chooser.Alternative.TargetPoint.Position = new(float.NaN, 0, 0); break;
                case "partial": NavMesh.Planner = (a, b) => (NavMeshPathStatus.PathPartial, [a, b]); break;
                case "wrong-end": NavMesh.Planner = (a, b) => (NavMeshPathStatus.PathComplete, [a, new(1, 0, 0)]); break;
                case "blocked-start": NavMesh.Edge = (a, b) => true; break;
                case "danger": Orbit.Navigation.DangerZones.Inside = true; break;
                case "owned": chooser.Alternative.TargetPoint.Owner = new(); break;
                case "not-free": chooser.Alternative.TargetPoint.Free = false; break;
                case "small-point": chooser.Alternative.TargetPoint.SubPointsCount = 0; break;
            }
            NativeGhostPatrolRecovery.Update(bot, decision, nav);
            check(bot.PatrollingData.PointControl.SetTargets == (guard == "valid" ? 1 : 0), "patrol failure respects " + guard);
            check(bot.PatrollingData.Arrivals == 0, "handoff never invokes arrival: " + guard);
            if (chooser.Selections != 0)
            {
                check(!chooser.SelectionWithSetting && chooser.SelectionWithoutNext, "chooser cannot install before validation: " + guard);
                check(!chooser.Filter(new() { Position = new(20, 0, 0) }), "failed point excluded from native filter: " + guard);
                Advance();
                for (var i = 0; i < 1000; i++) NativeGhostPatrolRecovery.Update(bot, decision, nav);
                check(chooser.Selections == 1 && NativeGhostNavigation.TakeQuery(), "handled failure is quiet and leaves query budget: " + guard);
            }
        }
    }
}
