using EFT;
using Orbit.Systems;
using UnityEngine;
using UnityEngine.AI;

internal static class NativeRecoveryTests
{
    private const string Regroup = "MoreBotsAPI.Behavior.Actions.HuntRegroupAction";

    private static BotOwner Bot(bool hunter = false)
    {
        var bot = new BotOwner();
        bot.Profile.Info.Settings.Role = hunter ? WildSpawnType.pmcBot : WildSpawnType.assault;
        bot.Brain.LastDecision = hunter ? (BotLogicDecision)9002 : BotLogicDecision.simplePatrol;
        bot.Brain.Agent._strategy = new BaseBrain { _owner = bot };
        if (hunter)
        {
            bot.BotFollower.BossToFollow = new() { Position = new(0, 0, 20) };
            bot.Hunt = new()
            {
                botOwner = bot, active = true, shouldRegroup = true, isRegrouping = true,
                regroupPoint = new(2, 0, 17), NextRegroupPoint = new(0, 0, 18),
            };
        }
        return bot;
    }

    private static void Sleep(NativeGhostSystem system, BotOwner bot)
    {
        system.Add(bot);
        bot.gameObject.activeSelf = false;
    }

    private static void Advance(float seconds)
    {
        Time.time += seconds;
        Time.deltaTime = 0.1f;
        Time.frameCount++;
    }

    internal static void Run(Action<bool, string> check, Func<NativeGhostSystem> setup)
    {
        // A complete route may return to a broken seam just beyond the initial route probe.
        // Repeated rescues without actual progress must end in failure, with distinct bounded
        // landings before that limit. A relocation alone never restarts the failure clock.
        var system = setup();
        var bot = Bot(); Sleep(system, bot);
        var nav = new NativeGhostNavigation(bot, new DoorSystem());
        NavMesh.Planner = (from, to) => from.sqrMagnitude < 0.1f
            ? (NavMeshPathStatus.PathPartial, [from, from])
            : (NavMeshPathStatus.PathComplete, [from, to]);
        nav.Request(new(30, 0, 0), 0.5f);
        var landings = new List<Vector3>();
        for (var round = 0; round < 8; round++)
        {
            bot.GetPlayer.Transform.position = default;
            for (var attempt = 0; attempt < 3; attempt++) { Advance(2.1f); nav.Blocked(); }
            Advance(31f);
            for (var scan = 0; scan < 9 && bot.Position.sqrMagnitude < 0.1f; scan++) { Advance(0.1f); nav.Update(); }
            if (nav.Failed) break;
            check(bot.Position.sqrMagnitude > 0.25f, "loop rescue still finds a bounded candidate");
            check(landings.All(p => Vector3.Distance(p, bot.Position) >= 0.75f), "failed rescue landing is not reused");
            check(bot.Position.magnitude <= 8.001f, "successive rescues stay within original eight-metre area");
            landings.Add(bot.Position);
            check(nav.StalledFor > 30f, "relocation does not erase elapsed stuck time");
            bot.GetPlayer.Transform.position = new(0.05f, 0, 0);
            nav.Walked(landings[^1], bot.Position);
            check(nav.RecoveringLocally, "walking back from a rescue cannot clear the original blockage");
            Advance(0.1f); nav.Update(); nav.Blocked();
        }
        check(nav.Failed && landings.Count > 0 && landings.Count < 8, "unproductive rescue loop returns bounded failure");
        check(system.WakeReason(bot) == null && !bot.gameObject.activeSelf, "recovery loop never forces group wake");
        // Moving away by ordinary walking permits a fresh recovery episode on the same order.
        bot.GetPlayer.Transform.position = new(15, 0, 0);
        Advance(1); nav.Update();
        check(nav.StalledFor < 0.01f, "real departure resets stuck timer");
        nav.Cancel();
        check(!nav.HasOrder && nav.StalledFor == 0, "explicit stop clears recovery state");

        // A one-metre full path that goes straight back through a seam must fail before teleport.
        system = setup(); bot = Bot(); Sleep(system, bot);
        nav = new NativeGhostNavigation(bot, new DoorSystem());
        NavMesh.Planner = (from, to) => from.sqrMagnitude < 0.1f
            ? (NavMeshPathStatus.PathPartial, [from, from])
            : (NavMeshPathStatus.PathComplete, [from, default, to]);
        NavMesh.Edge = (a, b) => a.sqrMagnitude > 0.01f && b.magnitude < a.magnitude;
        nav.Request(new(30, 0, 0), 0.5f);
        for (var i = 0; i < 8; i++) { Advance(2.1f); nav.Update(); }
        check(bot.Position.sqrMagnitude == 0, "PathComplete with blocked first segments never relocates");
        check(!NativeGhostNavigation.CanStartRoute(default, [default, new(0, 0, 1), new(0, 0, 0)]),
            "initial route validation checks successive corners");

        // Irbis-style end-to-end case, with the author's three-second regroup wait/arrival rules.
        system = setup(); bot = Bot(true); Sleep(system, bot);
        Physics.CapsuleBlocked = true; // No safe relocation here; only another native point can work.
        NavMesh.Edge = (a, b) => a.z < 0.5f && b.x > a.x + 0.0001f;
        bot.Mover.GoToPoint(bot.Hunt.regroupPoint, true, 0.5f);
        var oldPoint = bot.Hunt.regroupPoint;
        var leaderWaiting = true;
        var nextTick = 3f;
        var refreshedWhileWaiting = false;
        for (var i = 0; i < 800 && leaderWaiting; i++)
        {
            Advance(0.1f);
            if (Time.time >= nextTick)
            {
                nextTick = Time.time + 3f;
                // Contract taken from installed HuntRegroupAction.Update, not an ORBIT override.
                if (Vector3.Distance(bot.Position, bot.Hunt.regroupPoint) < 1f
                    || Vector3.Distance(bot.Position, bot.BotFollower.BossToFollow.Position) < 10f)
                    bot.Hunt.isRegrouping = false;
                bot.Mover.GoToPoint(bot.Hunt.regroupPoint, true, 0.5f);
                leaderWaiting = bot.Hunt.isRegrouping;
            }
            system.Move(bot);
            if (bot.Hunt.regroupPoint != oldPoint && !refreshedWhileWaiting)
            {
                check(Time.time >= 45f && bot.Hunt.isRegrouping && bot.Hunt.shouldRegroup,
                    "new point keeps author regroup flags and leader waiting until actual progress");
                refreshedWhileWaiting = true;
            }
        }
        check(refreshedWhileWaiting && bot.Hunt.Selections == 1, "stalled hunter asks original selector once");
        check(!leaderWaiting && bot.Position.z > 10f, "native arrival logic releases leader after follower physically progresses in Ghost");
        check(!bot.gameObject.activeSelf && system.WakeReason(bot) == null, "hunter completes recovery without waking");
        check(Log.Messages.Any(x => x.Contains("regroup retry: native point refreshed")), "successful regroup refresh is diagnosed");

        foreach (var invalid in new[] { "same", "nan", "partial", "wrong-end", "blocked-start", "danger", "changed-owner-state" })
        {
            system = setup(); bot = Bot(true); Sleep(system, bot);
            nav = new NativeGhostNavigation(bot, new DoorSystem());
            nav.Request(bot.Hunt.regroupPoint, 0.5f);
            var recovery = NativeGhostRegroup.Resolve(bot);
            oldPoint = bot.Hunt.regroupPoint;
            Advance(46);
            switch (invalid)
            {
                case "same": bot.Hunt.NextRegroupPoint = oldPoint; break;
                case "nan": bot.Hunt.NextRegroupPoint = new(float.NaN, 0, 0); break;
                case "partial": NavMesh.Planner = (a, b) => (NavMeshPathStatus.PathPartial, [a, b]); break;
                case "wrong-end": NavMesh.Planner = (a, b) => (NavMeshPathStatus.PathComplete, [a, new(3, 0, 3)]); break;
                case "blocked-start": NavMesh.Edge = (a, b) => true; break;
                case "danger": Orbit.Navigation.DangerZones.Inside = true; break;
                case "changed-owner-state":
                    var manager = bot.Hunt;
                    manager.Select = () => { manager.ignoreRegroup = true; return manager.NextRegroupPoint; }; break;
            }
            check(!recovery.Refresh(bot, Regroup, nav), "reject invalid native regroup candidate: " + invalid);
            var reason = invalid switch
            {
                "same" => "unchanged-point", "nan" => "nonfinite-point", "partial" => "incomplete-path",
                "wrong-end" => "end-outside-goal", "blocked-start" => "start-navmesh-edge", "danger" => "danger",
                _ => null,
            };
            if (reason != null) check(Log.Messages.Any(x => x.Contains("reason=" + reason)), "precise regroup rejection reason: " + invalid);
            check(bot.Hunt.regroupPoint == oldPoint && bot.Hunt.shouldRegroup && bot.Hunt.isRegrouping,
                "rejected candidate preserves original point and flags: " + invalid);
            Advance(1);
            recovery.Refresh(bot, Regroup, nav);
            check(bot.Hunt.Selections == 1, "failed regroup selection is rate limited: " + invalid);
        }

        foreach (var guard in new[] { "awake", "dead", "leader", "no-leader", "leader-dead", "near-leader", "arrived",
            "inactive", "not-regrouping", "done", "ignored", "dirty", "component", "fight", "pause", "decision", "no-order", "other-order" })
        {
            system = setup(); bot = Bot(true); Sleep(system, bot);
            nav = new NativeGhostNavigation(bot, new DoorSystem());
            nav.Request(bot.Hunt.regroupPoint, 0.5f);
            var manager = bot.Hunt;
            var recovery = NativeGhostRegroup.Resolve(bot);
            var decision = Regroup;
            Advance(46);
            switch (guard)
            {
                case "awake": bot.gameObject.activeSelf = true; break;
                case "dead": bot.IsDead = true; break;
                case "leader": bot.Boss.IamBoss = true; break;
                case "no-leader": bot.BotFollower.BossToFollow = null; break;
                case "leader-dead": bot.BotFollower.BossToFollow.Pawn.HealthController.IsAlive = false; break;
                case "near-leader": bot.GetPlayer.Transform.position = new(0, 0, 11); break;
                case "arrived": bot.GetPlayer.Transform.position = manager.regroupPoint; break;
                case "inactive": manager.active = false; break;
                case "not-regrouping": manager.shouldRegroup = false; break;
                case "done": manager.isRegrouping = false; break;
                case "ignored": manager.ignoreRegroup = true; break;
                case "dirty": manager.regroupPointDirty = true; break;
                case "component": bot.Hunt = new() { active = true }; break;
                case "fight": system.Pin(bot, 100); break;
                case "pause": bot.Mover.Pause = true; bot.Mover.RemainPause = 100; break;
                case "decision": decision = "MoreBotsAPI.Behavior.Actions.HuntTargetAction"; break;
                case "no-order": nav.Cancel(); break;
                case "other-order": nav.Request(new(99, 0, 0), 0.5f); Advance(46); break;
            }
            check(!recovery.Refresh(bot, decision, nav) && manager.Selections == 0, "regroup refresh respects " + guard);
        }

        // A pause or simulated fight cannot consume the 45-second failure window.
        foreach (var fight in new[] { false, true })
        {
            system = setup(); bot = Bot(true); Sleep(system, bot);
            Physics.CapsuleBlocked = true;
            NavMesh.Planner = (a, b) => (NavMeshPathStatus.PathPartial, [a, a]);
            bot.Mover.GoToPoint(bot.Hunt.regroupPoint, true, 0.5f);
            if (fight) system.Pin(bot, 200);
            else { bot.Mover.Pause = true; bot.Mover.RemainPause = 200; }
            for (var i = 0; i < 100; i++) { Advance(1); system.Move(bot); }
            check(bot.Hunt.Selections == 0, "paused/fighting hunter does not change regroup point");
            system.Pin(bot, 0); bot.Mover.RemainPause = 0;
            for (var i = 0; i < 40; i++) { Advance(1); system.Move(bot); }
            check(bot.Hunt.Selections == 0, "regroup failure timer restarts after pause/fight");
            for (var i = 0; i < 7; i++) { Advance(1); system.Move(bot); }
            check(bot.Hunt.Selections == 1, "stalled hunter can retry after resumed failure window");
        }

        system = setup(); bot = Bot(true); Sleep(system, bot);
        nav = new NativeGhostNavigation(bot, new DoorSystem());
        nav.Request(bot.Hunt.regroupPoint, 0.5f);
        var movingRecovery = NativeGhostRegroup.Resolve(bot);
        for (var i = 0; i < 20; i++)
        {
            Advance(5);
            bot.GetPlayer.Transform.position = new(-4 * (i + 1), 0, 0); // A legitimate detour away from the goal.
            nav.Update(); movingRecovery.Refresh(bot, Regroup, nav);
        }
        check(bot.Hunt.Selections == 0, "long moving detour is not mistaken for a stalled regroup");

        system = setup(); bot = Bot(true); Sleep(system, bot);
        nav = new NativeGhostNavigation(bot, new DoorSystem());
        nav.Request(bot.Hunt.regroupPoint, 0.5f);
        var throttled = NativeGhostRegroup.Resolve(bot);
        Advance(46);
        for (var i = 0; i < 4; i++) NativeGhostNavigation.TakeQuery();
        check(!throttled.Refresh(bot, Regroup, nav) && bot.Hunt.Selections == 0, "regroup selection obeys shared pathfinding budget");
        Advance(0.1f);
        check(throttled.Refresh(bot, Regroup, nav), "budget-deferred regroup selection runs next frame");
        check(!NativeGhostNavigation.CanStartRoute(default, [default, new(float.NaN, 0, 0)]), "nonfinite route corner rejected");
    }
}
