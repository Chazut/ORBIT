using System;
using System.Reflection;
using Orbit.Entities;
using Orbit.Navigation;
using Orbit.Systems;
using Orbit.Tasks.Strategies;
using UnityEngine;

internal static class StalledObjectiveTests
{
    static Waypoint Point(int id,WaypointCategory kind=WaypointCategory.ContainerLoot)
        =>new(id,kind,"raid291-PC",new(50,1,105),1,new(),new(),null);
    internal static void Run(Action<bool,string> check)
    {
        foreach(var kind in new[]{WaypointCategory.ContainerLoot,WaypointCategory.LooseLoot,WaypointCategory.Corpse,WaypointCategory.Quest,WaypointCategory.Synthetic})
        foreach(var matching in new[]{false,true})
        foreach(var alreadyBlacklisted in new[]{false,true})
        {
            Time.time=50;StalledWatchdogPort.Paused=StalledWatchdogPort.RetainBackpack=false;
            var bad=Point(787,kind);var good=Point(803);var squad=new Squad();
            squad.Objective.Location=matching?bad:good;
            var bot=new Agent{Id=7,Squad=squad,Position=new(52,1,107),LoSBlockedPoiId=787,LoSBlockedSinceTime=20};
            squad.Members.Add(bot);bot.Objective.Location=bad;bot.Objective.SplinterParent=bad;bot.Objective.Status=ObjectiveStatus.Moving;
            if(alreadyBlacklisted)squad.CompletedPoiIds.Add(bad.Id);
            var watchdog=new StalledWatchdogPort();watchdog.Tick(bot);
            Time.time+=30;watchdog.Tick(bot);
            check(bot.Objective.Location==bad,"wait full watchdog interval");
            Time.time+=.01f;watchdog.Tick(bot);
            check(bot.Objective.Location==null && bot.Objective.SplinterParent==null,"blocked target and splinter released");
            check(bot.Objective.Status==ObjectiveStatus.None && squad.CompletedPoiIds.Contains(bad.Id),"retire blocked POI without rearming it");
            check(squad.Objective.Location==(matching?null:good),"only matching squad target cleared");
            check(bot.LoSBlockedPoiId==-1 && bot.LoSBlockedSinceTime==-1,"old arrival window cleared");
            if(matching)
            {
                var wp=new WaypointSystem{OnRequest=s=>s.CompletedPoiIds.Contains(bad.Id)?good:bad};
                var strategy=new GotoObjectiveStrategy(wp);
                typeof(GotoObjectiveStrategy).GetMethod("AssignNewObjective",BindingFlags.NonPublic|BindingFlags.Instance)!.Invoke(strategy,new object[]{squad,false});
                check(squad.Objective.Location==good,"actual dispatch chooses a different destination after watchdog");
            }
        }
        foreach(var inactive in new[]{false,true})
        {
            Time.time=0;var squad=new Squad();var bad=Point(787);var a=new Agent{Squad=squad};squad.Members.Add(a);
            a.Objective.Location=bad;a.Objective.Status=ObjectiveStatus.Moving;var w=new StalledWatchdogPort();w.Tick(a);
            Time.time=20;a.IsActive=!inactive;StalledWatchdogPort.Paused=!inactive;w.Tick(a);
            Time.time=60;a.IsActive=true;StalledWatchdogPort.Paused=false;w.Tick(a);
            check(a.Objective.Location==bad && !squad.CompletedPoiIds.Contains(bad.Id),"combat or intentional pause resets watchdog");
            Time.time=80;a.Position=new(3,0,0);w.Tick(a);Time.time=100;w.Tick(a);
            check(a.Objective.Location==bad,"real progress restarts watchdog window");
        }
        foreach(var retain in new[]{false,true})
        {
            Time.time=0;StalledWatchdogPort.RetainBackpack=retain;
            var squad=new Squad();var exit=Point(1539,WaypointCategory.Exfil);squad.Objective.Location=exit;
            var a=new Agent{Squad=squad};squad.Members.Add(a);a.Objective.Location=exit;a.Objective.Status=ObjectiveStatus.Moving;
            var w=new StalledWatchdogPort();w.Tick(a);Time.time=31;w.Tick(a);
            check(a.Objective.Location==exit && squad.Objective.Location==exit && !squad.CompletedPoiIds.Contains(exit.Id),"exfil retains its independent recovery rules");
            check(w.ExfilStrikes==(retain?0:1),"backpack recovery preserves exit without premature arrival strike");
        }
        StalledWatchdogPort.RetainBackpack=false;
    }
}
