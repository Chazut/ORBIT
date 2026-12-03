using Comfort.Common;
using EFT;
using EFT.Interactive;
using Orbit.Entities;
using Orbit.Helpers;
using Orbit.Settings;
using Orbit.Systems;
using UnityEngine;
using UnityEngine.AI;

internal static class MarkedFloorTests
{
    private static int checks;
    private static void Check(bool ok, string message)
    { checks++; if (!ok) throw new Exception(message); }

    internal static void Run()
    {
        foreach (var height in new[] { -7.6f, 15f })
        foreach (var blocked in new[] { false, true })
        foreach (var pause in new[] { false, true })
            RunCase(height, blocked, pause);
        NavMesh.SampleQuery = null;
        NavMesh.PathQuery = null;
        Console.WriteLine($"PASS {checks} Marked Rush floor navigation checks");
    }

    private static void RunCase(float height, bool blocked, bool pause)
    {
        Time.time = 1; Time.frameCount = 0;
        ServerConfig.Rush = new(); ServerConfig.Rush.Average.Chance = 1;
        UnityEngine.Random.value = 0;
        Singleton<AbstractGame>.Instance = new();
        NavMesh.Route = null; NavMesh.Result = null; NavMesh.Calls = 0;
        NavMesh.Reachable = NavMesh.SampleOk = true; NavMesh.SampleOffset = default;
        var target = new Vector3(0, height, 10);
        var wrongFloor = new Vector3(0, 0, 10);
        var stairHeight = height / 3;
        NavMesh.SampleQuery = (p, radius) =>
        {
            var floor = (float)Math.Round(p.y / stairHeight) * stairHeight;
            return (Math.Abs(p.y - floor) < .6f, new(p.x, floor, p.z));
        };
        NavMesh.PathQuery = (a, b, path) =>
        {
            // A route to the room terminates on the wrong floor until a distant
            // staircase is reached. Taking that detour initially increases distance.
            var stairs = b.x > 30 && Math.Abs(b.y - stairHeight) < .1f;
            var pastStairs = a.x > 30 && Math.Abs(a.y - stairHeight) < .1f;
            var inRoom = Math.Abs(a.y - height) < .1f;
            var approach = Vector3.Distance(b, wrongFloor) < .01f;
            var complete = approach || (!blocked && (stairs || pastStairs || inRoom));
            path.status = complete ? NavMeshPathStatus.PathComplete : NavMeshPathStatus.PathPartial;
            path.corners = complete ? [a, b] : [a, wrongFloor];
            return true;
        };

        var site = new RushPoint { Id = "marked", Name = "RB-PKPM", Kind = "Marked",
            DoorId = "door", X = target.x, Y = target.y, Z = target.z,
            LootX = target.x, LootY = target.y, LootZ = target.z, Radius = 2, SearchSeconds = 1 };
        var waypoints = new WaypointSystem(); waypoints.Setup([site], "RezervBase");
        var door = new Door { transform = new() { position = target } }; waypoints.Door(door);
        var squad = new Squad(); squad.Members.Add(new() { Squad = squad, Position = new() });
        var main = waypoints.RollRushMain(squad);
        Check(main != null, "Marked objective selected");
        squad.MainObjectives = [main];
        var maxCalls = 0; var remoteInteraction = false;
        var sawWrongFloor = false; var usedStairs = false; var paused = false;
        for (var i = 0; i < 2000 && !main.Completed; i++)
        {
            Time.time += .1f; Time.frameCount++;
            var combat = pause && !paused && (sawWrongFloor || usedStairs);
            var calls = NavMesh.Calls;
            var unlocks = door.UnlockCalls;
            waypoints.TickRush(squad, combat); waypoints.PumpWork();
            maxCalls = Math.Max(maxCalls, NavMesh.Calls - calls);
            if (combat)
            {
                Check(main.Rush.Status == "paused" && !main.Completed, "combat pauses the same marked objective");
                paused = true;
                continue;
            }
            remoteInteraction |= door.UnlockCalls > unlocks
                && (!usedStairs || Vector3.Distance(squad.Leader.Position, target) > 2f);
            if (squad.Leader.Objective.Location is { } leg)
            {
                sawWrongFloor |= Vector3.Distance(leg.Position, wrongFloor) < .01f;
                usedStairs |= leg.Position.x > 30 && Math.Abs(leg.Position.y - stairHeight) < .1f;
                squad.Leader.Position = leg.Position;
                squad.Leader.Objective.Status = ObjectiveStatus.Finished;
            }
        }
        // A connected stair landing may be selected before the partial endpoint below the room.
        Check(sawWrongFloor || usedStairs, "fixture executes a staged approach");
        Check(!pause || paused, "combat interruption was exercised");
        Check(maxCalls <= 3, "navigation stays within three path calculations per frame");
        Check(!remoteInteraction, "no door interaction from partial or wrong-floor approach");
        Check(main.Completed, "marked objective finishes or skips within bounded work");
        if (blocked)
        {
            Check(door.UnlockCalls == 0 && door.DoorState == EDoorState.Locked, "disconnected room is never unlocked remotely");
            Check(main.Rush.Snapshot()[0].State.StartsWith("skipped"), "disconnected room is skipped without false success");
        }
        else
        {
            Check(usedStairs, $"Marked Rush reaches stairs for height {height}");
            Check(door.UnlockCalls == 1 && door.DoorState == EDoorState.Open, "door unlock and open occur after reaching correct floor");
            Check(Math.Abs(squad.Leader.Position.y - height) < .1f, "bot enters the room on its actual floor");
            Check(!main.Rush.Snapshot()[0].State.StartsWith("skipped"), "reachable room completes successfully");
        }
    }
}
