using EFT.Interactive;
using Orbit.Entities;
using Orbit.Navigation;
using Orbit.Systems;
using Orbit.Tasks.Strategies;
using UnityEngine;

int checks=0;
void Check(bool ok,string why){checks++;if(!ok)throw new Exception(why);}
(Squad,WaypointSystem,MainObjective,LootProbe,Waypoint) Setup()
{
 Time.time=64;var s=new Squad();s.Members.Add(new(){Position=new(81,0,31)});s.Members.Add(new(){Position=new(82,0,31)});
 var w=new WaypointSystem();var main=new MainObjective{CellCoords=new(8,3)};
 var loot=new Waypoint{Id=400,Category=WaypointCategory.LooseLoot,Position=new(88,0,38)};w.Add(loot);
 s.Objective.Location=loot;s.Objective.Duration=500;
 s.Leader.Objective.Location=loot;s.Leader.Objective.Status=ObjectiveStatus.Moving;
 s.RecentlyRefreshedCells[main.CellCoords]=Time.time-60;
 return(s,w,main,new LootProbe(w),loot);
}
{
 var(s,w,m,probe,loot)=Setup();
 for(var id=1;id<22;id++){var p=new Waypoint{Id=id,Category=WaypointCategory.ContainerLoot,Position=new(89,0,39)};w.Add(p);w.Negative(s,id);}
 var obsolete=w.Start(s);var followerSearch=w.Start(s.Members[1]);s.PendingDispatchCompletedCurrent=true;
 probe.Tick(s,m);
 if(args.Contains("--baseline"))
 {
  Check(s.Objective.Duration==0,"baseline entry falsely expires current timer");
  Check(w.IsSquadKnownUnreachable(s,1),"baseline keeps distant negatives");
  // This is the false retirement performed by AssignNewObjective(completedCurrent:true).
  s.CompletedPoiIds.Add(loot.Id);Time.time+=.5082f;probe.Tick(s,m);
  Check(m.Completed,"baseline reproduces raid217 cell-clean without any pickup");
  Console.WriteLine($"BASELINE REPRODUCED: {checks} checks");return;
 }
 Check(s.Objective.Duration==500 && !s.Objective.RepickRequested,"entry preserves active loot and timer");
 Check(s.Leader.Objective.Status==ObjectiveStatus.Moving && !s.CompletedPoiIds.Contains(400),"unvisited loot is not retired");
 Check(obsolete.Disposed && followerSearch.Disposed && w.Cancelled==2 && !s.PendingDispatchCompletedCurrent,"entry cancels stale group/member searches");
 Check(!w.IsSquadKnownUnreachable(s,1) && !m.Completed && m.LootValueLocalValidation,"distant negatives invalidated before clean check");
 w.Negative(s,1);Time.time+=.5082f;probe.Tick(s,m);
 Check(!m.Completed && w.IsSquadKnownUnreachable(s,1),"fresh local result retained, other unknown candidates prevent completion");
 for(var id=2;id<22;id++)w.Negative(s,id);
 Check(!probe.Clean(s,m.CellCoords),"one unlooted reachable candidate keeps main active");
 s.CompletedPoiIds.Add(400);w.Start(s.Members[1]);
 Check(!probe.Clean(s,m.CellCoords),"pending follower path prevents premature clean");
 w.Finish(s.Members[1]);probe.Tick(s,m);
 Check(m.Completed,"actual completion plus fresh local failures allows clean");
}
{
 var(s,w,m,probe,loot)=Setup();s.Objective.Location=new(){Category=WaypointCategory.Synthetic,Position=new(0,0,0)};
 probe.Tick(s,m);Check(s.Objective.RepickRequested && s.Objective.Duration==500,"entry requests non-completing reassignment of unrelated anchor");
 probe.Repick(s);Check(probe.LastCompleted==false && !s.Objective.RepickRequested,"actual strategy caller consumes priority request without completion");
}
{
 var(s,w,m,probe,loot)=Setup();s.Leader.Position=new(1,0,1);w.Negative(s,400);
 probe.Tick(s,m);Check(!m.Completed && !m.LootValueLocalValidation,"follower entry alone cannot validate distant path failures");
 s.Leader.Position=new(81,0,31);Time.time++;probe.Tick(s,m);
 Check(m.LootValueLocalValidation && !w.IsSquadKnownUnreachable(s,400) && !m.Completed,"later leader entry forces local revalidation despite cooldown");
 Time.time+=301;probe.Tick(s,m);Check(m.Completed,"engaged-time timeout remains functional");
}
foreach(var ghost in new[]{false,true})
{
 Time.time=100;var a=new Agent{IsDormant=ghost};var d=new Door{DoorState=EDoorState.Shut};var probe=new DoorProbe();
 Check(probe.OpenObjectiveDoor(a,d),"objective door starts correct pipeline");
 Check(!probe.OpenObjectiveDoor(a,d),"busy door cannot start another interaction");
 Check(ghost ? probe.GhostOpens==1 && a.Player.Executions==0 : probe.Watches==1 && a.Player.Executions==1 && a.Player.MovementContext.ResetCalls==1,"awake validated actor execution versus Ghost animation");
 Check(ghost || a.Movement.DoorInteractHoldUntil>Time.time,"awake movement held during animation");
}
{
 Time.time=200;var a=new Agent();a.Player.Accept=false;var probe=new DoorProbe();var d=new Door();
 Check(!probe.OpenObjectiveDoor(a,d) && a.Player.Executions==0 && probe.Watches==0,"rejected native result cannot be executed");
 d.DoorState=EDoorState.Locked;a.Player.Accept=true;
 Check(!probe.OpenObjectiveDoor(a,d),"opening adapter never bypasses locked-door permission");
}
Console.WriteLine($"PASS {checks} raid217 loot entry/cache and native door adapter checks");
