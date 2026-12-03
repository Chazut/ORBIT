using System;
using System.Linq;
using Orbit;
using Orbit.Entities;
using Orbit.Navigation;
using Orbit.Systems;
using Orbit.Tasks.Strategies;
using UnityEngine;

static class SyntheticLoopTests
{
    internal static void Run(Action<bool,string> check)
    {
        foreach(bool ghost in new[]{false,true})
        foreach(bool cooldown in new[]{false,true})
        {
            Time.time=400;Log.Messages.Clear();
            var anchor=new Waypoint(1990,WaypointCategory.Synthetic,"raid388",new(0,0,0),25,new(),new(),null);
            var squad=new Squad();squad.Objective.Location=anchor;squad.Objective.Status=SquadObjectiveState.Active;
            squad.Objective.StartTime=400;squad.Objective.Duration=500;
            squad.MainObjectives.Add(new MainObjective{Type=MainObjectiveType.LootValue,LootValueEnteredAt=350,CellCoords=new(8,3),Position=new(0,0,0)});
            for(int i=0;i<2;i++)
            {
                var member=new Agent{Id=i,Squad=squad,IsDormant=ghost,Position=new(cooldown?20:6,0,0)};
                // Guard moved beyond the 5m arrival radius; its old assignment has already been cleared.
                member.Objective.Location=null;member.Objective.Status=ObjectiveStatus.None;
                // Keep the leader busy so only the follower's fallback runs in this regression.
                if(i==0){member.Objective.Location=anchor;member.Objective.Status=ObjectiveStatus.Moving;}
                squad.Members.Add(member);
            }
            if(cooldown)squad.RecentlyVisitedPoiCooldowns[anchor.Id]=520;
            var waypoints=new WaypointSystem();var strategy=new GotoObjectiveStrategy(waypoints);
            for(int i=0;i<30;i++){Time.time=400+i*.1f;strategy.Tick(squad);}
            check(squad.Members[1].Objective.Location==null,"no exhausted synthetic fallback, ghost="+ghost+", cooldown="+cooldown);
            check(waypoints.Requests==0,"active leader prevents premature global dispatch");
            check(!squad.MainObjectives[0].Completed,"no artificial main completion");
            check(squad.Members[1].IsDormant==ghost,"ghost state preserved");
            check(Log.Messages.Count(x=>x.Contains("assigned objective ")&&!x.Contains("Waypoint("))<=1,"empty assignment is not logged every tick");
            // With a meaningful travel leg and expired cooldown, returning to the anchor remains possible.
            Time.time=530;squad.Members[1].Position=new(30,0,0);strategy.Tick(squad);
            check(squad.Members[1].Objective.Location==anchor,"legitimate distant return remains possible");
        }
    }
}
