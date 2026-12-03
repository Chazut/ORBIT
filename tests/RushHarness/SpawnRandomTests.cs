using Comfort.Common;
using EFT;
using Orbit.Entities;
using Orbit.Helpers;
using Orbit.Settings;
using Orbit.Systems;
using UnityEngine;
using UnityEngine.AI;

static class SpawnRandomTests
{
    static int checks;
    static void Check(bool ok, string message) { checks++; if (!ok) throw new Exception(message); }
    static RushPoint Point(float x, string id) => new() { Id = id, Name = id, Kind = "Spawn", X = x, Radius = 1, SearchSeconds = 1 };
    static (WaypointSystem, Squad) Setup(List<RushPoint> sites, Vector3 spawn = default)
    {
        Time.time = 1; Time.frameCount = 0; Singleton<AbstractGame>.Instance = new();
        ServerConfig.Rush = new(); ServerConfig.Rush.Average.Chance = 1; ServerConfig.Rush.Average.SpawnWeight = 1;
        NavMesh.Route = null; NavMesh.Result = null; NavMesh.PathQuery = null; NavMesh.SampleQuery = null;
        NavMesh.Reachable = NavMesh.SampleOk = true; NavMesh.SampleOffset = default; NavMesh.Calls = 0;
        UnityEngine.Random.value = 0;
        var w = new WaypointSystem(); w.Setup(sites);
        var s = new Squad { SpawnPosition = spawn }; s.Members.Add(new() { Squad = s });
        s.MainObjectives = [w.RollRushMain(s)];
        return (w, s);
    }
    static string Current(Squad s) => s.MainObjectives[0].Rush.Snapshot().Single(p => p.State == "current").Id;
    public static void Run()
    {
        // Equal chances for all nearby candidates, regardless of catalogue order.
        foreach (var reverse in new[] { false, true })
        {
            var random = new System.Random(73019);
            UnityEngine.Random.IntRange = random.Next;
            var counts = new Dictionary<string, int> { ["nearest"] = 0, ["middle"] = 0, ["boundary"] = 0 };
            for (var trial = 0; trial < 3000; trial++)
            {
                var points = new List<RushPoint> { Point(100, "nearest"), Point(125, "middle"), Point(150, "boundary"), Point(150.1f, "outside"), Point(1000, "far") };
                if (reverse) points.Reverse();
                var (w, s) = Setup(points); w.TickRush(s, false);
                var id = Current(s);
                Check(counts.ContainsKey(id), "only nearby sectors eligible"); counts[id]++;
                Check(NavMesh.Calls == 0, "random selection performs no navigation queries");
            }
            foreach (var count in counts.Values) Check(count > 850 && count < 1150, "nearby candidates have equal chances");
            Console.WriteLine($"Nearby roll reverse={reverse}: {string.Join(", ", counts.Select(p => p.Key + "=" + p.Value))}");
        }

        // Every concurrent squad keeps its rolled target until the approach begins.
        UnityEngine.Random.IntRange = (a, b) => 0;
        var (queued, squad) = Setup([Point(100, "near"), Point(140, "chosen"), Point(800, "far")]);
        queued.TickRush(squad, false); Check(Current(squad) == "chosen", "non-nearest target can win");
        UnityEngine.Random.IntRange = (_, _) => throw new Exception("queued work must not reroll target");
        Time.frameCount++; Time.time += .017f; queued.PumpWork();
        Check(squad.Leader.Objective.Location?.Position.x == 140 && NavMesh.Calls == 1, "only chosen path computed next frame");

        // Recompute the nearby pool from the bot's position after the first visit.
        UnityEngine.Random.IntRange = (a, b) => b - 1;
        var (next, mover) = Setup([Point(200, "first"), Point(250, "second"), Point(270, "third"), Point(800, "far")]);
        for (var frame = 0; frame < 400; frame++)
        {
            Time.frameCount = frame; Time.time = 1 + frame / 60f;
            if (frame % 30 == 0) next.TickRush(mover, false);
            next.PumpWork();
            if (mover.MainObjectives[0].Rush.Snapshot().Any(p => p.Id == "first" && p.State == "visited"))
                UnityEngine.Random.IntRange = (a, b) => 0;
            if (mover.Leader.Objective.Location is {} location)
            { mover.Leader.Position = location.Position; mover.Leader.Objective.Status = ObjectiveStatus.Finished; }
            if (mover.MainObjectives[0].Rush.Snapshot().Any(p => p.Id == "third" && p.State == "current")) break;
        }
        Check(Current(mover) == "third", "second roll uses new nearby pool and can choose non-nearest");
        Check(mover.MainObjectives[0].Rush.Snapshot().Single(p => p.Id == "first").State == "visited", "visited site excluded from next roll");

        // No alternative nearby, or coincident sectors, must still select safely.
        UnityEngine.Random.IntRange = (a, b) => 0;
        var (single, lone) = Setup([Point(100, "only-near"), Point(900, "far")]); single.TickRush(lone, false);
        Check(Current(lone) == "only-near", "single nearby target retained");
        var (zero, same) = Setup([Point(0, "zero-a"), Point(0, "zero-b"), Point(200, "far")], new(1000, 0, 0)); zero.TickRush(same, false);
        Check(Current(same) == "zero-b", "coincident points handled without division by zero");
        UnityEngine.Random.IntRange = null;
        Console.WriteLine($"PASS {checks} nearby Spawn Rush checks");
    }
}
