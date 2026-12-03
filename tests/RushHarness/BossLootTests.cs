using Comfort.Common;
using EFT;
using EFT.Interactive;
using Orbit.Entities;
using Orbit.Helpers;
using Orbit.Navigation;
using Orbit.Systems;
using UnityEngine;
using UnityEngine.AI;

static class BossLootTests
{
    static int checks;
    static void Check(bool condition,string message){checks++;if(!condition)throw new Exception(message);}
    static (Squad s,WaypointSystem w,RushPlan r,Waypoint body) Setup(bool ghost=false,int count=3)
    {
        Time.time=1;Time.frameCount=0;Singleton<AbstractGame>.Instance=new();ServerConfig.Rush=new();
        NavMesh.Reachable=NavMesh.SampleOk=true;NavMesh.Route=null;NavMesh.PathQuery=null;NavMesh.SampleQuery=null;
        NavMesh.Result=null;NavMesh.SampleOffset=default;Physics.Blocked=true;Physics.Calls=0;
        var s=new Squad();for(var i=0;i<count;i++)s.Members.Add(new(){Id=i,Squad=s,IsDormant=ghost,Position=new(i,0,0)});
        var w=new WaypointSystem();w.Setup([new(){Kind="Boss",Id="boss",Name="boss sector",Boss="bossSanitar",X=200,SearchSeconds=30}]);
        s.MainObjectives=[w.RollRushMain(s)];
        var body=Body(901,new(100,0,0));w.RegisterRushCorpse(body,"bossSanitar");
        return(s,w,s.MainObjectives[0].Rush,body);
    }
    static Waypoint Body(int id,Vector3 position)=>new(id,WaypointCategory.Corpse,"boss",position,9,new(),new(),new Corpse{transform=new(){position=position}});
    static bool Tick(Squad s,WaypointSystem w,bool combat=false,float delta=.25f)
    {Time.time+=delta;Time.frameCount++;var result=w.TickRush(s,combat);w.PumpWork();return result;}
    static Agent Owner(Squad s,Waypoint body)=>s.Members.FirstOrDefault(a=>a.Objective.Location==body);
    public static void Run()
    {
        foreach(var ghost in new[]{false,true})
        {
            var(s,w,r,body)=Setup(ghost);var killer=s.Members[2];
            w.RememberRushBossKill(s,body,"bossSanitar");killer.Bot.IsDead=true;s.Members.Remove(killer);
            Check(Tick(s,w),"collection owns dispatch after killer dies");
            Check(r.Main.Completed&&r.Status=="boss killed by squad","own kill validates beyond sight radius without killer");
            Check(s.BossLoot.Pending&&!s.ExtractRequested,"completed main leaves collection pending");
            var first=Owner(s,body);Check(first!=null&&first!=killer,"survivor assigned");
            Check(s.Members.All(a=>a.IsDormant==ghost),"awake/Ghost states untouched");
            first.Bot.IsDead=true;s.Members.Remove(first);Tick(s,w);
            var next=Owner(s,body);Check(next!=null&&next!=first,"second survivor takes over");
            next.InFlight=true;next.Objective.Status=ObjectiveStatus.Looting;s.CompletedPoiIds.Add(body.Id);
            for(var i=0;i<150;i++)Tick(s,w,delta:1);
            Check(s.BossLoot.Pending&&next.Objective.Location==body,"native transfer protected past marker and timeout");
            next.InFlight=false;next.Objective.Status=ObjectiveStatus.Finished;Tick(s,w);
            Check(!s.BossLoot.Pending&&!s.BossLoot.Owns(next),"collection releases once transfer ends");

            (s,w,r,body)=Setup(ghost);
            var observer=s.Members[1];observer.Position=new(98,0,0);observer.Bot.LookSensor.Visible=false;
            observer.Bot.LookSensor.HeadPoint=new(-900,200,-900);
            Check(w.PerceivedRushBoss(s,"bossSanitar",out var found)=="boss body found"&&found==body,"near corpse detected with blocked/wrong cached vision");
            Check(Physics.Calls==0,"proximity never calls vision raycasts");Tick(s,w);
            Check(r.Main.Completed&&r.Status=="boss body found"&&s.BossLoot.Pending,"foreign boss discovery schedules real loot");
            first=Owner(s,body);first.ValueSkippedPoiIds.Add(body.Id);first.Objective.Status=ObjectiveStatus.Finished;Tick(s,w);
            Check(Owner(s,body)!=first&&Owner(s,body)!=null,"full/no-value looter hands off to squadmate");
            foreach(var a in s.Members)a.ValueSkippedPoiIds.Add(body.Id);Tick(s,w);
            Check(!s.BossLoot.Pending,"all members full never trap extraction");

            foreach(var reason in new[]{"combat","ghost fight","inactive","claim","access pending","unreachable","disabled","emergency","missing","solo"})
            {
                (s,w,r,body)=Setup(ghost);w.RememberRushBossKill(s,body,"bossSanitar");
                if(reason=="inactive")foreach(var a in s.Members)a.IsActive=false;
                if(reason=="claim")w.Claims[body.Id]=100;
                if(reason=="access pending")w.AccessPending=true;
                if(reason=="unreachable")w.AccessAllowed=false;
                if(reason=="disabled")foreach(var a in s.Members)a.LootEnabled=false;
                if(reason=="emergency"){s.ExtractRequested=true;s.ExtractRequestedReason="raid time";}
                if(reason=="solo")foreach(var a in s.Members)a.SoloExtractRequested=true;
                if(reason=="missing")s.CompletedPoiIds.Add(body.Id);
                if(reason=="ghost fight")s.GhostFightUntil=1000;
                for(var i=0;i<140;i++)Tick(s,w,reason=="combat",1);
                Check(r.Main.Completed,reason+" does not lose confirmed kill");
                if(reason is "combat" or "ghost fight")
                {
                    Check(s.BossLoot.Pending&&Owner(s,body)==null,"combat pauses without using collection budget");
                    s.GhostFightUntil=0;Tick(s,w);
                    Check(Owner(s,body)!=null,"looting resumes after combat");
                }
                else Check(!s.BossLoot.Pending,reason+" bounded exit or unavailable skip");
            }
            (s,w,r,body)=Setup(ghost);w.RememberRushBossKill(s,body,"bossSanitar");Tick(s,w);
            first=Owner(s,body);w.Claims[body.Id]=first.Id;first.Objective.Status=ObjectiveStatus.Failed;
            Tick(s,w);Check(Owner(s,body)!=first&&Owner(s,body)!=null,"failed approach claim released for survivor");
            var active=Owner(s,body);active.InFlight=true;active.Objective.Status=ObjectiveStatus.Looting;
            w.Claims[body.Id]=active.Id;Tick(s,w,true);
            Check(active.Objective.Location==body&&w.Claims[body.Id]==active.Id,"combat never cancels in-flight transfer");
            active.InFlight=false;Tick(s,w,true);Tick(s,w);
            Check(Owner(s,body)!=null,"combat recovery can resume the boss");
        }

        foreach(var delta in new[]{new Vector3(30,0,0),new Vector3(30.1f,0,0),new Vector3(1,2.5f,0),new Vector3(1,2.6f,0),new Vector3(1,-4,0)})
        {
            var(s,w,r,b)=Setup();foreach(var a in s.Members)a.Position=b.Position+delta;
            var expected=delta.sqrMagnitude<=900&&Math.Abs(delta.y)<=2.5;
            Check((w.PerceivedRushBoss(s,"bossSanitar",out _)!=null)==expected,"radius/floor boundary "+delta);
            Check(w.PerceivedRushBoss(s,"bossGluhar",out _)==null,"wrong boss never completes");
        }
        {
            var(s,w,r,b)=Setup();var other=new Squad{Id=s.Id};other.Members.Add(new(){Squad=other});
            w.RememberRushBossKill(s,b,"bossSanitar");
            Check(!other.BossLoot.TryGetKill("bossSanitar",out _),"recycled squad id never inherits kill knowledge");
            Check(w.PerceivedRushBoss(other,"bossSanitar",out _)==null,"another squad receives no remote death knowledge");
            Tick(s,w);s.BossLoot.Enqueue(s,b);Check(s.BossLoot.Pending,"duplicate enqueue still single pending body");
            s.CompletedPoiIds.Add(b.Id);Tick(s,w);Check(!s.BossLoot.Pending,"duplicate cannot queue another attempt");
        }
        {
            var(s,w,r,b)=Setup();s.Leader.Bot.EnemiesController.EnemyInfos["boss"]=new(){IsVisible=true,Person=new(){Profile=new(){Info=new(){Settings=new(){Role=Role.bossSanitar}}}}};
            Tick(s,w,true);Check(r.Status=="boss seen"&&r.Main.Completed,"live-boss perception unchanged");
            s.ExtractRequested=true;s.ExtractRequestedReason="all mains done";w.RememberRushBossKill(s,b,"bossSanitar");Tick(s,w,true);
            Check(r.Status=="boss killed by squad"&&s.BossLoot.Pending&&!s.ExtractRequested,"late combat kill after seen cancels only automatic departure");
            Tick(s,w);Check(Owner(s,b)!=null,"late corpse reaches collection pipeline");
        }
        {
            var(s,w,r,b)=Setup();w.AccessPending=true;w.RememberRushBossKill(s,b,"bossSanitar");Tick(s,w);
            Check(Owner(s,b)==null&&s.BossLoot.Pending,"deferred access cannot bypass route authorization");
            w.AccessPending=false;Tick(s,w);Check(Owner(s,b)!=null,"access resolution resumes collection");
            s.BossLoot.Cancel(s,w,"strategy deactivated");Check(!s.BossLoot.Pending&&s.Members.All(a=>!s.BossLoot.Owns(a)),"deactivation clears ownership");
        }
        {
            var(s,w,r,b)=Setup();var killer=s.Members[2];
            killer.Objective.Location=b;killer.Objective.Status=ObjectiveStatus.Looting;killer.InFlight=true;
            w.Claims[b.Id]=killer.Id;s.CompletedPoiIds.Add(b.Id);w.RememberRushBossKill(s,b,"bossSanitar");
            Tick(s,w);Check(s.BossLoot.Pending&&killer.Objective.Location==b&&w.Claims[b.Id]==killer.Id,"adopts pre-existing transfer before completed marker");
            killer.InFlight=false;killer.Objective.Status=ObjectiveStatus.Finished;Tick(s,w);Check(!s.BossLoot.Pending,"adopted transfer finishes before departure");
            (s,w,r,b)=Setup();w.RememberRushBossKill(s,b,"bossSanitar");Tick(s,w);var owner=Owner(s,b);
            owner.InFlight=true;owner.Objective.Status=ObjectiveStatus.Looting;w.Claims[b.Id]=owner.Id;
            owner.Bot.IsDead=true;owner.Player.HealthController.IsAlive=false;s.Members.Remove(owner);Tick(s,w);
            Check(Owner(s,b)!=null&&!w.Claims.ContainsKey(b.Id),"dead in-flight owner cannot retain a stale claim");
        }
        {
            var(s,w,r,b)=Setup();w.RememberRushBossKill(s,null,"bossSanitar");Tick(s,w);
            Check(r.Main.Completed&&r.Status=="boss killed by squad"&&!s.BossLoot.Pending,"missing/dangerous body still validates kill without a loot detour");
            (s,w,r,b)=Setup();w.RememberRushBossKill(s,b,"Pmc");Tick(s,w);
            Check(!r.Main.Completed,"ordinary kills cannot complete a boss target");
        }
        Console.WriteLine($"PASS {checks} Boss Rush kill/discovery/survivor/transfer/timeout checks");
    }
}
