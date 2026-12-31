using Comfort.Common;
using EFT;
using Orbit.Entities;
using Orbit.Helpers;
using Orbit.Systems;
using UnityEngine;
using UnityEngine.AI;
static class SniperSpacingTests
{
 public static void Run(){int checks=0;void Check(bool ok,string why){checks++;if(!ok)throw new Exception("Sniper spacing: "+why);}
 foreach(bool ghost in new[]{false,true})foreach(bool distant in new[]{false,true})foreach(bool blockedSpacing in new[]{false,true}){
  Time.time=10;Time.frameCount=0;ServerConfig.Rush=new();ServerConfig.Rush.Average.Chance=1;Singleton<AbstractGame>.Instance=new();SniperCombat.Clear();SniperCombat.AlertDanger=_=>false;
  NavMesh.Reachable=NavMesh.SampleOk=true;NavMesh.SampleOffset=default;NavMesh.Route=null;NavMesh.PathQuery=null;NavMesh.SampleQuery=null;NavMesh.Result=null;
  if(blockedSpacing)NavMesh.PathQuery=(a,b,p)=>{p.corners=[a,b];p.status=(a-b).sqrMagnitude<36?NavMeshPathStatus.PathPartial:NavMeshPathStatus.PathComplete;return true;};
  Physics.Blocked=false;Physics.Roof=false;Physics.HitDistance=0;UnityEngine.Random.value=0;
  var s=new Squad();for(int i=0;i<3;i++)s.Members.Add(new(){Squad=s,Position=new(0,10,i*4),IsDormant=ghost});
  var actor=s.Leader;actor.Player.HandsController.Item=new(){WeapClass="assaultRifle",Sights=[new(){Zoom=4}]};actor.GhostBestWeapon=actor.Player.HandsController.Item;
  var w=new WaypointSystem();w.Setup([new(){Id="watch",Name="roof",Kind="Sniper",X=distant?200:20,Y=10,Radius=1}]);var main=w.RollRushMain(s);s.MainObjectives=[main];bool spaced=false,approached=false;
  for(int tick=0;tick<250&&!main.Completed;tick++){
   Time.time+=blockedSpacing?.25f:.05f;Time.frameCount++;w.TickRush(s,false);w.PumpWork();approached|=main.Rush.Status=="approaching site";
   var followers=s.Members.Skip(1).Select(a=>a.Objective.Location).ToArray();
   if(followers.All(x=>x!=null)){
    Check((followers[0].Position-followers[1].Position).sqrMagnitude>=6.25f,"followers never share a destination");
    if(actor.Objective.Location is {} lead)foreach(var f in followers)Check((f.Position-lead.Position).sqrMagnitude>=6.25f,"follower separated from actor");
    if(main.Rush.Status!="holding")spaced=true;
   }
   foreach(var a in s.Members)if(a.Objective.Location is {} point){a.Position=point.Position;a.Objective.Status=ObjectiveStatus.Finished;}
  }
  Check(blockedSpacing||spaced,"spacing before final post including nearby survey");Check(!distant||approached,"distant site approach exercised");
  Check(main.Rush.Status=="holding"||main.Completed,"spacing does not starve planning");Check(Orbit.Log.Messages.Any(x=>x.Contains("SNIPER SPACING:")),"spacing logged");
  Time.time+=.05f;Time.frameCount++;w.TickRush(s,true);Check(s.Members.All(a=>a.Objective.Location==null),"combat releases orders");
 }
 foreach(bool ghost in new[]{false,true}) { ContendedApproach(ghost); checks++; }
 Console.WriteLine($"PASS {checks} sniper spacing checks (approach, survey, Ghost, holding, combat release)");}
 static void ContendedApproach(bool ghost)
 {
  Time.time=10;
  Time.frameCount=0;
  ServerConfig.Rush=new();
  ServerConfig.Rush.Average.Chance=1;
  Singleton<AbstractGame>.Instance=new();
  SniperCombat.Clear();
  SniperCombat.AlertDanger=_=>false;
  NavMesh.Reachable=NavMesh.SampleOk=true;
  NavMesh.SampleOffset=default;
  NavMesh.Route=null;
  NavMesh.PathQuery=null;
  NavMesh.SampleQuery=null;
  NavMesh.Result=null;
  Physics.Blocked=Physics.Roof=false;
  Physics.HitDistance=0;
  UnityEngine.Random.value=0;

  // A non-leader has the scope. All four members start at the same spawn.
  var squad=new Squad();
  for(int i=0;i<4;i++) squad.Members.Add(new(){Id=i,Squad=squad,Position=new(-169.36f,21.33f,-362.37f),IsDormant=ghost});
  var actor=squad.Members[1];
  actor.Player.HandsController.Item=new(){WeapClass="assaultRifle",Sights=[new(){Zoom=4}]};
  actor.GhostBestWeapon=actor.Player.HandsController.Item;
  var w=new WaypointSystem();
  w.Setup([new(){Id="roof",Name="roof",Kind="Sniper",X=-205.59f,Y=30.54f,Z=-346.18f,Radius=1,WatchYaw=25}],"Interchange");
  var main=w.RollRushMain(squad);
  squad.MainObjectives=[main];
  var other=new OtherWork();
  for(int tick=0;tick<36&&!main.Completed;tick++){
   Time.time+=.45f;
   Time.frameCount++;
   if(!w.TryOperationWork(other)) throw new Exception("Unexpected pending work at the start of the strategy tick");
   w.TickRush(squad,false);
   Time.time+=.05f;
   Time.frameCount++;
   var before=NavMesh.Calls;
   w.PumpWork();
   if(NavMesh.Calls-before>1) throw new Exception("More than one path query in the deferred slot");
   foreach(var a in squad.Members)
    if(a.Objective.Location is {} point){a.Position=point.Position;a.Objective.Status=ObjectiveStatus.Finished;}
  }
  if(main.Rush.Status!="holding") throw new Exception("Scoped member never occupied the roof: "+main.Rush.Status);
  foreach(var member in squad.Members.Where(m=>m!=actor)){
   var delta=member.Position-actor.Position;
   if(member.Objective.Location==null||delta.sqrMagnitude<6.25f||delta.sqrMagnitude>81f||Math.Abs(delta.y)>1.5f)
    throw new Exception($"Escort left behind under contention: ghost={ghost}, member={member.Id}, delta={delta}");
  }
  w.TickRush(squad,true);
  if(squad.Members.Any(a=>a.Objective.Location!=null)) throw new Exception("Combat did not release escort orders");
 }

 sealed class OtherWork : IObjectiveWork
 {
  public void ResumeObjectiveWork()=>throw new Exception("The first squad should take the immediate slot");
 }
}
