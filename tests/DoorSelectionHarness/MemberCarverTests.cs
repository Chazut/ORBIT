using Orbit.Systems;
using Orbit.Entities;
using Orbit.Navigation;
using Orbit.Tasks.Strategies;
using EFT.Interactive;
using Random=UnityEngine.Random;

static class MemberCarverTests
{
    internal static void Run(Action<bool,string> check)
    {
        foreach(var ghost in new[]{false,true})foreach(var shared in new[]{false,true})
        {
            DoorNavMesh.Opened.Clear();Random.Values.Clear();Random.Calls=0;
            var door=new Door(500);var room=new Waypoint{Id=1,LockedDoorsOnPath=new(){door}};
            var squad=new Squad();var member=new Agent{Squad=squad,IsDormant=ghost};squad.Members.Add(member);
            squad.Objective.Location=new Waypoint{Id=503};
            member.Objective.Location=room;member.Objective.Status=ObjectiveStatus.Moving;
            if(shared)squad.Objective.Location=room;
            var wp=new WaypointSystem();Random.Values.Enqueue(.1f);
            check(wp.TryPrepareMemberWaypoint(squad,room),"member obtains grant");
            for(int i=0;i<20;i++)CarverStrategy.Tick(squad);
            check(DoorNavMesh.IsCarverOpened(500),"member route remains open when shared anchor is outside marked");
            check(door.DoorState==EDoorState.Locked,"tracking does not physically unlock door");
            member.IsActive=false;CarverStrategy.Tick(squad);
            check(!DoorNavMesh.IsCarverOpened(500),"combat handover closes blocked passage");
            check(squad.OpenCarverDoors.Contains(door),"interrupted target remains tracked");
            member.IsActive=true;CarverStrategy.Tick(squad);
            check(DoorNavMesh.IsCarverOpened(500),"return from combat restores unchanged member target");
            check(Random.Calls==1,"resume requires no new roll");
            squad.Objective.Location=null;CarverStrategy.Tick(squad);
            check(DoorNavMesh.IsCarverOpened(500),"live member target survives a missing squad anchor");
            member.Objective.Status=ObjectiveStatus.Failed;CarverStrategy.Tick(squad);
            check(!DoorNavMesh.IsCarverOpened(500)&&squad.OpenCarverDoors.Count==0,"failed member destination releases navigation");
            check(squad.ForceUnlockDoorIds.Contains(500),"navigation cleanup does not erase probability decision");
            check(wp.TryPrepareMemberWaypoint(squad,room)&&Random.Calls==1,"later retry reuses granted decision");
            member.Objective.Status=ObjectiveStatus.Moving;
            member.Player.HealthController.IsAlive=false;CarverStrategy.Tick(squad);
            check(!DoorNavMesh.IsCarverOpened(500)&&squad.OpenCarverDoors.Count==0,"dead member does not retain door passage");
        }
        {
            DoorNavMesh.Opened.Clear();Random.Values.Clear();
            var door=new Door(501);var room=new Waypoint{Id=2,LockedDoorsOnPath=new(){door}};
            var first=new Squad{Main=true};var second=new Squad{Main=true};var wp=new WaypointSystem();
            first.Objective.Location=room;second.Objective.Location=room;
            check(wp.TryPrepareMemberWaypoint(first,room)&&wp.TryPrepareMemberWaypoint(second,room),"two squads can need the same door");
            check(second.OpenCarverDoors.Contains(door),"already prepared shared carver is tracked for later squad too");
            first.Objective.Location=null;CarverStrategy.Tick(first);CarverStrategy.Tick(second);
            check(DoorNavMesh.IsCarverOpened(501),"remaining squad restores route after first squad departs");
            door.DoorState=EDoorState.Open;CarverStrategy.Tick(second);
            check(second.OpenCarverDoors.Count==0,"native opening ends forced carver tracking");
            check(DoorNavMesh.IsCarverOpened(501),"cleanup does not re-close a physically opened door");
        }
    }
}
