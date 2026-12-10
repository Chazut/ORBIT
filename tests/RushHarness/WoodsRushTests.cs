using Comfort.Common;
using EFT;
using Orbit;
using Orbit.Entities;
using Orbit.Helpers;
using Orbit.Settings;
using Orbit.Systems;
using UnityEngine;
using UnityEngine.AI;

internal static class WoodsRushTests
{
    internal static void Run(Action<bool, string> check)
    {
        foreach (var ghost in new[] { false, true })
        foreach (var mode in new[] { "normal", "blocked", "interrupted", "expanded", "early", "estimate", "corrected" })
            RunRoute(check, ghost, mode);
    }

    // Recorded Woods point and nearby ground level, with synthetic connectivity.
    // Strategy runs every half second, the shared queue once per frame.
    private static void RunRoute(Action<bool, string> check, bool ghost, string mode)
    {
        Time.time = 1; Time.frameCount = 0; Singleton<AbstractGame>.Instance = new();
        ServerConfig.Rush = new(); ServerConfig.Rush.Average.Chance = 1;
        const float y = 22.923f;
        var target = new Vector3(286.75772f, y, -515.12415f);
        var savedY = mode == "estimate" ? 12.457f : mode == "corrected" ? y : -3.56f;
        var site = new RushPoint { Id = "woods", Name = "USECBaseCamp01 copy", Kind = "Custom", FloorId = "base",
            X = target.x, Z = target.z, Y = savedY, LootY = savedY, Radius = 28, CustomMode = "Camp", CampSeconds = 2 };
        var w = new WaypointSystem(); w.Setup([site], "Woods");
        w.TestShiftCovers = [new(target, new(1, 0, 0), Orbit.Navigation.CoverCategory.Hard, CoverLevel.Sit)];
        var s = new Squad();
        s.Members.Add(new() { Id = 1, Squad = s, Position = target - new Vector3(240, 0, 0), IsDormant = ghost });
        var actor = s.Leader;
        var main = w.RollRushMain(s); s.MainObjectives = [main];
        Log.InfoEnabled = true; Log.Messages.Clear();
        Physics.Blocked = Physics.Roof = Physics.SphereBlocked = false;
        Physics.GeometryQuery = (p, d) => (true, new RaycastHit { point = new(p.x, y, p.z), normal = Vector3.up, collider = new TerrainCollider() });
        NavMesh.SampleQuery = (p, radius) => (Math.Abs(p.y - y) <= radius, new(p.x, y, p.z));
        bool blocked = false;
        int previewCalls = 0;
        NavMesh.PathQuery = (a, b, path) =>
        {
            bool preview = Vector3.Distance(a, actor.Position) > .01f;
            if (preview) previewCalls++;
            var distance = Vector3.Distance(a, b);
            bool expandedOnly = mode == "expanded" && preview && Math.Abs(b.z - target.z) < 1;
            bool complete = !blocked && !expandedOnly && distance <= 81;
            path.status = complete ? NavMeshPathStatus.PathComplete : NavMeshPathStatus.PathPartial;
            path.corners = [a, complete ? b : a];
            return true;
        };
        int peak = 0;
        void Frame(bool strategy, bool combat = false)
        {
            Time.time += 1f / 60; Time.frameCount++;
            int before = NavMesh.Calls;
            if (strategy) w.TickRush(s, combat);
            w.PumpWork();
            peak = Math.Max(peak, NavMesh.Calls - before);
            check(peak <= 3, "Woods shared frame budget");
        }
        Frame(true);
        for (int i = 0; i < 90 && actor.Objective.Location == null; i++) Frame(false);
        var first = actor.Objective.Location;
        check(first != null && Time.frameCount < 75, "queued Woods ranking, repair and first order");
        int startup = Time.frameCount;
        check(main.Position == target && site.Y == savedY && !main.Completed, "terrain hint is local to this plan");
        check(Vector3.Distance(first.Position, target) > 100 && main.Rush.Status == "approach", "no distant camp");
        actor.Position = first.Position - new Vector3(12, 0, 0);
        for (int i = 1; i <= (mode == "early" ? 35 : 90); i++) Frame(i % 30 == 0);
        check(previewCalls > 0 && actor.Objective.Location == first, "preview never replaces an active order");
        if (mode == "interrupted")
        {
            Frame(true, true);
            check(actor.Objective.Location == null && main.Rush.Status == "paused", "combat interrupts preview");
            for (int i = 0; i < 16; i++) Frame(false);
            Frame(true);
            check(actor.Objective.Location == null, "interrupted preview cannot dispatch after combat");
            return;
        }
        actor.Position = first.Position - new Vector3(.5f, 0, 0);
        actor.Objective.Status = ObjectiveStatus.Finished;
        blocked = mode == "blocked";
        var calls = NavMesh.Calls;
        Frame(true);
        if (mode == "early")
        {
            for (int i = 0; i < 4 && actor.Objective.Location == first; i++) Frame(false);
            check(previewCalls == 23 && actor.Objective.Location != first, "finish queued work across early arrival");
        }
        else check(NavMesh.Calls == calls + 1, "one fresh path check from actual feet");
        if (blocked)
        {
            check(actor.Objective.Location == null && !main.Completed, "discard stale route");
            blocked = false;
            for (int i = 0; i < 12 && actor.Objective.Location == null; i++) Frame(false);
        }
        var second = actor.Objective.Location;
        check(second != null && second != first, "handoff without a strategy wait");
        if (mode == "expanded") check(Math.Abs(second.Position.z - target.z) > 1, "expanded detour prepared in flight");
        else
        {
            actor.Position = second.Position - new Vector3(10, 0, 0);
            for (int i = 1; i <= 30; i++) Frame(i == 30);
            actor.Position = second.Position; actor.Objective.Status = ObjectiveStatus.Finished;
            Frame(true);
            check(actor.Objective.Location != null && Vector3.Distance(actor.Objective.Location.Position, target) < 1,
                "last segment goes to corrected height");
            check(main.Rush.Status == "approach", "only actual arrival allows camping");
            for (int i = 0; i < 360 && !main.Completed; i++)
            {
                if (actor.Objective.Location is { } order)
                { actor.Position = order.Position; actor.Objective.Status = ObjectiveStatus.Finished; }
                Frame(i % 30 == 0);
            }
            check(main.Completed && main.Rush.Status == "completed" && actor.Position.y == y,
                "Woods camp completed on verified ground: " + main.Rush.Status);
        }
        Console.WriteLine($"PASS Woods {mode} ghost={ghost} first order={startup} frames, preview paths={previewCalls}, peak={peak}");
    }
}
