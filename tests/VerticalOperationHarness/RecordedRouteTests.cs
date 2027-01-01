using EFT;
using EFT.Interactive;
using Orbit.Entities;
using Orbit.Helpers;
using Orbit.Navigation;
using Orbit.Settings;
using Orbit.Systems;
using UnityEngine;
using UnityEngine.AI;

internal static class RecordedRouteTests
{
 static int checks;
 static void Check(bool ok,string why) {checks++;if(!ok)throw new Exception(why);}
 static void Reset()
 {
  Time.time=1;Time.frameCount=0;ServerConfig.MultiStep=new();ServerConfig.Rush=new();
  Physics.Blocked=false;Physics.Roof=false;Physics.BlockQuery=null;Physics.DetailedQuery=null;Physics.HitCollider=null;
  Physics.RoomFloor=null;
  NavMesh.SampleQuery=(p,r)=>(true,p);NavMesh.SampleOffset=default;NavMesh.PathQuery=null;NavMesh.Route=null;NavMesh.Result=null;
  NavMesh.SampleOk=true;NavMesh.Reachable=true;Orbit.Log.Messages.Clear();UnityEngine.Object.Scene=[];MultiStepAccess.Reset();
 }
 static (Squad,WaypointSystem) Team(Vector3 start)
 {var s=new Squad();s.Members.Add(new(){Squad=s,Position=start});var w=new WaypointSystem();w.Setup([]);return(s,w);}
 static void Tick(OperationPlan p,Squad s,WaypointSystem w,bool move=true)
 {
  Time.time+=.25f;Time.frameCount++;var before=NavMesh.Calls;p.Tick(s,w,false);w.PumpWork();
  Check(NavMesh.Calls-before<=3,"operation spends at most three path queries per frame");
  if(move&&s.Leader.Objective.Location is {} point){s.Leader.Position=point.Position;s.Leader.Objective.Status=ObjectiveStatus.Finished;}
 }
 static void CustomsBasement()
 {
  Reset();
  var power=new Switch{Id="custom_DesignStuff_00034",DoorState=EDoorState.Open};
  var gate=new Door{Id="door_Custom_Construction_Factory_00000",DoorState=EDoorState.Open};
  UnityEngine.Object.Scene=[power,gate];
  // Recorded Customs trigger and positions before and after the basement fix.
#if SPT5
  var exit=new ExfiltrationPoint{name="ex_customs_pmc_zb1013"};
  exit.Trigger=new(){bounds=new(new(200.98f,-1.145f,-153.085f),new(4.04f,3.39f,6.99f))};
  var point=new Waypoint(109,WaypointCategory.Exfil,exit.name,new(199.32f,-2.79f,-145.25f),1,new(),new(),exit);
#else
  var exit=new ExfiltrationPoint{name="EXFIL_ZONE_ZB013",Settings=new(){Name="EXFIL_ZB013"}};
  exit.Trigger=new(){bounds=new(new(200.98f,-1.15f,-153.09f),new(4.04f,3.26f,7f))};
  var inside=new Vector3(200.98f,-2.77f,-155.53f);
  var point=new Waypoint(109,WaypointCategory.Exfil,exit.name,inside,1,new(),new(),exit){ExfilInteriorPosition=inside};
#endif
  var operation=new MultiStepCatalog("bigmap",[point]).Operations.Single(o=>o.Id=="zb013");
  Check(point.ExfilGate==gate && MultiStepAccess.IsConditional(exit),"ZB-013 is tied to its powered Factory gate");
  var (squad,world)=Team(new(199.16f,-2.82f,-144.82f));
  var waiting=new Agent{Id=12,Squad=squad,Position=new(197.83f,-2.82f,-143.98f)};
  var walking=new Agent{Id=13,Squad=squad,Position=waiting.Position};
  var blocked=new Agent{Id=14,Squad=squad,Position=waiting.Position};
  squad.Members.Add(blocked);
  squad.Members.Add(walking);
  squad.Members.Add(waiting);
  var plan=new OperationPlan(operation,false);
  squad.Operation=plan;
  plan.Begin(squad);
  for(int i=0;i<30 && squad.Leader.Objective.Location!=point;i++) Tick(plan,squad,world,false);
  Check(squad.Leader.Objective.Location==point,"ZB-013 dispatches the basement waypoint after the gate opens");
  squad.Leader.Position=new(200.35f,-2.82f,-149.89f);
  Check(ExfilArrival.IsInside(squad.Leader,point),"basement entry starts the timer in the powered trigger");
  // Removal can put a failed approach ahead of a member still counting down.
  waiting.Position=new(200.51f,-2.82f,-150.71f);
  Check(waiting.Objective.Location==point && ExfilArrival.IsInside(waiting,point)
      && walking.Objective.Location==point && !ExfilArrival.IsInside(walking,point),"staggered arrivals at ZB-013");
  Check(blocked.Objective.Location==point,"the blocked member was also ordered to the exit");
  blocked.Objective.Status=ObjectiveStatus.Failed;
  waiting.Objective.Status=ObjectiveStatus.Extracting;
  walking.Objective.Status=ObjectiveStatus.Moving;
  squad.Members.RemoveAt(0);
  var calls=NavMesh.Calls;
  for(int i=0;i<12;i++) Tick(plan,squad,world,false);
  Check(plan.Active && waiting.Objective.Location==point && waiting.Objective.Status==ObjectiveStatus.Extracting
      && NavMesh.Calls==calls,"losing the operator preserves the active countdown without routing back to the entrance");
  Check(walking.Objective.Location==point && walking.Objective.Status==ObjectiveStatus.Moving,
      "the member outside still has to enter the trigger");
  squad.Members.Remove(blocked);
  squad.Members.Remove(waiting);
  Tick(plan,squad,world,false);
  Check(walking.Objective.Location==point && walking.Objective.Status==ObjectiveStatus.Moving,
      "the last member keeps its approach after the second departure");
  squad.Leader.Position=new(201.71f,1.73f,-151.57f);
  Check(!ExfilArrival.IsInside(squad.Leader,point),"warehouse upstairs cannot keep the timer running");
  ExfilArrival.Abandon(squad.Leader,point);
  Tick(plan,squad,world,false);
  Check(!plan.Active && squad.Leader.Objective.Location==null && squad.FailedOperationExits.Contains("zb013"),
      "blocked ZB-013 walk retires the operation instead of reissuing the same exit");
 }
 static void Object14()
 {
  foreach (var scenario in new[]{"normal","ghost","combat","displaced","closed","blocked","stalled","busy","open","delay","upper"})
  {
   Reset();
   Physics.RoomFloor=21.326f;
   Physics.Blocked=scenario=="blocked";
   var power=new Switch{Id=MultiStepCatalog.Mall+"00055",DoorState=EDoorState.Open};
   var alarm=new Switch{Id=MultiStepCatalog.Mall+"00058",DoorState=EDoorState.Open};
   var urinal=new Switch{Id=MultiStepCatalog.Mall+"00064",DoorState=EDoorState.Open};
   var reader=new KeycardDoor{Id=MultiStepCatalog.Mall+"00051",DoorState=EDoorState.Open,
    transform=new(){position=new(-51.91f,22.29f,45.84f)}};
   var lever=new Switch{Id=MultiStepCatalog.Mall+"00061",transform=new(){position=new(-47.7f,22.89f,42.62f)},
    DoorState=scenario=="open"?EDoorState.Open:EDoorState.Shut};
   var container=new Door{Id=MultiStepCatalog.Mall+"00048",transform=new(){position=new(80f,21.33f,90f)}};
   UnityEngine.Object.Scene=[power,alarm,urinal,reader,lever,container];
   var definition=new MultiStepCatalog("interchange",[]).Operations.Single(o=>o.Id=="object14");
   var plan=new OperationPlan(definition,scenario!="ghost");
   var start=scenario=="upper"?new Vector3(-51.3f,27.1f,46.8f):new Vector3(-51.31f,21.33f,46.85f);
   var(s,w)=Team(start);s.Operation=plan;
   s.Leader.IsDormant=scenario=="ghost";
   var entered=false;var returned=false;var paused=false;
   lever.BeforeInteract=()=>{
    Check(InterchangeExitWalk.Entered(s.Leader.Position),"Object 14 lever requires physical entry");
    if (scenario!="delay") container.DoorState=EDoorState.Open;
   };
#if SPT5
   w.WalkSaferoom=(agent,path)=>{
#else
   w.WalkPhysical=(agent,path)=>{
#endif
    Check((path[0]-agent.Position).sqrMagnitude<.01f,"Object 14 walk starts at actual feet");
    Check(reader.DoorState==EDoorState.Open,"Object 14 respects 11SR door");
    if (InterchangeExitWalk.Entered(path[^1]))
    {
     Check(path.Length>=3 && !returned,"Object 14 crosses the doorway before using the lever");
     entered=true;
    }
    else
    {
     Check(entered && lever.Interactions==1 && (path[^1]-InterchangeExitWalk.Outside).sqrMagnitude<.01f,
      "Operator returns to the parking mesh once the lever opens");
     returned=true;
    }
    return true;
   };
   if(scenario=="open")container.DoorState=EDoorState.Open;
   if(scenario=="combat")
   {
    plan.RefreshPending(w);
    Check(plan.Current.SaferoomLever,"Pre-open 11SR access can be granted before Begin");
   }
   plan.Begin(s);
   for(int i=0;i<180&&plan.Active;i++)
   {
    Tick(plan,s,w,false);
    if(plan.Current.SaferoomLever && scenario=="closed")reader.DoorState=EDoorState.Shut;
    if(plan.Current.Kind==OperationStepKind.Wait && scenario=="delay" && i>30)container.DoorState=EDoorState.Open;
    if(s.Leader.Objective.Location is not {} order)continue;
    if(order.Name=="Walk 11SR")Check(order.InterchangeWalk,"11SR physical walks must disable teleport");
    if(scenario=="upper" && !entered)
    {
     Check((order.Position-InterchangeExitWalk.Outside).sqrMagnitude<.01f,"From upstairs, route to parking first");
    }
    if(scenario=="stalled")continue;
    if(scenario=="busy" && entered){reader.DoorState=EDoorState.Shut;continue;}
    if((scenario=="combat" || scenario=="displaced") && returned && !paused)
    {
     s.Leader.Position=new(-51.3f,21.33f,scenario=="combat"?45.72f:50.75f);
     plan.Tick(s,w,true);paused=true;
     Check(s.Leader.Objective.Location==null,"Combat takes ownership during the 11SR return");
     continue;
    }
    s.Leader.Position=order.Position;s.Leader.Objective.Status=ObjectiveStatus.Finished;
   }
   Check(s.Leader.Objective.Location==null,"Object 14 orders released on completion, failure and cancellation");
   if(scenario is "closed" or "blocked" or "stalled" or "busy")
    Check(!plan.Active && lever.Interactions==0 && plan.Status!="completed","Object 14 fails closed: "+scenario);
   else if(scenario=="open")
    Check(!entered && !plan.Active && plan.Status=="completed" && lever.Interactions==0,"Already-open lever is not replayed");
   else
    Check(!plan.Active && plan.Status=="completed" && entered && returned && lever.Interactions==1 &&
      (scenario is not ("combat" or "displaced") || paused),"Object 14 completes through the real room: "+scenario+" status="+plan.Status);
  }
 }
 internal static void Run()
 {
  CustomsBasement();
  Object14();
  Reset();
#if SPT5
  const string mall="interchange";
  Check(RecordedRouteLibrary.Has("Interchange","mall-urinal") && !RecordedRouteLibrary.Has("Interchange@rework","mall-urinal"),"SPT 5 recorded routes use the single mall map id");
#else
  const string mall="interchange@rework";
  Check(RecordedRouteLibrary.Has("Interchange@rework","mall-urinal") && !RecordedRouteLibrary.Has("Interchange","mall-urinal"),"SPT 4.1 recorded routes are scoped to the mall rework");
#endif
  foreach(var key in new[]{"interchange-roof","west","east","customs-roof"})
   Check(RecordedRouteLibrary.Routes.Any(r=>r.Key==key+":roof"),"walked roof perimeter retained: "+key);
  var route=RecordedRouteLibrary.Routes.Single(r=>r.Key=="warehouse-power");
  var search=new RecordedRouteSearch();var middle=route.Points.Length/2;var origin=route.Points[middle];
  Check(search.Enable("bigmap",route.Key,origin)&&search.Cursor==middle,"join at nearest middle point, never restart at entrance");
  int last=search.Cursor;
  for(var i=0;i<50&&search.Cursor<route.Points.Length-1;i++)
  {var n=NavMesh.Calls;if(search.Find(origin,out var point))origin=point;Check(search.Cursor>=last&&NavMesh.Calls-n<=3,"forward cursor and bounded route search");last=search.Cursor;search.ResetSearch();}
  Check(search.Cursor==route.Points.Length-1,"following walking hints reaches last recorded point");
  search.Reset();search.Enable("bigmap",route.Key,route.Points[middle]);NavMesh.Reachable=false;
  NavMesh.PathQuery=(a,b,p)=>{p.status=NavMeshPathStatus.PathInvalid;p.corners=[];return false;};
  for(var i=0;i<1000;i++) {var n=NavMesh.Calls;search.Find(route.Points[middle],out _);Check(search.Active&&NavMesh.Calls-n<=3,"repeated failures keep rescue alive and bounded");}
  NavMesh.PathQuery=null;NavMesh.Reachable=true;search.ResetSearch();Check(search.Find(route.Points[middle],out _),"route can recover after connectivity returns");
  // A reachable mesh endpoint may be almost three metres beside the recorded foot position.
  Reset();search.Reset();origin=route.Points[middle];search.Enable("bigmap",route.Key,origin);
  NavMesh.SampleQuery=(p,r)=>(true,p+new Vector3(2.9f,0,0));
  Check(search.Find(origin,out var sampled),"offset native mesh endpoint can be reached");var beforeCursor=search.Cursor;
  origin=sampled;search.ResetSearch();search.Find(origin,out _);
  Check(search.Cursor>beforeCursor,"reaching the sampled endpoint advances the route despite footstep offset");
  // Infinite navigation retries are scoped to requested steps, without touching a remote switch.
  Reset();ServerConfig.MultiStep.StepTimeout=30;
  var sw=new Switch{Id=MultiStepCatalog.Mall+"00064",transform=new(){position=new(-51.269f,37.6f,-124.153f)}};
  var def=new OperationDefinition{Id="saferoom-loot",MapKey=mall,Power=new(){DoorState=EDoorState.Open}};
  def.Steps.Add(new(){Label="Move urinal",Kind=OperationStepKind.Switch,Object=sw,RetryNavigation=true});
  var(s,w)=Team(new(-30,25,-100));var plan=new OperationPlan(def,false);s.Operation=plan;plan.Begin(s);
  NavMesh.PathQuery=(a,b,p)=>{p.status=NavMeshPathStatus.PathInvalid;p.corners=[];return false;};
  for(int i=0;i<1600;i++)Tick(plan,s,w,false);
  Check(plan.Active&&sw.Interactions==0&&Time.time>300,"upper-floor approach persists through many timeouts without remote use");
  NavMesh.PathQuery=null;
  for(int i=0;i<600&&plan.Active;i++)Tick(plan,s,w);
  Check(!plan.Active&&plan.Status=="completed"&&sw.Interactions==1,"persistent urinal step completes when navigation becomes possible");
  // Test the real catalog and real operation together. Inventory has no keys/card model.
  foreach(var (closeWorks,missing) in new[]{(false,false),(true,false),(false,true)})
  {
   Reset();
   var power=new Switch{Id=MultiStepCatalog.Mall+"00055",DoorState=EDoorState.Open};
   var alarm=new Switch{Id=MultiStepCatalog.Mall+"00058",DoorState=EDoorState.Open};
   var urinal=new Switch{Id=MultiStepCatalog.Mall+"00064",transform=new(){position=new(0,1,0)}};
   var reader=new InteractiveProxy{transform=new(){position=new(0,0,0)}};
   var card=new KeycardDoor{Id=MultiStepCatalog.Mall+"00051",DoorState=EDoorState.Locked,Proxies=[reader],transform=new(){position=new(100,0,0)}};
   reader.Link=card;
   var close=new Switch{Id=MultiStepCatalog.Mall+"00060",Operatable=closeWorks,transform=new(){position=new(100,1,0)}};
   var exit=new ExfiltrationPoint{name="Saferoom Exfil",Status=EExfiltrationStatus.AwaitsManualActivation,Trigger=new(){bounds=new(new(100,0,0),new(6,3,6))}};
   var point=new Waypoint(1,WaypointCategory.Exfil,"Saferoom",new(100,0,0),1,new(),new(),exit){ExfilInteriorPosition=new(100,0,0)};
   UnityEngine.Object.Scene=missing?[power,alarm,urinal,card]:[power,alarm,urinal,card,close];
   var catalog=new MultiStepCatalog("interchange",[point]);
   var operation=catalog.Operations.Single(o=>o.Id=="saferoom-extract");
   Check(operation.Steps.Any(x=>x.BestEffort&&(missing?x.Object==null:x.Object==close)),"close command is present and best effort");
   Check(operation.Steps.Any(x=>x.Object==alarm)&&!operation.Steps.Any(x=>x.Object?.Id==MultiStepCatalog.Mall+"00061"),"general alarm recorded; no Object 14 detour");
   (s,w)=Team(new(0,-8,0));plan=new(operation,false);s.Operation=plan;plan.Begin(s);
   for(int i=0;i<8;i++)Tick(plan,s,w,false);
   Check(card.UnlockCalls==0,"cannot scan upstairs reader from lower floor");
   for(int i=0;i<1000&&plan.Status!="extracting";i++)
   {
    Tick(plan,s,w);
    if(card.UnlockCalls>0)Check(urinal.DoorState==EDoorState.Open,"urinal opens before native card scan");
    if(close.Interactions>0)card.DoorState=EDoorState.Shut;
   }
   Check(card.UnlockCalls==1&&card.ScanPrepared,"successful native scan requires LockForInteraction and no inventory card");
   Check(plan.Status=="extracting"&&plan.Active,"closing failure or success both lead to extraction");
   Check(closeWorks?close.Interactions==1:close.Interactions==0,"only operatable close command is used");
   Check(MultiStepAccess.ExitActive(exit,s.Leader),"this bot can finish inside Saferoom after verified access");
   s.Leader.Position=new(110,0,0);Check(!MultiStepAccess.ExitActive(exit,s.Leader),"outside room cannot force extraction");
   s.Leader.Position=new(100,3,0);Check(!MultiStepAccess.ExitActive(exit,s.Leader),"different floor cannot force extraction");
   s.Leader.Position=new(100,0,0);power.DoorState=EDoorState.Shut;Check(!MultiStepAccess.ExitActive(exit,s.Leader),"unpowered saferoom not bypassed");power.DoorState=EDoorState.Open;
   var outsider=new Agent{Squad=new(),Position=s.Leader.Position};Check(!MultiStepAccess.ExitActive(exit,outsider),"other bots do not inherit relaxed exfil condition");
   Check(!MultiStepAccess.ExitActive(exit),"shared native exfil availability is unchanged");
   exit.Status=EExfiltrationStatus.NotPresent;Check(!MultiStepAccess.ExitActive(exit,s.Leader),"unavailable exit is never reopened");
  }
#if SPT5
  foreach (var blocked in new[] {true,false})
  {
   Reset();
   Physics.RoomFloor=21.326f;
   Physics.Blocked=blocked;
   var power=new Switch{Id=MultiStepCatalog.Mall+"00055",DoorState=EDoorState.Open};
   var card=new KeycardDoor{Id=MultiStepCatalog.Mall+"00051",DoorState=EDoorState.Open,transform=new(){position=new(-51.91f,22.29f,45.84f)}};
   var exit=new ExfiltrationPoint{name=InterchangeExitWalk.Room,Status=EExfiltrationStatus.AwaitsManualActivation,
    Trigger=new(){bounds=new(new(-47.73f,22.97f,44.055f),new(9.084f,3.27f,3.265f))}};
   var parking=new Vector3(-49.49f,21.35f,46.27f);
   var point=new Waypoint(1,WaypointCategory.Exfil,exit.name,parking,225f,new(),new(),exit);
   MultiStepAccess.Protect(exit);
   def=new(){Id="saferoom-extract",Extraction=true,Power=power,MapKey="interchange"};
   def.Steps.Add(new(){Label="Reader",Kind=OperationStepKind.Access,Object=card});
   def.Steps.Add(new(){Label="Loot",Kind=OperationStepKind.Loot,Object=card});
   def.Steps.Add(new(){Label="Regroup",Kind=OperationStepKind.Regroup,Exit=point});
   def.Steps.Add(new(){Label="Extract",Kind=OperationStepKind.Extract,Exit=point});
   (s,w)=Team(InterchangeExitWalk.Outside);
   var suitcase=new LootableContainer {transform=new(){position=new(-47.75f,21.98f,46.59f)}};
   var crate=new LootableContainer {transform=new(){position=new(-47.5f,21.32f,42.92f)}};
   w.SaferoomLoot.Add(new(71,WaypointCategory.ContainerLoot,"parking",parking,1,new(),new(),suitcase));
   w.SaferoomLoot.Add(new(72,WaypointCategory.ContainerLoot,"inside",parking,1,new(),new(),crate));
   var entered=false; var looted=false;
   w.WalkSaferoom=(agent,path)=> {
    Check((path[0]-agent.Position).sqrMagnitude<.01f,"walk starts at the current position");
    Check(InterchangeExitWalk.Entered(path[^1]),"11SR walks end inside the room");
    if (!entered) Check(path.Length>=3,"the path crosses the actual doorway");
    entered=true;return true;
   };
   plan=new(def,false);s.Operation=plan;plan.Begin(s);
   for(int i=0;i<60&&plan.Active&&plan.Status!="extracting";i++)
   {
    Tick(plan,s,w,false);
    if (s.Leader.Objective.Location is not {} order || order==point) continue;
    Check(order.Id!=71,"parking suitcase never selected");
    Check(plan.OwnsRoomWalk(s.Leader),"validated walker stays on physical floor instead of snapping to parking");
    Check(!plan.OwnsRoomWalk(new Agent {Position=s.Leader.Position}),"nearby nonparticipants still use native navigation");
    if (order.Id==72) { Check(InterchangeExitWalk.Entered(s.Leader.Position),"operator entered before looking for loot");looted=true; }
    s.Leader.Position=order.Position; s.Leader.Objective.Status=ObjectiveStatus.Finished;
   }
   if(blocked) Check(!entered&&!looted&&!plan.Active&&s.FailedOperationExits.Contains(def.Id),"blocked door reroutes the squad");
   else Check(entered&&looted&&plan.Status=="extracting"&&MultiStepAccess.ExitActive(exit,s.Leader),"11SR loot and departure require physical entry");
   Check(plan.OwnsRoomWalk(s.Leader)==!blocked,"only actual occupants remain protected while extracting");
   if (!blocked)
   {
    exit.Status=EExfiltrationStatus.Countdown;
    s.Leader.Objective.Status=ObjectiveStatus.Extracting;
    Check(ExfilArrival.IsInside(s.Leader,point),"live 11SR collider confirms boarding");
    ExfilArrival.BoardRoom(s.Leader,exit);
    exit.Status=EExfiltrationStatus.NotPresent;
    exit.Trigger.bounds=default;
    ExfilArrival.CaptureRoomDeparture(exit);
    Tick(plan,s,w,false);
    Check(plan.Owns(s.Leader)&&plan.Active&&s.Leader.Objective.Status==ObjectiveStatus.Extracting
       &&s.Leader.Objective.Location==point,"11SR operation keeps the order when the strategy updates before the action");
   }
   s.Leader.Position=parking;
   Check(!plan.OwnsRoomWalk(s.Leader),"room walk guard expires outside the exit");
   Check(!MultiStepAccess.ExitActive(exit,s.Leader),"no departure outside after a valid regroup");
  }
#endif
  // Optional close may fail, but settings cancellation must still end the operation.
  Reset();(s,w)=Team(default);def=new(){Id="saferoom-extract",Extraction=true,Power=new(){DoorState=EDoorState.Open}};
  def.Steps.Add(new(){Label="Close Saferoom",Kind=OperationStepKind.Switch,Object=new Switch(),BestEffort=true});
  def.Steps.Add(new(){Label="Extract",Kind=OperationStepKind.Extract,Object=new Switch()});
  plan=new(def,false);plan.Begin(s);ServerConfig.MultiStep.Enabled=false;Tick(plan,s,w,false);
  Check(!plan.Active&&plan.Status=="cancelled","optional failure handling cannot bypass disabling the feature");
  // Recorded sniper roof: temporary blockage recovers within its budget, then holds and descends.
  foreach(var blockedInitially in new[]{false,true})
  {
   Reset();ServerConfig.Rush.TravelTimeout=30;
   var path=RecordedRouteLibrary.Routes.Single(r=>r.Key=="customs-roof:up");
   (s,w)=Team(path.Points[0]);w.RecordedMap="bigmap";s.Leader.Player.HandsController.Item=new();
   var site=new RushPoint{Id="2f4305d88fee4c2995594b8cef3633ee",Name="recorded roof",Kind="Sniper",X=190,Y=0,Z=175,Elevated=true,WatchDistance=100,WatchArc=360};
   var style=new RushStyle{SniperHoldMin=1,SniperHoldMax=1};var sniper=new SniperPlan(site,style);var main=new MainObjective();
   if(blockedInitially)NavMesh.PathQuery=(a,b,p)=>{p.status=NavMeshPathStatus.PathInvalid;p.corners=[];return false;};
   for(int i=0;i<(blockedInitially?160:0);i++)
   {
    Time.time+=.25f;Time.frameCount++;var n=NavMesh.Calls;sniper.Tick(s,w,main,false);w.PumpWork();
    Check(!main.Completed&&NavMesh.Calls-n<=3,"temporary blockage keeps bounded work before deadline");
   }
   if(blockedInitially)Check(Orbit.Log.Messages.Any(x=>x.StartsWith("SNIPER FALLBACK:")),"failed autonomous route actually enables recorded rescue");
   NavMesh.PathQuery=null;bool held=false,departed=false;
   for(int i=0;i<1500&&!main.Completed;i++)
   {
    Time.time+=.25f;Time.frameCount++;var n=NavMesh.Calls;sniper.Tick(s,w,main,false);w.PumpWork();
    Check(NavMesh.Calls-n<=3,"sniper resumed routing stays bounded");
    held|=sniper.Status=="holding";departed|=sniper.Status=="leaving post";
    if(s.Leader.Objective.Location is {} leg){s.Leader.Position=leg.Position;s.Leader.Objective.Status=ObjectiveStatus.Finished;}
   }
   Check(main.Completed&&sniper.Status=="completed"&&held&&departed,"recorded roof reaches hold then returns to ground");
   Check(s.Leader.Position.y<2,"sniper completes after descent, not while stranded on roof");
   if(!blockedInitially)Check(!Orbit.Log.Messages.Any(x=>x.StartsWith("SNIPER FALLBACK:")),"connected native navigation never enables recorded rescue");
  }
  Console.WriteLine($"PASS {checks} recorded navigation, urinal/card and optional Saferoom closure checks");
 }
}
