using System;
using EFT.Interactive;
using Orbit.Entities;
using Orbit.Navigation;
using Orbit.Tasks.Actions;
using UnityEngine;

static class WoodsBunkerTests
{
    internal static void Run(Action<bool,string> check)
    {
        var exit = new ExfiltrationPoint {
            Status = EExfiltrationStatus.RegularMode,
            Settings = new() { Name = "ZB-014", ExfiltrationType = EExfiltrationType.Individual, ExfiltrationTime = 8 }
        };
        var shape = new Collider { bounds = new() { Spatial=true, min=new(-5,-2,-5), max=new(5,2,5) } };
        exit.gameObject.Components[typeof(Collider)] = shape;
        var s = new Scenario(false, WaypointCategory.Exfil, 225, exit);
        var bot = s.Bot;
        var location = bot.Objective.Location;
        bot.Squad.ExtractRequested = true;
        check(!ExfilArrival.IsInside(bot, location), "ZB-014 with no gate fails closed");
        var door = location.ExfilGate = new Door();
        foreach (var state in new[]{EDoorState.Locked, EDoorState.Shut, EDoorState.Interacting})
        {
            door.DoorState = state;
            check(!ExfilArrival.IsInside(bot, location), "ZB-014 requires open gate: " + state);
        }
        door.DoorState = EDoorState.Open;
        shape.Closest = p => p + Vector3.one;
        check(!ExfilArrival.IsInside(bot, location), "adjacent room inside rotated bounding box rejected");
        check(!ExtractAction.ForceDespawn(bot), "emergency watchdog cannot bypass the gate");
        s.Run(180, false);
        check(bot.Bot.LeaveData.Removals == 0 && !bot.Squad.CompletedPoiIds.Contains(location.Id),
            "generic arrival timeout cannot abandon or extract while the bunker approach owns entry");
        shape.Closest = null;
        bot.Objective.Location = location;
        bot.Objective.Status = ObjectiveStatus.Extracting;
        var action = new ExtractAction(s.Data,.1f);
        action.Activate(bot);
        action.Update();
        Time.time += 4;
        door.DoorState = EDoorState.Shut;
        action.Update();
        check(bot.Objective.Status != ObjectiveStatus.Extracting && bot.Bot.LeaveData.Removals == 0,
            "closing the gate cancels the countdown");
        door.DoorState = EDoorState.Open;
        exit.Status = EExfiltrationStatus.NotPresent;
        check(!ExfilArrival.IsInside(bot, location), "an inactive bunker cannot be forced open");
        exit.Status = EExfiltrationStatus.RegularMode;
        bot.Objective.Status = ObjectiveStatus.Extracting;
        action.Update();
        Time.time += 7;
        action.Update();
        check(bot.Bot.LeaveData.Removals == 0, "return requires a new full countdown");
        Time.time += 1;
        action.Update();
        check(bot.Bot.LeaveData.Removals == 1, "open gate and actual arrival allow normal extraction");
    }
}
