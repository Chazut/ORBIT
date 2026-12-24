using Orbit.Entities;
using Orbit.Navigation;
using Orbit.Systems;
using UnityEngine;
using UnityEngine.AI;
static class Raid150Tests
{
 static Agent Bot(Vector3 p=default){var b=new EFT.BotOwner{Position=p};b.Mover=new(){_owner=b};return new(){Bot=b,Player=new(){Owner=b},IsActive=true,IsDormant=true};}
 public static void Run(Action<bool,string> check)
 {
  NavMesh.Sample=(p,r)=>new(p.x,0,p.z);NavMesh.PathStatus=NavMeshPathStatus.PathComplete;Physics.Blocked=true;
  var system=new MovementSystem();var a=Bot();a.Objective.Location.Position=new(70,0,0);
  system.MoveToByPath(a,a.Objective.Location.Position);
  var old=system._moveJobs.Peek().Job;
  system.Rescue(a,new(4,0,0));
  check(a.Movement.Status==MovementStatus.Moving && a.Objective.Status==ObjectiveStatus.Moving,"rescue keeps moving intent while replacement is pending");
  check(system._moveJobs.Count==2,"reproduction has old pre-TP and replacement jobs queued");
  var replacement=system._moveJobs.Last().Job;
  check(replacement.Origin.Equals(new Vector3(4,0,0)),"replacement starts at sampled landing, not pre-TP island");
  old.Path=new[]{new Vector3(0,0,0),new Vector3(70,0,0)};old.Status=NavMeshPathStatus.PathComplete;
  system.Jobs();check(a.Movement.Path==null,"ready old result is ignored after rescue");
  system._navJobExecutor.Update();system._navJobExecutor.Update();system.Jobs();
  check(a.Movement.Path!=null && a.Movement.Path[0].Equals(new Vector3(4,0,0)),"only landing route is installed");
  check(a.Movement.Target.Equals(new Vector3(70,0,0)),"rescue keeps requested destination");
  system=new();a=Bot();system.MoveToByPath(a,new(50,0,0));system.MoveToByPath(a,new(90,0,0));system._navJobExecutor.Update();system._navJobExecutor.Update();system.Jobs();
  check(a.Movement.Target.Equals(new Vector3(90,0,0)),"new dispatch invalidates older queued target");
  check(system._moveJobs.Count==0,"all original queue entries processed once");
  system=new();a=Bot();system.MoveToByPath(a,new(50,0,0));a.IsActive=false;system.Jobs();
  check(system._moveJobs.Count==0 && a.Movement.Path==null,"inactive pending requests are discarded before completion");
  system=new();a=Bot();a.Objective.Status=ObjectiveStatus.Looting;system.Rescue(a,new(4,0,0));
  check(system._moveJobs.Count==0 && a.Objective.Status==ObjectiveStatus.Looting,"rescue cannot invent travel during looting");
  system=new();a=Bot();a.Objective.Location.Category=WaypointCategory.Exfil;a.Objective.Location.ExfilInteriorPosition=new(90,-1,0);
  NavMesh.Sample=(p,r)=>p;system.Rescue(a,new(4,0,0));
  check(system._moveJobs.Peek().Job.Target.Equals(new Vector3(90,-1,0)),"recovery keeps underground interior approach, not surface marker");
  NavMesh.Sample=(p,r)=>new(p.x,0,p.z);
  system=new();a=Bot(new(0,4,0));a.Movement.Path=new[]{new Vector3(0,0,0),new Vector3(5,0,0)};
  NavMesh.Sample=(p,r)=>null;system.MoveToByPath(a,new(70,0,0));
  check(system._moveJobs.Peek().Job.Origin.Equals(new Vector3(0,0,0)),"normal ghost repath can still use its old validated corner when origin sampling fails");
  NavMesh.Sample=(p,r)=>new(p.x,0,p.z);
  // 41 disconnected nearest POIs used to starve the reachable 42nd point forever.
  system=new();a=Bot();
  for(int i=0;i<85;i++)system._waypointSystem.Cells[0,0].Waypoints.Add(new(){Id=i,Position=new(4+i*.5f,0,0)});
  system._waypointSystem.Reachable=(from,to)=>to.x>=24.5f;
  check(!system.FindSpawn(a,out _),"first spawn batch cannot reach its nearest 40 candidates");
  check(a.Stuck.SpawnIslandWaypointCursor==40 && system._waypointSystem.ReachChecks==40,"first batch capped at 40 paths");
  check(system.FindSpawn(a,out var landing) && landing.x==24.5f,"next batch reaches the previously starved POI");
  check(system._waypointSystem.ReachChecks==62,"near prefix rechecked before two additional candidates");
  system._waypointSystem.Reachable=(from,to)=>false;
  a.Stuck.SpawnIslandWaypointCursor=0;system._waypointSystem.ReachChecks=0;
  system.FindSpawn(a,out _);system.FindSpawn(a,out _);system.FindSpawn(a,out _);system.FindSpawn(a,out _);
  check(a.Stuck.SpawnIslandWaypointCursor==0 && system._waypointSystem.ReachChecks==145,"entire candidate pool covered before wrapping");
  system.FindSpawn(a,out _);check(a.Stuck.SpawnIslandWaypointCursor==40,"new cycle can retry after dynamic NavMesh changes");
  system._waypointSystem.Cells[0,0].Waypoints.Clear();check(!system.FindSpawn(a,out _) && a.Stuck.SpawnIslandWaypointCursor==0,"empty pool resets cursor safely");
  system._waypointSystem.Cells[0,0].Waypoints.Add(new(){Id=99,Position=new(8,4,0)});NavMesh.Sample=(p,r)=>p;
  check(!system.FindSpawn(a,out _),"spawn rescue cannot jump to another storey");
  system._waypointSystem.Cells[0,0].Waypoints[0].Position=new(8,0,0);system._waypointSystem.Reachable=(from,to)=>true;
  system._humanPlayers.Add(Bot(new(50,0,0)).Player);Physics.Blocked=false;
  check(!system.FindSpawn(a,out _),"spawn landing visible to human is rejected");
  Physics.Blocked=true;system._humanPlayers[0].Owner.Position=new(16,0,0);
  check(!system.FindSpawn(a,out _),"spawn landing within ten metres of human is rejected");
  system._humanPlayers.Clear();NavMesh.Sample=(p,r)=>null;
  check(!system.FindSpawn(a,out _),"missing NavMesh cannot pass rescue");
  NavMesh.Sample=(p,r)=>p;check(system.FindSpawn(a,out _),"valid concealed same-floor candidate accepted");
  check(Log.Lines.Any(l=>l.Contains("spawn-island candidates:")&&l.Contains("visible=1")),"destination refusal diagnostics retain visibility reason");
  foreach(var extracting in new[]{false,true})
  {
   system=new();a=Bot();a.Stuck.SpawnIslandSeenAt=1;a.Stuck.SpawnProgress.Observe(a.Position,1);a.Stuck.SpawnIslandDisconnectedSince=25;a.Squad.ExtractRequested=extracting;
   var reference=Bot(new(100,0,0));reference.Squad.Id=1;
   a.Objective.Location.Position=new(70,0,0);var originalTarget=a.Objective.Location;
   if(extracting){a.Objective.Location.Category=WaypointCategory.Exfil;a.Objective.Location.ExfilInteriorPosition=new(71,-1,0);}
   for(int i=0;i<85;i++)system._waypointSystem.Cells[0,0].Waypoints.Add(new(){Id=i,Position=new(4+i*.5f,0,0)});
   system._waypointSystem.Reachable=(from,to)=>to.x>=24.5f;
   // This case isolates the legacy POI batching after the new nearby search has exhausted.
   a.Stuck.LocalEscape.Active=a.Stuck.LocalEscape.Complete=true;
   a.Stuck.LocalEscape.LastUsed=a.Stuck.LocalEscape.CompletedAt=31;
   NavMesh.PathStatus=NavMeshPathStatus.PathPartial;Time.time=31;system.Spawn(a,new(){a,reference});
   check(a.Player.Teleports==0 && a.Stuck.SpawnIslandNextProbeAt==34,"failed spawn batch schedules next probe");
   Time.time=32;system.Spawn(a,new(){a,reference});check(system._waypointSystem.ReachChecks==40,"spawn path budget is not repeated during backoff");
   Time.time=34;system.Spawn(a,new(){a,reference});
   check(a.Player.Teleports==1 && a.Stuck.SpawnIslandRescued && a.Position.x==24.5f,"actual spawn watchdog rescues from second batch");
   check(system._waypointSystem.CacheClears==1,"successful relocation clears island reachability cache");
   if(extracting)
   {
    check(a.Squad.ExtractRequested && a.Objective.Location==originalTarget && a.Squad.Generated==0,"spawn rescue preserves committed extract and main list");
    check(system._moveJobs.Count==1 && system._moveJobs.Peek().Job.Target.Equals(new Vector3(71,-1,0)),"committed extract gets fresh interior route from landing");
   }
   else check(a.Squad.Generated==1 && a.Objective.Status==ObjectiveStatus.Failed && system._moveJobs.Count==0,"spawn rescue keeps existing main refresh without resurrecting old route");
  }
  NavMesh.PathStatus=NavMeshPathStatus.PathComplete;
  var history=new ArrivalFailureHistory();float progress;
  check(history.Record(2369,1,0,out progress)==1,"first Prokill miss");
  check(history.Record(2414,1.3f,1,out progress)==1,"first Glock miss");
  check(history.Record(2369,1,2,out progress)==2,"alternating Prokill miss retained");
  check(history.Record(2414,1.3f,3,out progress)==2,"alternating Glock miss retained");
  check(history.Record(2369,1,4,out progress)==3 && history.Record(2414,1.3f,5,out progress)==3,"both alternating POIs reach blacklist threshold");
  history.Forget(2369);check(history.Record(2369,1,6,out progress)==1,"successful arrival clears only this POI");
  history.Record(77,100,7,out _);history.Record(78,1,8,out _);
  check(history.Record(77,60,9,out progress)==1 && progress==40,"partial path progress resets its own strikes across alternation");
  check(history.Record(2414,1,400,out progress)==1,"old failure memory expires");
  history=new();for(int i=0;i<33;i++)history.Record(i,1,i,out _);
  check(history.Record(0,1,34,out _)==1 && history.Record(32,1,35,out _)==2,"bounded memory evicts oldest and retains recent entries");
 }
}
