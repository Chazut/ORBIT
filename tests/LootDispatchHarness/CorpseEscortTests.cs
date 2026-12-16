using System;
using System.Linq;
using System.Collections.Generic;
using Orbit.Entities;
using Orbit.Navigation;
using Orbit.Systems;
using Orbit.Tasks.Strategies;
using UnityEngine;
using UnityEngine.AI;

static class CorpseEscortTests
{
    static Waypoint Point(int id,Vector3 pos,WaypointCategory category=WaypointCategory.Corpse)
        =>new(id,category,"fixture",pos,1,new(),new(),category==WaypointCategory.Corpse?new MonoBehaviour():null);
    static (Squad,WaypointSystem,GotoObjectiveStrategy,Waypoint,Waypoint) Setup(bool ghost,WaypointCategory mission=WaypointCategory.Synthetic)
    {
        Time.time=768;NavMesh.Reset();
        var s=new Squad();var wp=new WaypointSystem();
        var anchor=Point(1279,new(-403.75f,-32.8908f,53.75f),mission);
        var corpse=Point(1000012,new(-687.8807f,-28.0853f,-152.5669f));wp.AddCorpse(corpse);
        s.Objective.Location=anchor;s.Objective.Status=SquadObjectiveState.Wait;
        s.Objective.StartTime=640;s.Objective.Duration=130;
        for(var i=0;i<4;i++)
        {
            var a=new Agent{Id=i,Squad=s,IsDormant=ghost,Position=anchor.Position};
            a.Player.HealthController.IsAlive=true;
            a.Objective.Location=anchor;a.Objective.Status=ObjectiveStatus.Finished;s.Members.Add(a);
        }
        s.Members[2].OwnKillCorpseIds.Add(corpse.Id);
        return(s,wp,new(wp),anchor,corpse);
    }

    internal static void Run(Action<bool,string> check)
    {
        foreach (var distance in new[] { 50f, 50.1f })
        {
            var (s,wp,st,anchor,corpse)=Setup(false);
            var agent=s.Members[0]; var owner=s.Members[2];
            st.Tick(s);
            owner.Position=corpse.Position;
            agent.Position=corpse.Position+new Vector3(0,0,25);
            owner.Objective.Status=ObjectiveStatus.Looting;
            var pickup=new Waypoint(214,WaypointCategory.LooseLoot,"edge",corpse.Position+new Vector3(distance,0,0),
                1,new(),new(),new MonoBehaviour());
            wp.EscortPick=pickup;
            st.Tick(s);
            check((agent.Objective.Location==pickup)==(distance<=50f) && wp.Claims.Contains(pickup.Id)==(distance<=50f),
                $"escort uses the 50 m corpse radius at {distance} m independently of the ordinary sweep");
            if (distance>50f) continue;
            agent.Objective.Status=ObjectiveStatus.Moving;
            Time.time+=16f;
            st.Tick(s);
            check(agent.Objective.Location==pickup && wp.Claims.Contains(pickup.Id),"longer approaches have time to reach the pickup");
            Time.time+=20f;
            st.Tick(s);
            check(agent.Objective.Location!=pickup && !wp.Claims.Contains(pickup.Id),"distant pickup still times out");
        }
        foreach (var mode in new[]{"complete","active","interrupt","refused","absent","pending"})
        {
            var (s,wp,st,anchor,corpse)=Setup(false);
            var agent=s.Members[0]; var other=s.Members[1]; var owner=s.Members[2];
            st.Tick(s);
            agent.Position=other.Position=owner.Position=corpse.Position;
            owner.Objective.Status=ObjectiveStatus.Looting;
            var pickup=new Waypoint(213,WaypointCategory.ContainerLoot,"local",corpse.Position,1,new(),new(),new MonoBehaviour());
            if (mode!="absent") wp.EscortPick=pickup;
            wp.AccessPending=mode=="pending";
            wp.PrepareMember=(_,_)=>mode!="refused";
            st.Tick(s);
            if(mode=="pending")
            {
                check(!wp.Claims.Contains(pickup.Id),"pending validation does not reserve a real item");
                wp.AccessPending=false;
                st.Tick(s);
            }
            if(mode is "absent" or "refused")
            {
                check(agent.Objective.Location!=pickup && !wp.Claims.Contains(pickup.Id),"no reachable pickup leaves escort cover available");
                continue;
            }
            check(agent.Objective.Location==pickup && other.Objective.Location!=pickup && wp.Claims.Contains(pickup.Id),"one companion reserves a nearby pickup");
            check(owner.Objective.Location==corpse && s.Objective.Location==anchor,"owner and mission unchanged");
            if(mode=="complete")
            {
                agent.Objective.Status=ObjectiveStatus.Finished;
                s.CompletedPoiIds.Add(pickup.Id);
                st.Tick(s);
                check(agent.Objective.Location!=pickup && s.CompletedPoiIds.Contains(pickup.Id),"pickup stays completed while cover resumes");
            }
            if(mode=="active") agent.Objective.Status=ObjectiveStatus.Looting;
            s.CorpseEscort.End(s,wp,"test");
            check(mode=="active" ? agent.Objective.Location==pickup && wp.Claims.Contains(pickup.Id)
                : !wp.Claims.Contains(pickup.Id) && agent.Objective.Location==anchor,"ending escort preserves only active transfers");
        }
        foreach(var ghost in new[]{false,true})
        foreach(var mission in new[]{WaypointCategory.Synthetic,WaypointCategory.Quest})
        {
            var(s,wp,st,anchor,corpse)=Setup(ghost,mission);var owner=s.Members[2];
            st.Tick(s);
            check(s.CorpseEscort.Active && s.CorpseEscort.Looter==owner,"pending killer becomes sole escort owner");
            check(s.Objective.Location==anchor && s.Objective.Status==SquadObjectiveState.Wait,"mission retained while detouring");
            check(owner.Objective.Location==corpse,"looter travels to corpse");
            check(s.Members.Where(a=>a!=owner).All(a=>a.Objective.Status==ObjectiveStatus.None && a.Objective.Location!=anchor),"waiting squad receives follow destinations");
            var slots=s.Members.Where(a=>a!=owner).Select(a=>a.Objective.Location).ToArray();
            var queries=NavMesh.PathCalls;
            for(int i=0;i<100;i++){Time.time+=.02f;st.Tick(s);}
            check(NavMesh.PathCalls==queries,"stationary owner does not cause repeated path queries");
            check(s.Members.Where(a=>a!=owner).Select(a=>a.Objective.Location).SequenceEqual(slots),"stable waypoint IDs across ticks");
            owner.Position=new(-520,-32,0);Time.time+=4;st.Tick(s);
            check(s.Members.Where(a=>a!=owner).All(a=>(a.Objective.Location.Position-owner.Position).sqrMagnitude<=225),"followers relocate near travelling looter");
            owner.Position=corpse.Position;owner.Objective.Status=ObjectiveStatus.Looting;
            owner.LootHandler=new(){LootTaskRunning=true};
            s.CompletedPoiIds.Add(corpse.Id);Time.time+=90;st.Tick(s);
            check(s.CorpseEscort.Active && owner.Objective.Status==ObjectiveStatus.Looting,"consumed marker cannot cut running loot");
            check(s.Objective.Location==anchor && !s.CompletedPoiIds.Contains(anchor.Id),"elapsed original timer cannot finish quest/anchor remotely");
            slots=s.Members.Where(a=>a!=owner).Select(a=>a.Objective.Location).ToArray();
            check(slots.All(p=>(p.Position-corpse.Position).sqrMagnitude>=9 && (p.Position-corpse.Position).sqrMagnitude<=225),"guards within 3-15m of corpse");
            check(slots.SelectMany((a,i)=>slots.Skip(i+1).Select(b=>(a.Position-b.Position).sqrMagnitude)).All(d=>d>=9),"guard spacing at least 3m");
            owner.LootHandler.LootTaskRunning=false;owner.Objective.Status=ObjectiveStatus.Finished;Time.time+=1;st.Tick(s);
            check(!s.CorpseEscort.Active && s.Objective.Location==anchor,"returns to original mission");
            check(s.Members.All(a=>a.Objective.Location==anchor && a.Objective.Status==ObjectiveStatus.None),"whole group resumes by walking before guarding");
            check(s.Members.All(a=>a.IsDormant==ghost),"escort never wakes or sleeps bots");
        }

        {
            var(s,wp,st,anchor,corpse)=Setup(true);st.Tick(s);var owner=s.Members[2];
            var other=s.Members[1];var otherBody=Point(300,new(50,0,0));wp.AddCorpse(otherBody);
            other.Objective.Location=otherBody;other.Objective.Status=ObjectiveStatus.Looting;other.LootHandler=new(){LootTaskRunning=true};
            Time.time+=5;st.Tick(s);
            check(s.CorpseEscort.Looter==owner && other.Objective.Location==otherBody && other.LootHandler.LootTaskRunning,"sticky owner; another live transfer untouched");
            s.CompletedPoiIds.Add(corpse.Id);owner.Objective.Status=ObjectiveStatus.Finished;Time.time+=1;st.Tick(s);
            Time.time+=1;st.Tick(s);
            check(s.CorpseEscort.Looter==other && other.LootHandler.LootTaskRunning,"next active looter becomes shared anchor");
        }
        foreach(var reason in new[]{"combat","extract","death","removed","mission","solo"})
        {
            var(s,wp,st,anchor,corpse)=Setup(false);st.Tick(s);var owner=s.Members[2];
            if(reason=="combat")owner.IsActive=false;
            if(reason=="extract"){s.ExtractRequested=true;wp.Exfil=Point(400,new(400,0,0),WaypointCategory.Exfil);}
            if(reason=="death")owner.Player.HealthController.IsAlive=false;
            if(reason=="removed")s.Members.Remove(owner);
            if(reason=="mission")s.Objective.Location=Point(900,new(0,0,0),WaypointCategory.Synthetic);
            if(reason=="solo"){owner.SoloExtractRequested=true;owner.SoloExtractTarget=Point(400,new(400,0,0),WaypointCategory.Exfil);}
            Time.time+=1;st.Tick(s);
            check(!s.CorpseEscort.Active,$"escort releases on {reason}");
            check(s.Members.All(a=>a.Objective.Location==null || a.Objective.Location.Name!="CorpseEscort"),$"no stale guard destination after {reason}");
        }
        {
            var(s,wp,st,anchor,corpse)=Setup(true);st.Tick(s);
            var member=s.Members[0];member.SoloExtractRequested=true;member.SoloExtractTarget=Point(700,new(0,0,0),WaypointCategory.Exfil);
            Time.time+=4;st.Tick(s);
            check(member.Objective.Location==member.SoloExtractTarget && s.CorpseEscort.Active,"emergency member can depart while escort continues");
        }
        {
            var(s,wp,st,anchor,corpse)=Setup(true);st.Tick(s);var owner=s.Members[2];
            var next=Point(77,corpse.Position+new Vector3(5,0,0));wp.AddCorpse(next);
            s.CorpseEscort.ContinueSweep(owner,next);owner.Objective.Location=next;owner.Objective.Status=ObjectiveStatus.None;
            Time.time+=3;st.Tick(s);
            check(s.CorpseEscort.Target==next && s.Objective.Location==anchor,"adjacent sweep preserves the original mission");
        }
        {
            var(s,wp,st,anchor,corpse)=Setup(true);s.Objective.Location=corpse;st.Tick(s);var owner=s.Members[2];
            s.CompletedPoiIds.Add(corpse.Id);owner.Objective.Status=ObjectiveStatus.Finished;
            Time.time+=1;st.Tick(s);
            check(!s.CorpseEscort.Active && s.Objective.Location!=corpse,"consumed corpse anchor is not resumed/re-looted");
        }
        {
            var(s,wp,st,anchor,corpse)=Setup(true);st.Tick(s);var m=s.Members[0];var failed=m.Objective.Location;
            m.Objective.Status=ObjectiveStatus.Failed;s.CompletedPoiIds.Add(failed.Id);s.RecentlyVisitedPoiCooldowns[failed.Id]=900;
            Time.time+=4;st.Tick(s);
            check(m.Objective.Location!=failed && (m.Objective.Location.Position-failed.Position).sqrMagnitude>=4,"failed guard spot replaced without returning to it");
            check(!s.CompletedPoiIds.Contains(failed.Id) && !s.RecentlyVisitedPoiCooldowns.ContainsKey(failed.Id),"temporary navigation memory cleaned");
        }
        {
            var(s,wp,st,anchor,corpse)=Setup(true);s.Objective.Location=corpse;s.PreInterruptObjectiveLocation=anchor;st.Tick(s);
            var owner=s.Members[2];var next=Point(89,corpse.Position+new Vector3(6,0,0),WaypointCategory.LooseLoot);
            s.CorpseEscort.ContinueSweep(owner,next);owner.Objective.Location=next;owner.Objective.Status=ObjectiveStatus.Looting;
            s.CompletedPoiIds.Add(corpse.Id);Time.time+=1;st.Tick(s);
            check(s.CorpseEscort.Active && s.PreInterruptObjectiveLocation==anchor,"original mission remains saved through a loose-loot sweep");
            owner.Objective.Status=ObjectiveStatus.Finished;Time.time+=1;st.Tick(s);
            check(!s.CorpseEscort.Active && s.PreInterruptObjectiveLocation==null && s.Objective.Location==anchor,"opportunistic corpse sweep restores original patrol anchor");
        }
        {
            var(s,wp,st,anchor,corpse)=Setup(false);st.Tick(s);var owner=s.Members[2];
            owner.Objective.Status=ObjectiveStatus.Looting;owner.LootHandler=new(){LootTaskRunning=true};
            owner.IsActive=false;Time.time+=1;st.Tick(s);
            check(!s.CorpseEscort.Active && owner.Objective.Location==corpse && owner.LootHandler.LootTaskRunning,"escort cancellation leaves running loot action in charge of its transfer");
        }
        foreach(var ghost in new[]{false,true})
        {
            var(s,wp,st,anchor,corpse)=Setup(ghost);
            NavMesh.Reachable=(from,to)=>false;
            st.Tick(s);
            var member=s.Members[0];
            var slot=member.Objective.Location;
            check(slot!=null && slot.Name=="CorpseEscort" && slot.Position.Equals(member.Position),"disconnected escort holds locally");
            Time.time+=4.1f;
            st.Tick(s);
            check(member.Objective.Location==slot,"one retry reuses the hold without a fake arrival");
            Time.time+=4.1f;
            st.Tick(s);
            check(member.Objective.Location!=slot && !s.CorpseEscort.UpdateMember(s,member,0,wp),"unreachable escort stops holding even if looter is still busy");
            check(s.CorpseEscort.Active && s.CorpseEscort.Looter==s.Members[2],"release leaves looter in charge");
            NavMesh.Reset();
        }
        CoverChecks(check);
    }

    static void CoverChecks(Action<bool,string> check)
    {
        var(s,wp,st,anchor,corpse)=Setup(false);var a=s.Members[0];a.Position=new(0,0,0);
        var soft=new CoverPoint(new(5,0,0),new(),CoverCategory.Soft,CoverLevel.Sit);
        var hard=new CoverPoint(new(0,0,8),new(),CoverCategory.Hard,CoverLevel.Sit);
        var covers=new List<CoverPoint>{soft,hard};var occupied=new List<Vector3>();var rejected=new List<Vector3>();
        check(wp.TryPickCorpseEscortPosition(a,new(),new(),covers,occupied,rejected,0,out var selected) && selected.Equals(hard),"hard cover preferred over soft cover");
        occupied.Add(hard.Position);
        check(wp.TryPickCorpseEscortPosition(a,new(),new(),covers,occupied,rejected,0,out selected) && selected.Equals(soft),"occupied cover excluded");
        NavMesh.Reachable=(from,to)=>to.z==0;
        occupied.Clear();
        check(wp.TryPickCorpseEscortPosition(a,new(),new(),covers,occupied,rejected,0,out selected) && selected.Equals(soft),"partial path to hard cover rejected");
        NavMesh.Reset();covers=new(){new(new(6,3,0),new(),CoverCategory.Hard,CoverLevel.Stay)};
        check(wp.TryPickCorpseEscortPosition(a,new(),new(),covers,occupied,rejected,0,out selected) && selected.Position.y==0,"other-floor cover rejected for local fallback");
        NavMesh.Reachable=(from,to)=>false;var start=NavMesh.PathCalls;
        check(!wp.TryPickCorpseEscortPosition(a,new(),new(),covers,occupied,rejected,0,out selected),"no invalid destination when disconnected");
        check(NavMesh.PathCalls-start<=20,"bounded path search on disconnected terrain");
        NavMesh.Reset();NavMesh.Sample=p=>p+new Vector3(0,3,0);
        check(!wp.TryPickCorpseEscortPosition(a,new(),new(),null,occupied,rejected,0,out selected),"sample cannot snap to another storey");
    }
}
