using System;
using System.Linq;
using EFT.Interactive;
using Orbit;
using Orbit.Entities;
using Orbit.Navigation;
using UnityEngine;

internal static class AirdropArrivalTests
{
    internal static void Run(Action<bool, string> check)
    {
        foreach (var role in new[] { 1, 2 })
        foreach (var distance in new[] { .9f, 1.5f })
        foreach (var child in new[] { false, true })
        {
            var crate = new LootableContainer();
            var test = Arrival(crate, distance);
            test.Bot.Bot.Profile.Info.Settings.Role = role;
            Physics.Blocked = true;
            Physics.FirstHit = new Collider { name = "crate_collider", transform = child
                ? new Transform { parent = new Transform { parent = crate.transform } } : crate.transform };
            test.Run(3, false);
            check(test.Bot.Objective.Status == ObjectiveStatus.Looting,
                $"role {role}, distance {distance}, child {child}: own crate hit permits arrival");
            check(!test.Bot.Squad.CompletedPoiIds.Contains(1123), "accepted crate is not blacklisted");
            check((Physics.LastOrigin - LootVisibility.Target(crate)).sqrMagnitude < .0001f,
                "arrival ray targets the crate above ground, not the sampled waypoint");
            check(Log.Messages.Count(m => m.Contains("AIRDROP ARRIVAL:") && m.Contains("clear=True")) == 1,
                "accepted arrival is diagnosed once before loot starts");
        }

        foreach (var blocker in new[] { "wall", "closed_door", "crate_parent", "other_crate" })
        foreach (var distance in new[] { .9f, 1.5f })
        {
            var crate = new LootableContainer();
            var test = Arrival(crate, distance);
            Physics.Blocked = true;
            Physics.FirstHit = new Collider { name = blocker };
            test.Run(3, false);
            if (blocker != "wall")
            {
                check(test.Bot.Objective.Status == ObjectiveStatus.Looting, "non-wall permits arrival: " + blocker);
                continue;
            }
            check(test.Bot.Objective.Status != ObjectiveStatus.Looting, blocker + " still prevents arrival");
            test.Run(110, false);
            bool ReportsBlocker(string message) => message.Contains("collider=" + blocker)
                && ((message.Contains("AIRDROP ARRIVAL:") && message.Contains("clear=False"))
                    || (message.Contains("LOOT WALL DETOUR:") && message.Contains("reason=line-of-sight")));
            check(Log.Messages.Any(ReportsBlocker), "arrival or earlier wall detour names the actual blocker");
            check(Log.Messages.Count(ReportsBlocker) <= 2,
                "blocked crate does not emit a diagnostic every frame");
        }

        var clear = Arrival(new LootableContainer(), .9f);
        clear.Run(3, false);
        check(clear.Bot.Objective.Status == ObjectiveStatus.Looting, "clear air still permits arrival");
        var expectedMask = LayersMaskController.HighPolyWithTerrainMask
            | LayersMaskController.LowPolyColliderLayerMask | (1 << LayersMaskController.DoorLayer);
        check(Physics.LastMask == expectedMask
            && Physics.LastTriggers == QueryTriggerInteraction.Ignore, "shared sight preserves world mask and ignores triggers");

        var floor = Arrival(new LootableContainer(), .9f);
        floor.Waypoints.FloorReached = false;
        floor.Run(3, false);
        check(floor.Bot.Objective.Status != ObjectiveStatus.Looting, "visible crate on another floor is refused");
        check(!Log.Messages.Any(m => m.Contains("clear=True")), "floor refusal is not reported as successful arrival");

        var far = Arrival(new LootableContainer(), 4.1f);
        far.Run(3, false);
        check(far.Bot.Objective.Status != ObjectiveStatus.Looting, "visibility does not extend the arrival distance");
        check(Physics.SightQueries == 0, "far targets do not add sight raycasts");

        var missing = Arrival(null, .9f);
        missing.Run(3, false);
        check(missing.Bot.Objective.Status != ObjectiveStatus.Looting, "missing airdrop target fails closed");
        check(Log.Messages.Any(m => m.Contains("targetMissing=True")), "missing target is diagnosed");

        var ghost = Arrival(new LootableContainer(), .9f);
        ghost.Bot.IsDormant = true;
        Physics.Blocked = true;
        Physics.FirstHit = new Collider { name = "wall" };
        ghost.Run(3, false);
        check(ghost.Bot.Objective.Status != ObjectiveStatus.Looting && Physics.SightQueries > 0,
            "wall blocks dormant arrival as well");

        foreach (var category in new[] { WaypointCategory.ContainerLoot, WaypointCategory.LooseLoot })
        {
            var regular = new Scenario(false, category, 1f, new LootableContainer());
            regular.Bot.Position = new(.9f, 0, 0);
            Physics.Blocked = true;
            Physics.FirstHit = new Collider { transform = regular.Bot.Objective.Location.Target.transform };
            regular.Run(3, false);
            check(regular.Bot.Objective.Status == ObjectiveStatus.Looting, "ordinary loot accepts its own collider, like an airdrop");
        }

        var absentHit = Arrival(new LootableContainer(), .9f);
        Physics.Blocked = true;
        Physics.FirstHit = null;
        absentHit.Run(3, false);
        check(absentHit.Bot.Objective.Status == ObjectiveStatus.Looting, "missing hit does not establish a wall");

        var sensor = Arrival(new LootableContainer(), .9f);
        sensor.Bot.Bot.LookSensor = new Sensor { HeadPoint = new(.9f, 1.7f, 0) };
        sensor.Run(3, false);
        check(sensor.Bot.Objective.Status == ObjectiveStatus.Looting, "real head point and fallback both work");

        Physics.Blocked = false;
        Physics.FirstHit = null;
    }

    private static Scenario Arrival(LootableContainer crate, float distance)
    {
        var test = new Scenario(false, WaypointCategory.ContainerLoot, 1f, crate);
        test.Bot.Objective.Location.IsAirdrop = true;
        test.Bot.Position = new(distance, 0, 0);
        test.Bot.Objective.Status = ObjectiveStatus.Moving;
        test.Bot.Movement.Status = distance > 1 ? MovementStatus.Stopped : MovementStatus.Moving;
        Physics.FirstHit = null;
        Physics.SightQueries = 0;
        return test;
    }
}
