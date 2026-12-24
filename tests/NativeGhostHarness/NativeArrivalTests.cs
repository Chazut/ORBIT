using EFT;
using Orbit.Patches;
using Orbit.Systems;
using UnityEngine;
using UnityEngine.AI;

internal static class NativeArrivalTests
{
    private static BotOwner Bot()
    {
        var bot = new BotOwner();
        bot.Brain.LastDecision = BotLogicDecision.simplePatrol;
        bot.Brain.Agent._strategy = new BaseBrain { _owner = bot };
        return bot;
    }

    private static void Sleep(NativeGhostSystem system, BotOwner bot)
    {
        system.Add(bot);
        bot.gameObject.activeSelf = false;
    }

    private static void Advance(float seconds = 0.1f)
    {
        Time.time += seconds; Time.deltaTime = 0.1f; Time.frameCount++;
    }

    internal static void Run(Action<bool, string> check, Func<NativeGhostSystem> setup)
    {
        new NativeGhostZigzagGoalPatch().Enable();
        new NativeFollowerArrivalDiagnosticPatch().Enable();
        var goal = new Vector3(10, 0, 0);
        var end = new Vector3(9.94f, 0, 0);
        foreach (var orderBeforeSleep in new[] { true, false })
        {
            var system = setup(); var bot = Bot();
            bot.BotFollower.BossToFollow = new() { Position = goal };
            bot.GetPlayer.Transform.position = new(9.445f, 0, 0);
            NavMesh.Planner = (a, b) => (NavMeshPathStatus.PathComplete, [a, end]);
            if (!orderBeforeSleep) Sleep(system, bot);
            check(BotRun.CalcPathToMoveZigZagAndGo(goal, bot, EZigZAgType.percentOffset), "native zigzag route still succeeds");
            if (orderBeforeSleep)
            {
                check(bot.Mover.ActualPathController.ReachDist == 0.5f, "awake route radius unchanged");
                Sleep(system, bot);
            }
            check(bot.Mover.ActualPathController.ReachDist < 0.445f, "Ghost radius accounts for projected endpoint");
            check(!PatrolMoveSimple.IsCome(bot, goal, false, out var distance) && distance > 0.55f,
                "raid regression begins outside native arrival but within endpoint radius");
            for (var i = 0; i < 20; i++) { Advance(); system.Move(bot); }
            check(PatrolMoveSimple.IsCome(bot, goal, false, out distance), "native follower arrival becomes true after physical movement");
            check(bot.Position.x > 9.5f && bot.Position.x <= end.x, "arrival reached along original route without teleporting to goal");
            check(!bot.gameObject.activeSelf && system.WakeReason(bot) == null, "projected route arrival stays Ghost");
            check(Log.Messages.Any(x => x.Contains("go-to-way-goal")), "semantic goal provenance is logged");
        }

        // Scope cleanup is tested through real Harmony patches, including nested bots and exceptions.
        {
            var system = setup(); var bot = Bot(); Sleep(system, bot);
            bot.GetPlayer.Transform.position = new(9.496f, 0, 0);
            NavMesh.Planner = (a, b) => (NavMeshPathStatus.PathComplete, [a, new(9.501f, 0, 0)]);
            BotRun.CalcPathToMoveZigZagAndGo(goal, bot, EZigZAgType.allSteps);
            for (var i = 0; i < 5; i++) { Advance(); system.Move(bot); }
            check(PatrolMoveSimple.IsCome(bot, goal, false, out _), "sub-centimetre endpoint tolerance cannot strand bot outside goal radius");
        }
        {
            var system = setup(); var a = Bot(); var b = Bot();
            var nested = new Vector3(0, 0, 12);
            BotRun.BeforeWay = owner =>
            {
                if (ReferenceEquals(owner, a)) BotRun.CalcPathToMoveZigZagAndGo(nested, b, EZigZAgType.allSteps);
            };
            NavMesh.Planner = (from, to) => (NavMeshPathStatus.PathComplete, [from, to * 0.99f]);
            BotRun.CalcPathToMoveZigZagAndGo(goal, a, EZigZAgType.allSteps);
            var na = new NativeGhostNavigation(a, new DoorSystem());
            var nb = new NativeGhostNavigation(b, new DoorSystem());
            NativeGhostOrders.AdoptOnSleep(a.Mover, na); NativeGhostOrders.AdoptOnSleep(b.Mover, nb);
            check(na.Target == goal && nb.Target == nested, "nested zigzag calls retain each bot's real destination");
            na.Cancel(); nb.Cancel();
            BotRun.BeforeWay = _ => throw new InvalidOperationException("native failure");
            var thrown = false;
            try { BotRun.CalcPathToMoveZigZagAndGo(goal, a, EZigZAgType.allSteps); }
            catch (InvalidOperationException) { thrown = true; }
            check(thrown, "goal capture does not swallow native exceptions");
            a.Mover.GoToByWay([a.Position, nested], 0.5f);
            NativeGhostOrders.AdoptOnSleep(a.Mover, na);
            check(na.Target == nested, "failed scoped call cannot contaminate next raw waypoint order");
            check(NativeGhostOrders.WayGoal(a.Mover, end, out var scoped) == end && !scoped, "goal scope is empty after exception");
        }

        // Tightened path tolerance must not leak into awake movement or defeat native pauses/stops.
        foreach (var mode in new[] { "wake", "clear", "pause", "fight", "stop", "late-reach", "strict-boundary", "unreachable" })
        {
            var system = setup(); var bot = Bot(); Sleep(system, bot);
            if (mode == "strict-boundary") bot.GetPlayer.Transform.position = new(9.5f, 0, 0);
            NavMesh.Planner = (a, b) => (NavMeshPathStatus.PathComplete, [a, mode == "unreachable" ? new(9.2f, 0, 0) : end]);
            BotRun.CalcPathToMoveZigZagAndGo(goal, bot, EZigZAgType.allSteps);
            switch (mode)
            {
                case "wake": system.Remove(bot); break;
                case "clear": NativeGhostSystem.Clear(); break;
                case "pause": bot.Mover.Pause = true; bot.Mover.RemainPause = 100; break;
                case "fight": system.Pin(bot, 100); break;
                case "stop": bot.Mover.Stop(); break;
                case "late-reach": bot.Mover.SetReachDist(0.2f); break;
            }
            for (var i = 0; i < 100; i++) { Advance(); system.Move(bot); }
            if (mode is "wake" or "clear")
                check(bot.Mover.ActualPathController.ReachDist == 0.5f, "native path tolerance restored on " + mode);
            if (mode is "pause" or "fight" or "stop")
                check(bot.Position == default && !bot.gameObject.activeSelf, "arrival repair respects " + mode);
            if (mode == "late-reach")
                check(Vector3.Distance(bot.Position, goal) < 0.2f, "late native tolerance update respected");
            if (mode == "strict-boundary")
                check(bot.Position.x > 9.5f, "exact radius boundary does not complete strict native arrival early");
            if (mode == "unreachable")
            {
                check(bot.Position.x <= 9.2f && !PatrolMoveSimple.IsCome(bot, goal, false, out _), "unreachable semantic goal never fabricates native arrival");
                check(system.WakeReason(bot) == null, "unreachable projected goal does not force wake");
            }
        }
        {
            var system = setup(); NativeGhostSystem.GoalOrderReady = false;
            check(!system.CanSleep(Bot()), "missing original goal bridge leaves native movement awake");
        }

        // A safe local repair can use a partial route only if walking leaves the eight-metre area.
        foreach (var route in new[] { "useful", "short", "backwards", "nan", "blocked-start", "wall", "danger", "height", "visible" })
        {
            var system = setup(); var bot = Bot(); Sleep(system, bot);
            var nav = new NativeGhostNavigation(bot, new DoorSystem());
            var target = new Vector3(50, 0, 0);
            var partialEnd = route switch { "short" => new Vector3(2, 0, 0), "backwards" => new(-20, 0, 0), "nan" => new(float.NaN, 0, 0), _ => new(20, 0, 0) };
            NavMesh.Planner = (a, b) => a.sqrMagnitude < 0.1f
                ? (NavMeshPathStatus.PathPartial, [a, a])
                : (NavMeshPathStatus.PathPartial, [a, partialEnd]);
            if (route == "blocked-start") NavMesh.Edge = (a, b) => true;
            if (route == "wall") Physics.SweepBlocked = true;
            if (route == "danger") Orbit.Navigation.DangerZones.Inside = true;
            if (route == "height") NavMesh.Sampler = p => new(p.x, p.y + 1, p.z);
            if (route == "visible")
            {
                Comfort.Common.Singleton<GameWorld>.Instance.AllAlivePlayersList.Add(new() { Transform = new() { position = new(60, 0, 0) } });
                Physics.Occluded = (a, b) => false;
            }
            nav.Request(target, 0.5f);
            for (var i = 0; i < 40 && bot.Position == default; i++) { Advance(2.1f); nav.Update(); }
            if (route == "useful")
            {
                check(bot.Position.magnitude >= 0.5f && bot.Position.magnitude <= 8, "partial recovery remains bounded to eight metres");
                check(nav.Target == target && nav.Summary.Contains("nav=PathPartial"), "partial rescue keeps original goal and partial status");
                check(Log.Messages.Any(x => x.Contains("relocated in Ghost:") && x.Contains("nav=PathPartial")), "partial rescue has explicit diagnostics");
                // Reach this frontier, then return to the old blockage. The same frontier cannot justify another rescue.
                bot.GetPlayer.Transform.position = partialEnd; bot.Mover.ActualPathController.Stop();
                Advance(3); nav.Update();
                bot.GetPlayer.Transform.position = default; bot.Mover.ActualPathController.Stop();
                for (var i = 0; i < 40; i++) { Advance(2.1f); nav.Update(); }
                check(bot.Position == default, "already reached frontier cannot trigger repeat partial relocation");
                check(Log.Messages.Any(x => x.Contains("partial-repeated-frontier")), "repeated frontier rejection is diagnosed");
            }
            else
            {
                check(bot.Position == default, "unsafe or unhelpful partial recovery rejected: " + route);
                check(Log.Messages.Any(x => x.Contains("rejected=[")), "failed recovery exposes bounded rejection counts: " + route);
            }
            check(!bot.gameObject.activeSelf && system.WakeReason(bot) == null, "partial recovery never forces group wake: " + route);
        }

        // Diagnostics never replace the original return value or the out-distance.
        {
            var system = setup(); var bot = Bot(); bot.BotFollower.BossToFollow = new() { Position = goal };
            NativePatrolDiagnostics.BeforeSleep(bot);
            for (var i = 0; i < 100; i++)
                check(!PatrolMoveSimple.IsCome(bot, goal, false, out var dist) && dist == 10f, "follower diagnostic preserves native result and distance");
            check(Log.Messages.Count(x => x.StartsWith("NATIVE FOLLOWER ARRIVAL:")) == 1, "follower arrival log limited to one per minute");
            Time.time = 61; bot.gameObject.activeSelf = false; bot.GetPlayer.Transform.position = new(9.4f, 0, 0);
            check(PatrolMoveSimple.IsCome(bot, goal, true, out _), "extra follower target uses original one-metre radius");
            check(Log.Messages.Any(x => x.Contains("NATIVE FOLLOWER ARRIVAL:") && x.Contains("ghost=True arrived=True")
                && x.Contains("checks=100 arrivals=1") && x.Contains("extraTarget=True") && x.Replace(',', '.').Contains("reach=1.000m")), "follower snapshot exposes interval counts and active target");
            NativePatrolDiagnostics.Forget(bot); Time.time = 122;
            var count = Log.Messages.Count;
            PatrolMoveSimple.IsCome(bot, goal, false, out _);
            check(Log.Messages.Count == count, "forgotten follower emits no diagnostics");
        }
    }
}
