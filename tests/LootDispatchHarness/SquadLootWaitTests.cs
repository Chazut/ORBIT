using System;
using System.Linq;
using Orbit.Entities;
using Orbit.Navigation;
using Orbit.Sain;
using Orbit.Settings;
using Orbit.Systems;
using UnityEngine;
using UnityEngine.AI;

static class SquadLootWaitTests
{
    static Waypoint Point(int id, Vector3 p, WaypointCategory category=WaypointCategory.Synthetic)
        => new(id,category,"fixture",p,1,new(),new(),category==WaypointCategory.Synthetic?null:new MonoBehaviour());

    static (Squad s, WaypointSystem wp, Agent looter, Waypoint body, Waypoint mission) Setup(SquadLootWaitMode mode,bool ghost=true)
    {
        Time.time=100;NavMesh.Reset();UnityEngine.Random.value=.5f;UnityEngine.Random.IntOffset=0;
        PersonalityProfile.Style=new(){CoverChance=mode==SquadLootWaitMode.Follow?0:1,StayBehindChance=mode==SquadLootWaitMode.HoldCover?1:0};
        var s=new Squad();var wp=new WaypointSystem();
        var mission=Point(1,new(100,0,0));s.Objective.Location=mission;
        var body=Point(2,new(20,0,0),WaypointCategory.Corpse);wp.AddCorpse(body);
        for(int i=0;i<4;i++)
        {
            var member=new Agent{Id=i,Squad=s,Position=new(0,0,i),IsDormant=ghost};
            member.Player.HealthController.IsAlive=true;member.Objective.Location=mission;
            member.Objective.Status=ObjectiveStatus.Finished;s.Members.Add(member);
        }
        s.Members[2].OwnKillCorpseIds.Add(body.Id);
        var voxel=new EFT.Voxel();wp._botsController.CoversData.Voxels.Add(voxel);
        foreach(var p in new[]{new Vector3(0,0,6),new Vector3(0,0,-6),new Vector3(6,0,0),new Vector3(20,0,6),new Vector3(20,0,-6),new Vector3(26,0,0)})
            voxel.Points.Add(new(){Position=p,CoverType=CoverType.Wall,CoverLevel=CoverLevel.Sit});
        return(s,wp,s.Members[2],body,mission);
    }
    static void Tick(Squad s,WaypointSystem wp,bool combat=false)
    {
        s.CorpseEscort.Maintain(s,wp,combat);
        for(int i=0;i<s.Size;i++)s.CorpseEscort.UpdateMember(s,s.Members[i],i,wp);
    }
    static void Finish(Agent looter,Squad s,Waypoint body)
    {
        looter.Position=body.Position;looter.Objective.Status=ObjectiveStatus.Finished;
        if(looter.LootHandler!=null)looter.LootHandler.LootTaskRunning=false;
        s.CompletedPoiIds.Add(body.Id);Time.time+=5;
    }
    internal static void Run(Action<bool,string> check)
    {
        check(new SquadLootWaitStyle{CoverChance=1,StayBehindChance=1}.Choose(1,1)==SquadLootWaitMode.HoldCover,"Unity inclusive one obeys 100 percent settings");
        check(new SquadLootWaitStyle{CoverChance=0,StayBehindChance=1}.Choose(0,0)==SquadLootWaitMode.Follow,"zero cover chance never opts in");
        {
            var(s,wp,looter,body,mission)=Setup(SquadLootWaitMode.EscortCover);Tick(s,wp);var guard=s.Members[0];
            for(int i=0;i<3;i++){guard.Objective.Status=ObjectiveStatus.Failed;Time.time+=4;Tick(s,wp);}
            var position=guard.Objective.Location;var queries=NavMesh.PathCalls;
            Time.time+=7;Tick(s,wp);
            check(guard.Objective.Location==position && guard.Guard.CoverPoint.Value.Category==CoverCategory.None,"repeated real arrival failures briefly wait locally");
            Time.time+=1;Tick(s,wp);
            check(guard.Objective.Location==mission && guard.Guard.CoverPoint==null,"eight seconds of failed escort release the guard to the mission");
            for(int i=0;i<22;i++){Time.time+=1;Tick(s,wp);}
            check(NavMesh.PathCalls==queries,"arrival failures cannot cause endless cover searches");
        }
        foreach(var ghost in new[]{false,true})
        foreach(var mode in new[]{SquadLootWaitMode.Follow,SquadLootWaitMode.EscortCover,SquadLootWaitMode.HoldCover})
        {
            var(s,wp,looter,body,mission)=Setup(mode,ghost);Tick(s,wp);
            check(s.CorpseEscort.Mode==mode,"requested weighted mode");
            check(s.CorpseEscort.Looter==looter && looter.Objective.Location==body,"kill owner unchanged");
            var guards=s.Members.Where(m=>m!=looter).ToArray();
            var positions=guards.Select(m=>m.Objective.Location).ToArray();
            check(guards.All(g=>g.Guard.CoverPoint.Value.Category==(mode==SquadLootWaitMode.Follow?CoverCategory.None:CoverCategory.Hard)),"cover choice versus ordinary follow");
            check(guards.All(g=>!s.CorpseEscort.IsWaitingInCover(g)),"approaching cover does not report occupied cover");
            foreach(var g in guards){g.Position=g.Objective.Location.Position;g.Objective.Status=ObjectiveStatus.Finished;}
            check(guards.All(g=>s.CorpseEscort.IsWaitingInCover(g)==(mode!=SquadLootWaitMode.Follow)),"only real occupied cover reported");
            guards[0].Position+=new Vector3(0,3,0);
            check(!s.CorpseEscort.IsWaitingInCover(guards[0]),"another floor never reports cover");
            guards[0].Position=guards[0].Objective.Location.Position;
            var paths=NavMesh.PathCalls;
            UnityEngine.Random.value=0;
            for(int i=0;i<150;i++){Time.time+=.1f;Tick(s,wp);}
            check(s.CorpseEscort.Mode==mode && NavMesh.PathCalls==paths,"no reroll or path search on stable wait");
            looter.Position=body.Position;looter.Objective.Status=ObjectiveStatus.Looting;looter.LootHandler=new(){LootTaskRunning=true};
            s.CompletedPoiIds.Add(body.Id);Time.time+=5;Tick(s,wp);
            check(s.CorpseEscort.Active && !s.CorpseEscort.Returning,"consumed marker preserves running transfer");
            if(mode==SquadLootWaitMode.HoldCover)
                check(guards.Select(g=>g.Objective.Location).SequenceEqual(positions),"hold stays put while owner leaves");
            else
                check(guards.All(g=>(g.Objective.Location.Position-body.Position).sqrMagnitude<=225),"escort follows to body");
            Finish(looter,s,body);Tick(s,wp);
            if(mode==SquadLootWaitMode.HoldCover)
            {
                check(s.CorpseEscort.Returning && s.Objective.Location==mission,"return phase retains saved mission");
                check(looter.Position.x==20 && looter.Objective.Location!=body && looter.Objective.Location!=mission,"return is walk order, no teleport");
                check(guards.Select(g=>g.Objective.Location).SequenceEqual(positions),"waiters hold until return");
                check(s.CorpseEscort.IsEscortWaypoint(looter.Objective.Location),"regroup does not pollute mission visit history");
                looter.Objective.Status=ObjectiveStatus.Finished;Time.time+=1;Tick(s,wp);
                check(s.CorpseEscort.Returning,"remote Finished cannot fake rendezvous");
                looter.Position=looter.Objective.Location.Position;Tick(s,wp);
            }
            check(!s.CorpseEscort.Active && s.Members.All(m=>m.Objective.Location==mission),"group resumes saved objective together");
            check(s.Members.All(m=>m.IsDormant==ghost),"same decisions without forced wake or sleep");
        }
        foreach(var interruptedDuringReturn in new[]{false,true})
        foreach(var reason in new[]{"combat","extract","death","removed","mission","solo","no waiters","timeout","blocked"})
        {
            var(s,wp,looter,body,mission)=Setup(SquadLootWaitMode.HoldCover);Tick(s,wp);
            if(interruptedDuringReturn){Finish(looter,s,body);Tick(s,wp);}
            switch(reason)
            {
                case "extract":s.ExtractRequested=true;break;
                case "death":looter.Player.HealthController.IsAlive=false;break;
                case "removed":s.Members.Remove(looter);break;
                case "mission":s.Objective.Location=Point(100,new());break;
                case "solo":looter.SoloExtractRequested=true;looter.Objective.Location=Point(100,new(),WaypointCategory.Exfil);break;
                case "no waiters":foreach(var m in s.Members.Where(m=>m!=looter))m.Player.HealthController.IsAlive=false;break;
                case "timeout":Time.time+=61;break;
                case "blocked":looter.Objective.Status=ObjectiveStatus.Failed;break;
            }
            if(!interruptedDuringReturn && reason is "timeout" or "blocked" or "no waiters")continue;
            Tick(s,wp,reason=="combat");
            check(!s.CorpseEscort.Active,$"release {reason}, returning={interruptedDuringReturn}");
            check(s.Members.Where(m=>m!=looter).All(m=>!s.CorpseEscort.IsWaitingInCover(m)),"no stale cover display");
            if(reason=="solo")check(looter.Objective.Location.Category==WaypointCategory.Exfil,"solo departure retained");
        }
        {
            var(s,wp,looter,body,mission)=Setup(SquadLootWaitMode.HoldCover);Tick(s,wp);Finish(looter,s,body);
            NavMesh.Reachable=(a,b)=>false;Tick(s,wp);
            check(!s.CorpseEscort.Active && looter.Objective.Location==mission,"unreachable return releases group immediately");
        }
        foreach(var distant in new[]{false,true})
        {
            var(s,wp,looter,body,mission)=Setup(SquadLootWaitMode.HoldCover);
            if(distant){looter.OwnKillCorpseIds.Clear();body=Point(3,new(100,0,0),WaypointCategory.Corpse);wp.AddCorpse(body);looter.OwnKillCorpseIds.Add(body.Id);}
            else NavMesh.Reachable=(a,b)=>false;
            Tick(s,wp);check(s.CorpseEscort.Mode==SquadLootWaitMode.EscortCover,"long or disconnected detour cannot leave group behind");
        }
        {
            var(s,wp,looter,body,mission)=Setup(SquadLootWaitMode.EscortCover);NavMesh.Reachable=(a,b)=>false;Tick(s,wp);
            check(s.Members.Where(m=>m!=looter).All(m=>m.Objective.Location!=mission && m.Guard.CoverPoint.Value.Category==CoverCategory.None),"first failed search stops obsolete mission immediately");
            Time.time+=9;Tick(s,wp);var paths=NavMesh.PathCalls;
            for(int i=0;i<44;i++){Time.time+=1;Tick(s,wp);}
            check(NavMesh.PathCalls==paths,"no cover searches during the isolated escort cooldown");
            check(s.Members.Where(m=>m!=looter).All(m=>m.Objective.Location==mission),"unreachable escorts resume the mission during cooldown");
            NavMesh.Reachable=(a,b)=>true;
            Time.time+=1;Tick(s,wp);
            check(NavMesh.PathCalls>paths && s.Members.Where(m=>m!=looter).All(m=>s.CorpseEscort.IsEscortWaypoint(m.Objective.Location)),
                "escorts can rejoin after the 45 second cooldown when the route becomes reachable");
        }
        {
            var(s,wp,looter,body,mission)=Setup(SquadLootWaitMode.HoldCover);wp._botsController.CoversData.Voxels.Clear();Tick(s,wp);
            check(s.Members.Where(m=>m!=looter).All(m=>m.Guard.CoverPoint.Value.Category==CoverCategory.None),"no cover uses spaced walkable points");
        }
        foreach(var category in new[]{WaypointCategory.ContainerLoot,WaypointCategory.LooseLoot})
        {
            var(s,wp,looter,body,mission)=Setup(SquadLootWaitMode.HoldCover);looter.OwnKillCorpseIds.Clear();
            var container=Point(5,new(10,0,0),category);looter.Objective.Location=container;looter.Objective.Status=ObjectiveStatus.Looting;looter.LootHandler=new(){LootTaskRunning=true};Tick(s,wp);
            check(s.CorpseEscort.Active && s.CorpseEscort.Target==container,"settled teammates can wait for non-corpse loot");
            s.CompletedPoiIds.Add(container.Id);Time.time+=10;Tick(s,wp);check(s.CorpseEscort.Active,"container transfer preserved");
        }
        {
            var(s,wp,looter,body,mission)=Setup(SquadLootWaitMode.HoldCover);s.Personality.Archetype=PersonalityArchetype.Cautious;Tick(s,wp);
            check(PersonalityProfile.LastArchetype==PersonalityArchetype.Cautious,"leader personality selects configured table");
            Finish(looter,s,body);Tick(s,wp);var other=s.Members[1];var busy=Point(8,new(),WaypointCategory.ContainerLoot);
            other.Objective.Location=busy;other.LootHandler=new(){LootTaskRunning=true};Tick(s,wp,true);
            check(other.Objective.Location==busy && other.LootHandler.LootTaskRunning,"interruption never cancels another transfer");
        }
        foreach(var name in new[]{"Timmy","Cautious","Average","Aggressive","VeryAggressive"})
        {
            var style=SquadLootWaitStyle.For(name);var counts=new int[3];
            for(int a=0;a<100;a++)for(int b=0;b<100;b++)counts[(int)style.Choose((a+.5f)/100,(b+.5f)/100)]++;
            check(Math.Abs(counts[0]/10000f-(1-style.CoverChance))<.0001,"follow probability is complement");
            check(Math.Abs(counts[2]/10000f-style.CoverChance*style.StayBehindChance)<.0001,"hold probability is conditional product");
            check(counts.All(n=>n>0),"all three behaviors possible in each default archetype");
        }
    }
}
