using System.Text.Json;
using Comfort.Common;
using EFT;
using Orbit.Entities;
using Orbit.Helpers;
using Orbit.Settings;
using Orbit.Systems;
using UnityEngine;
using UnityEngine.AI;

static class SpawnStartTests
{
    static int checks;
    static void Check(bool value, string message) { checks++; if (!value) throw new Exception(message); }
    static void Reset()
    {
        Time.time = 1; Time.frameCount = 0; Singleton<AbstractGame>.Instance = new();
        ServerConfig.Rush = new(); ServerConfig.Rush.Average.Chance = 1; ServerConfig.Rush.Average.SpawnWeight = 1;
        NavMesh.Route = null; NavMesh.Result = null; NavMesh.PathQuery = null; NavMesh.SampleQuery = null;
        NavMesh.Reachable = NavMesh.SampleOk = true; NavMesh.SampleOffset = default; NavMesh.Calls = 0;
        UnityEngine.Random.value = 0;
        UnityEngine.Random.IntRange = (a, b) => b - 1;
    }
    static List<RushPoint> Sectors()
    {
        var json = JsonDocument.Parse(File.ReadAllText(OrbitTestPaths.Repo("work/spawn-rush-start-fix/raid219-sectors.json")));
        return json.RootElement.EnumerateArray().Select(p => new RushPoint {
            Id = p.GetProperty("id").GetString(), Name = p.GetProperty("name").GetString(), Kind = "Spawn",
            X = p.GetProperty("x").GetSingle(), Y = p.GetProperty("y").GetSingle(), Z = p.GetProperty("z").GetSingle(),
            Radius = 30, SearchSeconds = 1
        }).ToList();
    }
    static Squad Add(WaypointSystem w, Vector3 position, bool ghost = false)
    {
        var s = new Squad { SpawnPosition = position };
        s.Members.Add(new() { Squad = s, Position = position, IsDormant = ghost });
        s.MainObjectives = [w.RollRushMain(s)];
        Check(s.MainObjectives[0] != null, "opening spawn plan exists");
        return s;
    }
    static void Frame(int frame, WaypointSystem w, params Squad[] squads)
    {
        Time.frameCount = frame; Time.time = 1 + frame / 60f;
        Singleton<AbstractGame>.Instance.GameTimer.PastTime = TimeSpan.FromSeconds(frame / 60f);
        var before = NavMesh.Calls;
        if (frame % 30 == 0) foreach (var s in squads) w.TickRush(s, false);
        w.PumpWork();
        Check(NavMesh.Calls - before <= 3, "shared navigation budget, at most three path calls in a frame");
    }
    static RushPoint Point(float x, string id) => new() { Id = id, Name = id, Kind = "Spawn", X = x, SearchSeconds = 1, Radius = 1 };

    public static void Run(bool baseline)
    {
        foreach (var ghost in new[] { false, true })
        {
            Reset(); var w = new WaypointSystem(); var sites = Sectors(); w.Setup(sites, "bigmap");
            var origin = new Vector3(-1.93f, -5.30f, 126.95f); var s = Add(w, origin, ghost);
            var complete = new HashSet<string> { "spawn-10", "spawn-13", "spawn-15", "spawn-17", "spawn-18" };
            var distantQueries = 0;
            NavMesh.PathQuery = (a, b, p) => {
                var site = sites.Find(x => Vector3.Distance(new(x.X, x.Y, x.Z), b) < .1f);
                if (site != null && !complete.Contains(site.Id)) {
                    distantQueries++; p.status = NavMeshPathStatus.PathPartial; p.corners = [a, Vector3.MoveTowards(a, b, 80)];
                } else { p.status = NavMeshPathStatus.PathComplete; p.corners = [a, b]; }
                return true;
            };
            int frame = 0;
            for (; frame < 3600 && s.Leader.Objective.Location == null; frame++) Frame(frame, w, s);
            var elapsed = (frame - 1) / 60f;
            Check(s.Leader.Objective.Location != null, "movement order issued");
            Check(s.MainObjectives[0].Rush.Snapshot().Single(p => p.State == "current").Id == "spawn-10", "same nearest target as recorded raid");
            if (baseline) Check(elapsed > 35 && distantQueries == 18, "old delay reproduced through all distant sectors");
            else { Check(elapsed < 1, "first order within one second"); Check(distantQueries == 0 && NavMesh.Calls == 1, "no path ranking, only selected travel path"); }
            Console.WriteLine($"{(baseline ? "BASELINE" : "CURRENT")} raid219 ghost={ghost}: first order {elapsed:F3}s, paths={NavMesh.Calls}, distant sectors={distantQueries}");
        }
        if (baseline) { Console.WriteLine($"PASS {checks} baseline checks"); return; }

        // Pending staged navigation resumes between the 0.5s strategy ticks.
        Reset(); var staged = new WaypointSystem(); staged.Setup([Point(200, "near"), Point(800, "far")]);
        var squad = Add(staged, new());
        NavMesh.PathQuery = (a, b, p) => { p.status = b.x > 100 ? NavMeshPathStatus.PathPartial : NavMeshPathStatus.PathComplete; p.corners = [a, b.x > 100 ? new(80, 0, 0) : b]; return true; };
        for (int f = 0; f < 30 && squad.Leader.Objective.Location == null; f++) Frame(f, staged, squad);
        Check(squad.Leader.Objective.Location?.Position.x == 80 && Time.time < 1.5f, "staged leg issued before next strategy tick");
        Check(!squad.MainObjectives[0].Completed, "partial route is not a visit");

        // Many opening squads share the same queue without multiplying path work per frame.
        Reset(); var shared = new WaypointSystem(); shared.Setup([Point(200, "near"), Point(900, "far")]);
        var squads = Enumerable.Range(0, 12).Select(_ => Add(shared, new())).ToArray();
        for (int f = 0; f < 60 && squads.Any(s => s.Leader.Objective.Location == null); f++) Frame(f, shared, squads);
        Check(squads.All(s => s.Leader.Objective.Location != null), "all twelve squads receive an order within a second");

        // A queued approach must recheck combat, extraction, and the absolute opening deadline.
        foreach (var reason in new[] { "combat", "extraction", "deadline" }) {
            Reset(); var w = new WaypointSystem(); w.Setup([Point(200, "near")]); var s = Add(w, new()); Frame(0, w, s);
            if (reason == "combat") s.Leader.IsActive = false;
            if (reason == "extraction") s.ExtractRequested = true;
            Time.frameCount = 1; Time.time += .016f;
            if (reason == "deadline") Singleton<AbstractGame>.Instance.GameTimer.PastTime = TimeSpan.FromSeconds(301);
            w.PumpWork(); Check(s.Leader.Objective.Location == null && NavMesh.Calls == 0, "queued movement respects " + reason);
        }
        // Completion starts a fresh nearest-sector selection from the current position.
        Reset(); var next = new WaypointSystem(); next.Setup([Point(200, "first"), Point(250, "second"), Point(900, "far")]);
        var mover = Add(next, new());
        for (int f = 0; f < 180; f++) {
            Frame(f, next, mover);
            if (mover.Leader.Objective.Location != null) { mover.Leader.Position = mover.Leader.Objective.Location.Position; mover.Leader.Objective.Status = ObjectiveStatus.Finished; }
            if (mover.MainObjectives[0].Rush.Snapshot().Any(p => p.Id == "second" && p.State == "current")) break;
        }
        Check(mover.MainObjectives[0].Rush.Snapshot().Any(p => p.Id == "second" && p.State == "current"), "second nearest sector selected without scanning far routes");
        Console.WriteLine($"PASS {checks} Spawn Rush startup checks");
    }
}
