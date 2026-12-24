using Orbit.Entities;using Orbit.Systems;using UnityEngine;using UnityEngine.AI;
static class Raid150Tests
{
 public static void Run(Action<bool,string> check)
 {
  var wp=new WaypointSystem("TarkovStreets");var target=new Vector3(-21.93f,10.4509888f,-55.998f);var feet=new Vector3(-21.1f,9.63501f,-58);
  NavMesh.Sample=(p,r)=>new(p.x,9.63501f,p.z);
  check(!wp.MatchesZoneFloor("2nd-floor",feet),"raid height reproduces catalogue mismatch");
  check(wp.MatchesZoneFloorAtTarget("2nd-floor",target,feet),"target ground accepts foxest standing beside elevated loot");
  check(wp.MatchesZoneFloorAtTarget("2nd-floor",new(-21.74f,10.32f,-55.73f),feet),"Glock table height accepts actual walkable surface");
  check(!wp.MatchesZoneFloorAtTarget("2nd-floor",target,new(feet.x,6.3f,feet.z)),"real lower storey rejected");
  NavMesh.Sample=(p,r)=>null;Time.time=11;
  check(!wp.MatchesZoneFloorAtTarget("2nd-floor",target,feet),"missing target mesh fails closed and cached surface expires");
  NavMesh.Sample=(p,r)=>new(p.x+2,p.y,p.z);Time.time=22;
  check(!wp.MatchesZoneFloorAtTarget("2nd-floor",target,feet),"sideways sample cannot identify target floor");
  NavMesh.Sample=(p,r)=>new(p.x,9.63501f,p.z);Time.time=33;
  var squad=new Squad();var member=new Agent{Position=feet};squad.Members.Add(member);
  var main=new MainObjective{Type=MainObjectiveType.Kills,Position=target,CellCoords=wp.WorldToCell(target),ZoneFloorId="2nd-floor",KillsRoamTargetDuration=180.83786f};
  var timer=new KillsCheck(wp);timer.Tick(squad,main,942);
  check(main.KillsRoamStartedAt==942,"main starts on sampled correct floor");
  for(int i=1;i<=180;i++)timer.Tick(squad,main,942+i);
  check(!main.Completed && main.KillsFloorElapsed==180,"timer accumulates actual floor time without early completion");
  timer.Tick(squad,main,1123);check(main.Completed,"foxest main completes after181s on raid floor");
  main=new(){Type=MainObjectiveType.Kills,Position=target,CellCoords=wp.WorldToCell(target),ZoneFloorId="2nd-floor",KillsRoamTargetDuration=180};
  timer.Tick(squad,main,1);timer.Tick(squad,main,11);member.Position=new(feet.x,6,feet.z);timer.Tick(squad,main,12);timer.Tick(squad,main,200);
  check(!main.Completed && main.KillsFloorElapsed==10,"time on actual lower floor is excluded");
  member.Position=feet;timer.Tick(squad,main,201);timer.Tick(squad,main,371);check(main.Completed,"timer resumes without counting absent interval");
  check(wp.MatchesZoneFloorAtTarget(null,target,new(0,-10,0)),"unscoped main retains legacy semantics");
  NavMesh.Sample=(p,r)=>null;
 }
}
