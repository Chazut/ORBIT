using Orbit.Entities;
using Orbit.Helpers;
using Orbit.Navigation;
using Orbit.Settings;
using Orbit.Systems;
using UnityEngine;
using UnityEngine.AI;

static class AirdropContinuationTests
{
    static int checks;
    static void Check(bool value, string reason) { checks++; if (!value) throw new Exception(reason); }
    static Waypoint Point(int id, WaypointCategory category = WaypointCategory.Synthetic)
        => new(id, category, "test", new(100, 0, 100), 1, new(), new(), null);
    static (Squad s, WaypointSystem w, AmbushSite site, AmbushDirector d) Setup()
    {
        ServerConfig.Ambush = new(); ServerConfig.Loot = new(); ServerConfig.MainObjectives = new();
        Time.time = 100; Time.frameCount = 0; UnityEngine.Random.value = 0;
        NavMesh.Route = null; NavMesh.Reachable = NavMesh.SampleOk = true; NavMesh.SampleOffset = default;
        Physics.Blocked = false; Orbit.Log.Messages.Clear();
        var s = new Squad(); s.Members.Add(new() { Id = 1, Squad = s, Position = new(100, 0, 100) });
        s.Objective.Location = Point(800); s.Objective.Duration = 200;
        var w = new WaypointSystem();
        var site = w.RegisterReleasedAirdrop(new() { transform = new() { position = new(120, 0, 100) } }, new(120, 0, 100));
        w.RegisterAmbushAirdrop(site.Drop);
        var d = new AmbushDirector(w);
        ServerConfig.Ambush.Average.AirdropChance = 1;
        ServerConfig.Ambush.Average.AirdropDurationMin = ServerConfig.Ambush.Average.AirdropDurationMax = 90;
        d.OnAirdropReleased(site, new[] { s });
        // Any unintended second selection would now fail, and any rerolled duration would be obvious.
        ServerConfig.Ambush.Average.AirdropChance = 0;
        ServerConfig.Ambush.Average.AirdropDurationMin = ServerConfig.Ambush.Average.AirdropDurationMax = 999;
        UnityEngine.Random.value = 1;
        return (s, w, site, d);
    }
    static void Begin(Squad s, WaypointSystem w, AmbushSite site)
    {
        var positions = s.Members.ToDictionary(a => a, a => new CoverPoint(a.Position, new(1, 0, 0), CoverCategory.Hard, CoverLevel.Sit));
        s.Camp.Begin(s, site, positions, w);
    }
    static void Arrive(Squad s)
    {
        foreach (var a in s.Members) { a.Position = a.Objective.Location.Position; a.Objective.Status = ObjectiveStatus.Finished; }
    }
    static void Resume(Squad s, WaypointSystem w, AmbushSite site, AmbushDirector d)
    {
        Time.time += 3;
        for (var i = 0; i < 100 && !s.Camp.Active; i++)
        { Time.frameCount++; Time.time += .02f; d.TryStartPending(s); }
        Check(s.Camp.Active && s.Camp.Site == site, "same crate resumes with chance now zero");
        Check(!s.Camp.AirdropPaused && s.Camp.Duration == 90, "duration never rerolled");
        Check(!s.Camp.VisitedAirdrops.Contains(site), "resumed crate still not visited");
    }
    public static void Run()
    {
        foreach (var stage in new[] { "pending", "approach", "holding", "loot" })
        {
            var (s, w, site, d) = Setup();
            if (stage != "pending") Begin(s, w, site);
            if (stage is "holding" or "loot")
            {
                Arrive(s); s.Camp.Tick(s, w); Time.time += stage == "loot" ? 90 : 20; s.Camp.Tick(s, w);
            }
            var held = s.Camp.Held;
            s.Leader.Bot.Memory.HaveEnemy = true;
            if (s.Camp.Active) s.Camp.Tick(s, w); else d.TryStartPending(s);
            Check(s.Camp.AirdropPaused && !s.Camp.Active && s.Camp.PendingAirdrop == site, stage + " interruption retains intent");
            Check(s.Camp.GetAirdropObjective()?.AirdropStage == "paused", stage + " RR row persists paused");
            Check(!s.Camp.ReservesPendingAirdrop && w.Claims.Count == 0, stage + " corpse dispatch and claims released");
            var pauseLogs = Orbit.Log.Messages.Count(x => x.Contains("state=paused"));
            for (var i = 0; i < 600; i++) { Time.time += .5f; d.TryStartPending(s); }
            Check(s.Camp.AirdropPaused && s.Camp.Held == held, stage + " long combat does not consume hold or route timeout");
            Check(Orbit.Log.Messages.Count(x => x.Contains("state=paused")) == pauseLogs, "no per-tick pause log spam");
            s.Leader.Bot.Memory.HaveEnemy = false;
            // Model queued own kill, approach, then actual inventory work before completion.
            var corpse = Point(901, WaypointCategory.Corpse); w.PendingKill = corpse; s.Leader.OwnKillCorpseIds.Add(corpse.Id);
            Time.time += 1; Check(!d.TryStartPending(s) && s.Camp.AirdropPaused, "queued own kill precedes airdrop resume");
            s.Leader.Objective.Location = corpse; s.Leader.Objective.Status = ObjectiveStatus.Moving;
            Time.time += 1; Check(!d.TryStartPending(s), "corpse approach not overwritten");
            s.Leader.InFlight = true; s.Leader.Objective.Status = ObjectiveStatus.Looting;
            Time.time += 1; Check(!d.TryStartPending(s), "inventory session not overwritten");
            s.Leader.InFlight = false; s.Leader.Objective.Status = ObjectiveStatus.Finished; s.CompletedPoiIds.Add(corpse.Id);
            s.Objective.Location = Point(802); // Underlying main may have changed during detour.
            Resume(s, w, site, d);
            Check(s.Camp.Held == held, "elapsed wait survives rebuild");
            Arrive(s); s.Camp.Tick(s, w); Time.time += 90 - held; s.Camp.Tick(s, w);
            Check(s.Camp.Looter != null, "remaining hold reaches real loot handoff");
            s.Camp.Looter.Objective.Status = ObjectiveStatus.Finished;
            Check(!s.Camp.Tick(s, w) && s.Camp.AirdropTarget == null, "finished crate clears intent");
            Check(s.Camp.VisitedAirdrops.Contains(site) && w.Claims.Count == 0, "completed visit releases all claims");
            Check(Orbit.Log.Messages.Count(x => x.StartsWith("AIRDROP CONTINUATION:") && x.Contains("state=completed")) == 1, "one explicit completion event");
        }
        foreach (var reason in new[] { "disabled", "missing", "extract", "dead", "solo-extract", "removed" })
        {
            var (s, w, site, d) = Setup(); Begin(s, w, site); s.Camp.Interrupt(s, "strategy deactivated");
            if (reason == "disabled") ServerConfig.Ambush.Airdrops.Enabled = false;
            if (reason == "missing") site.Drop = null;
            if (reason == "extract") s.ExtractRequested = true;
            if (reason == "dead") s.Leader.Player.HealthController.IsAlive = false;
            if (reason == "solo-extract") s.Leader.SoloExtractRequested = true;
            if (reason == "removed") d.Prune(new List<Squad>()); else d.TryStartPending(s);
            Check(s.Camp.AirdropTarget == null && !s.Camp.AirdropPaused, "terminal cancellation while paused: " + reason);
            Check(Orbit.Log.Messages.Any(x => x.Contains("state=abandoned")), "terminal reason recorded: " + reason);
        }
        {
            var (s, w, site, d) = Setup(); Begin(s, w, site); Arrive(s); s.Camp.Tick(s, w);
            Time.time += 90; s.Camp.Tick(s, w); s.Camp.Looter.Objective.Status = ObjectiveStatus.Failed;
            Check(!s.Camp.Tick(s, w) && s.Camp.AirdropTarget == null, "failed loot ends with bounded abandonment");
            Check(Orbit.Log.Messages.Any(x => x.Contains("state=abandoned reason=airdrop loot failed"))
                && !Orbit.Log.Messages.Any(x => x.Contains("state=completed")), "failed inventory is never called completed");
        }
        {
            var (s, w, site, d) = Setup(); Begin(s, w, site);
            var foreign = Point(999); s.Leader.Objective.Location = foreign;
            Check(!s.Camp.Tick(s, w) && s.Camp.AirdropPaused, "changed assignment pauses rather than forgets");
            Check(s.Leader.Objective.Location == foreign, "pause never clears foreign assignment");
            s.Members.Add(new() { Id = 2, Squad = s, Position = new(100, 0, 110) });
            Resume(s, w, site, d); Check(s.Camp.Slots.Count == 2, "formation rebuilt for new group");
        }
        {
            var (s, w, site, d) = Setup(); s.Leader.Position = new(300, 0, 100); d.TryStartPending(s);
            var approach = s.Camp.Approach; Check(approach != null, "route started");
            s.Leader.Bot.Memory.HaveEnemy = true; Check(approach.Tick() && approach.Failure == null, "queued route callback does not poison intent on combat");
            d.TryStartPending(s); Check(s.Camp.AirdropPaused && s.Camp.Approach == null, "director releases queued route on pause");
        }
        {
            var (s, w, site, d) = Setup(); Begin(s, w, site); Arrive(s); s.Camp.Tick(s, w);
            Time.time += 90; s.Camp.Tick(s, w);
            var crate = s.Camp.Looter.Objective.Location;
            Check(!s.Camp.PreserveInterruptedAirdropLoot(s, crate, w), "genuine inventory failure is not retried forever");
            s.Leader.Bot.Memory.IsUnderFire = true;
            Check(!s.Camp.PreserveInterruptedAirdropLoot(s, Point(990), w), "unrelated loot failure not intercepted");
            Check(s.Camp.PreserveInterruptedAirdropLoot(s, crate, w), "combat cancellation before strategy tick preserves crate");
            Check(s.Camp.AirdropPaused && !s.CompletedPoiIds.Contains(crate.Id), "cancelled loot not completed or blacklisted");
            s.Leader.Bot.Memory.IsUnderFire = false;
            Check(s.Camp.PreserveInterruptedAirdropLoot(s, crate, w), "late cancellation result still recognized while paused");
            Resume(s, w, site, d); Arrive(s); s.Camp.Tick(s, w);
            Check(s.Camp.Looter != null && s.Camp.Held == 90, "interrupted crate resumes looting without repeating hold");
            s.Camp.Interrupt(s, "strategy deactivated");
            Check(s.Camp.AirdropPaused, "second interruption retained");
            Resume(s, w, site, d);
        }
        {
            var (s, w, site, d) = Setup();
            var positions = s.Members.ToDictionary(a => a, a => new CoverPoint(a.Position, new(1,0,0), CoverCategory.Hard, CoverLevel.Sit));
            s.Camp.Begin(s, site, positions, w, directLoot: true);
            s.Camp.Interrupt(s, "strategy deactivated"); Time.time += 3;
            s.Camp.ResumeAirdrop(s); s.Camp.Begin(s, site, positions, w);
            Check(s.Camp.Duration == 0 && s.Camp.Tick(s, w) && s.Camp.Looter != null, "direct-loot fallback does not gain a new camp timer");
        }
        foreach (var deactivate in new[] { false, true })
        {
            var (s, w, site, d) = Setup(); Begin(s, w, site); Arrive(s); s.Camp.Tick(s, w);
            Time.time += 90; s.Camp.Tick(s, w); s.Camp.Looter.Objective.Status = ObjectiveStatus.Finished;
            s.Leader.Bot.Memory.HaveEnemy = true; s.ExtractRequested = true;
            if (deactivate) s.Camp.Interrupt(s, "strategy deactivated"); else s.Camp.Tick(s, w);
            Check(s.Camp.AirdropTarget == null && !s.Camp.AirdropPaused, "finished loot takes priority over interruption");
            Check(Orbit.Log.Messages.Any(x => x.Contains("state=completed reason=airdrop loot completed")), "success still recorded when loot triggers extraction");
        }
        Console.WriteLine($"PASS: {checks} airdrop continuation checks");
    }
}
