using UnityEngine;
using UnityEngine.AI;
using EFT;
using Orbit.Systems;
using Comfort.Common;
static class Raid286Tests {
 internal static void Run(Action<bool,string> check) {
  BotOwner Fresh() { Physics.Reset(); BotLandingGuard.Clear(); Time.time=0; NavMesh.Available=true;NavMesh.Sampler=null;NavMesh.Router=null;NavMesh.Calls=0;NavMesh.PathStatus=NavMeshPathStatus.PathComplete;Orbit.Navigation.DangerZones.Inside=false;Singleton<GameWorld>.Instance=new();Log.Lines.Clear();return new(); }
  foreach(var floor in new[]{-5.71f,4.82f,-1f,1f}) {
   var b=Fresh();Physics.FloorY=floor;b.gameObject.activeSelf=false;
   for(var i=0;i<20;i++){Time.time+=.3f;check(!BotLandingGuard.PrepareWake(b),"wrong floor remains rejected "+floor);}
   check(b.GetPlayer.Teleports==0,"no vertical teleport "+floor);
   BotLandingGuard.Wake(b,new(0,floor,0));check(b.GetPlayer.Teleports==0,"postactivation cannot bypass floor guard");
  }
  foreach(var radius in new[]{.4f,.9f,1.8f,2.7f}) {
   var b=Fresh();b.gameObject.activeSelf=false;Physics.OccupiedAt=p=>p.x*p.x+p.z*p.z<radius*radius;
   var success=false;for(var i=0;i<6&&!success;i++){Time.time+=.3f;success=BotLandingGuard.PrepareWake(b);}
   check(success,"Stvol finds lateral clearance "+radius);check(BotGroundPlacement.HasSupport(b.GetPlayer),"real floor before activation");
   check(MathF.Abs(b.GetPlayer.Position.y)<.65f&&b.GetPlayer.Position.magnitude<=3.1f,"local same-floor result");
   check(!b.gameObject.activeSelf,"search never activates body itself");
  }
  {
   var b=Fresh();b.gameObject.activeSelf=false;
   Physics.OccupiedAt=p=>Vector3.Distance(p,b.GetPlayer.Position)<2.5f;
   var success=false;
   for(var i=0;i<5&&!success;i++) { b.GetPlayer.Position+=new Vector3(.2f,0,0);Time.time+=.3f;success=BotLandingGuard.PrepareWake(b); }
   check(success,"moving Ghost still reaches outer search rings");
   check(b.GetPlayer.Teleports==1,"one safe placement after progressive moving search");
  }
  foreach(var mode in new[]{"wall","stairs","detour","disconnected","no-floor","occupied","danger","other-body"}) {
   var b=Fresh();Physics.OccupiedAt=p=>p.x*p.x+p.z*p.z<.2f;
   switch(mode) {
    case "wall":Physics.SegmentBlocked=(a,z)=>true;break;
    case "stairs":NavMesh.Router=(a,z)=>new[]{a,new Vector3(0,3,0),z};break;
    case "detour":NavMesh.Router=(a,z)=>new[]{a,new Vector3(3,0,-3),z};break;
    case "disconnected":NavMesh.PathStatus=NavMeshPathStatus.PathPartial;break;
    case "no-floor":Physics.Floor=false;break;
    case "occupied":Physics.Blocked=true;break;
    case "danger":Orbit.Navigation.DangerZones.Inside=true;break;
    case "other-body":NavMesh.Sampler=(v,d)=>new Vector3(.5f,0,0);Singleton<GameWorld>.Instance.AllAlivePlayersList.Add(new Player{Position=new(.5f,0,0)});break;
   }
   for(var i=0;i<5;i++){Time.time+=.3f;check(!BotLandingGuard.PrepareWake(b),"unsafe destination "+mode);}
   check(b.GetPlayer.Teleports==0,"no unsafe placement "+mode);
  }
  {
   var b=Fresh();Physics.OccupiedAt=p=>p.x*p.x+p.z*p.z<.2f;
   Singleton<GameWorld>.Instance.AllAlivePlayersList.Add(new Player{Position=new(5,0,0),AIData=new(){IsAI=false}});
   check(BotLandingGuard.PrepareWake(b),"nearby human does not indefinitely suppress a safe wake");
  }
  {
   var b=Fresh();Physics.Floor=false;for(var i=0;i<50;i++)BotLandingGuard.PrepareWake(new BotOwner());
   check(NavMesh.Calls<=32,"mass retries share probe budget");
   Time.time=.3f;Physics.Floor=true;check(BotLandingGuard.PrepareWake(b),"newly available ground resumes wake");
  }
  {
   var b=Fresh();Physics.Slope=.2f;check(BotLandingGuard.PrepareWake(b),"small slope adjustment allowed");
   check(BotGroundPlacement.HasSupport(b.GetPlayer),"slope support verified");
  }
 }
}
