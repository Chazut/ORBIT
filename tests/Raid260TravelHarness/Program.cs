using Orbit.Entities;using Orbit.Navigation;using Orbit.Systems;using Orbit.Tasks.Actions;using UnityEngine;
int checks=0;void Check(bool v,string m){checks++;if(!v)throw new Exception(m);}
foreach(var scenario in new[]{(start:37f,pin:49.14f,end:96.14f),(start:217.3f,pin:194.07f,end:265.07f)})
{
 var m=new MovementSystem();var probe=new TravelProbe(m);var body=new Waypoint{Id=1000005,Category=WaypointCategory.Corpse,Position=new(100,0,0)};
 var a=new Agent{Id=5,IsDormant=true};a.Objective.Location=body;probe.ActiveEntities.Add(a);
 for(float t=scenario.start;t<=scenario.end+1;t++)
 {
  Time.time=t;if(t>=scenario.pin)a.Squad.GhostFightUntil=scenario.end;
  var moves=m.Moves;probe.Update();
  Check(!a.Squad.CompletedPoiIds.Contains(body.Id)&&a.Objective.Status!=ObjectiveStatus.Failed,"actual raid combat interval does not blacklist body");
  if(t>=scenario.pin&&t<scenario.end)Check(m.Moves==moves,"no move submission while combat pins Ghost");
 }
 Check(a.Objective.Status==ObjectiveStatus.Moving&&m.Moves==1,"body approach resumes after sound/combat window");
 Time.time=scenario.end+2;probe.Update(); Time.time=scenario.end+15;probe.Update();Check(a.Objective.Status==ObjectiveStatus.Moving,"combat interval excluded from fresh stall clock");
 Time.time=scenario.end+35;probe.Update();Check(a.Objective.Status==ObjectiveStatus.Failed&&a.Squad.CompletedPoiIds.Contains(body.Id),"real 30s movement stall still recovers");
}
foreach(var dormant in new[]{true,false})
{
 var probe=new TravelProbe(new());var a=new Agent{IsDormant=dormant};a.Objective.Location=new(){Id=42,Category=WaypointCategory.Corpse};probe.ActiveEntities.Add(a);
 Time.time=1;probe.Update();Time.time=2;probe.Update();Time.time=33;probe.Update();Check(a.Objective.Status==ObjectiveStatus.Failed,"ordinary stationary bots retain watchdog");
}
Console.WriteLine($"PASS {checks} production travel/dispatch watchdog checks (raid260 timing fixtures)");
