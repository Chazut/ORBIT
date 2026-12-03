using Comfort.Common;
using EFT;
using Orbit.Entities;
using Orbit.Helpers;
using Orbit.Settings;
using Orbit.Systems;
using UnityEngine;
using UnityEngine.AI;

internal static class OtherFloorTests
{
    private static int checks;
    private static void Check(bool ok, string message)
    { checks++; if (!ok) throw new Exception(message); }

    internal static void Run()
    {
        foreach (var map in new[] { "Interchange", "Interchange@rework" })
        foreach (var mode in new[] { "Search", "Camp", "Loot", "CampThenLoot" })
        foreach (var ghost in new[] { false, true })
        foreach (var route in new[] { "side stairs", "stairs behind", "disconnected" })
        foreach (var pause in new[] { false, true })
            RunCase(map, mode, ghost, route, pause);
        NavMesh.SampleQuery = null; NavMesh.PathQuery = null;
        Console.WriteLine($"PASS {checks} Other Rush floor navigation checks");
    }

    private static void RunCase(string map, string mode, bool ghost, string route, bool pause)
    {
        Time.time = 1; Time.frameCount = 0;
        ServerConfig.Rush = new(); ServerConfig.Rush.Average.Chance = 1;
        UnityEngine.Random.value = 0; Singleton<AbstractGame>.Instance = new();
        NavMesh.Route = null; NavMesh.Result = null; NavMesh.Calls = 0;
        NavMesh.Reachable = NavMesh.SampleOk = true; NavMesh.SampleOffset = default;
        var site = ServerConfig.Rush.Points(map).Single(p => p.Kind == "Custom").Copy();
        site.CustomMode = mode; site.SearchSeconds = 1; site.CampSeconds = 1; site.LootSeconds = 2;
        var target = new Vector3(site.X, site.Y, site.Z);
        var origin = target + new Vector3(0, -15, -10);
        var wrongFloor = new Vector3(target.x, origin.y, target.z);
        bool Stairs(Vector3 p) => Math.Abs(p.y - origin.y - 5) < .1f
            && (route == "stairs behind" ? p.z < origin.z - 30 : p.x > target.x + 30);
        NavMesh.SampleQuery = (p, radius) =>
        {
            var floor = origin.y + (float)Math.Round((p.y - origin.y) / 5) * 5;
            return (Math.Abs(p.y - floor) < .6f, new(p.x, floor, p.z));
        };
        NavMesh.PathQuery = (a, b, path) =>
        {
            // A distant stair landing initially takes the actor away from Techlight.
            // The room becomes reachable only after that connected landing is reached.
            var complete = Vector3.Distance(b, wrongFloor) < .01f
                || route != "disconnected" && (Stairs(b) || Stairs(a) || Math.Abs(a.y - target.y) < .1f);
            path.status = complete ? NavMeshPathStatus.PathComplete : NavMeshPathStatus.PathPartial;
            path.corners = complete ? [a, b] : [a, wrongFloor];
            return true;
        };
        var waypoints = new WaypointSystem(); waypoints.Setup([site], map); waypoints.Exhausted = true;
        var squad = new Squad(); squad.Members.Add(new() { Squad = squad, Position = origin, IsDormant = ghost });
        var main = waypoints.RollRushMain(squad); squad.MainObjectives = [main];
        Check(main != null && main.ZoneFloorId == "3rd-floor", "Other objective retains authored floor");
        var maxCalls = 0; var usedStairs = false; var reachedFloor = false; var startedOnWrongFloor = false;
        for (var i = 0; i < 2000 && !main.Completed; i++)
        {
            Time.time += .1f; Time.frameCount++;
            var combat = pause && i >= 5 && i < 35;
            var calls = NavMesh.Calls;
            waypoints.TickRush(squad, combat); waypoints.PumpWork();
            maxCalls = Math.Max(maxCalls, NavMesh.Calls - calls);
            if (combat)
            {
                Check(main.Rush.Status == "paused" && !main.Completed, "combat pauses the same Other objective");
                continue;
            }
            if (main.Rush.Status is "searching" or "camping" or "looting area" || waypoints.LastLootRadius > 0)
                startedOnWrongFloor |= Math.Abs(squad.Leader.Position.y - target.y) > 2.5f;
            if (squad.Leader.Objective.Location is { } leg)
            {
                usedStairs |= Stairs(leg.Position);
                squad.Leader.Position = leg.Position;
                squad.Leader.Objective.Status = ObjectiveStatus.Finished;
                reachedFloor |= Math.Abs(leg.Position.y - target.y) < .1f;
            }
        }
        var label = $"{map}/{mode}/{ghost}/{route}/{pause}";
        Check(maxCalls <= 3, "bounded navigation work: " + label);
        Check(!startedOnWrongFloor, "no activity before reaching target floor: " + label);
        Check(main.Completed, "bounded completion: " + label);
        if (route == "disconnected")
        {
            Check(main.Rush.Snapshot()[0].State.StartsWith("skipped"), "unreachable floor skipped: " + label);
            Check(!reachedFloor && waypoints.LastLootRadius == 0, "no remote loot or forced arrival: " + label);
        }
        else
        {
            Check(usedStairs && reachedFloor, "detour reaches target floor: " + label);
            Check(main.Rush.Snapshot()[0].State == "visited", "reachable Other point completed: " + label);
            if (mode is "Loot" or "CampThenLoot")
                Check(waypoints.LastLootCenter == target && waypoints.LastLootRadius == site.LootRadius,
                    "loot starts at authored Techlight point: " + label);
        }
    }
}
