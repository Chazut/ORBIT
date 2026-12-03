using Orbit.Systems;using Orbit.Entities;using Orbit.Navigation;using EFT.Interactive;using UnityEngine;using UnityEngine.AI;using Orbit.Helpers;
OperationInteractionTests.Run();
DoorAccessRouteTests.Run();
Raid267Tests.Run();
if (args.Contains("--raid267-only")) return;
Raid266Tests.Run();
if (args.Contains("--raid266-only")) return;
SnoopsBeta4Tests.Run();
Raid255Tests.Run();
ReserveTests.Run();
SwitchAccessTests.Run();
InteractionSurfaceTests.Run();
SwitchApproachTests.Run();
D2StandingTests.Run();
int checks=0;void Check(bool b,string s){checks++;if(!b)throw new Exception(s);}
foreach(var blocked in new[]{false,true}) {
 ServerConfig.MultiStep=new();Time.time=1;Time.frameCount=0;
 var target=new Vector3(0,15,10);var under=new Vector3(0,0,10);
 NavMesh.SampleQuery=(p,r)=>{var y=(float)Math.Round(p.y/5)*5;return(Math.Abs(y-p.y)<1.25,new(p.x,y,p.z));};
 NavMesh.PathQuery=(a,b,p)=>{var stair=!blocked&&b.x>30&&Math.Abs(b.y-5)<.1;var upper=!blocked&&a.x>30&&Math.Abs(a.y-5)<.1;var same=Vector3.Distance(b,under)<.01;
 p.status=stair||upper||same?NavMeshPathStatus.PathComplete:NavMeshPathStatus.PathPartial;p.corners=p.status==NavMeshPathStatus.PathComplete?[a,b]:[a,under];return true;};
 var power=new Switch{DoorState=EDoorState.Open};var sw=new Switch{transform=new(){position=target}};
 var def=new OperationDefinition{Id="urinal",Power=power};def.Steps.Add(new(){Label="Move urinal",Kind=OperationStepKind.Switch,Object=sw});
 var s=new Squad();s.Members.Add(new(){Squad=s});var w=new WaypointSystem();var plan=new OperationPlan(def,false);plan.Main=new();s.MainObjectives.Add(plan.Main);plan.Begin(s);
 var climbed=false;
 for(var i=0;i<3000&&plan.Active;i++) {
  Time.time+=.05f;Time.frameCount++;var calls=NavMesh.Calls;plan.Tick(s,w,false);w.PumpWork();
  Check(NavMesh.Calls-calls<=3,"multi-step navigation queries bounded per frame");
  if(s.Leader.Objective.Location is {} leg) {s.Leader.Position=leg.Position;s.Leader.Objective.Status=ObjectiveStatus.Finished;climbed|=leg.Position.y>=4;}
  if(sw.Interactions>0)Check(Math.Abs(s.Leader.Position.y-target.y)<.1,"no switch activation from wrong floor");
 }
 Check(!plan.Active, "multi-step finishes bounded retries");
 if(blocked)Check(plan.Status=="unreachable step"&&sw.Interactions==0,"disconnected operation fails without activating remotely");
 else Check(plan.Status=="completed"&&sw.Interactions==1&&climbed,"DIZZY scenario detours through stairs then activates upstairs");
}
Console.WriteLine($"PASS {checks} full multi-step vertical route checks");

foreach(var blocked in new[]{false,true})
{
 ServerConfig.MultiStep=new();Time.time=1;Time.frameCount=0;
 NavMesh.SampleQuery=(p,r)=>(true,new(p.x,0,p.z));
 NavMesh.PathQuery=(a,b,p)=>
 {
  if(a.x>=60&&!blocked) {p.status=NavMeshPathStatus.PathComplete;p.corners=[a,b];return true;}
  if(Math.Abs(b.x-85)<.001) {p.status=NavMeshPathStatus.PathPartial;p.corners=[a,new(84.5f,0,0)];return true;}
  if(b.x>=85||blocked) {p.status=NavMeshPathStatus.PathPartial;p.corners=[a,new(85,0,0)];return true;}
  p.status=NavMeshPathStatus.PathComplete;p.corners=[a,b];return true;
 };
 var power=new Switch{DoorState=EDoorState.Open};var sw=new Switch{transform=new(){position=new(100,0,0)}};
 var def=new OperationDefinition{Id="zb013",Power=power};def.Steps.Add(new(){Label="Warehouse power",Kind=OperationStepKind.Switch,Object=sw});
 var s=new Squad();s.Members.Add(new(){Squad=s});var w=new WaypointSystem();var plan=new OperationPlan(def,false);plan.Main=new();s.MainObjectives.Add(plan.Main);plan.Begin(s);
 var usedFallback=false;
 for(var i=0;i<3000&&plan.Active;i++)
 {
  Time.time+=.05f;Time.frameCount++;var calls=NavMesh.Calls;plan.Tick(s,w,false);w.PumpWork();
  Check(NavMesh.Calls-calls<=3,"alternative verification shares multi-step work budget");
  if(s.Leader.Objective.Location is {} leg)
  {usedFallback|=Math.Abs(leg.Position.x-65)<.01;s.Leader.Position=leg.Position;s.Leader.Objective.Status=ObjectiveStatus.Finished;}
  if(sw.Interactions>0)Check(Vector3.Distance(s.Leader.Position,sw.transform.position)<=1,"switch never activated from fallback leg");
 }
 Check(!plan.Active,"alternative operation completes or terminates");
 if(blocked)Check(plan.Status=="unreachable step"&&sw.Interactions==0,"all rejected alternatives still fail without touching switch");
 else Check(plan.Status=="completed"&&sw.Interactions==1&&usedFallback,"operation follows alternate approach before reaching and activating switch");
}
Console.WriteLine($"PASS {checks} including full operation alternative-approach regressions");
RecordedRouteTests.Run();
Raid260Tests.Run();
MasakiTests.Run();
