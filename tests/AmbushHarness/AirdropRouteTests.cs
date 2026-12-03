using Comfort.Common;
using EFT;
using EFT.Interactive;
using Orbit.Entities;
using Orbit.Navigation;
using Orbit.Helpers;
using Orbit.Systems;
using UnityEngine;
using UnityEngine.AI;

static class AirdropRouteTests
{
    static int checks;
    static void Check(bool value, string label) { checks++; if (!value) throw new Exception(label); }
    static (Squad, WaypointSystem, AmbushSite, AmbushDirector) Setup(float distance = 480)
    {
        Singleton<AbstractGame>.Instance = new();
        ServerConfig.Ambush = new(); ServerConfig.Ambush.Average.AirdropChance = 1;
        ServerConfig.MainObjectives = new(); ServerConfig.PlayerScav = new(); ServerConfig.Loot = new();
        Time.time = 10; Time.frameCount = 0; UnityEngine.Random.value = 0;
        NavMesh.Route = null; NavMesh.Reachable = NavMesh.SampleOk = true; NavMesh.SampleOffset = default;
        Physics.Blocked = false; Physics.LinecastQuery = null; Physics.GeometryQuery = null;
        var squad = new Squad();
        for (int i = 0; i < 3; i++) squad.Members.Add(new() { Id = i + 1, Squad = squad, Position = new(100, 0, 100 + i * 3) });
        var ws = new WaypointSystem { HaveCover = false };
        var site = ws.RegisterReleasedAirdrop(new LootableContainer { transform = new() { position = new(100 + distance, 200, 100) } }, new(100 + distance, 0, 100));
        var director = new AmbushDirector(ws); director.OnAirdropReleased(site, new[] { squad });
        Check(squad.Camp.PendingAirdrop == site, "airdrop chosen at release");
        return (squad, ws, site, director);
    }
    public static void Run()
    {
        // Long paths to the final destination fail, connected legs remain walkable.
        // Land and correct the estimate while the trip is in progress.
        foreach (var landAt in new[] { 25f, 999f })
        {
            var (s, w, site, director) = Setup();
            NavMesh.Route = (a, b, p) =>
            {
                var complete = Vector3.Distance(a, b) <= 81;
                p.status = complete ? NavMeshPathStatus.PathComplete : NavMeshPathStatus.PathPartial;
                p.corners = complete ? [a, b] : [a, Vector3.MoveTowards(a, b, 60)];
                return true;
            };
            var started = Time.time; var landed = false; var legsBefore = 0; var legsAfter = 0;
            Waypoint last = null;
            for (int i = 0; i < 8000 && !s.Camp.Active; i++)
            {
                Time.time += .05f; Time.frameCount++;
                if (!landed && Time.time - started >= landAt)
                {
                    site.Drop.transform.position = site.Position + new Vector3(4, 0, 2);
                    w.RegisterAmbushAirdrop(site.Drop); landed = true;
                }
                var calls = NavMesh.Calls;
                Check(director.TryStartPending(s), "advancing approach is not globally timed out");
                w.PumpWork();
                // Formation searches have their own bounded budget; approach itself <= 3 queries/frame.
                if (!s.Camp.Active && s.Camp.Approach?.Ready != true)
                    Check(NavMesh.Calls - calls <= 3, "route and queue share one slice per frame");
                if (s.Leader.Objective.Location != last)
                {
                    last = s.Leader.Objective.Location;
                    if (landed) legsAfter++; else legsBefore++;
                }
                foreach (var a in s.Members)
                    if (a.Objective.Location is { } order)
                        a.Position = Vector3.MoveTowards(a.Position, order.Position, .1f);
                if (!site.Landed) Check(s.Camp.Looter == null, "no loot before landing");
            }
            Check(s.Camp.Active && legsBefore > 0 && legsBefore + legsAfter > 4, "multiple reachable legs reach local formation: active="+s.Camp.Active+" legs="+legsBefore+" after="+legsAfter+" elapsed="+(Time.time-started)+" x="+s.Leader.Position.x+" log="+string.Join("\n",Orbit.Log.Messages.TakeLast(8)));
            Check(Time.time - started > 120, "real progress survives old 120-second cutoff");
            if (landed) Check(legsAfter > 2 && s.Camp.Looter != null, "same detour continues after landing through crate loot handoff");
            else
            {
                foreach (var a in s.Members) { a.Position = a.Objective.Location.Position; a.Objective.Status = ObjectiveStatus.Finished; }
                Check(s.Camp.Tick(s, w) && s.Camp.Looter == null, "arrival during descent waits for real landing");
                site.Drop.transform.position = site.Position; w.RegisterAmbushAirdrop(site.Drop);
                Check(s.Camp.Tick(s, w) && s.Camp.Looter != null, "later landing starts crate loot");
            }
            Check(!s.Camp.VisitedAirdrops.Contains(site), "formation alone never marks visited");
        }
        foreach (var reason in new[] { "stalled", "unreachable", "wrong-floor", "removed" })
        {
            var (s, w, site, director) = Setup();
            if (reason == "unreachable") NavMesh.Reachable = false;
            if (reason == "wrong-floor") NavMesh.SampleOffset = new(0, -5, 0);
            director.TryStartPending(s);
            Waypoint foreign = null;
            if (reason == "combat") s.Leader.Bot.Memory.HaveEnemy = true;
            if (reason == "removed") site.Drop = null;
            if (reason == "assignment")
            {
                foreign = new(99999, WaypointCategory.Synthetic, "foreign", new(20, 0, 20), 1, new(), new(), null);
                s.Leader.Objective.Location = foreign;
                site.Position += new Vector3(10, 0, 0); // Retarget must not overwrite the newer order.
            }
            for (int i = 0; i < 1500 && s.Camp.PendingAirdrop != null; i++)
            {
                Time.time += .05f; Time.frameCount++; director.TryStartPending(s); w.PumpWork();
            }
            Check(s.Camp.PendingAirdrop == null && !s.Camp.Active, "bounded failure or interruption: " + reason);
            Check(s.Camp.VisitedAirdrops.Contains(site), "definitively abandoned approach cannot reroll indefinitely");
            if (foreign != null) Check(s.Leader.Objective.Location == foreign, "foreign assignment preserved");
        }
        // Near the drop, formation still fails from the current side of the obstacle.
        // The fallback must move to the crate rather than repeat a static cover search.
        {
            var (s, w, site, director) = Setup(35);
            NavMesh.Reachable = false;
            for (int i = 0; i < 300 && s.Camp.Approach?.ToCrate != true; i++)
            { Time.frameCount++; Time.time += .01f; director.TryStartPending(s); }
            Check(s.Camp.Approach?.ToCrate == true, "failed local cover and direct paths continue staged approach to crate");
            NavMesh.Reachable = true;
            for (int i = 0; i < 600 && !s.Camp.Active; i++)
            {
                Time.time += .05f; Time.frameCount++; director.TryStartPending(s); w.PumpWork();
                foreach (var a in s.Members)
                    if (a.Objective.Location is { } order) a.Position = Vector3.MoveTowards(a.Position, order.Position, .25f);
            }
            Check(s.Camp.Active, "fallback reaches crate and completes formation");
        }
        File.WriteAllLines(OrbitTestPaths.Output("work/raid316-fixes/airdrop-events.log"), Orbit.Log.Messages);
        Console.WriteLine($"PASS {checks} raid316 staged airdrop checks");
    }
}
