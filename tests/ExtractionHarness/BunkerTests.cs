using System;
using EFT.Interactive;
using Orbit.Entities;
using Orbit.Navigation;
using UnityEngine;
using UnityEngine.AI;

static class BunkerTests
{
    public static void Run(Action<bool,string> check)
    {
#if SPT5
        const bool blockCourtyard = true;
#else
        const bool blockCourtyard = false;
#endif
        foreach (var map in new[] { "factory4_day", "factory4_night", "factory_event" })
        {
            check(ExfilNavigation.IsBlacklisted(map, "exit_o", null) == blockCourtyard,
                $"{map} Courtyard Gate before exit settings load");
            check(ExfilNavigation.IsBlacklisted(map, "wrapper", "Gate_o") == blockCourtyard,
                $"{map} Courtyard Gate by settings name");
            foreach (var name in new[] { "Gate 0", "Gate 3", "Cellars", "Gate m", "Office Window", "Camera Bunker Door" })
                check(!ExfilNavigation.IsBlacklisted(map, "exit_0", name), $"{map} keeps {name}");
        }
        check(!ExfilNavigation.IsBlacklisted("bigmap", "exit_o", "Gate_o"), "Factory restriction stays local");

        foreach (var ghost in new[] { false, true })
            foreach (var name in new[] { "ZB-014", "Cellars", "Gate m" })
                KeyedExtraction(check, ghost, name);

        // These generic individual exits retain the normal local fallback.
        Scenario Bunker()
        {
            var scenario = new Scenario();
            scenario.Car.Settings.ExfiltrationType = EExfiltrationType.Individual;
            scenario.Car.Status = EExfiltrationStatus.RegularMode;
            return scenario;
        }
        {
            var s = Bunker(); var bot = s.Add(false,new(0,7,0),ObjectiveStatus.None);
            s.Exit.ExfilInteriorPosition=new(0,-1,0);
            s.Tick(0); s.Tick(.2f); s.Tick(15.3f); s.Tick(15.5f); s.Tick(20.6f);
            check(s.Movement.Destination.Equals(new Vector3(0,-1,0)),"Goto aims at interior target while retaining original approach anchor");
            check(bot.Bot.LeaveData.Removals == 1,"unreachable basement still despawns from surface");
            check(bot.Position.y == 7 && !s.Squad.CompletedPoiIds.Contains(s.Exit.Id),"surface fallback never blacklists or redirects the exit");
        }
        {
            var s = Bunker(); var bot = s.Add(false,new(0,7,0),ObjectiveStatus.None);
            s.Tick(0); s.Tick(.2f);
            for (int i=1;i<=5;i++)
            {
                bot.Position = new(i%2==0 ? 0 : 2,7-i*.7f,0);
                s.Tick(i*10);
                check(bot.Bot.LeaveData.Removals==0 && bot.Objective.Status==ObjectiveStatus.Moving,"active descent may last over 15 seconds");
            }
            bot.Position=default;s.Tick(51);s.Tick(51.2f);s.Tick(56.3f);
            check(bot.Bot.LeaveData.Removals==1,"normal extraction completes after reaching basement");
            check(!s.Squad.CompletedPoiIds.Contains(s.Exit.Id),"descent keeps the same exit");
        }
        {
            var s = Bunker(); var bot=s.Add(false,new(0,7,0),ObjectiveStatus.None);
            s.Tick(0);s.Tick(.2f);bot.Position=new(.1f,7,0);s.Tick(16);s.Tick(16.2f);s.Tick(22);
            check(bot.Bot.LeaveData.Removals==1,"tiny position jitter cannot postpone the local fallback forever");
        }
        {
            var s=Bunker();var bot=s.Add(false,new(0,7,0),ObjectiveStatus.None);
            s.Exit.ExfilInteriorPosition=new(0,-10,0);
            var fail=typeof(Orbit.Tasks.Actions.GotoObjectiveAction).GetMethod("TrackArrivalFailure",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance);
            for(int i=0;i<3;i++)fail.Invoke(s.Goto,new object[]{bot,s.Exit});
            check(bot.Objective.Status==ObjectiveStatus.Extracting && bot.Objective.Location==s.Exit,"three failed foot-exit arrivals keep local extraction fallback");
        }
        {
            var exfil=Scenario.NewCar();var collider=exfil.GetComponent<Collider>();
            collider.bounds=new(){Spatial=true,min=new(-5,-4,-5),max=new(5,-1,5)};
            NavMesh.Queries=0;NavMesh.Sampler=(p,r)=>{ check(r==1,"interior probes use bounded one metre radius");return new(p.x,-3.7f,p.z); };
            check(ExfilNavigation.TryInteriorPoint(exfil,out var target) && target.y==-3.7f && NavMesh.Queries==1,"lower interior surface selected before roof");
            NavMesh.Queries=0;NavMesh.Sampler=(p,r)=>new(p.x,4,p.z);
            check(!ExfilNavigation.TryInteriorPoint(exfil,out _) && NavMesh.Queries==27,"all roof samples rejected with bounded work");
            NavMesh.Queries=0;NavMesh.Sampler=(p,r)=>NavMesh.Queries<3?new(p.x,4,p.z):new(p.x,-3.7f,p.z);
            check(ExfilNavigation.TryInteriorPoint(exfil,out target) && target.y<0 && NavMesh.Queries==3,"scan continues past invalid roof samples");
            collider.Closest=p=>p+Vector3.one;
            check(!ExfilNavigation.TryInteriorPoint(exfil,out _),"bounds overlap alone cannot accept point outside actual trigger shape");
            collider.Closest=null;NavMesh.Sampler=(p,r)=>null;
            check(!ExfilNavigation.TryInteriorPoint(exfil,out _),"no interior navmesh retains caller's approach fallback");
            NavMesh.Queries=0;
            check(!ExfilNavigation.TryInteriorPoint(Scenario.NewCar(false),out _) && NavMesh.Queries==0,"missing trigger makes no navmesh queries");
            collider.bounds=default;
            check(!ExfilNavigation.TryInteriorPoint(exfil,out _) && NavMesh.Queries==0,"disabled empty trigger uses existing fallback");
#if SPT5
            // 5.0: tall trigger sunk into the ground (floor 5.5 m above its bottom) must still find the floor inside it.
            collider.bounds=new(){Spatial=true,min=new(-5,0,-5),max=new(5,12,5)};
            NavMesh.Queries=0;NavMesh.Sampler=(p,r)=>Mathf.Abs(p.y-5.5f)<=r?new(p.x,5.5f,p.z):null;
            check(ExfilNavigation.TryInteriorPoint(exfil,out target) && target.y==5.5f,"tall sunk trigger finds the ground floor inside it");
            NavMesh.Sampler=(p,r)=>Mathf.Abs(p.y-5.5f)<=r||Mathf.Abs(p.y-10.5f)<=r?new(p.x,p.y<8f?5.5f:10.5f,p.z):null;
            check(ExfilNavigation.TryInteriorPoint(exfil,out target) && target.y==5.5f,"tall trigger keeps the lowest surface before a roof");
            NavMesh.Queries=0;NavMesh.Sampler=(p,r)=>null;
            check(!ExfilNavigation.TryInteriorPoint(exfil,out _) && NavMesh.Queries<=9*19,"tall trigger scan stays bounded");
            // 5.0: huge map-edge trigger (Lighthouse Coastal South Road) with the road 8 m above the box bottom.
            collider.bounds=new(){Spatial=true,min=new(-40,-2,-18),max=new(40,25,18)};
            NavMesh.Queries=0;NavMesh.Sampler=(p,r)=>Mathf.Abs(p.y-8f)<=2.5f?new(p.x,8f,p.z):null;
            check(ExfilNavigation.TryApproachPoint(exfil,out var road) && road.y==8f && NavMesh.Queries<=25*13,"huge sunk trigger finds the road inside it with bounded work");
            NavMesh.Sampler=(p,r)=>Mathf.Abs(p.y-8f)<=2.5f||Mathf.Abs(p.y-20f)<=2.5f?new(p.x,p.y<14f?8f:20f,p.z):null;
            check(ExfilNavigation.TryApproachPoint(exfil,out road) && road.y==8f,"huge trigger keeps the lowest surface");
            // 5.0: navmesh stops 20 m short of the trigger (Interchange Emercom/Railway): approach at the mesh edge up to 30 m; 35 m stays lost.
            var meshEnd=new Vector3(60,8,0);
            NavMesh.Sampler=(p,r)=>Mathf.Abs(p.y-8f)<=2.5f&&(p-meshEnd).magnitude<=r?meshEnd:null;
            check(ExfilNavigation.TryApproachPoint(exfil,out road) && (road-meshEnd).sqrMagnitude<.0001f,"navmesh ending 20m outside the trigger gives an approach point");
            meshEnd=new Vector3(66,8,0);
            check(ExfilNavigation.TryApproachPoint(exfil,out road) && (road-meshEnd).sqrMagnitude<.0001f,"navmesh ending 26m outside the trigger (Interchange car exit) gives an approach point");
            meshEnd=new Vector3(75,8,0);
            check(!ExfilNavigation.TryApproachPoint(exfil,out _),"navmesh 35m outside the trigger stays lost");
            collider.bounds=new(){Spatial=true,min=new(-5,0,-5),max=new(5,2,5)};
            NavMesh.Queries=0;NavMesh.Sampler=(p,r)=>null;
            check(!ExfilNavigation.TryApproachPoint(exfil,out _) && NavMesh.Queries==25,"short trigger approach scan unchanged");
#endif
        }
    }

    private static void KeyedExtraction(Action<bool, string> check, bool ghost, string name)
    {
        var scenario = new Scenario();
        var exit = scenario.Exit;
        scenario.Car.Settings.Name = name;
        scenario.Car.Settings.ExfiltrationType = EExfiltrationType.Individual;
        scenario.Car.Settings.ExfiltrationTime = 7;
        scenario.Car.Status = EExfiltrationStatus.RegularMode;
        var gate = new Door { DoorState = EDoorState.Locked };
        gate.transform.position = new(-6, 0, 0);
        if (name == "ZB-014") exit.ExfilGate = gate;
        else
        {
            gate.KeyId = "5448ba0b4bdc2d02308b456c";
            string id = name == "Gate m" ? "door_Factory_Rework_Areas_00006" : "door_Factory_Rework_Basement_00006";
            KeyedExfilAccess.BindFactoryGate(exit, new System.Collections.Generic.Dictionary<string, Door> { [id] = gate });
        }
        exit.ExfilInteriorPosition = default(Vector3);
        var bot = scenario.Add(true, new(-12, 0, 0), ObjectiveStatus.None);
        bot.IsDormant = ghost;
        check(KeyedExfilAccess.Choose(scenario.Squad, bot, exit, true), "fixture selects the keyed exit");
        NavMesh.Sampler = (position, _) => position;
        NavMesh.Connected = true;

        for (var second = 0; second <= 17; second++)
            scenario.Tick(second);
        var handle = new Vector3(-7, 0, 0);
        check(bot.Objective.Location == exit && scenario.Movement.Destination.Equals(handle)
              && gate.Unlocks == 0 && bot.Bot.LeaveData.Removals == 0,
              "the PMC keeps its approach to the outside handle beyond the generic 15s timeout");

        bot.Position = handle;
        scenario.Tick(18);
        check(gate.DoorState == EDoorState.Shut && gate.Unlocks == 1, "the approaching PMC unlocks the gate");
        scenario.Tick(19);
        scenario.Tick(20);
        check(gate.Opens == 1 && scenario.Movement.Destination.Equals(exit.ExfilInteriorPosition.Value),
              "the PMC opens the gate and receives an order into the exit room");
        scenario.Tick(28);
        check(bot.Bot.LeaveData.Removals == 0 && bot.Objective.Status == ObjectiveStatus.Moving,
              "opening the door cannot start extraction from the outside");

        bot.Position = exit.ExfilInteriorPosition.Value;
        scenario.Tick(29);
        scenario.Tick(30);
        scenario.Tick(36.9f);
        check(bot.Objective.Status == ObjectiveStatus.Extracting && bot.Bot.LeaveData.Removals == 0,
              "the full seven-second countdown runs inside the room");
        scenario.Tick(37);
        scenario.Tick(38);
        check(bot.Bot.LeaveData.Removals == 1, "the task manager completes extraction exactly once");
    }
}
