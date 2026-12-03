using System.Collections;
using System.Reflection;
using Comfort.Common;
using EFT;
using Orbit;
using Orbit.Entities;
using Orbit.Helpers;
using Orbit.Navigation;
using Orbit.Settings;
using Orbit.Systems;
using UnityEngine;
using UnityEngine.AI;

internal static class InitialKillSearchTests
{
    private static int _checks;
    private static readonly List<string> _logs = new();
    private static void Check(bool ok, string message) { _checks++; if (!ok) throw new Exception(message); }
    private static Waypoint Point(int id, Vector3 p, WaypointCategory kind = WaypointCategory.Synthetic)
        => new(id, kind, "test", p, 1, new(), new(), null);
    private static (WaypointSystem ws, AmbushDirector dir, Squad squad, MainObjective main) Setup(bool alternate = true)
    {
        _logs.AddRange(Log.Messages.Where(m => m.StartsWith("KILL AMBUSH SEARCH:"))); Log.Messages.Clear();
        Singleton<AbstractGame>.Instance = new(); ServerConfig.Ambush = new(); ServerConfig.MainObjectives = new();
        Time.time = 100; Time.frameCount = 0; Physics.Blocked = false; Physics.LinecastQuery = null;
        NavMesh.Reachable = true; NavMesh.SampleOk = true; NavMesh.SampleOffset = default; NavMesh.Route = null;
        UnityEngine.Random.value = 0; PerformanceJournal.Enabled = false; Log.InfoEnabled = true;
        var ws = new WaypointSystem(); ws.Add(Point(1, new(120, 0, 100)));
        if (alternate)
        {
            ws.Add(Point(2, new(170, 0, 100)));
            ws.Add(Point(3, new(120, 0, 160)));
            ws.Add(Point(4, new(50, 0, 100)));
        }
        var squad = new Squad(); squad.Members.Add(new() { Id = 1, Squad = squad, Position = new(100, 0, 100) });
        squad.Objective.Location = Point(99, new(120, 0, 100)); squad.Objective.Duration = 200;
        var main = new MainObjective { Type = MainObjectiveType.Kills, KillAmbush = true, Position = new(120, 0, 100),
            KillZoneCenter = new(120, 0, 100), KillZoneRadius = 80, KillsRoamTargetDuration = 224.049316f };
        squad.MainObjectives.Add(main);
        return (ws, new(ws), squad, main);
    }
    private static IDictionary Jobs(AmbushDirector dir) => (IDictionary)typeof(AmbushDirector)
        .GetField("_formations", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(dir);
    private static void Search((WaypointSystem ws, AmbushDirector dir, Squad squad, MainObjective main) t)
    {
        t.dir.TryStart(t.squad);
        for (var i = 0; Jobs(t.dir).Contains(t.squad) && i < 2000; i++)
        {
            Time.time += .02f; Time.frameCount++;
            var paths = NavMesh.Calls; var probes = t.ws.CoverQueries;
            t.dir.Prune([t.squad]); t.dir.TryStart(t.squad);
            Check(NavMesh.Calls - paths + t.ws.CoverQueries - probes <= 4, "initial search respects shared frame query budget");
        }
        Check(!Jobs(t.dir).Contains(t.squad), "initial search settles");
    }
    private static void Retry((WaypointSystem ws, AmbushDirector dir, Squad squad, MainObjective main) t)
    { Time.time = MathF.Max(Time.time, t.main.CampRetryAt) + .01f; Time.frameCount++; Search(t); }

    public static void Run()
    {
        // Raid311: no cover at any anchor, repeated calls must not recreate 44 searches.
        foreach (var ghost in new[] { false, true })
        {
            var t = Setup(); t.squad.Leader.IsDormant = ghost; t.ws.HaveCover = false;
            Search(t);
            Check(!t.main.Completed && t.main.CampSearchAttempt == 2 && t.main.CampSite == null, "first failure schedules alternate");
            var probes = t.ws.CoverQueries; t.dir.TryStart(t.squad);
            Check(t.ws.CoverQueries == probes, "cooldown performs no cover probes");
            for (var attempt = 2; attempt <= 4; attempt++)
            {
                Retry(t);
                Check(t.main.Completed == (attempt == 4), "only fourth anchor failure abandons main");
                Check(t.main.CampSearchAttempt == Math.Min(attempt + 1, 4), "next untried anchor is scheduled");
            }
            Check(t.main.CampState == "failed" && !t.squad.Camp.Active, "all four anchors exhausted");
            var anchors = t.main.CampRejectedAnchors;
            Check(anchors.Count == 3 && anchors.Distinct().Count() == 3, "every failed prior anchor is remembered once");
            for (var i = 0; i < anchors.Count; i++)
                for (var j = i + 1; j < anchors.Count; j++)
                    Check((anchors[i] - anchors[j]).sqrMagnitude >= 400f, "all tried anchors remain separated");
            Check(t.main.CampElapsed == 0 && t.main.CampStartedAt == 0, "roaming is never counted as held time");
            probes = t.ws.CoverQueries;
            for (var i = 0; i < 44; i++) { Time.time += 16; Time.frameCount++; t.dir.TryStart(t.squad); }
            Check(t.ws.CoverQueries == probes, "failed initial main cannot restart indefinitely");
            Check(Log.Messages.Any(m => m.Contains("state=failed") && m.Contains("no cover candidates")), "reason logged with Performance off");
        }
        {
            var t = Setup(); Physics.LinecastQuery = (from, to) => to.x < 150;
            Search(t); Check(!t.squad.Camp.Active && t.main.CampRejectedAnchors.Single() == new Vector3(120, 0, 100), "blocked first sightline rejected");
            Retry(t); Check(t.squad.Camp.Active && t.main.CampSite.Position == new Vector3(170, 0, 100), "alternate anchor obtains safe cover");
            Check(t.main.CampInitialSearchResolved && t.main.CampElapsed == 0, "cover selected without premature hold progress");
            t.squad.Leader.Position = t.squad.Leader.Objective.Location.Position;
            t.squad.Leader.Objective.Status = ObjectiveStatus.Finished; t.squad.Camp.Tick(t.squad, t.ws);
            Time.time += 224.1f; t.squad.Camp.Tick(t.squad, t.ws);
            Check(t.main.Completed && t.main.CampState == "completed", "alternate camp completes through real hold time");
        }
        foreach (var successAttempt in new[] { 3, 4 })
        {
            var t = Setup();
            Physics.LinecastQuery = (from, to) => successAttempt == 3 ? to.z < 150 : to.x >= 100;
            Search(t);
            for (var attempt = 2; attempt <= successAttempt; attempt++) Retry(t);
            var expected = successAttempt == 3 ? new Vector3(120, 0, 160) : new Vector3(50, 0, 100);
            Check(t.squad.Camp.Active && t.main.CampSite.Position == expected, "later untried anchor succeeds: " + successAttempt);
            Check(t.main.CampSearchAttempt == successAttempt && !t.main.Completed && t.main.CampElapsed == 0,
                "later anchor preserves attempt and real hold accounting");
            Check(t.main.CampRejectedAnchors.Count == successAttempt - 1, "all previous rejections preserved on success");
        }
        {
            var t = Setup(false); t.ws.Add(Point(2, new(170, 0, 100))); t.ws.HaveCover = false;
            Search(t); Retry(t); var probes = t.ws.CoverQueries; Retry(t);
            Check(t.main.Completed && t.main.CampSearchAttempt == 3 && t.main.CampState == "failed", "fewer than four eligible anchors abandons early");
            Check(t.ws.CoverQueries == probes && t.main.CampRejectedAnchors.Count == 2, "exhausted anchors cannot be revisited");
        }
        {
            var t = Setup(false); t.ws.HaveCover = false;
            // Duplicate positions, another floor, outside the zone, corpse and exit are not alternate anchors.
            t.main.ZoneFloorId = "upstairs"; t.main.Position = t.main.KillZoneCenter = new(120, 10, 100);
            t.ws.Add(Point(3, new(120, 10, 100))); t.ws.Add(Point(4, new(125, 10, 100)));
            t.ws.Add(Point(5, new(170, 0, 100))); t.ws.Add(Point(6, new(210, 10, 100)));
            t.ws.Add(Point(7, new(160, 10, 100), WaypointCategory.Corpse));
            t.ws.Add(Point(8, new(170, 10, 100), WaypointCategory.Exfil));
            Search(t); Retry(t);
            Check(t.main.Completed && t.main.CampFailure == "no alternate anchor in main zone and floor", "alternate respects zone/floor and separation");
        }
        foreach (var failure in new[] { "height", "off mesh", "path", "LOS" })
        {
            var t = Setup();
            if (failure == "height") NavMesh.SampleOffset = new(0, 3, 0);
            if (failure == "off mesh") NavMesh.SampleOk = false;
            if (failure == "path") NavMesh.Reachable = false;
            if (failure == "LOS") Physics.Blocked = true;
            Search(t); Retry(t); Retry(t); Retry(t);
            Check(t.main.Completed && !t.squad.Camp.Active && t.main.CampSearchAttempt == 4, "all anchors retain safety: " + failure);
        }
        {
            var t = Setup(); var started = Time.time;
            for (var attempt = 1; attempt <= 4; attempt++)
            {
                if (attempt > 1) { Time.time = t.main.CampRetryAt + .1f; Time.frameCount++; }
                t.dir.TryStart(t.squad); Time.time += 30; t.dir.Prune([t.squad]);
                Check(t.main.Completed == (attempt == 4), "30s timeout advances through all four attempts");
                Check(t.main.CampSearchAttempt == Math.Min(attempt + 1, 4), "timeout keeps bounded attempt counter");
            }
            Check(t.main.CampState == "failed" && Time.time - started >= 135f && Time.time - started < 135.5f,
                "four full searches and three cooldowns abandon after about 135s");
        }
        {
            var t = Setup(); t.dir.TryStart(t.squad);
            for (var i = 0; i < 3; i++)
            {
                Time.time += 11; t.squad.Leader.Position += new Vector3(11, 0, 0); t.dir.Prune([t.squad]);
                if (i < 2) { Time.time = t.main.CampRetryAt + .1f; Time.frameCount++; t.dir.TryStart(t.squad); }
            }
            Check(t.main.CampSearchAttempt == 2 && !t.main.Completed, "movement restarts retain accumulated search budget");
        }
        foreach (var interrupt in new[] { "combat", "ghost combat", "corpse", "extract", "disabled", "member" })
        {
            var t = Setup(); t.dir.TryStart(t.squad); Time.time += 1;
            if (interrupt == "combat") t.squad.CombatCallerMemberIdx = 0;
            if (interrupt == "ghost combat") t.squad.GhostFightUntil = Time.time + 300;
            if (interrupt == "corpse") t.squad.Leader.InFlight = true;
            if (interrupt == "extract") t.squad.ExtractRequested = true;
            if (interrupt == "disabled") ServerConfig.Ambush.Enabled = false;
            if (interrupt == "member") t.squad.Leader.IsActive = false;
            t.dir.Prune([t.squad]); Time.time += 300; t.dir.TryStart(t.squad);
            Check(!t.main.Completed && t.main.CampSearchAttempt == 1 && t.main.CampInitialSearchElapsed < 2, "interrupt does not consume attempts/time: " + interrupt);
            t.squad.CombatCallerMemberIdx = -1; t.squad.GhostFightUntil = 0; t.squad.Leader.InFlight = false;
            t.squad.ExtractRequested = false; ServerConfig.Ambush.Enabled = true; t.squad.Leader.IsActive = true;
            Retry(t); Check(t.squad.Camp.Active && t.main.CampSearchAttempt == 1, "same anchor resumes safely after " + interrupt);
        }
        {
            var t = Setup(); t.dir.TryStart(t.squad); Time.time += 31; t.dir.Prune([]);
            Check(Jobs(t.dir).Count == 0 && !t.main.Completed && !t.squad.Camp.Active, "removed squad releases pending calculation");
            Check(t.main.CampSearchAttempt == 1, "removed squad does not consume timed-out search attempt");
        }
        {
            var t = Setup(); t.dir.TryStart(t.squad); t.squad.MainObjectives.Clear();
            t.dir.Prune([t.squad]);
            Check(Jobs(t.dir).Count == 0 && !t.main.Completed && !t.squad.Camp.Active, "removed main cannot acquire stale cover");
        }
        _logs.AddRange(Log.Messages.Where(m => m.StartsWith("KILL AMBUSH SEARCH:")));
        File.WriteAllLines(OrbitTestPaths.Output("work/raid311-rengoku-fix/initial-search-messages.log"), _logs);
        Physics.LinecastQuery = null; PerformanceJournal.Enabled = true;
        Console.WriteLine($"PASS {_checks} initial Kill Ambush search checks");
    }
}
