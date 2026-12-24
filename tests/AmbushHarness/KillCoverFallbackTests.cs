using Orbit;
using Orbit.Entities;
using Orbit.Helpers;
using Orbit.Navigation;
using Orbit.Settings;
using Orbit.Systems;
using UnityEngine;
using UnityEngine.AI;

internal static class KillCoverFallbackTests
{
    private static int checks;
    private static void Check(bool ok, string why) { checks++; if (!ok) throw new Exception(why); }
    private static (WaypointSystem ws, Squad squad, MainObjective main, AmbushSite site) Setup()
    {
        ServerConfig.Ambush = new(); ServerConfig.Ambush.Hotspots.DistanceMin = 10; ServerConfig.Ambush.Hotspots.DistanceMax = 35;
        ServerConfig.Ambush.RequireCover = true;
        NavMesh.SampleQuery = null; NavMesh.SampleOk = true; NavMesh.SampleOffset = default; NavMesh.Reachable = true; NavMesh.Route = null;
        Physics.GeometryQuery = null; Physics.LinecastQuery = null; Physics.Blocked = false;
        Time.time = 100; Time.frameCount = 0; Log.InfoEnabled = true; PerformanceJournal.Enabled = false;
        var ws = new WaypointSystem { HaveCover = false };
        var center = new Vector3(120, 0, 100);
        ws.Add(new Waypoint(1, WaypointCategory.Synthetic, "anchor", center, 1, new(), new(), null));
        var squad = new Squad(); squad.Members.Add(new Agent { Squad = squad, Position = new(100, 0, 100) });
        var main = new MainObjective { Type = MainObjectiveType.Kills, KillAmbush = true, Position = center,
            KillZoneCenter = center, KillZoneRadius = 80 };
        squad.MainObjectives.Add(main);
        return (ws, squad, main, ws.CreateKillMainCampSite(main));
    }
    private static void Wall(Vector3 feet, int layer = 0)
        => Physics.GeometryQuery = (origin, direction) => (true, new RaycastHit {
            point = feet + Vector3.up + direction, normal = direction * -1, collider = new() { gameObject = new() { layer = layer } } });
    private static CoverPoint? Search(WaypointSystem ws, Squad squad, AmbushSite site, AmbushSearchBudget budget, List<Vector3> occupied = null)
    {
        using var it = ws.SearchAmbushCover(squad.Leader, site, ServerConfig.Ambush.For(site.Kind), occupied ?? new(), budget).GetEnumerator();
        for (var step = 0; step < 5000; step++)
        {
            var paths = NavMesh.Calls; var rays = Physics.Calls; var native = ws.CoverQueries;
            var more = it.MoveNext();
            Check(NavMesh.Calls - paths <= 1 && Physics.Calls - rays <= 1 && ws.CoverQueries - native <= 1, "each step bounds expensive queries");
            if (!more) return null;
            if (it.Current.HasValue) return it.Current;
        }
        throw new Exception("unbounded cover search");
    }
    internal static void Run()
    {
        foreach (var layer in new[] { 0, 1 })
        {
            var t = Setup(); Wall(new(140, 0, 100), layer); var budget = new AmbushSearchBudget();
            var result = Search(t.ws, t.squad, t.site, budget);
            Check(result.HasValue && result.Value.Position == new Vector3(140, 0, 100), "raid414: usable physical shelter replaces missing hints");
            Check(result.Value.Category == (layer == 0 ? CoverCategory.Hard : CoverCategory.Soft), "wall/foliage kind preserved");
            Check(budget.Source == "geometry" && budget.GeometryProbes > 0 && budget.NativeQueries > 0 && budget.Rejections == "none", "successful fallback diagnosed");
        }
        foreach (var reason in new[] { "path", "LOS", "floor", "height", "zone", "near", "far", "spacing", "no mesh", "no wall" })
        {
            var t = Setup(); Wall(new(140, 0, 100));
            var occupied = new List<Vector3>();
            if (reason == "path") NavMesh.Reachable = false;
            if (reason == "LOS") Physics.Blocked = true;
            if (reason == "floor") t.site.Scope.FloorId = "upstairs";
            if (reason == "height") NavMesh.SampleQuery = (p, radius) => (true, radius == 8 ? new(p.x, 3, p.z) : p);
            if (reason == "zone") t.site.ZoneRadius = 5;
            if (reason == "near") Wall(new(125, 0, 100));
            if (reason == "far") Wall(new(160, 0, 100));
            if (reason == "spacing") occupied.Add(new(140, 0, 100));
            if (reason == "no mesh") NavMesh.SampleOk = false;
            if (reason == "no wall") Physics.GeometryQuery = null;
            var budget = new AmbushSearchBudget();
            Check(!Search(t.ws, t.squad, t.site, budget, occupied).HasValue, "fallback cannot bypass " + reason);
            Check(budget.GeometryProbes > 0 && budget.GeometryProbes <= 256 * 4 && budget.Remaining >= 0, "fallback work bounded for " + reason);
            Check(budget.Source == "none", "failure never reports a chosen source");
        }
        {
            var t = Setup(); t.ws.HaveCover = true; Wall(new(140, 0, 100)); var budget = new AmbushSearchBudget();
            Check(Search(t.ws, t.squad, t.site, budget).HasValue && budget.GeometryProbes == 0, "native shelter remains preferred");
        }
        {
            var t = Setup(); Wall(new(140, 0, 100));
            t.site.CoversReady = true; t.site.CoversRadius = 35;
            for (var i = 0; i < 40; i++) t.site.Covers.Add(new(new(100, 0, 100 + i * .1f), default, CoverCategory.Hard, CoverLevel.Sit));
            Physics.LinecastQuery = (from, to) => from.x < 120;
            var budget = new AmbushSearchBudget();
            Check(Search(t.ws, t.squad, t.site, budget).HasValue && budget.Source == "geometry", "unusable hints leave path budget for physical fallback");
            Check(budget.Remaining > 0 && budget.Remaining < 4, "reserved path budget used by fallback");
        }
        {
            var t = Setup(); t.ws.CoverQuery = p => p.y == 1 ? [new(p, default, CoverCategory.Hard, CoverLevel.Sit)] : [];
            NavMesh.SampleQuery = (p, radius) => (true, radius == 8 ? new(p.x, 1, p.z) : p);
            var budget = new AmbushSearchBudget();
            Check(Search(t.ws, t.squad, t.site, budget).HasValue && budget.GeometryProbes == 0, "native collection follows local ground height");
        }
        {
            var t = Setup(); t.site.Scope.FloorId = "upstairs"; var budget = new AmbushSearchBudget();
            Search(t.ws, t.squad, t.site, budget);
            Check(budget.GroundFloorRejected > 0 && t.ws.CoverQueries == 0, "wrong-floor sampling cannot collect another floor's hints");
        }
        {
            var t = Setup(); Wall(new(140, 0, 100));
            using var formation = new CampFormationSearch(t.ws, t.squad, t.site, t.main);
            Check(t.main.CampSearchRadius == 35, "telemetry uses effective radius before first step");
            while (formation.Step()) { Time.frameCount++; Time.time += .02f; }
            Check(formation.Success && formation.Positions.Count == 1, "physical cover forms actual camp");
            Check(Log.Messages.Last().Contains("CAMP COVER SEARCH:") && Log.Messages.Last().Contains($"radius={35f:F1}m")
                && Log.Messages.Last().Contains("source=geometry"), "summary available without performance logging");
            var count = Log.Messages.Count; formation.Dispose(); Check(Log.Messages.Count == count, "cleanup logs once");
        }
        {
            var t = Setup(); t.main.CampInitialSearchResolved = true; t.main.CampSearchRadius = 0;
            using var resumed = new CampFormationSearch(t.ws, t.squad, t.site, t.main);
            Check(t.main.CampSearchRadius == 35, "resumed Kill searches also publish radius");
            t.squad.CombatCallerMemberIdx = 0;
            Check(!resumed.Step() && resumed.Cancelled && resumed.Positions.Count == 0, "combat cancels fallback immediately");
            Check(Log.Messages.Last().Contains("state=cancelled"), "cancellation distinct from exhausted search");
        }
        {
            var t = Setup(); t.site.Kind = CampSiteKind.Extract; t.main.CampSearchRadius = 112.5f;
            using var expanded = new CampFormationSearch(t.ws, t.squad, t.site, t.main);
            Check(t.main.CampSearchRadius == 112.5f, "extract expansion is preserved");
        }
        {
            var t = Setup(); t.site.Kind = CampSiteKind.Airdrop; Wall(new(140, 0, 100)); var budget = new AmbushSearchBudget();
            Check(!Search(t.ws, t.squad, t.site, budget).HasValue && budget.GeometryProbes == 0, "airdrop direct-loot fallback is unchanged");
        }
        {
            var t = Setup(); t.site.Kind = CampSiteKind.Extract; Wall(new(150, 0, 100));
            Physics.LinecastQuery = (eye, target) => target.x < eye.x - 1;
            var budget = new AmbushSearchBudget();
            Check(!Search(t.ws, t.squad, t.site, budget).HasValue, "Streets: a lateral lane beside a blind building cannot qualify an exit post");
            t = Setup(); t.site.Kind = CampSiteKind.Extract; Wall(new(150, 0, 100));
            Physics.LinecastQuery = (eye, target) => false;
            budget = new AmbushSearchBudget();
            Check(Search(t.ws, t.squad, t.site, budget).HasValue && budget.Source == "geometry", "extract geometry fallback accepts a visible exit");
            Physics.LinecastQuery = (eye, target) => true;
            budget = new AmbushSearchBudget();
            Check(!Search(t.ws, t.squad, t.site, budget).HasValue && budget.Rejected.ContainsKey("no visible extract approach"), "fully blind posts rejected without exhausting a frame");
        }
        {
            var t = Setup(); ServerConfig.Ambush.RequireCover = false; var budget = new AmbushSearchBudget();
            Check(Search(t.ws, t.squad, t.site, budget).HasValue && budget.Source == "open", "open position remains opt-in when cover is not required");
        }
        Directory.CreateDirectory(OrbitTestPaths.Repo("work/raid414-ambush-20261110"));
        File.WriteAllLines(OrbitTestPaths.Repo("work/raid414-ambush-20261110/cover-messages.log"), Log.Messages.Where(m => m.StartsWith("CAMP COVER SEARCH:") || m.StartsWith("AMBUSH COVER:")));
        Setup();
        Console.WriteLine($"PASS {checks} Kill cover fallback regression checks");
    }
}
