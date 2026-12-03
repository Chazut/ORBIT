using System;
using Orbit.Entities;
using Orbit.Navigation;
using Orbit.Systems;
using Orbit.Tasks.Strategies;
using UnityEngine;
internal static class ExfilPinTests
{
    static Waypoint Exit(int id)=>new(id,WaypointCategory.Exfil,"exit",new(250,0,0),225,new(),new(),null);
    internal static void Run(Action<bool,string> check)
    {
        foreach(var ghost in new[]{true,false})
        {
            Time.time=400;var squad=new Squad();var bad=Exit(809);var good=Exit(810);
            squad.Objective.Location=bad;squad.Objective.Status=SquadObjectiveState.Active;squad.Objective.Duration=500;squad.Objective.StartTime=400;
            var bot=new Agent{Squad=squad,SoloExtractRequested=true,SoloExtractReason="loot",SoloExtractTarget=bad,IsDormant=ghost};
            squad.Members.Add(bot);bot.Objective.Location=bad;bot.Objective.Status=ObjectiveStatus.Failed;
            squad.CompletedPoiIds.Add(bad.Id);squad.NearestExfilCached=bad;squad.NearestExfilCachedAt=400;
            var wp=new WaypointSystem{Exfil=good};var strategy=new GotoObjectiveStrategy(wp);
            strategy.Tick(squad);
            check(bot.SoloExtractTarget==good && bot.Objective.Location==good,"blacklisted solo target is replaced in actual dispatch");
            check(bot.SoloExtractRequested && bot.SoloExtractReason=="loot" && bot.Objective.Status==ObjectiveStatus.None,"new exit rearmed with departure intent intact");
            for(int i=0;i<100;i++){Time.time+=.05f;strategy.Tick(squad);}
            check(bot.SoloExtractTarget==good && wp.ExfilScans==1,"no repeated reselection of stable solo exit");
            check(bot.IsDormant==ghost,"exit recovery does not alter Ghost state");
        }
        {
            Time.time=100;var squad=new Squad();squad.Members.Add(new(){Squad=squad});
            var wp=new WaypointSystem{Exfil=Exit(1)};
            var first=wp.FindNearestEligibleExfil(squad);
            check(wp.ExfilScans==1 && first==wp.Exfil,"initial exit is cached");
            Time.time+=.1f;check(wp.FindNearestEligibleExfil(squad)==first && wp.ExfilScans==1,"valid cached exit avoids repeated path queries");
            squad.CompletedPoiIds.Add(first.Id);wp.Exfil=Exit(2);
            check(wp.FindNearestEligibleExfil(squad)==wp.Exfil && wp.ExfilScans==2,"blacklist invalidates otherwise fresh cached result");
        }
    }
}
