using EFT;
using Orbit.Systems;
using UnityEngine;
using UnityEngine.AI;

internal static class CornerContinuationTests
{
    private static void Tick(NativeGhostSystem system, BotOwner bot)
    {
        Time.time += .1f; Time.deltaTime = .1f; Time.frameCount++;
        system.Move(bot);
    }

    private static BotOwner Follow(NativeGhostSystem system, Vector3 from, Vector3 corner, Vector3 target, float reach = .5f)
    {
        var bot = new BotOwner();
        bot.Brain.LastDecision = (BotLogicDecision)9001;
        bot.Brain.Agent._strategy = new BaseBrain { _owner = bot };
        bot.Hunt = new() { botOwner = bot, active = true };
        bot.GetPlayer.Transform.position = from;
        system.Add(bot); bot.gameObject.activeSelf = false;
        NativeGhostSystem.AllowWayOrder(bot.Mover, [from, corner, target], reach);
        return bot;
    }

    internal static void Run(Action<bool, string> check, Func<NativeGhostSystem> setup)
    {
        // Raid267's logged position/corner, with an explicitly simulated reachable next segment.
        var from = new Vector3(-645.109f, -59.642f, 496.077f);
        var corner = new Vector3(-645.120f, -59.644f, 496.075f);
        var target = from + new Vector3(0, 0, 10);
        var system = setup(); var bot = Follow(system, from, corner, target);
        NavMesh.Edge = (a, b) => Vector3.Distance(b, corner) < .001f;
        for (var i = 0; i < 20; i++) Tick(system, bot);
        check(bot.Position.z > from.z + 2, "almost-reached edge corner continues along next native segment in Ghost");
        check(!bot.gameObject.activeSelf && system.WakeReason(bot) == null, "corner correction does not wake hunter");
        check(bot.Mover.ActualPathController.Completions == 0, "intermediate corner never fabricates destination arrival");
        check(Log.Messages.Any(x => x.Contains("continued past reached corner")), "corner continuation has diagnostic evidence");
        check(NativeGhostNavigation.CanStartRoute(from, [from, corner, target]), "local recovery validator agrees with live corner continuation");
        var capture = Environment.GetEnvironmentVariable("ORBIT_CORNER_TEST_LOG");
        if (!string.IsNullOrEmpty(capture)) File.AppendAllLines(capture, Log.Messages);
        for (var i = 0; i < 100; i++) Tick(system, bot);
        check(Vector3.Distance(bot.Position, target) < .6f, "original final destination reached by walking");

        foreach (var hazard in new[] { "wall", "occupied", "next-edge", "no-sample", "projection", "nan", "danger", "far-corner", "other-floor", "last-corner", "closed-door", "budget" })
        {
            setup(); var doors = new DoorSystem(); system = new NativeGhostSystem(doors);
            var current = hazard == "far-corner" ? from + new Vector3(-.25f, 0, 0)
                : hazard == "other-floor" ? from + new Vector3(0, .2f, 0) : corner;
            bot = Follow(system, from, current, hazard == "last-corner" ? current : target, hazard == "last-corner" ? .001f : .5f);
            if (hazard == "last-corner")
            {
                bot.Mover.ActualPathController.SetReachDist(.001f);
                NativeGhostSystem.SetReachDistance(bot.Mover, .001f);
            }
            NavMesh.Edge = (a, b) => hazard == "next-edge" || Vector3.Distance(b, current) < .001f
                || hazard is "far-corner" or "other-floor" && Vector3.Distance(b, from) > .0001f;
            Physics.SweepBlocked = hazard == "wall"; Physics.CapsuleBlocked = hazard == "occupied";
            if (hazard is "projection" or "no-sample" or "nan")
                NavMesh.Sampler = p => p.z > from.z + .02f ? hazard == "projection" ? p + new Vector3(0, 2, 0)
                    : hazard == "nan" ? new(float.NaN, 0, 0) : null : p;
            Orbit.Navigation.DangerZones.Inside = hazard == "danger";
            if (hazard == "closed-door")
                doors.Doors = [new() { DoorState = EFT.Interactive.EDoorState.Locked, Collider = new() { bounds = new() { ContainsPoint = true } } }];
            if (hazard == "budget")
            {
                Time.time += .1f; Time.frameCount++;
                for (var i = 0; i < 4; i++) NativeGhostNavigation.TakeQuery();
                system.Move(bot);
            }
            else Tick(system, bot);
            check(!Log.Messages.Any(x => x.Contains("continued past reached corner")), "unsafe corner cannot be skipped: " + hazard);
            check(bot.Mover.ActualPathController.Completions == 0, "no fake arrival for refused corner: " + hazard);
            check(Vector3.Distance(bot.Position, from) < .2f, "no jump beyond refused corner: " + hazard);
        }

        {
            system = setup(); bot = Follow(system, from, corner, target);
            NavMesh.Edge = (a, b) => Vector3.Distance(b, corner) < .001f;
            Physics.SweepBlocked = true;
            NavMesh.Planner = (a, b) => (NavMeshPathStatus.PathComplete, [a, corner, b]);
            for (var i = 0; i < 1000; i++) Tick(system, bot);
            check(system.WakeReason(bot)?.Contains("hunt movement stalled") == true, "persistent physical obstruction still permits last-resort wake");
            check(Vector3.Distance(bot.Position, from) < .01f, "last-resort wake never crosses obstruction");
        }

        {
            setup(); var doors = new DoorSystem();
            system = new NativeGhostSystem(doors); bot = Follow(system, from, corner, target);
            var nav = new NativeGhostNavigation(bot, doors);
            nav.Retain(target, .5f, NavMeshPathStatus.PathComplete, "test");
            bot.Mover.ActualPathController.IncCornerIndex();
            NativeGhostNavigation.ResetBudget();
            var before = bot.Position; var path = bot.Mover.ActualPathController.CurPath;
            check(nav.TrySkipReachedCorner(), "validated corner cursor advances");
            check(before == bot.Position && ReferenceEquals(path, bot.Mover.ActualPathController.CurPath)
                && path.CurIndex == 2 && nav.Target == target, "cursor change preserves body, path identity and destination");
            check(!nav.TrySkipReachedCorner(), "final destination never skipped");
            for (var i = 0; i < 10000; i++) nav.TrySkipReachedCorner();
            var allocated = GC.GetAllocatedBytesForCurrentThread(); var queries = NavMesh.Queries;
            for (var i = 0; i < 10000; i++) nav.TrySkipReachedCorner();
            check(allocated == GC.GetAllocatedBytesForCurrentThread() && queries == NavMesh.Queries, "unaffected route checks allocate nothing and calculate no paths");
        }
    }
}
