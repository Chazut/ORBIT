using System;
using Orbit.Entities;
using Orbit.Navigation;
using Orbit.Systems;
using Orbit.Tasks;
using Orbit.Tasks.Strategies;
using UnityEngine;

static class MarkedRoomDispatchTests
{
    internal static void Run(Action<bool,string> check)
    {
        var room = new MarkedRoomProgress();
        check(room.Incomplete("unreachable") == null, "unopened door must still fail");
        room.Transfer(491, false, true, false, false);
        check(room.Incomplete(MarkedRoomProgress.Remainder(1)) == null, "no transfer cannot count as partial");
        room.NextRoom();
        // Streets, Abandoned factory. Two members collected loot and left one point.
        room.Transfer(490, true, false, false, false);
        room.Transfer(491, false, true, false, false);
        room.Transfer(490, false, false, false, false);
        room.Transfer(491, true, false, false, false);
        check(room.At(491).HasFlag(MarkedRoomProgress.Evidence.NoPlacement) &&
            room.At(491).HasFlag(MarkedRoomProgress.Evidence.Taken), "retain both members' observations");
        check(room.Incomplete(MarkedRoomProgress.Remainder(1)) == "partial: 1 loot point remaining", "partial site");
        room.NextRoom();
        check(room.At(491) == MarkedRoomProgress.Evidence.None && room.Incomplete("no access") == null, "fresh site");
        check(room.Summary(0) == "partial: 1 loot point remaining", "partial status survives final cleanup");
        room.Transfer(500, true, false, true, true);
        check(room.At(500).HasFlag(MarkedRoomProgress.Evidence.Blocked) && !room.At(500).HasFlag(MarkedRoomProgress.Evidence.NoPlacement),
            "access is separate from inventory placement");
        check(room.Incomplete("room loot stalled") == "partial: room loot stalled" &&
            room.Summary(1) == "partial: 2 partially looted, 1 skipped", "multiple site outcomes");
        var cleared = new MarkedRoomProgress();
        cleared.Transfer(490, true, false, false, false);
        cleared.NextRoom();
        check(cleared.Summary(0) == null, "cleared room keeps normal completion");
        foreach(var ghost in new[]{true,false}) foreach(var solo in new[]{true,false})
        {
            Time.time=10;
            var anchor=new Waypoint(1,WaypointCategory.LooseLoot,"old",new(0,0,0),1,new(),new(),null);
            var next=new Waypoint(2,WaypointCategory.LooseLoot,"injector case",new(2,0,0),1,new(),new(),null);
            var exfil=new Waypoint(3,WaypointCategory.Exfil,"exit",new(200,0,0),1,new(),new(),null);
            var s=new Squad { ExtractRequested=!solo,ExtractRequestedReason="loot threshold" };
            var a=new Agent { Id=1,Squad=s,IsDormant=ghost,SoloExtractRequested=solo,SoloExtractReason="own loot threshold" };
            var mate=new Agent { Id=2,Squad=s,IsDormant=ghost };
            s.Members.Add(a);s.Members.Add(mate);s.Objective.Location=anchor;s.Objective.Duration=100;
            a.Objective.Location=anchor;mate.Objective.Location=anchor;
            var wp=new WaypointSystem { Next=next,Exfil=exfil };
            var strategy=new GotoObjectiveStrategy(wp);
            check(LootExtractSweep.Begin(a,wp,!solo),"sweep starts before strategy tick");
            for(var i=0;i<20;i++)
            {
                Time.time+=.1f;strategy.Tick(s);
                check(a.Objective.Location==next && a.LootExtractSweep!=null,"strategy preserves looter instead of exfil/own-kill reassignment");
            }
            check(!solo || s.Objective.Location!=exfil,"solo collector leaves squad goals intact");
            Time.time+=46;strategy.Tick(s);
            check(a.LootExtractSweep==null,"strategy releases looter at deadline");
            if(solo) check(a.Objective.Location==exfil,"solo extracts immediately on grace timeout");
            else { strategy.Tick(s);check(a.Objective.Location==exfil,"squad extracts immediately on grace timeout"); }
            check(a.IsDormant==ghost,"dispatch does not wake Ghost");
        }
    }
}
