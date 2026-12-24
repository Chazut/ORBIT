using EFT.Interactive;
using Orbit.Entities;
using Orbit.Helpers;
using Orbit.Navigation;
using Orbit.Settings;
using Orbit.Systems;
using UnityEngine;
using UnityEngine.AI;
internal static class Raid260Tests
{
 static int checks;
 static void Check(bool ok,string why){checks++;if(!ok)throw new Exception(why);}
 static (Squad,WaypointSystem) Reset()
 {
  Time.time=1;Time.frameCount=0;ServerConfig.MultiStep=new();ServerConfig.Rush=new();
  Physics.Blocked=false;Physics.Roof=false;Physics.BlockQuery=null;Physics.DetailedQuery=null;Physics.HitCollider=null;
  NavMesh.SampleQuery=(p,r)=>(true,p);NavMesh.SampleOffset=default;NavMesh.PathQuery=null;NavMesh.Route=null;NavMesh.Result=null;
  NavMesh.SampleOk=true;NavMesh.Reachable=true;Orbit.Log.Messages.Clear();
  var s=new Squad();s.Members.Add(new(){Squad=s});var w=new WaypointSystem();w.Setup([]);return(s,w);
 }
 static bool Tick(MainObjectiveApproach plan,Squad s,WaypointSystem w,bool combat=false)
 {
  Time.time+=1;Time.frameCount++;var before=NavMesh.Calls;var owns=plan.Tick(s,w,combat);w.PumpWork();
  Check(NavMesh.Calls-before<=3,"main approach path budget per frame");return owns;
 }
 static MainObjective Goal(Squad s,WaypointSystem w,Vector3 p)
 {var main=new MainObjective{Type=MainObjectiveType.Kills,Position=p,CellCoords=w.WorldToCell(p)};s.MainObjectives.Add(main);w.Add(new(w.NewRuntimeWaypointId(),WaypointCategory.Synthetic,"ground anchor",p,1,new(),new(),null));return main;}
 internal static void Run()
 {
  var(s,w)=Reset();var main=Goal(s,w,new(200,0,0));var plan=new MainObjectiveApproach();
  for(int t=0;t<59;t++)Check(!Tick(plan,s,w),"normal POIs retain priority before stall threshold");
  for(int t=0;t<8&&!plan.Owns(s.Leader);t++)Tick(plan,s,w);
  Check(plan.Owns(s.Leader)&&s.Leader.Objective.Location.Position==main.Position,"circulating through different POIs triggers native approach toward main");
  Check(!main.Completed,"routing never marks the main complete");
  var corpse=new Waypoint(42,WaypointCategory.Corpse,"own kill",new(25,0,0),1,new(),new(),new MonoBehaviour());
  w.OwnKill=corpse;Check(!Tick(plan,s,w)&&!plan.Owns(s.Leader),"own kill pauses directed main");
  Check(!main.Completed,"own kill preserves pending main");w.OwnKill=null;
  Tick(plan,s,w);Check(plan.Owns(s.Leader),"main approach resumes after looting");
  s.Leader.Position=main.Position;Tick(plan,s,w);Check(!plan.Owns(s.Leader)&&!main.Completed,"arrival returns control to actual Kill execution");
  (s,w)=Reset();main=Goal(s,w,new(300,0,0));plan=new();
  for(int t=0;t<100;t++){if(t%4==0)s.Leader.Position+=new Vector3(4,0,0);Tick(plan,s,w);Check(!plan.Owns(s.Leader),"ordinary progress does not activate rescue");}
  (s,w)=Reset();main=Goal(s,w,new(200,0,0));plan=new();s.GhostFightUntil=200;
  for(int t=0;t<150;t++){Tick(plan,s,w);Check(!plan.Owns(s.Leader),"Ghost combat time is not circulation time");}
  s.GhostFightUntil=0;for(int t=0;t<50;t++){Tick(plan,s,w);Check(!plan.Owns(s.Leader),"fresh travel grace after fight");}
  for(int t=0;t<15;t++)Tick(plan,s,w);Check(plan.Owns(s.Leader),"real postcombat stall eventually detected");
  (s,w)=Reset();main=Goal(s,w,new(100,0,0));plan=new();
  var def=new OperationDefinition{Id="mall-power"};def.Steps.Add(new(){Kind=OperationStepKind.Switch,Object=new Switch()});
  var operation=new MainObjective{Type=MainObjectiveType.MultiStep,Position=new(300,0,0),Operation=new OperationPlan(def,false)};s.MainObjectives.Add(operation);
  NavMesh.PathQuery=(a,b,p)=>{p.status=NavMeshPathStatus.PathInvalid;p.corners=[];return false;};
  for(int t=0;t<1000&&plan.Select(s)!=operation;t++)Tick(plan,s,w);
  Check(plan.Select(s)==operation&&!main.Completed,"52sierra unreachable Kill main deferred so Mall power can start");
  // Kill zone arrival on the wrong floor must not end directed navigation.
  (s,w)=Reset();main=Goal(s,w,new(20,15,20));main.ZoneFloorId="upstairs";plan=new();
  for(int t=0;t<70;t++)Tick(plan,s,w);
  Check(plan.Owns(s.Leader),"same map cell below goal does not count as arrival");
  s.Leader.Position=main.Position;Tick(plan,s,w);Check(!plan.Owns(s.Leader),"correct floor releases main approach");
  // Real Boss Rush planner needs to consider stairs outside its direct approach cone.
  (s,w)=Reset();var target=new Vector3(0,15,10);var under=new Vector3(0,0,10);
  NavMesh.SampleQuery=(p,r)=>{var y=(float)Math.Round(p.y/5)*5;return(Math.Abs(y-p.y)<1.25,new(p.x,y,p.z));};
  NavMesh.PathQuery=(a,b,p)=>{var stair=b.x>30&&Math.Abs(b.y-5)<.1;var upper=a.x>30&&Math.Abs(a.y-5)<.1;var same=Vector3.Distance(b,under)<.01;p.status=stair||upper||same?NavMeshPathStatus.PathComplete:NavMeshPathStatus.PathPartial;p.corners=p.status==NavMeshPathStatus.PathComplete?[a,b]:[a,under];return true;};
  main=new(){Type=MainObjectiveType.Rush};var rush=new RushPlan("Boss",[new(){Id="IDEA",Name="IDEA",Kind="Boss",Y=15,Z=10,Radius=2}],1){Main=main};main.Rush=rush;s.MainObjectives.Add(main);
  bool climbed=false;
  for(int t=0;t<1300&&!main.Completed;t++){Time.time+=.1f;Time.frameCount++;var before=NavMesh.Calls;rush.Tick(s,w,false);w.PumpWork();Check(NavMesh.Calls-before<=3,"Boss routing remains sliced");if(s.Leader.Objective.Location is {} leg){s.Leader.Position=leg.Position;s.Leader.Objective.Status=ObjectiveStatus.Finished;climbed|=leg.Position.y>=5;}}
  Check(climbed,"Boss Rush explores elevated staircase instead of repeating basement points");
  // Sniper must yield even before it has selected its actor/post.
  (s,w)=Reset();s.Leader.Player.HandsController.Item=new();main=new();
  var sniper=new SniperPlan(new(){Id="test",Kind="Sniper",Name="roof",X=250,Y=15,WatchDistance=100,WatchArc=360},new RushStyle());
  w.OwnKill=corpse;s.Leader.Objective.Location=corpse;
  for(int t=0;t<100;t++){Time.time++;Time.frameCount++;Check(!sniper.Tick(s,w,main,false),"sniper yields for pending own kill");Check(s.Leader.Objective.Location==corpse&&!main.Completed,"sniper retains body and main");}
  w.OwnKill=null;s.Leader.Objective.Location=null;
  Check(sniper.Tick(s,w,main,false)&&!main.Completed,"sniper resumes its approach after own kill");
  // Quest points are contained by the real collider, never by a floor chosen from its AABB alone.
  Reset();var volume=new Collider{bounds=new(new(0,11,0),new(5,2,5))};
  NavMesh.SampleQuery=(p,r)=>(true,new(p.x,0,p.z));
  Check(!QuestWaypointPlacement.TryFind(new(0,10,0),volume,out _),"basement NavMesh snap rejected for upstairs quest");
  NavMesh.SampleQuery=(p,r)=>(true,new(p.x,10,p.z));
  Check(QuestWaypointPlacement.TryFind(new(0,10,0),volume,out var at)&&at.y==10,"valid contained quest standing point accepted");
  volume.Closest=p=>p+new Vector3(3,0,0);Check(!QuestWaypointPlacement.TryFind(new(0,10,0),volume,out _),"actual shape containment required even inside bounds");
  for(int i=1;i<=7;i++)Check(QuestWaypointPlacement.IsEliminationZone("place_merch_022_"+i),"Long Line kill counters excluded from visits");
  Check(!QuestWaypointPlacement.IsEliminationZone("place_merch_021_2"),"unrelated quest ID unaffected");
  Console.WriteLine($"PASS {checks} raid260 main progress, Boss floors, own kills and quest placement checks");
 }
}
