using System;
using EFT.Interactive;
using Orbit.Entities;
using UnityEngine;

static class NativeDepartureTests
{
    public static void Run(Action<bool, string> check)
    {
#if SPT5
        // The switch starts 11SR's countdown before the first extracting tick.
        // EFT disables the collider just before notifying the loot grid.
        foreach (var variant in new[] {"inside","left","late","combat","stale","cancelled","wrong-exit"})
        {
            var scenario = new Scenario();
            var room = scenario.Car;
            room.Settings.ExfiltrationType = EExfiltrationType.Manual;
            room.name = Orbit.Navigation.InterchangeExitWalk.Room;
            var inside = new Vector3(-47.9f,21.326f,43.89f);
            var outside = new Vector3(-49.49f,21.35f,46.27f);
            room.GetComponent<Collider>().bounds = new() { Spatial=true,min=new(-52.27f,21.335f,42.42f),max=new(-43.18f,24.6f,45.68f) };
            var target = new Orbit.Navigation.Waypoint(42,Orbit.Navigation.WaypointCategory.Exfil,room.name,outside,225,new(),new(),room);
            var member = scenario.Add(false,inside,location:target);
            room.OnStatusChanged += (p,previous) => {
                if (previous == EExfiltrationStatus.Countdown && p.Status == EExfiltrationStatus.NotPresent)
                    Orbit.Navigation.ExfilArrival.CaptureRoomDeparture(p);
            };
            scenario.Tick(.8f);
            if (variant is "left" or "late") member.Position=outside;
            if (variant=="combat") member.IsActive=false;
            if (variant=="cancelled") room.SetStatusLogged(EExfiltrationStatus.Hidden,"cancelled countdown");
            Time.time=5;
            room.SetStatusLogged(EExfiltrationStatus.NotPresent,"native room closed");
            if (variant=="late") member.Position=inside;
            if (variant=="wrong-exit") member.Objective.Location=Scenario.NewExit(Scenario.NewCar(),200);
            if (variant=="stale") Time.time=6.2f;
            check(Orbit.Navigation.ExfilArrival.CompletingRoom(member,room)==(variant=="inside"), $"11SR departure proof {variant}");
            scenario.Tick(Time.time+.01f);
            check(member.Bot.LeaveData.Removals==(variant=="inside"?1:0),$"11SR finish before local timer {variant}");
        }
#endif
        // Extract--Rat: native raid time can reach departure before Unity time.
        foreach (var drift in new[] { 0.005f, 0.05f, 0.25f, 5f, 55f })
        foreach (var partySize in new[] { 0, 1, 3 })
        {
            var scenario = new Scenario();
            var members = new Agent[Math.Max(1, partySize)];
            for (var i = 0; i < members.Length; i++) members[i] = scenario.Add(partySize == 0);
            Time.deltaTime = 0.02f;
            scenario.Tick(0.02f);
            Time.time = 60f - drift;
            Time.deltaTime = 0.005f;
            scenario.Car.SetStatusLogged(EExfiltrationStatus.NotPresent, "native car departure");
            scenario.Tick(60.005f - drift);
            foreach (var member in members)
                check(member.Bot.LeaveData.Removals == 1,
                    $"present participant extracts at native departure with {drift}s clock difference, party={partySize}");
            scenario.Tick(61f);
            foreach (var member in members)
                check(member.Bot.LeaveData.Removals == 1, "native departure cannot despawn a participant twice");
        }

        // A departing car cannot wait for the rest of a gathering squad.
        {
            var scenario = new Scenario();
            var present = scenario.Add(false);
            var absent = scenario.Add(false, new(50, 0, 0), active: false);
            scenario.Tick(0);
            Time.time = 30;
            scenario.Car.SetStatusLogged(EExfiltrationStatus.NotPresent, "native departure during gathering");
            scenario.Tick(30.01f);
            check(present.Bot.LeaveData.Removals == 1, "present waiting member leaves with car during gathering");
            absent.IsActive = true;
            scenario.Tick(30.02f);
            check(absent.Bot.LeaveData.Removals == 0 && absent.Objective.Location == null,
                "absent gathering member selects another exit");
        }

        foreach (var cancelledStatus in new[] { EExfiltrationStatus.UncompleteRequirements, EExfiltrationStatus.Hidden, EExfiltrationStatus.AwaitsManualActivation })
        {
            var scenario = new Scenario();
            var member = scenario.Add(true);
            scenario.Tick(0);
            Time.time = 10;
            scenario.Car.SetStatusLogged(cancelledStatus, "countdown cancelled");
            scenario.Car.SetStatusLogged(EExfiltrationStatus.NotPresent, "unavailable without departure");
            scenario.Tick(10.01f);
            check(member.Bot.LeaveData.Removals == 0 && member.Objective.Location == null,
                "unavailability after cancellation is not a car departure");
        }

        {
            var scenario = new Scenario();
            scenario.Car.SetStatusLogged(EExfiltrationStatus.NotPresent, "car already left");
            var late = scenario.Add(true);
            scenario.Tick(1);
            check(late.Bot.LeaveData.Removals == 0 && late.Objective.Location == null,
                "new participant arriving after departure cannot extract");
        }

        foreach (var changedTarget in new[] { false, true })
        {
            var scenario = new Scenario();
            var member = scenario.Add(true);
            scenario.Tick(0);
            if (changedTarget) member.Objective.Location = Scenario.NewExit(Scenario.NewCar(), 200);
            else member.Objective.Status = ObjectiveStatus.Looting;
            Time.time = 10;
            scenario.Car.SetStatusLogged(EExfiltrationStatus.NotPresent, "native departure");
            scenario.Tick(10.01f);
            check(member.Bot.LeaveData.Removals == 0, "bot no longer waiting for this car cannot extract with it");
        }
    }
}
