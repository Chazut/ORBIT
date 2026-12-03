using System;
using Orbit;
using Orbit.Entities;
using Orbit.Navigation;
using Orbit.Systems;
using Orbit.Tasks.Strategies;
using UnityEngine;

static class LowichTests
{
    internal static void Run(Action<bool,string> check)
    {
        foreach(var ghost in new[]{true,false})
        foreach(var offset in new[]{0f,5.2f})
        {
            Time.time=400;
            var anchor=new Waypoint(914,WaypointCategory.Synthetic,"Lowich",new(0,23,0),25,new(),new(),null);
            var s=new Squad();s.Objective.Location=anchor;s.Objective.Status=SquadObjectiveState.Active;
            s.Objective.Duration=500;s.Objective.StartTime=400;
            s.MainObjectives.Add(new(){Type=MainObjectiveType.LootValue,CellCoords=new(8,3),LootValueEnteredAt=350,Position=new(0,0,0)});
            var a=new Agent{Id=0,Squad=s,IsDormant=ghost,Position=new(offset,23,0)};
            s.Members.Add(a);a.Objective.Location=anchor;a.Objective.Status=ObjectiveStatus.Finished;
            var next=new Waypoint(915,WaypointCategory.ContainerLoot,"Remaining loot",new(40,23,0),1,new(),new(),null);
            var wp=new WaypointSystem{Next=next};var st=new GotoObjectiveStrategy(wp);
            st.Tick(s);
            check(wp.Requests==1 && s.Objective.Location==next,"Lowich leaves exhausted synthetic anchor, including a cover step outside its radius");
            check(!s.MainObjectives[0].Completed,"local exhaustion never completes the entire main");
            check(s.RecentlyVisitedPoiCooldowns.ContainsKey(914),"visited patrol anchor is on cooldown");
            st.Tick(s);
            check(a.Objective.Location==next && a.IsDormant==ghost,"new destination without a forced wake");
        }
        // None with an actual travel target, as well as Failed, cannot prove arrival or exhaustion.
        foreach(var status in new[]{ObjectiveStatus.None,ObjectiveStatus.Moving,ObjectiveStatus.Failed})
        {
            Time.time=500;var s=new Squad();
            var anchor=new Waypoint(914,WaypointCategory.Synthetic,"unreached",new(50,23,0),25,new(),new(),null);
            s.Objective.Location=anchor;s.Objective.Status=SquadObjectiveState.Active;s.Objective.Duration=500;s.Objective.StartTime=500;
            s.MainObjectives.Add(new(){Type=MainObjectiveType.LootValue,CellCoords=new(8,3),LootValueEnteredAt=350});
            var a=new Agent{Id=0,Squad=s,Position=new(0,23,0)};s.Members.Add(a);
            a.Objective.Location=anchor;a.Objective.Status=status;
            var wp=new WaypointSystem();new GotoObjectiveStrategy(wp).Tick(s);
            check(wp.Requests==0,"unreached synthetic is not exhausted");
        }
    }
}
