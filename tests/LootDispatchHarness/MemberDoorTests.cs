using System;
using Orbit.Entities;
using Orbit.Navigation;
using Orbit.Systems;
using Orbit.Tasks.Strategies;
using UnityEngine;

static class MemberDoorTests
{
    internal static void Run(Action<bool,string> check)
    {
        {
            Time.time=20;
            var anchor=new Waypoint(10,WaypointCategory.ContainerLoot,"finished pickup",new(0,2.24f,0),1,new(),new(),null);
            var next=new Waypoint(1622,WaypointCategory.LooseLoot,"queued sweep",new(4,3.26f,0),1,new(),new(),null);
            var squad=new Squad();squad.Objective.Location=anchor;squad.Objective.Duration=500;
            var member=new Agent{Id=1,Squad=squad};member.Objective.Location=anchor;member.Objective.Status=ObjectiveStatus.Finished;
            squad.Members.Add(member);
            var wp=new WaypointSystem{PendingPick=next,PendingParent=anchor};
            var strategy=new GotoObjectiveStrategy(wp);strategy.Tick(squad);
            check(member.Objective.Location==next,"queued sweep resumes even when finished leader remains aligned with old anchor");
            check(member.Objective.SplinterParent==anchor,"queued sweep retains parent without changing squad anchor");
        }
        foreach(var ghost in new[]{false,true})
        {
            Time.time=20;
            var anchor=new Waypoint(10,WaypointCategory.ContainerLoot,"anchor",new(0,2.24f,0),1,new(),new(),null);
            var room=new Waypoint(1622,WaypointCategory.LooseLoot,"moonshine",new(4,3.26f,0),1,new(),new(),null);
            var squad=new Squad();squad.Objective.Location=anchor;squad.Objective.Duration=500;
            var leader=new Agent{Id=1,Squad=squad,IsDormant=ghost};leader.Objective.Location=anchor;leader.Objective.Status=ObjectiveStatus.Looting;
            var member=new Agent{Id=2,Squad=squad,IsDormant=ghost,Position=room.Position};
            squad.Members.Add(leader);squad.Members.Add(member);
            var wp=new WaypointSystem{Follower=room,AccessPending=true};
            var strategy=new GotoObjectiveStrategy(wp);
            strategy.Tick(squad);
            check(member.Objective.Location==null && wp.Claims.Count==0,"pending access cannot claim even already in radius");
            check(wp.PendingPick==room,"selected pending target retained");
            wp.Follower=new Waypoint(999,WaypointCategory.LooseLoot,"random other loot",new(100,3,0),1,new(),new(),null);
            wp.AccessPending=false;
            strategy.Tick(squad);
            check(member.Objective.Location==room && member.Objective.Status==ObjectiveStatus.Looting,"completed access resumes exact target before random reselection");
            check(leader.Objective.Status==ObjectiveStatus.Looting,"pending follower leaves current loot untouched");
        }
        foreach(var ghost in new[]{false,true})
        foreach(var roam in new[]{false,true})
        foreach(var near in new[]{false,true})
        foreach(var allowed in new[]{false,true})
        {
            Time.time=20;
            var anchor=new Waypoint(503,WaypointCategory.ContainerLoot,"outside suitcase",new(0,8,0),1,new(),new(),null);
            var room=new Waypoint(1589,WaypointCategory.LooseLoot,"marked ammo",new(15,8,0),1,new(),new(),null);
            var squad=new Squad();
            squad.Objective.Location=anchor;squad.Objective.Duration=500;squad.Objective.StartTime=20;
            squad.Objective.Status=SquadObjectiveState.Active;
            var leader=new Agent{Id=10,Squad=squad,IsDormant=ghost};
            leader.Objective.Location=anchor;leader.Objective.Status=ObjectiveStatus.Looting;
            var member=new Agent{Id=12,Squad=squad,IsDormant=ghost,Position=near?room.Position:new(10,8,0)};
            squad.Members.Add(leader);squad.Members.Add(member);
            if(roam)squad.MainObjectives.Add(new MainObjective{Type=MainObjectiveType.Kills,KillsRoamStartedAt=1,Position=anchor.Position});
            int calls=0;
            var wp=new WaypointSystem{Follower=room,Roam=room};
            wp.PrepareMember=(s,p)=>{check(s==squad&&p==room,"checks the member's actual target, not the outside anchor");calls++;return allowed;};
            var strategy=new GotoObjectiveStrategy(wp);
            strategy.Tick(squad);
            check(calls==1,$"chosen member target goes through door policy once (ghost={ghost}, roam={roam}, near={near})");
            check(allowed?member.Objective.Location==room:member.Objective.Location==null,"refused room cannot be assigned");
            check(allowed || !wp.Claims.Contains(room.Id),"refused room cannot be claimed via already-in-radius shortcut");
            check(allowed || member.Objective.Status==ObjectiveStatus.None,"refusal is not a movement failure or successful loot");
            check(!squad.CompletedPoiIds.Contains(room.Id),"refusal does not consume room loot");
            check(leader.Objective.Location==anchor&&leader.Objective.Status==ObjectiveStatus.Looting,"leader loot stays intact");
            check(member.IsDormant==ghost,"door preparation does not wake Ghost");
            if(allowed)
            {
                member.Objective.Status=ObjectiveStatus.Moving;
                for(int i=0;i<10;i++){Time.time+=.1f;strategy.Tick(squad);}
                check(calls==1,"active member target is not re-prepared every tick");
            }
            else
            {
                var outside=new Waypoint(2000,WaypointCategory.LooseLoot,"outside item",new(20,8,0),1,new(),new(),null);
                wp.Roam=outside;wp.Follower=outside;wp.PrepareMember=(s,p)=>p==outside;
                Time.time+=.1f;strategy.Tick(squad);
                check(member.Objective.Location==outside,"member can choose accessible loot on next tick");
            }
        }
    }
}
