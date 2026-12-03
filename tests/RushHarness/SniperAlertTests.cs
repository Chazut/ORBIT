using Comfort.Common;
using EFT;
using Orbit.Entities;
using Orbit.Helpers;
using Orbit.Navigation;
using Orbit.Systems;
using UnityEngine;
using UnityEngine.AI;
static class SniperAlertTests {
 static int checks;
 static void Check(bool v,string why){checks++;if(!v)throw new Exception(why);}
 static void Tick(Squad s,WaypointSystem w,bool combat=false){Time.time+=.25f;Time.frameCount++;w.TickRush(s,combat);w.PumpWork();}
 static void Move(Squad s){foreach(var a in s.Members)if(a.Objective.Location is {} p){a.Position=p.Position;a.Objective.Status=ObjectiveStatus.Finished;}}
 internal static (Squad,WaypointSystem,MainObjective) Setup(bool ghost=false,float duration=40){
  Time.time=10;Time.frameCount=0;Singleton<AbstractGame>.Instance=new();ServerConfig.Rush=new();SniperCombat.Clear();SniperCombat.AlertDanger=_=>false;
  ServerConfig.Rush.Average.Chance=1;ServerConfig.Rush.Average.SniperHoldMin=ServerConfig.Rush.Average.SniperHoldMax=duration;
  NavMesh.Reachable=NavMesh.SampleOk=true;NavMesh.SampleOffset=default;NavMesh.Route=null;NavMesh.PathQuery=null;NavMesh.SampleQuery=null;NavMesh.Result=null;
  Physics.Blocked=false;Physics.Roof=false;Physics.HitDistance=0;UnityEngine.Random.value=0;
  var s=new Squad();s.Members.Add(new(){Squad=s,Position=new(0,10,0),IsDormant=ghost});
  s.Leader.Player.HandsController.Item=new(){WeapClass="assaultRifle",Sights=[new(){Zoom=4}]};
  s.Leader.GhostBestWeapon=s.Leader.Player.HandsController.Item;
  var w=new WaypointSystem();w.Setup([new(){Id="watch",Name="roof",Kind="Sniper",X=20,Y=10,Radius=1}]);
  var m=w.RollRushMain(s);s.MainObjectives=[m];
  for(var i=0;i<150&&m.Rush.Status!="holding";i++){Tick(s,w);Move(s);}
  Check(m.Rush.Status=="holding"&&!m.Completed,"natural planner reaches post");return(s,w,m);
 }
 internal static void Run(){
  {
   var(s,w,m)=Setup(true);var a=s.Leader;var post=a.Position;
   Check(m.Rush.Sniper.ContactObserver==a,"installed Ghost actor available to contact scan");
   a.Position+=new Vector3(0,-5,0);Check(m.Rush.Sniper.ContactObserver==null,"other floor cannot scan as installed sniper");a.Position=post;
   a.SoloExtractRequested=true;Check(m.Rush.Sniper.ContactObserver==null,"solo extraction stops contact scan");a.SoloExtractRequested=false;
   s.ExtractRequested=true;Check(m.Rush.Sniper.ContactObserver==null,"squad extraction stops contact scan");s.ExtractRequested=false;
   a.IsActive=false;Check(m.Rush.Sniper.ContactObserver==null,"inactive actor cannot provide contacts");a.IsActive=true;
   m.Completed=true;Check(m.Rush.Sniper.ContactObserver==null,"completed objective cannot provide contacts");
  }
  foreach(var ghost in new[]{false,true}){
   var(s,w,m)=Setup(ghost);var post=m.Position;var before=m.CampElapsed;
   Tick(s,w,true);s.Leader.Position=post+new Vector3(0,-9,0);
   for(int i=0;i<10;i++)Tick(s,w,true);
   Check(m.CampElapsed<=before+.25f,"off-roof combat does not consume hold timer");
   Check(s.Leader.Objective.Location==null&&!m.Rush.Owns(s.Leader),"combat releases movement");
   Tick(s,w);Check(!m.Completed&&m.Rush.Status!="looting own kill","resume initiates return");
   Check(s.Leader.Objective.Location?.Position.y==post.y,"return routes to original roof height");
   var held=m.CampElapsed;
   for(int i=0;i<150&&m.Rush.Status!="holding";i++){Move(s);Tick(s,w);}
   Check(m.Rush.Status=="holding"&&SniperPlan.Near(s.Leader.Position,post,3),"actual arrival restores post");
   Check(m.CampElapsed>=held&&m.CampElapsed<held+2,"return preserves original hold budget");
   Check(Orbit.Log.Messages.Any(x=>x.Contains("state=returning"))&&Orbit.Log.Messages.Any(x=>x.Contains("reason=post-reached")),"return and arrival logged");
   for(int i=0;i<200&&!m.Completed;i++){Tick(s,w);Move(s);}
   Check(m.Completed&&m.CampElapsed>=40,"eventual finish with original total hold");
   Check(!SniperCombat.HasLease(s.Leader.Bot),"finish removes combat lease");
  }
  {
   var(s,w,m)=Setup();var a=s.Leader;var post=m.Position;Tick(s,w,true);
   Check(SniperCombat.ObserveAlert(a.Bot,"SeekCover",true,false,post+new Vector3(40,-10,0),false,new()),"heard-only alert starts at occupied post");
   a.Position=post+new Vector3(8,0,0);var held=m.CampElapsed;
   for(int i=0;i<20;i++){SniperCombat.ObserveAlert(a.Bot,"SeekCover",true,false,post+new Vector3(40,-10,0),false,new());Tick(s,w,true);}
   Check(m.CampElapsed>=held+4.9f,"local alert cover counts toward fixed duration");
   Tick(s,w);for(int i=0;i<30&&m.Rush.Status!="holding";i++){Move(s);Tick(s,w);}
   Check(m.Rush.Status=="holding"&&SniperPlan.Near(a.Position,post,3),"returns from local cover too");
  }
  {
   var(s,w,m)=Setup();Tick(s,w,true);s.Leader.Position+=new Vector3(0,-9,0);Tick(s,w);
   s.ExtractRequested=true;Tick(s,w);
   Check(m.Completed&&!SniperCombat.HasLease(s.Leader.Bot),"extraction cancels return without constraint");
  }
  {
   var(s,w,m)=Setup();Tick(s,w,true);s.Leader.Position+=new Vector3(0,-9,0);
   s.Leader.Bot.IsDead=true;s.Leader.IsActive=false;Tick(s,w);Check(m.Completed,"dead actor without scoped replacement ends safely");
  }
  {
   var(s,w,m)=Setup();var a=s.Leader;Tick(s,w,true);a.Position+=new Vector3(0,-9,0);
   w.OwnKills[a]=new(900,WaypointCategory.Corpse,"own kill",new(60,1,0),1,new(),new(),new MonoBehaviour());
   Tick(s,w);Tick(s,w);Check(m.Rush.Status!="looting own kill"&&a.Objective.Location?.Category==WaypointCategory.Synthetic,"pending loot does not sidetrack post return");
  }
  {
   var(s,w,m)=Setup();var a=s.Leader;Tick(s,w,true);a.Position+=new Vector3(0,-9,0);
   var corpse=new Waypoint(901,WaypointCategory.Corpse,"transfer",a.Position,1,new(),new(),new MonoBehaviour());
   a.Objective.Location=corpse;a.InFlight=true;Tick(s,w);
   Check(a.Objective.Location==corpse&&!m.Completed,"return cannot interrupt a native item transfer");
   a.InFlight=false;Tick(s,w);Check(a.Objective.Location?.Category==WaypointCategory.Synthetic,"return resumes after transfer");
  }
  {
   var(s,w,m)=Setup();Tick(s,w,true);s.Leader.Position+=new Vector3(0,-9,0);
   NavMesh.Reachable=false;
   for(int i=0;i<1800&&!m.Completed;i++)Tick(s,w);
   Check(m.Completed,"unreachable return terminates within bounded budget");
   Check(!SniperCombat.HasLease(s.Leader.Bot),"failed return clears constraint");
  }
  Console.WriteLine($"PASS {checks} sniper alert planner checks (real planner, return, timers, Ghost, extraction, failure)");
 }
}
