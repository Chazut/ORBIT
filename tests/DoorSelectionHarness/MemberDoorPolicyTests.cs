using Orbit.Systems;
using Orbit.Entities;
using Orbit.Navigation;
using EFT.Interactive;
using UnityEngine;
using Random=UnityEngine.Random;

static class MemberDoorPolicyTests
{
    static void Reset(){DoorNavMesh.Opened.Clear();Random.Values.Clear();Random.Calls=0;Log.Lines.Clear();}
    static Waypoint Room(int id,Door door)=>new(){Id=id,Position=new(10,8,10),LockedDoorsOnPath=new(){door}};
    internal static void Run(Action<bool,string> check)
    {
        foreach(var allowed in new[]{false,true})
        {
            Reset();var door=new Door(238);var squad=new Squad();var wp=new WaypointSystem();
            Random.Values.Enqueue(allowed?.1f:.9f);
            var items=new[]{Room(1589,door),Room(1599,door),Room(1607,door),Room(1668,door)};
            for(int member=0;member<3;member++)foreach(var item in items)
                check(wp.TryPrepareMemberWaypoint(squad,item)==allowed,"all room items and members reuse the same squad decision");
            check(Random.Calls==1,"one roll for USEC-VII's four room items and squadmates");
            check(door.DoorState==EDoorState.Locked,"assignment never unlocks a distant door");
            check(DoorNavMesh.Opened.Contains(238)==allowed,"success alone prepares navigation");
            check(squad.OpenCarverDoors.Count==(allowed?1:0),"one carver tracked without duplicate entries");
            check(squad.ForceUnlockDoorIds.Contains(238)==allowed,"movement receives the unlock grant only on success");
            check(squad.FailedDoorUnlockIds.Contains(238)!=allowed,"refusal is retained");
            check(squad.CompletedPoiIds.Count==0,"uncollected room loot is not consumed");
            check(wp.Force==0&&wp._assignments.Count==0&&wp._cells[0,0].Congestion==0,"member preparation does not reserve another squad cell");
            wp.Candidate=items[0];check((wp.Assign(squad)!=null)==allowed,"later shared assignment reuses member door decision");
            check(Random.Calls==1,"shared assignment cannot reroll member decision");
            var other=new Squad();Random.Values.Enqueue(.1f);
            check(wp.TryPrepareMemberWaypoint(other,items[0]),"another squad may make its own decision");
            check(Random.Calls==2,"separate squads do not share probability decisions");
            door.DoorState=EDoorState.Open;
            check(wp.TryPrepareMemberWaypoint(squad,items[0]),"real world unlock restores access after a refusal");
            check(Random.Calls==2,"already unlocked door needs no new roll");
        }
        foreach(var pmc in new[]{false,true})foreach(var protectedDoor in new[]{false,true})
        {
            Reset();var door=new Door(300){Protected=protectedDoor};var squad=new Squad{Pmc=pmc,Main=true};
            var room=Room(1,door);var wp=new WaypointSystem();
            check(wp.TryPrepareMemberWaypoint(squad,room)==(pmc&&!protectedDoor),"only PMC ordinary doors can receive a grant, even at main anchors");
            check(Random.Calls==0,"main guarantee and forbidden roles/prerequisites do not roll randomly");
            check(DoorNavMesh.Opened.Contains(300)==(pmc&&!protectedDoor),"prerequisite doors remain blocked");
            door.DoorState=EDoorState.Shut;
            check(wp.TryPrepareMemberWaypoint(squad,room),"unlocked closed doors retain native opening for every role");
        }
        foreach(var roam in new[]{false,true})foreach(var pmc in new[]{false,true})
        {
            Reset();var door=new Door(310){Protected=pmc};var squad=new Squad{Pmc=pmc};
            var anchor=new Waypoint{Id=503,Category=WaypointCategory.ContainerLoot,Position=new(0,8,0)};
            var room=Room(1589,door);var outside=new Waypoint{Id=5,Position=new(20,8,10)};
            var wp=new WaypointSystem();wp._cells[0,0].Waypoints.AddRange(new[]{room,outside});
            Waypoint Pick()=>roam?wp.FindRoamSplinterForMember(new(-10,8,10),anchor.Position,squad,new(),50,true,true,true,true):wp.FindLootSplinterForFollower(anchor,squad,new(),50);
            check(Pick()==outside,"forbidden locked destinations do not starve accessible loot");
            wp._cells[0,0].Waypoints.Remove(outside);
            check(Pick()==null,"no repeated assignment of a protected or non-PMC locked destination");
            check(squad.FailedDoorUnlockIds.Count==0,"prerequisite/role filtering is not a failed probability roll");
            door.DoorState=EDoorState.Open;check(Pick()==room,"selection admits door once unlocked normally");
        }
        {
            Reset();var first=new Door(320);var second=new Door(321);var room=Room(1,first);room.LockedDoorsOnPath.Add(second);
            var wp=new WaypointSystem();var squad=new Squad();Random.Values.Enqueue(.1f);Random.Values.Enqueue(.9f);
            check(!wp.TryPrepareMemberWaypoint(squad,room),"member destination requires all door grants");
            check(DoorNavMesh.Opened.Count==0,"partial grant does not open navigation on a refused route");
            check(!wp.TryPrepareMemberWaypoint(squad,room)&&Random.Calls==2,"failed second door prevents repeated rolls");
        }
        {
            Reset();var room=new Waypoint{LockedDoorsOnPath=null};var wp=new WaypointSystem();
            check(wp.TryPrepareMemberWaypoint(new Squad(),room),"ordinary loot with no locked doors is unchanged");
            check(Random.Calls==0&&DoorNavMesh.Opened.Count==0,"ordinary assignment introduces no random draw or carver operation");
        }
    }
}
