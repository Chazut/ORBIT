using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Orbit.Entities;
using Orbit.Navigation;
using Orbit.Systems;
using UnityEngine;

internal static class RaidRetryTests
{
    internal static void Run(Action<bool, string> check, string[] args)
    {
        var bank = new Scenario();
        bank.Squad.ExtractRequested = false;
        var looter = bank.Add(false, new(67.52f,2.81f,230.46f), ObjectiveStatus.None);
        looter.Objective.Location = null;
        bank.Squad.Objective.Location = new Waypoint(774,WaypointCategory.ContainerLoot,"cashbox",default,1f,null,null,null);
        MovementSystem.ReplanOrphanedLoot(looter);
        check(bank.Squad.Objective.RepickRequested, "bluedogs: failed guard walk with no personal objective reselects loot");
        bank.Squad.Objective.RepickRequested = false;
        looter.Objective.Location = bank.Squad.Objective.Location;
        MovementSystem.ReplanOrphanedLoot(looter);
        check(!bank.Squad.Objective.RepickRequested, "Active pickup is not reselected by guard recovery");
        // Logged feet, floor probe, next corner and first failed pickup in each Ground Zero raid.
        LootCase(check, new(115.29f,14.13f,9.37f), new(115.42f,14.13f,9.80f),
            new(115.81f,14.14f,12.17f), new(114.59f,22.80f,8.64f), 437, 659);
        LootCase(check, new(115.46f,14.13f,9.65f), new(115.48f,14.13f,9.80f),
            new(115.81f,14.14f,12.17f), new(4.61f,24.49f,31.01f), 427, 316);
        foreach (var edge in new[] { new Vector3(323.52f,9.45f,-63.10f), new Vector3(565.67f,6.68f,-59.54f) })
        {
            var scene = new Scenario();
            var feet = edge - new Vector3(0,0,.4f);
            var bot = scene.Add(false, feet, ObjectiveStatus.Moving);
            var next = new Waypoint(120, WaypointCategory.Synthetic, "patrol", edge + new Vector3(0,0,20), 1f, null, null, null);
            var path = new[] { feet, edge + new Vector3(0,0,2), next.Position };
            Time.time = 10;
            bot.Stuck.Recovery.Avoid.Add(edge);
            check(!WaypointSystem.DeferCrossingLoot(bot,next,feet,path), "scav gets a first attempt to bypass the obstruction");
            bot.Stuck.Recovery.DetourFailed(feet,edge,22);
            check(WaypointSystem.DeferCrossingLoot(bot,next,feet,path), "another patrol point crossing the same refused edge is deferred");
            check(!WaypointSystem.DeferCrossingLoot(bot,next,feet,new[]{feet,feet+new Vector3(0,0,-8)}), "patrol along a different edge remains available");
            Time.time = 23;
            check(!WaypointSystem.DeferCrossingLoot(bot,next,feet,path), "patrol can try again after the failed detour expires");
        }
        var doors = new DoorOpenRefusals();
        doors.Record(3, default, 10);
        check(doors.Contains(3, default, 10.99f), "Fedosey waits after a BSG refusal");
        check(!doors.Contains(4, default, 10.1f), "another bot can open it");
        check(!doors.Contains(3, new(1.2f,0,0), 10.1f), "a new approach can open it");
        doors.Record(3, default, 10);
        check(!doors.Contains(3, default, 11), "refused interaction becomes eligible again");
        var recovery = new OrbitMovementRecovery();
        Time.time = 10; recovery.DeferUnsafeTeleport();
        Time.time = 10.49f; check(recovery.TeleportCheckDeferred, "Baozai waits after a failed visibility check");
        Time.time = 10.5f; check(!recovery.TeleportCheckDeferred, "check humans again when eligible");
        if (args.Length == 2 && args[0] == "--raid-retry-samples") Replay(check, args[1]);
    }

    private static void LootCase(Action<bool, string> check, Vector3 feet, Vector3 edge,
        Vector3 corner, Vector3 goal, int firstId, int secondId)
    {
        Waypoint Pickup(int id, Vector3 pos, WaypointCategory type = WaypointCategory.LooseLoot)
            => new(id, type, "pickup", pos, 1f, null, null, null);
        var first = Pickup(firstId, goal);
        var other = Pickup(secondId, goal + new Vector3(4,0,0));
        var scene = new Scenario();
        var bot = scene.Add(false, feet, ObjectiveStatus.Moving, location:first);
        var mate = scene.Add(false, feet, ObjectiveStatus.Moving, location:first);
        var rec = bot.Stuck.Recovery;
        Time.time = 12; rec.Avoid.Add(edge);
        Vector3[] route = {feet, corner, other.Position};
        check(!WaypointSystem.DeferCrossingLoot(bot, other, feet, route), "allow the first detour attempt");
        rec.DetourFailed(feet, edge, 22); rec.RefusedDestination(goal);
        bot.Movement.Status = MovementStatus.Failed;
        scene.Tick(12.1f);
        check(bot.Objective.Location == null && bot.AccessRejectedPoiIds.Contains(firstId,feet,Time.time),
            "failed loot released by the movement action");
        check(!scene.Squad.CompletedPoiIds.Contains(firstId) && !scene.Squad.Objective.RepickRequested,
            "failed route does not consume squadmate's loot");
        check(WaypointSystem.DeferCrossingLoot(bot, other, feet, route), "different item behind same edge refused");
        check(!WaypointSystem.DeferCrossingLoot(mate, other, feet, route), "the other member keeps their approach");
        check(!WaypointSystem.DeferCrossingLoot(bot, other, feet, new[]{feet,feet+new Vector3(0,0,-4)}),
            "another route from the same side is open");
        check(!WaypointSystem.DeferCrossingLoot(bot, Pickup(9,goal,WaypointCategory.Quest), feet,route),
            "quest route remains eligible");
        var drop = Pickup(10, goal, WaypointCategory.ContainerLoot);
        drop.IsAirdrop = true;
        check(!WaypointSystem.DeferCrossingLoot(bot, drop, feet,route), "airdrop keeps its dedicated approach");
        mate.AccessRejectedPoiIds.RejectEdge(firstId, feet, Time.time);
        bot.Objective.Location = first;
        check(scene.Waypoints.DeferRefusedLoot(bot,first) && scene.Squad.Objective.RepickRequested,
            "repick the shared anchor when every member is blocked");
#if SPT5
        var leg = Pickup(11, goal, WaypointCategory.Synthetic);
        bot.Objective.Location = leg;
        scene.Squad.Camp.Approach = new CampApproachPort { Owned = true };
        check(!scene.Waypoints.DeferRefusedLoot(bot, leg) && bot.Objective.Location == leg,
            "a refused airdrop leg stays with the approach, which counts it as a failed leg");
        scene.Squad.Camp.Approach = null;
        check(scene.Waypoints.DeferRefusedLoot(bot, leg) && bot.Objective.Location == null,
            "the same refused synthetic point without an airdrop approach is released");
#endif
        check(!bot.AccessRejectedPoiIds.Contains(firstId, feet + new Vector3(0,3,0), Time.time),
            "a change of floor releases the previous target");
        Time.time=22;
        check(!WaypointSystem.DeferCrossingLoot(bot, other, feet, route), "retry the detour after expiry");
    }

    private static void Replay(Action<bool,string> check, string path)
    {
        var doors = new Dictionary<string,DoorOpenRefusals>();
        var recovery = new OrbitMovementRecovery();
        int opens=0, safety=0, doorFrames=0, proximityFrames=0;
        foreach (var line in File.ReadLines(path))
        {
            var row = line.Split('\t');
            Time.time = float.Parse(row[2], CultureInfo.InvariantCulture);
            if (row[0] == "112053")
            {
                doorFrames++;
                if (!doors.TryGetValue(row[3], out var entry)) doors.Add(row[3], entry=new());
                if (entry.Contains(3, default, Time.time)) continue;
                entry.Record(3,default,Time.time); opens++;
            }
            else
            {
                proximityFrames++;
                if (recovery.TeleportCheckDeferred) continue;
                recovery.DeferUnsafeTeleport(); safety++;
            }
        }
        check(doorFrames == 870 && proximityFrames == 440 && doors.Count == 3, "recorded raid samples");
        check(opens > 3 && opens < doorFrames/5 && safety > 1 && safety < proximityFrames/5, "bounded retries");
        Console.WriteLine($"Recorded schedule, fixed approach: BSG opens {doorFrames} -> {opens}, teleport safety checks {proximityFrames} -> {safety}.");
    }
}

namespace Orbit.Entities
{
    public partial class Agent { public readonly MemberWaypointRejections AccessRejectedPoiIds = new(); }
}
namespace Orbit.Systems
{
    public partial class WaypointSystem
    {
        public void ReleaseClaim(int id, int agent) { }
        private static void RejectMemberAnchor(Squad squad, Waypoint pick)
        {
            if (squad.Objective.Location == pick) squad.Objective.RepickRequested = true;
        }
        private static bool CanSelectMemberDoorTarget(Squad squad, Waypoint pick)
            => squad.Members.Exists(m => !m.AccessRejectedPoiIds.Contains(pick.Id, m.Position, Time.time));
    }
}
