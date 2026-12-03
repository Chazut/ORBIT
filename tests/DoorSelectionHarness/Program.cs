using Random=UnityEngine.Random;
using Orbit.Systems;using Orbit.Entities;using Orbit.Navigation;using EFT.Interactive;using UnityEngine;
int checks=0;void Check(bool b,string reason){if(!b)throw new Exception(reason);checks++;}
void Reset(){DoorNavMesh.Opened.Clear();Random.Values.Clear();Random.Calls=0;Time.time=10;Log.Lines.Clear();}
Waypoint Room(int id,Door door,WaypointCategory cat=WaypointCategory.LooseLoot)=>new(){Id=id,Position=new(id,8,10),Category=cat,LockedDoorsOnPath=new(){door}};
foreach(var probability in new[]{.45f,0f}){
 Reset();var door=new Door(10);var anchor=Room(1,door,WaypointCategory.ContainerLoot);var wp=new WaypointSystem{Candidate=anchor};var squad=new Squad();squad.Personality.LockedDoorUnlockProba=probability;
 squad.LastLootCell=new(9,9);
 Check(wp.Assign(squad)==null,"failed opening cannot become a squad anchor");
 Check(wp._assignments.Count==0&&wp._cells[0,0].Congestion==0&&wp.Force==0,"rejected door does not reserve a cell or leak repulsion");
 Check(squad.LastLootCell==new Vector2Int(9,9)&&squad.LootCellCooldowns.Count==0,"rejected door does not cool previous loot cell");
 Check(DoorNavMesh.Opened.Count==0,"refused door remains physically and navigationally closed");
 Check(squad.FailedDoorUnlockIds.Contains(10),"refusal remembered per squad");
 var calls=Random.Calls;for(int i=0;i<100;i++)Check(wp.Assign(squad)==null,"repeated selection stays refused");
 Check(Random.Calls==calls,"refused door never rerolls");
 Check(!squad.CompletedPoiIds.Contains(anchor.Id),"door rejection does not consume unlooted items");
 door.DoorState=EDoorState.Open;
 Check(wp.Assign(squad)==anchor,"actual later unlock makes former anchor selectable");
 Check(Random.Calls==calls,"open door needs no new roll");
}
foreach(var main in new[]{false,true}){
 Reset();var door=new Door(20);var anchor=Room(1,door);var wp=new WaypointSystem{Candidate=anchor};var squad=new Squad{Main=main};Random.Values.Enqueue(.1f);
 Check(wp.Assign(squad)==anchor,"successful opening keeps normal assignment");
 Check(DoorNavMesh.Opened.Contains(20)&&door.DoorState==EDoorState.Locked,"only navigation opens before arrival");
 Check(wp._cells[0,0].Congestion==1&&wp.Force==1,"valid assignment reserves exactly once");
 Check(Random.Calls==(main?0:1),"main guaranteed, intermediate uses its probability");
}
{
 Reset();var first=new Door(30);var second=new Door(31);var anchor=Room(1,first);anchor.LockedDoorsOnPath.Add(second);var wp=new WaypointSystem{Candidate=anchor};var squad=new Squad();Random.Values.Enqueue(.1f);Random.Values.Enqueue(.9f);
 Check(wp.Assign(squad)==null,"one refused door rejects a multi-door destination");
 Check(DoorNavMesh.Opened.Count==0,"partial grant cannot open carvers for a rejected route");
}
foreach(var picker in new[]{"splinter","roam","sweep"}){
 Reset();var door=new Door(40);var anchor=Room(1,door,WaypointCategory.ContainerLoot);var squad=new Squad();squad.FailedDoorUnlockIds.Add(40);var wp=new WaypointSystem();
 var room=Room(2,door);var outside=new Waypoint{Id=3,Position=new(7,8,10)};wp._cells[0,0].Waypoints.AddRange(new[]{room,outside});var agent=new Agent{Squad=squad};
 Waypoint Pick()=>picker switch{"splinter"=>wp.FindLootSplinterForFollower(anchor,squad,new(),30),"roam"=>wp.FindRoamSplinterForMember(new(-10,8,10),anchor.Position,squad,new(),30,true,true,true,true),_=>wp.FindNearbySweepTarget(anchor.Position,agent,30)};
 Check(Pick()==outside,"nearby "+picker+" excludes loot behind refused door");
 wp._cells[0,0].Waypoints.Remove(outside);Check(Pick()==null,"all candidates behind refused door yields no target: "+picker);
 var another=new Squad();Check(!wp.Denied(another,room),"refusal is not global");
 door.DoorState=EDoorState.Open;Check(Pick()==room,"later world unlock restores candidate: "+picker);
 squad.CompletedPoiIds.Add(2);Check(Pick()==null,"consumed loot stays excluded: "+picker);squad.CompletedPoiIds.Clear();
 wp._claims[2]=9;Check(Pick()==null,"claimed loot stays excluded: "+picker);wp._claims.Clear();
 wp.Unreachable.Add(2);Check(Pick()==null,"other path failures stay excluded: "+picker);
}
DoorFallbackTests.Run(Check);
MemberDoorPolicyTests.Run(Check);
MemberCarverTests.Run(Check);
Console.WriteLine($"Door selection: {checks} checks passed.");
