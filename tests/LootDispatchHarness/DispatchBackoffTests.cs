using System;
using System.Reflection;
using Orbit.Entities;
using Orbit.Navigation;
using Orbit.Systems;
using Orbit.Tasks.Strategies;
using UnityEngine;
static class DispatchBackoffTests
{
 internal static void Run(Action<bool,string> check)
 {
  var method=typeof(GotoObjectiveStrategy).GetMethod("AssignNewObjective",BindingFlags.NonPublic|BindingFlags.Instance);
  var wp=new WaypointSystem();var strategy=new GotoObjectiveStrategy(wp);
  var s=new Squad();s.Members.Add(new Agent{Squad=s,Position=default});
  void Assign()=>method.Invoke(strategy,new object[]{s,false});
  for(int tick=0;tick<18000;tick++){Time.time=tick/60f;Assign();}
  check(wp.Requests>=60&&wp.Requests<=64,"five minutes of failed frame dispatch uses at most 64 searches");
  check(s.ConsecutiveDispatchFailures==wp.Requests,"suppressed attempts do not accumulate false failures");
  var count=wp.Requests;s.Leader.Position=new(4,0,0);Assign();
  check(wp.Requests==count+1,"real movement immediately permits a fresh selection");
  // Raid 117: a scav squad pinned to its empty cell stayed pinned after it had left the place of the failures.
  check(s.ConsecutiveDispatchFailures==1,"leaving the place of the failures releases the islanded pin");
  count=wp.Requests;s.ExtractRequested=true;Assign();
  check(wp.ExfilScans>0&&s.FailedDispatchWasExtract,"new extraction intent bypasses old roam delay");
  s.ExtractRequested=false;wp.Next=new(901,WaypointCategory.Synthetic,"open",new(20,0,0),25,new(),new(),null);
  Assign();
  check(s.Objective.Location==wp.Next&&s.ConsecutiveDispatchFailures==0&&s.NextDispatchAttemptAt==0,"successful selection clears retry state");
  // The same position can discover a changed door within five seconds without moving the squad.
  wp.Next=null;Time.time=1000;Assign();Time.time=s.NextDispatchAttemptAt;
  wp.Next=new(902,WaypointCategory.Synthetic,"now-open",new(25,0,0),25,new(),new(),null);Assign();
  check(s.Objective.Location==wp.Next,"changed world is retried after the bounded delay");
 }
}
