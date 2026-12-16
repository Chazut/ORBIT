using System;
using EFT.Interactive;
using Orbit.Entities;
using Orbit.Navigation;
using UnityEngine;
using UnityEngine.AI;

internal static class WallLootApproachTests
{
    // Customs, FadeMan_TV at 334.8 seconds. Endpoints extracted from the suitcase collider
    // and the installed Waypoints bigmap mesh. The original waypoint lies outside the warehouse.
    private static readonly Vector3 feet = new(421.29f, 1.25f, -87.45f);
    private static readonly Vector3 waypoint = new(420.49f, 1.25f, -87.97f);
    private static readonly Vector3 centre = new(419.36645f, 1.867f, -87.83107f);
    private static readonly Vector3 stand = new(418.8529f, 1.4f, -87.8008f);
    internal static void Run(Action<bool,string> check)
    {
        Shatun(check);
        CompareRoomArrival(check);
        var propTarget = new LootableContainer { Collider = new Collider() };
        foreach (var prop in new[] { "lamp_custom_Trailer", "tent_bed", "small_loot_container", "trailer_park", "boat_trailer", "tent_rope" })
        {
            var collider = new Collider { name = prop };
            Physics.SegmentHit = (a,b) => new RaycastHit { collider = collider, normal = new Vector3(1,0,0), distance = .5f };
            try { check(LootVisibility.Check(new Vector3(2,0,0), propTarget, out _), "loot remains accessible past " + prop); }
            finally { Physics.SegmentHit = null; }
        }
        var fabric = new Collider { name = "Military_tent_02_BALLISTIC_fabric" };
        foreach (var normal in new[] { Vector3.up, new Vector3(.6f,.8f,0) })
        {
            Physics.SegmentHit = (a,b) => new RaycastHit { collider = fabric, normal = normal, distance = .5f };
            try { check(!LootVisibility.Check(new Vector3(2,0,0), propTarget, out _), "fabric roof or sloping side blocks the segment"); }
            finally { Physics.SegmentHit = null; }
        }
        check(LootVisibility.Check(new Vector3(2,0,0), propTarget, out _), "open flap or open cargo door needs no detour");
        foreach (var shell in new[] { "sklad_concrete", "camo_tent_01_BALLISTIC_fabric", "container_12m_red_new", "Trailer_01_door_left", "prizep_krone_box_liner_update" })
        foreach (var arrival in new[] { "waypoint", "nav-snap", "blocked-session" })
        foreach (bool connected in new[] { true, false })
        foreach (bool dormant in new[] { false, true })
        {
            var scene = new Scenario();
            scene.Squad.ExtractRequested = false;
            var suitcase = new LootableContainer { Collider = new Collider {
                bounds = new Bounds { min = centre - Vector3.up * .15f, max = centre + Vector3.up * .15f } } };
            var loc = new Waypoint(304, WaypointCategory.ContainerLoot, "plastic_suitcase_140_open_cover",
                waypoint, arrival == "nav-snap" ? .25f : 1f, new(), new(), suitcase);
            var bot = scene.Add(false, feet, ObjectiveStatus.None, location: loc);
            bot.IsDormant = dormant;
            var partition = new Collider { name = "concrete 1", transform = new Transform {
                parent = new Transform { name = shell } },
                SurfaceProbe = ray => new RaycastHit { distance = .1f, normal = -ray.direction } };
            // Also exercise a barrier that appears after navigation or interaction starts.
            bool barrierPresent = arrival == "waypoint";
            Physics.SegmentHit = (a,b) =>
            {
                if (!barrierPresent) return null;
                // Local plane of the concrete partition, from the map collision mesh.
                var normal = new Vector3(.99f,0,-.15f);
                float da = Vector3.Dot(a - new Vector3(420.16f,1.8f,-87.6f), normal);
                float db = Vector3.Dot(b - new Vector3(420.16f,1.8f,-87.6f), normal);
                if (da * db >= 0) return null;
                float t = da / (da-db);
                return new RaycastHit { collider = partition, normal = normal, point = a+(b-a)*t, distance = (b-a).magnitude*t };
            };
            NavMesh.Sampler = (seed, radius) => stand;
            NavMesh.Route = (start,end,path) =>
            {
                check((start-feet).sqrMagnitude < .001f && (end-stand).sqrMagnitude < .001f, "path query uses bot feet and item-side stand");
                path.status = connected ? NavMeshPathStatus.PathComplete : NavMeshPathStatus.PathPartial;
                return true;
            };
            try
            {
                scene.Tick(1);
                barrierPresent = true;
                if (arrival == "nav-snap") bot.Movement.Status = MovementStatus.Stopped;
                if (arrival == "blocked-session")
                {
                    bot.Objective.Status = ObjectiveStatus.Looting;
                    WallLootApproach.ResumeAfterBlockedSession(bot);
                }
                else scene.Tick(2);
                check(bot.Objective.Status == ObjectiveStatus.Moving, "cannot open the suitcase through the warehouse partition");
                scene.Tick(3);
                if (!connected)
                {
                    for (int i=0; i<26; i++) scene.Tick(3.1f+i*.15f);
                    check(bot.Objective.Status == ObjectiveStatus.Failed && scene.Movement.Orders == (arrival == "waypoint" ? 0 : 1), "partial paths exhaust the search without a claim");
                    continue;
                }
                int expectedOrders = arrival == "waypoint" ? 1 : 2;
                check(scene.Movement.Orders == expectedOrders && scene.Movement.Destination.Equals(stand), "orders normal travel to the accessible side");
                bot.Position = new Vector3(419.5f,.85f,-82.5f);
                scene.Tick(10);
                bot.Position = new Vector3(410f,1.35f,-98.5f);
                scene.Tick(22);
                check(bot.Objective.Status == ObjectiveStatus.Moving && scene.Movement.Orders == expectedOrders, "keeps the detour while it leads away from the suitcase");
                bot.Position = stand;
                scene.Tick(26);
                check(bot.Objective.Status == ObjectiveStatus.Looting, "claims the suitcase on its side, outside original waypoint radius");
                var poi = bot.Objective.Location;
                WallLootApproach.ResumeAfterBlockedSession(bot);
                bot.Objective.WallApproach = WallLootApproach.CreateDetour(bot);
                check(bot.Objective.StandBlocked(poi, stand, Time.time), "Sparja: redispatch keeps the failed stand");
                check(!new Objective().StandBlocked(poi, stand, Time.time), "Teammates retain independent access");
                check(!bot.Objective.StandBlocked(poi, stand + new Vector3(0,0,.7f), Time.time), "A different approach remains eligible");
                check(!bot.Objective.StandBlocked(poi, stand, Time.time + 60), "A changed scene can be retried later");
                var relay = new Objective();
                var shelf = poi.Position;
                check(relay.CanSkipTravel(poi, shelf, Time.time), "first in-radius dispatch can claim loot");
                relay.RejectStand(poi, shelf, Time.time);
                check(!relay.CanSkipTravel(poi, shelf, Time.time + 1), "Shoreline relay cannot skip the detour on redispatch");
                check(new Objective().CanSkipTravel(poi, shelf, Time.time + 1), "another squad member can try the shelf");
                check(relay.CanSkipTravel(poi, shelf, Time.time + 60), "the shelf is eligible after the normal cooldown");
                check(!relay.CanSkipTravel(poi, shelf + Vector3.up * 100f, Time.time + 60), "cooldown expiry never bypasses distance");
                int dispatched = scene.Movement.Orders;
                scene.Tick(27);
                check(scene.Movement.Orders == dispatched && bot.Objective.Status == ObjectiveStatus.Moving,
                    "A failed interaction cannot reclaim or dispatch the same snapped stand");
                bot.Objective.WallApproach.NextSample = 25;
                scene.Tick(28);
                check(bot.Objective.Status == ObjectiveStatus.Failed && scene.Movement.Orders == dispatched,
                    "Exhaustion cannot re-offer a rejected furniture stand");
            }
            finally { Physics.SegmentHit = null; NavMesh.Route = null; NavMesh.Sampler = null; }
        }
    }

    private static void CompareRoomArrival(Action<bool,string> check)
    {
        var goal = new Vector3(-512.72f,15.52f,-392.84f);
        foreach (bool ghost in new[] { false, true })
        foreach (bool container in new[] { false, true })
        foreach (bool room in new[] { false, true })
        foreach (var (distance,status,expected) in new[] {
            (1f,MovementStatus.Moving,ObjectiveStatus.Looting),
            (2f,MovementStatus.Moving,ObjectiveStatus.Moving),
            (3.37f,MovementStatus.Stopped,ObjectiveStatus.Looting),
            (4f,MovementStatus.Stopped,ObjectiveStatus.Looting),
            (4.1f,MovementStatus.Stopped,ObjectiveStatus.Failed),
            (2f,MovementStatus.Failed,ObjectiveStatus.Failed)
        })
        {
            var scene = new Scenario();
            scene.Squad.ExtractRequested = false;
            InteractableObject item = container ? new LootableContainer() : new LootItem();
            item.transform.position = goal + Vector3.up;
            var loc = new Waypoint(453, container ? WaypointCategory.ContainerLoot : WaypointCategory.LooseLoot,
                "Shatun", goal, 1f, new(), new(), item);
            var bot = scene.Add(false, new Vector3(-512.60f,15.52f,-389.47f), ObjectiveStatus.None, location: loc);
            bot.IsDormant = ghost;
            if (room)
            {
                bot.Objective.RoomLootTarget = loc;
                bot.Objective.RoomLootStand = _ => true;
            }
            bot.Movement.Status = MovementStatus.Stopped;
            scene.Tick(1);
            check(bot.Objective.Status == ObjectiveStatus.Moving && bot.Objective.WallApproach == null
                && scene.Movement.Orders == 1 && scene.Movement.Destination.Equals(goal),
                "a valid projection always dispatches ordinary travel before any stopped recovery");
            bot.Position = goal + new Vector3(0,0,distance);
            bot.Movement.Status = status;
            scene.Tick(4);
            check(bot.Objective.Status == expected,
                $"loot arrival room={room} container={container} ghost={ghost} {distance}m {status}: {bot.Objective.Status}");
            if (room && status == MovementStatus.Moving && distance == 2f)
            {
                bot.Objective.RoomLootStand = feet => feet.z < goal.z + 1f;
                bot.Movement.Status = MovementStatus.Stopped;
                scene.Tick(5);
                check(bot.Objective.Status == ObjectiveStatus.Failed,
                    "a visible target cannot authorize stopped pickup from outside the room");
            }
        }
    }

    private static void Shatun(Action<bool,string> check)
    {
        // Woods, chipo1. Use the first five projected goals as fixture XZ positions.
        // Deliberately project each waypoint back onto the bot to test physical reach.
        var entry = new Vector3(-512.60f, 15.52f, -389.47f);
        Vector3[] goals = {
            new(-512.03f, 15.52f, -389.18f), new(-513.76f, 15.52f, -390.52f),
            new(-512.78f, 15.52f, -392.30f), new(-512.79f, 15.52f, -392.59f),
            new(-512.72f, 15.52f, -392.84f)
        };
        try
        {
            foreach (bool ghost in new[] { false, true })
            foreach (bool container in new[] { false, true })
            foreach (bool bounded in new[] { false, true })
            for (int i = 0; i <= goals.Length; i++)
            {
                var scene = new Scenario();
                scene.Squad.ExtractRequested = false;
                bool blocked = i == goals.Length;
                var dest = goals[blocked ? i-1 : i];
                InteractableObject item = container ? new LootableContainer() : new LootItem();
                item.transform.position = dest + Vector3.up * 1.4f;
                var loc = new Waypoint(453, container ? WaypointCategory.ContainerLoot : WaypointCategory.LooseLoot,
                    "Shatun", entry, 1f, new(), new(), item);
                var bot = scene.Add(false, entry, ObjectiveStatus.None, location: loc);
                bot.IsDormant = ghost;
                bot.Objective.RoomLootTarget = loc;
                if (bounded) bot.Objective.RoomLootStand = _ => true;
                NavMesh.Route = (a,b,path) =>
                {
                    path.corners = new[] {a,b};
                    path.status = NavMeshPathStatus.PathComplete;
                    return true;
                };
                NavMesh.Sampler = (seed,radius) => blocked ? entry + new Vector3(0,0,-.6f) : dest;
                bot.Movement.Status = MovementStatus.Stopped;
                scene.Tick(1);
                if (blocked)
                {
                    for (int n=1; n<=27; n++) scene.Tick(1+n*.15f);
                    check(bot.Objective.Status == ObjectiveStatus.Failed && scene.Movement.Orders == 0,
                        "reject visible room loot when all reachable stands are too far away");
                    continue;
                }
                if (i > 0)
                {
                    check(bot.Objective.Status == ObjectiveStatus.Moving && scene.Movement.Destination.Equals(dest),
                        "walk to distant room loot even if already on its projected waypoint");
                    scene.Movement.Step(bot, .2f);
                    scene.Tick(1.3f);
                    check(bot.Objective.Status == ObjectiveStatus.Moving, "no remote pickup during approach");
                    scene.Movement.Step(bot, 10f);
                }
                scene.Tick(2);
                check(bot.Objective.Status == ObjectiveStatus.Looting, "nearby shelf loot is accessible from the floor");
            }
        }
        finally { NavMesh.Route = null; NavMesh.Sampler = null; }
    }
}
