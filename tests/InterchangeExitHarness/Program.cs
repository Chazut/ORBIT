using Orbit.Entities;
using Orbit.Navigation;
using EFT.Interactive;
using UnityEngine;
#if SPT5
using static Orbit.Navigation.InterchangeExitWalk;
#else
const string Room = "ex_interchange_pmc_saferoom";
const string Car = "ex_interchange_pmc_auto";
#endif

int passed = 0;
void Check(bool ok, string description)
{
    if (!ok) throw new Exception(description);
    Console.WriteLine($"PASS {description}");
    passed++;
}

var parking = new Vector3(-49.49f,21.35f,46.27f);
var volume = new Collider(new(new(-47.73f,22.97f,44.055f),new(9.084f,3.27f,3.265f)));
var room = new ExfiltrationPoint(volume) { Conditional=true, Status=EExfiltrationStatus.AwaitsManualActivation };
var agent = new Agent { Position=parking };
var exit = new Waypoint { Name=Room, Position=parking, Target=room };
Check(!ExfilArrival.IsInside(agent,exit),"no 11SR extraction at the original parking approach");
#if SPT5
Check(!InRoom(new(-47.75f,21.98f,46.59f)), "parking suitcase excluded");
Check(InRoom(new(-47.5f,21.32f,42.92f)) && InRoom(new(-47.06f,22.77f,45.08f)),"inside containers retained");
Check(!InRoom(new(-47.5f,27.1f,42.92f)), "mall store above excluded");
Check(!AtEntrance(new(-51.34f,27.11f,46.75f)), "approach cannot begin from the floor above");
Check(TryRoomGoal(volume,out var goal) && Entered(goal),"standing spot in the real volume");
var door = new Door { DoorState=EDoorState.Shut };
Check(!TryRoomWalk(Outside,goal,door,out _), "closed door cannot be crossed");
door.DoorState=EDoorState.Open;
Check(TryRoomWalk(Outside,goal,door,out var path) && path.Length>=3 && Entered(path[^1]), "open threshold crossed with intermediate point");
Check(TryRoomWalk(goal,Outside,door,out _),"loot-only operation can exit via doorway");
Physics.Blocked = p => p.z > 45.4f && p.z < 46.3f;
Check(!TryRoomWalk(Outside,goal,door,out _), "door physically obstructed despite open state");
Physics.Blocked = _ => false;
agent.Position = goal;
Check(ExfilArrival.IsInside(agent,exit), "inside 11SR after physical entry");
volume.Hollow=true;
Check(!ExfilArrival.IsInside(agent,exit), "bounding box alone cannot grant entry");
exit.Target=new ExfiltrationPoint(null){Conditional=true};
Check(!ExfilArrival.IsInside(agent,exit), "missing 11SR collider fails closed");
exit.Name="ZB-013"; exit.Target=room; agent.Position=parking;
Check(ExfilArrival.IsInside(agent,exit), "Customs conditional fallback unchanged");
#else
agent.Position = new Vector3(-47.73f,21.39f,44.055f);
Check(ExfilArrival.IsInside(agent,exit),"SPT 4.1 keeps a valid room trigger");
agent.Position = new Vector3(-47.73f,27.1f,44.055f);
Check(!ExfilArrival.IsInside(agent,exit),"SPT 4.1 rejects the floor above 11SR");
#endif

var road = new Vector3(-272.09f,20.74f,-375.27f);
var car = new Collider(new(new(-302.89f,20.43f,-367.73f),new(8,3,7)));
exit = new Waypoint {Name=Car, Position=road, Target=new ExfiltrationPoint(car)};
Physics.Floor = _ => 20.74f;
agent.Position = road;
Check(!ExfilArrival.IsInside(agent,exit), "car cannot activate at the original mesh edge");
#if SPT5
Check(TryCarWalk(road,car,out var lane) && lane[0].x==road.x && car.bounds.Contains(lane[^1]), "walk into car trigger from observed mesh edge");
agent.Position = lane[^1];
Check(ExfilArrival.IsInside(agent,exit) && ExfilArrival.IsInsideDepartingCar(agent,exit), "real rider remains eligible for departure");
Physics.Blocked = p => p.x < -282f && p.x > -284f;
Check(!TryCarWalk(road,car,out _), "impassable road rejected before dispatch");
Physics.Blocked = p => p.x < -282f && p.x > -284f && p.z < -370f;
Check(TryCarWalk(road,car,out _), "partially blocked road can use an alternate lane");
Physics.Blocked = _ => false;
Physics.Floor = p => p.x < -289f && p.x > -291f ? null : 20.74f;
Check(!TryCarWalk(road,car,out _), "no walking over voids");
#else
agent.Position = car.bounds.center;
Check(ExfilArrival.IsInside(agent,exit) && ExfilArrival.IsInsideDepartingCar(agent,exit),"SPT 4.1 keeps riders within the car trigger");
#endif
Console.WriteLine($"{passed} checks passed.");
