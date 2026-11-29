using System;
using EFT.Interactive;
using Orbit.Entities;
using Orbit.Navigation;
using UnityEngine;
using UnityEngine.AI;

internal static class FactoryDrawerTests
{
    // Factory level530, concrete MeshCollider 48931, also present in player collider 50692.
    // Local panel extents and doorway measured from the transformed triangles.
    private static RaycastHit? Intersect(Collider panel, Vector3 from, Vector3 to)
    {
        var delta = to - from;
        if (Math.Abs(delta.z) < .00001f) return null;
        float z = delta.z > 0 ? 36.356f : 36.506f;
        float t = (z - from.z) / delta.z;
        if (t <= 0 || t >= 1) return null;
        var point = from + delta * t;
        if (point.x < 11.128f || point.x > 19.391f || point.y < 8.064f || point.y > 11.385f
            || point.x > 14.487f && point.x < 15.487f && point.y < 10.123f) return null;
        return new RaycastHit { collider = panel, point = point, distance = delta.magnitude * t,
            normal = new Vector3(0, 0, delta.z > 0 ? -1 : 1) };
    }

    internal static void Run(Action<bool, string> check)
    {
        var stand = new Vector3(12.30f, 8.0853f, 37.90f);
        var door = new Vector3(15f, 8.09f, 36.2f);
        var partition = new MeshCollider { name = "Admin_office_Floor_03_BALLISTIC_concrete" };
        partition.SurfaceProbe = ray => Intersect(partition, ray.origin, ray.origin + ray.direction * .2f);
        Physics.SegmentHit = (a, b) => Intersect(partition, a, b);
        try
        {
            foreach (bool ghost in new[] { false, true })
                CheckConsecutiveDrawers(ghost, check);
            foreach (var (id, name, y, feet) in new[] {
                (89, "card_file_box_03", 8.589676f, new Vector3(11.50f, 8.14f, 35.40f)),
                (87, "card_file_box_02", 8.899676f, new Vector3(11.57f, 8.14f, 35.38f)),
                (88, "card_file_box_04", 8.309676f, new Vector3(11.58f, 8.14f, 35.39f)) })
            {
                var center = new Vector3(11.667f, y, 37.1814f);
                var drawer = new LootableContainer { Collider = new Collider { bounds = new Bounds {
                    min = center - Vector3.up * .1f, max = center + Vector3.up * .1f } } };
                foreach (float height in new[] { 1f, 1.7f })
                {
                    check(!LootVisibility.Check(feet + Vector3.up * height, drawer, out var hit) && hit.collider == partition, name + " blocked from Alan's side");
                    check(LootVisibility.Check(stand + Vector3.up * height, drawer, out _), name + " accessible from its own side");
                }
                foreach (bool ghost in new[] { false, true })
                {
                    var scene = new Scenario();
                    scene.Squad.ExtractRequested = false;
                    var point = new Waypoint(id, WaypointCategory.ContainerLoot, name, feet, 1f, new(), new(), drawer);
                    var bot = scene.Add(false, feet, ObjectiveStatus.None, location: point);
                    bot.IsDormant = ghost;
                    NavMesh.Sampler = (seed, range) => stand;
                    NavMesh.Route = (a, b, path) =>
                    {
                        bool valid = a.Equals(feet) && b.Equals(stand);
                        path.status = valid ? NavMeshPathStatus.PathComplete : NavMeshPathStatus.PathPartial;
                        return valid;
                    };
                    scene.Tick(1); scene.Tick(2); scene.Tick(3);
                    check(bot.Objective.Status == ObjectiveStatus.Moving && scene.Movement.Destination.Equals(stand), name + " dispatches a detour");
                    bot.Position = door;
                    scene.Tick(9);
                    check(bot.Objective.Status == ObjectiveStatus.Moving, name + " still moving at the doorway");
                    bot.Position = stand;
                    scene.Tick(14);
                    check(bot.Objective.Status == ObjectiveStatus.Looting, name + " opens only on arrival in the other room");
                }
            }
            check(Intersect(partition, door + Vector3.up, door + new Vector3(0, 1, .55f)) == null, "the baked route crosses the physical doorway");
        }
        finally { Physics.SegmentHit = null; NavMesh.Sampler = null; NavMesh.Route = null; }
    }

    private static void CheckConsecutiveDrawers(bool ghost, Action<bool, string> check)
    {
        var scene = new Scenario();
        scene.Squad.ExtractRequested = false;
        var back = new Vector3(12.20f, 8.09f, 36.00f);
        var stand = new Vector3(12.80f, 8.09f, 37.60f);
        var bot = scene.Add(false, back, ObjectiveStatus.None);
        bot.IsDormant = ghost;
        int pathQueries = 0;
        NavMesh.Sampler = (seed, radius) => stand;
        NavMesh.Route = (from, to, path) =>
        {
            pathQueries++;
            path.status = NavMeshPathStatus.PathComplete;
            return from.Equals(back) && to.Equals(stand);
        };
        // HZ0001's four independent targets, all assigned a point behind the same partition.
        float time = 1;
        foreach (var (id, height) in new[] { (88, 8.31f), (89, 8.59f), (87, 8.90f), (86, 9.19f) })
        {
            var centre = new Vector3(11.667f, height, 37.1814f);
            var drawer = new LootableContainer { Collider = new Collider { bounds = new Bounds {
                min = centre - Vector3.up * .1f, max = centre + Vector3.up * .1f } } };
            bot.Objective.Location = new Waypoint(id, WaypointCategory.ContainerLoot, "drawer", back, 1f, new(), new(), drawer);
            bot.Objective.Status = ObjectiveStatus.None;
            scene.Tick(time++);
            if (id == 88)
            {
                check(bot.Objective.Status == ObjectiveStatus.Moving && scene.Movement.Orders == 1
                    && scene.Movement.Destination.Equals(stand), "HZ0001: first order goes to the accessible side");
                bot.Position = stand;
                scene.Tick(time++);
            }
            check(bot.Objective.Status == ObjectiveStatus.Looting && scene.Movement.Destination.Equals(stand),
                "HZ0001: claim drawer " + id + " from the cabinet side");
            check(pathQueries == 1, "the other drawers need no path around the wall");
        }
        // A clear position alone must not bypass the ordinary floor or ownership checks.
        scene.Waypoints.Claim = false;
        bot.Objective.Status = ObjectiveStatus.None;
        scene.Tick(time++);
        check(bot.Objective.Status == ObjectiveStatus.Finished, "a claimed drawer remains owned by the other bot");
        scene.Waypoints.Claim = true;
        scene.Waypoints.FloorReached = false;
        bot.Objective.Status = ObjectiveStatus.None;
        scene.Tick(time);
        check(bot.Objective.Status == ObjectiveStatus.Moving, "a different floor cannot claim an adjacent drawer");

        scene.Waypoints.FloorReached = true;
        bot.Position = new Vector3(14f, 8.09f, 15f);
        bot.Objective.Status = ObjectiveStatus.None;
        int samples = 0;
        NavMesh.Sampler = (seed, radius) => ++samples == 1 ? back : stand;
        int before = scene.Movement.Orders;
        scene.Tick(++time);
        check(scene.Movement.Orders == before && samples == 1, "reject the blocked NavMesh sample before issuing a distant order");
        scene.Tick(++time);
        check(scene.Movement.Orders == before + 1 && scene.Movement.Destination.Equals(stand)
            && pathQueries == 1, "normal staged travel to a visible-side stand from a distance");
        bot.Movement.Status = MovementStatus.Failed;
        var otherStand = stand + new Vector3(1, 0, 0);
        NavMesh.Sampler = (seed, radius) => otherStand;
        NavMesh.Route = (from, to, path) =>
        {
            pathQueries++;
            path.status = NavMeshPathStatus.PathPartial;
            return true;
        };
        for (int tick = 0; tick < 27; tick++) scene.Tick(++time);
        check(scene.Movement.Orders == before + 1 && pathQueries > 1 && bot.Objective.Status == ObjectiveStatus.Failed,
            "a failed distant approach cannot issue a second order to a disconnected stand or claim the drawer");
    }
}
