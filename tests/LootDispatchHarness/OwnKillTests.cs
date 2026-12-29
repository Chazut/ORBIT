using System;
using System.Collections.Generic;
using Orbit.Entities;
using Orbit.Navigation;
using Orbit.Systems;
using Orbit.Tasks.Strategies;
using UnityEngine;

namespace Orbit.Systems
{
    public partial class WaypointSystem
    {
        const int OwnKillCorpseMaxCellDistance=3;
        readonly Dictionary<int,Vector2Int> _waypointCells=new();
        readonly CellData[,] _cells=new CellData[16,16];
        public HashSet<int> Unreachable=new();
        public void AddCorpse(Waypoint w)
        {
            _waypointCells[w.Id]=Cell;
            (_cells[Cell.x,Cell.y]??=new()).Waypoints.Add(w);
        }
        bool WasCorpseKilledBySquad(int id,int squad)=>_waypointCells.ContainsKey(id);
        bool IsWaypointReachable(Waypoint w,Squad s)=>!Unreachable.Contains(w.Id);
        readonly struct ClaimView(HashSet<int> claims) { internal bool ContainsKey(int id)=>claims.Contains(id);
            internal bool TryGetValue(int id,out int holder){holder=0;return claims.Contains(id);} }
        ClaimView _claims=>new(Claims);
        class CellData { public List<Waypoint> Waypoints=new(); public bool HasWaypoints => Waypoints.Count > 0; }
        private bool IsValidCell(Vector2Int c) => c.x>=0 && c.x<16 && c.y>=0 && c.y<16 && _cells[c.x,c.y]!=null;
        internal bool IsSquadKnownUnreachable(Squad s,int id) => Unreachable.Contains(id);
        private bool IsSquadPmc(Squad s) => true;
        private bool HasFailedDoorOnPath(Squad s, Waypoint p) => false;
        private bool CanSelectMemberDoorTarget(Squad s, Waypoint p) => true;
        public bool IsUnavailableLooseLoot(Waypoint p) => false;
        public void RemoveCorpse(int id)=>_waypointCells.Remove(id);
    }
}

namespace Orbit.Systems { internal static class MultiStepAccess { internal static bool CanForceUnlock(EFT.Interactive.Door d) => false; } }

static class OwnKillTests
{
    static Waypoint Point(int id,WaypointCategory type=WaypointCategory.Corpse)
        =>new(id,type,"fixture",new(50,23,0),25,new(),new(),null);
    internal static void Baseline(Action<bool,string> check)
    {
        Time.time=500;var s=new Squad();var a=new Agent{Position=new(0,23,0)};s.Members.Add(a);
        var body=Point(7);var wp=new WaypointSystem{Next=body};wp.AddCorpse(body);
        s.Objective.Location=body;s.Objective.Duration=0;s.Objective.StartTime=0;
        a.Objective.Location=body;a.Objective.Status=ObjectiveStatus.Moving;
        new GotoObjectiveStrategy(wp).Tick(s);
        check(s.CompletedPoiIds.Contains(7),"baseline falsely completes an unreached corpse");
    }
    internal static void Run(Action<bool,string> check)
    {
        foreach (var ghost in new[] { false, true })
            CheckTimedDeparture(ghost, check);
        {
            var s = new Squad(); var a = new Agent(); s.Members.Add(a);
            var wp = new WaypointSystem();
            foreach (var (id,x) in new[] { (1,90), (2,15), (3,40) })
            {
                wp.AddCorpse(new Waypoint(id,WaypointCategory.Corpse,"distance",new(x,0,0),1,new(),new(),null));
                a.OwnKillCorpseIds.Add(id);
            }
            check(wp.TryGetNextOwnKillCorpseForAgent(s,a).Id==2,"nearest body wins across kill order");
            wp.Claims.Add(2);
            check(wp.TryGetNextOwnKillCorpseForAgent(s,a).Id==3,"next closest reachable body wins while nearest is claimed");
            a.Position=new(85,0,0);
            check(wp.TryGetNextOwnKillCorpseForAgent(s,a).Id==1,"distance is measured again from the current looter");
        }
        foreach(var ghost in new[]{true,false})
        foreach(var extracting in new[]{true,false})
        foreach(var pausedAirdrop in new[]{false,true})
        {
            Time.time=500;
            var squad=new Squad();var agent=new Agent{Id=0,IsDormant=ghost,Position=new(0,23,0)};
            squad.Members.Add(agent);squad.ExtractRequested=extracting;
            squad.Camp.PendingAirdrop=pausedAirdrop?new object():null;squad.Camp.AirdropPaused=pausedAirdrop;
            var wp=new WaypointSystem();var route=Point(90,extracting?WaypointCategory.Exfil:WaypointCategory.Synthetic);
            wp.Exfil=route;wp.Next=route;squad.Objective.Location=route;squad.Objective.Status=SquadObjectiveState.Active;
            squad.Objective.StartTime=Time.time;squad.Objective.Duration=500;
            var strategy=new GotoObjectiveStrategy(wp);
            // Two kills during the route, followed by four while the first body is being searched.
            for(var id=1;id<=2;id++){wp.AddCorpse(Point(id));agent.OwnKillCorpseIds.Add(id);}
            strategy.Tick(squad);
            check(agent.Objective.Location.Id==1,"equal-distance bodies retain stable priority");
            agent.Objective.Status=ObjectiveStatus.Looting;
            for(var id=3;id<=6;id++){wp.AddCorpse(Point(id));agent.OwnKillCorpseIds.Add(id);}
            strategy.Tick(squad);
            check(agent.Objective.Location.Id==1 && agent.Objective.Status==ObjectiveStatus.Looting,"four kills cannot interrupt current loot");
            check(squad.CompletedPoiIds.Count==0,"kill dispatch never marks an unseen corpse complete");
            for(var id=1;id<=6;id++)
            {
                check(agent.Objective.Location.Id==id,"six bodies are visited in order");
                squad.CompletedPoiIds.Add(id);agent.Objective.Status=ObjectiveStatus.Finished;
                strategy.Tick(squad);
            }
            check(agent.OwnKillCorpseIds.Count==0,"only definitive completions empty the pending queue");
            check(agent.Objective.Location==route,"resume normal route or extraction after the last body");
            check(agent.IsDormant==ghost,"corpse queue never wakes or sleeps the bot");
        }
        {
            var s=new Squad();var a=new Agent();s.Members.Add(a);var wp=new WaypointSystem();
            for(var id=1;id<=6;id++){wp.AddCorpse(Point(id));a.OwnKillCorpseIds.Add(id);}
            wp.Claims.Add(1);wp.Unreachable.Add(2);s.CompletedPoiIds.Add(3);a.ValueSkippedPoiIds.Add(4);wp.RemoveCorpse(5);
            check(wp.TryGetNextOwnKillCorpseForAgent(s,a).Id==6,"temporary blocks do not stop a later eligible corpse");
            check(a.OwnKillCorpseIds.Count==3,"completed, value-skipped and removed bodies are pruned");
            wp.Claims.Clear();check(wp.TryGetNextOwnKillCorpseForAgent(s,a).Id==1,"released claim becomes eligible again");
            s.CompletedPoiIds.Add(1);wp.Unreachable.Clear();
            check(wp.TryGetNextOwnKillCorpseForAgent(s,a).Id==2,"temporary path failure is retained for retry");
        }
        {
            var s=new Squad();var a=new Agent{Position=new(0,23,0)};s.Members.Add(a);
            var body=Point(7);var wp=new WaypointSystem{Next=body};wp.AddCorpse(body);a.OwnKillCorpseIds.Add(7);
            s.Objective.Location=body;s.Objective.Duration=0;s.Objective.StartTime=0;
            a.Objective.Location=body;a.Objective.Status=ObjectiveStatus.Moving;
            new GotoObjectiveStrategy(wp).Tick(s);
            check(!s.CompletedPoiIds.Contains(7),"an expired timer cannot complete an unreached corpse even if re-picked");
        }
        {
            Time.time=500;var s=new Squad();var a=new Agent{Id=0};var b=new Agent{Id=1};
            s.Members.Add(a);s.Members.Add(b);var wp=new WaypointSystem();
            var route=Point(90,WaypointCategory.Synthetic);wp.Next=route;s.Objective.Location=route;
            s.Objective.Duration=500;s.Objective.StartTime=Time.time;s.Objective.Status=SquadObjectiveState.Active;
            for(var id=1;id<=4;id++){wp.AddCorpse(Point(id));(id%2==1?a:b).OwnKillCorpseIds.Add(id);}
            var st=new GotoObjectiveStrategy(wp);st.Tick(s);
            check(a.Objective.Location.Id==1 && b.Objective.Location.Id==2,"each squad member retains its own kill queue");
            a.LootHandler=new(){LootTaskRunning=true};s.CompletedPoiIds.Add(2);b.Objective.Status=ObjectiveStatus.Finished;
            st.Tick(s);check(a.Objective.Location.Id==1 && b.Objective.Location.Id==4,"one member can finish while another transfer stays in flight");
            a.LootHandler.LootTaskRunning=false;s.CompletedPoiIds.Add(1);a.Objective.Status=ObjectiveStatus.Finished;
            st.Tick(s);check(a.Objective.Location.Id==3,"pending transfer resumes its own remaining body");
            a.SoloExtractRequested=true;a.SoloExtractTarget=Point(99,WaypointCategory.Exfil);
            st.Tick(s);check(a.Objective.Location==a.SoloExtractTarget && a.OwnKillCorpseIds.Count>0,"emergency solo extraction still takes priority");
        }
    }

    private static void CheckTimedDeparture(bool ghost, Action<bool,string> check)
    {
        Time.time=500;
        var s=new Squad { ExtractRequested=true, RaidTimeDeparture=true };
        var exit=Point(14,WaypointCategory.Exfil);
        var body=Point(1000293);
        var wp=new WaypointSystem { Exfil=exit, Next=exit };
        wp.AddCorpse(body);
        s.Objective.Location=exit;s.Objective.Status=SquadObjectiveState.Active;
        s.Objective.StartTime=Time.time;s.Objective.Duration=500;
        var leader=new Agent { Id=0, Squad=s, IsDormant=ghost };
        var killer=new Agent { Id=1, Squad=s, IsDormant=ghost };
        s.Members.Add(leader);s.Members.Add(killer);
        leader.Objective.Location=exit;leader.Objective.Status=ObjectiveStatus.Extracting;
        killer.Objective.Location=exit;killer.Objective.Status=ObjectiveStatus.Moving;
        killer.OwnKillCorpseIds.Add(body.Id);
        var strategy=new GotoObjectiveStrategy(wp);
        strategy.Tick(s);
        check(killer.Objective.Location==exit && killer.Objective.Status==ObjectiveStatus.Moving,
            "a fresh kill cannot divert a member on the timed extraction route");
        check(leader.Objective.Status==ObjectiveStatus.Extracting,"the leader keeps its countdown");
        foreach (var previous in new[] { exit, Point(99, WaypointCategory.Synthetic) })
        {
            killer.Objective.Location=body;killer.Objective.SplinterParent=previous;
            killer.Objective.Status=ObjectiveStatus.Moving;
            strategy.Tick(s);
            check(killer.Objective.Location==exit && killer.Objective.SplinterParent==null,
                "time priority breaks a sticky detour even if the exit is unchanged");
        }
        killer.Objective.Location=body;killer.Objective.SplinterParent=exit;
        killer.Objective.Status=ObjectiveStatus.Looting;
        strategy.Tick(s);
        check(killer.Objective.Location==body,"let an in-flight loot action finish safely");
        killer.Objective.Status=ObjectiveStatus.Finished;
        wp.PendingPick=body;wp.PendingParent=exit;
        strategy.Tick(s);
        check(killer.Objective.Location==exit && wp.PendingPick==null,"do not resume a pending corpse route");
        check(!s.CompletedPoiIds.Contains(body.Id) && killer.OwnKillCorpseIds.Contains(body.Id),
            "prioritizing departure does not mark the corpse consumed");
    }
}
