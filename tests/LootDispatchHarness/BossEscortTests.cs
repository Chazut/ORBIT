using System;
using System.Linq;
using Orbit.Entities;
using Orbit.Navigation;
using Orbit.Sain;
using Orbit.Settings;
using Orbit.Systems;
using Orbit.Tasks.Strategies;
using UnityEngine;
using UnityEngine.AI;

static class BossEscortTests
{
    internal static void Run(Action<bool,string> check)
    {
        foreach(var ghost in new[]{false,true})foreach(var mode in new[]{SquadLootWaitMode.Follow,SquadLootWaitMode.EscortCover,SquadLootWaitMode.HoldCover})
        {
            Time.time=100;NavMesh.Reset();UnityEngine.Random.value=.5f;
            PersonalityProfile.Style=new(){CoverChance=mode==SquadLootWaitMode.Follow?0:1,StayBehindChance=mode==SquadLootWaitMode.HoldCover?1:0};
            var s=new Squad();var w=new WaypointSystem();var strategy=new GotoObjectiveStrategy(w);
            var body=new Waypoint(200,WaypointCategory.Corpse,"boss",new(20,0,0),9,new(),new(),new MonoBehaviour());
            w.AddCorpse(body);s.MainObjectives.Add(new(){Type=MainObjectiveType.Rush,Completed=true});
            s.Objective.Location=new(199,WaypointCategory.Synthetic,"former rush",new(30,0,0),1,new(),new(),null);
            for(var i=0;i<3;i++)s.Members.Add(new(){Id=i,Squad=s,IsDormant=ghost,Position=new(i,0,i)});
            foreach(var member in s.Members)member.Player.HealthController.IsAlive=true;
            s.BossLoot.Enqueue(s,body);
            check(s.BossLoot.Tick(s,w,false),"pending collection owns strategy pass");strategy.CheckMains(s);
            check(!s.ExtractRequested,"actual main completion method defers automatic extraction");
            strategy.Tick(s);var owner=s.CorpseEscort.Looter;
            check(owner!=null&&owner.Objective.Location==body,"real escort accepts assigned boss looter");
            for(var i=0;i<10;i++){Time.time+=.5f;s.BossLoot.Tick(s,w,false);strategy.Tick(s);}
            check(owner.Objective.Location==body,"real member dispatch cannot replace corpse with another objective");
            check(s.Members.Where(a=>a!=owner).All(a=>a.Objective.Location!=body),"one looter, followers wait individually");
            owner.Bot.IsDead=true;owner.Player.HealthController.IsAlive=false;s.Members.Remove(owner);
            Time.time+=1;s.BossLoot.Tick(s,w,false);strategy.Tick(s);
            var survivor=s.CorpseEscort.Looter;
            check(survivor!=null&&survivor!=owner&&survivor.Objective.Location==body,"real escort hands corpse to living member");
            survivor.Objective.Status=ObjectiveStatus.Looting;survivor.LootHandler=new(){LootTaskRunning=true};s.CompletedPoiIds.Add(body.Id);
            for(var i=0;i<10;i++){Time.time+=1;s.BossLoot.Tick(s,w,false);strategy.CheckMains(s);strategy.Tick(s);}
            check(s.BossLoot.Pending&&!s.ExtractRequested&&survivor.Objective.Location==body,"completion flag cannot interrupt running native transfer");
            survivor.LootHandler.LootTaskRunning=false;survivor.Objective.Status=ObjectiveStatus.Finished;
            Time.time+=1;s.BossLoot.Tick(s,w,false);strategy.CheckMains(s);
            check(!s.BossLoot.Pending&&!s.CorpseEscort.Active&&s.ExtractRequested,"actual main completion arms extract only after collection ends");
            check(s.Members.All(a=>a.IsDormant==ghost),"no Ghost lifecycle changes");
        }
    }
}
