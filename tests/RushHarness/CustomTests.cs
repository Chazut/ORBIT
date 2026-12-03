using Comfort.Common;using EFT;using Orbit.Entities;using Orbit.Helpers;using Orbit.Navigation;using Orbit.Settings;using Orbit.Systems;using UnityEngine;using UnityEngine.AI;
static class CustomTests {
 static int checks;static void Check(bool c,string m){if(!c)throw new Exception(m);checks++;}
 static (Squad s,WaypointSystem w,RushPlan r,RushPoint p) Setup(string mode,bool ghost=false,int size=1){
  Time.time=1;Time.frameCount=0;Singleton<AbstractGame>.Instance=new();ServerConfig.Rush=new();ServerConfig.Rush.Average.Chance=1;
  NavMesh.Reachable=NavMesh.SampleOk=true;NavMesh.Route=null;NavMesh.PathQuery=null;NavMesh.SampleQuery=null;NavMesh.Result=null;NavMesh.SampleOffset=default;
  var p=new RushPoint{Id="other",Name="Other",Kind="Custom",CustomMode=mode,X=40,SearchSeconds=2,CampSeconds=3,LootSeconds=6,LootRadius=12};
  var w=new WaypointSystem();w.Setup([p]);var s=new Squad();for(int i=0;i<size;i++)s.Members.Add(new(){Squad=s,Id=i,IsDormant=ghost});
  s.MainObjectives=[w.RollRushMain(s)];return(s,w,s.MainObjectives[0].Rush,p);
 }
 static void Tick(Squad s,WaypointSystem w,bool move=true,bool combat=false){Time.time+=.25f;Time.frameCount++;w.TickRush(s,combat);w.PumpWork();if(move)foreach(var a in s.Members)if(a.Objective.Location is {} p&&!a.InFlight){a.Position=p.Position;a.Objective.Status=ObjectiveStatus.Finished;}}
 static void Until(Squad s,WaypointSystem w,Func<bool> predicate){for(int i=0;i<1000&&!predicate();i++)Tick(s,w);Check(predicate(),"phase reached");}
 internal static void Run(){
  foreach(var ghost in new[]{false,true})foreach(var mode in new[]{"Search","Camp","Loot","CampThenLoot"}){
   var(s,w,r,p)=Setup(mode,ghost,3);w.Exhausted=false;
   var item=new Waypoint(900,WaypointCategory.LooseLoot,"item",new(42,0,0),1,new(),new(),new MonoBehaviour());w.Loot=item;
   if(mode=="Search"){Until(s,w,()=>r.Main.Completed);Check(!s.Members.Any(a=>a.Objective.Location==item),"legacy search does not force loot");continue;}
   if(mode is "Camp" or "CampThenLoot"){
    Until(s,w,()=>r.Status=="camping");Check(s.Leader.Guard.CoverPoint!=null,"camp uses Guard action");
    Check(s.Leader.Objective.Location!=item,"camp precedes looting");var start=Time.time;
    for(int i=0;i<24;i++)Tick(s,w,false,true);Check(!r.Main.Completed,"combat pauses camp duration");
    Until(s,w,()=>r.Status=="camping");Check(!r.Main.Completed,"camp resumes same objective");
    if(mode=="Camp"){Until(s,w,()=>r.Main.Completed);Check(Time.time-start>=9,"time spent fighting does not finish camp");continue;}
   }
   Until(s,w,()=>s.Members.Any(a=>a.Objective.Location==item));
   Check(w.LastLootRadius==12&&w.LastLootCenter==new Vector3(40,0,0),"loot radius is independent of patrol radius and old loot coordinates");
   var looter=s.Members.First(a=>a.Objective.Location==item);looter.InFlight=true;looter.Objective.Status=ObjectiveStatus.Looting;
   for(int i=0;i<40;i++)Tick(s,w,false);
   Check(!r.Main.Completed&&looter.Objective.Location==item,"loot timer never interrupts a transfer");
   looter.InFlight=false;looter.Objective.Status=ObjectiveStatus.Finished;Tick(s,w);
   Check(r.Main.Completed,"expired loot ends after transfer");
  }
  foreach(var mode in new[]{"Camp","Loot","CampThenLoot"}){
   var(s,w,r,p)=Setup(mode);w.Exhausted=true;
   if(mode=="Loot"){Until(s,w,()=>r.Main.Completed);Check(Time.time<10,"empty loot area leaves early");}
   else {Until(s,w,()=>r.Status=="camping");s.ExtractRequested=true;Tick(s,w);Check(r.Main.Completed,"extraction priority retained");}
  }
  Console.WriteLine($"PASS {checks} Other rush runtime checks");
 }
}
