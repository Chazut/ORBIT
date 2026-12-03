using Comfort.Common;
using EFT;
using Orbit.Entities;
using Orbit.Helpers;
using Orbit.Settings;
using Orbit.Systems;
using UnityEngine;

internal static class MarkedExclusionTests
{
    internal static void Run()
    {
        var checks = 0;
        void Check(bool ok, string message) { checks++; if (!ok) throw new Exception(message); }
        const string blockedDoor = "door_City_SW_01_B_Chekannaya_13_indoor_00000";
        foreach (var map in new[] { "TarkovStreets", "tarkovstreets", "TarkovStreets@rework" })
        foreach (var rename in new[] { false, true })
        {
            Singleton<AbstractGame>.Instance = new(); Time.time = 1;
            ServerConfig.Rush = new(); ServerConfig.Rush.Average.Chance = 1;
            var defaults = ServerConfig.Rush.Points(map);
            var blocked = defaults.Single(p => p.DoorId == blockedDoor).Copy();
            Check(!blocked.Enabled, "Mysterious excluded from fresh defaults");
            blocked.Enabled = true; blocked.Weight = 100;
            if (rename) { blocked.Id = "addon-renamed-point"; blocked.Name = "My marked room"; }
            ServerConfig.Rush.Maps[map] = [blocked];
            ServerConfig.Rush.Validate(); // Previously saved presets remain loadable.
            var w = new WaypointSystem(); w.Setup([blocked], map);
            w.Door(new() { Id = blockedDoor });
            var squad = new Squad(); squad.Members.Add(new() { Squad = squad });
            Check(w.RollRushMain(squad) == null, "enabled legacy/custom Mysterious entry never enters the pool");
            var supported = RushDefaults.Create()["TarkovStreets"].First(p => p.Kind == "Marked" && p.DoorId != blockedDoor).Copy();
            w.Door(new() { Id = supported.DoorId });
            // Always select the last weighted choice if the blocked entry leaks into the pool.
            UnityEngine.Random.value = 0;
            w.Setup([supported, blocked], map); w.Door(new() { Id = supported.DoorId }); w.Door(new() { Id = blockedDoor });
            var main = w.RollRushMain(squad);
            Check(main != null && main.Rush.Kind == "Marked", "other marked rooms stay available");
            Check(main.Rush.Snapshot().All(p => p.Name == supported.Name), "Mysterious cannot displace a supported room");
        }
        Console.WriteLine($"PASS {checks} hard Marked Rush exclusion checks");
    }
}
