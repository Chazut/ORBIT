using Comfort.Common;
using EFT;
using Orbit.Entities;
using Orbit.Helpers;
using Orbit.Navigation;
using Orbit.Settings;
using Orbit.Systems;
using UnityEngine;
using UnityEngine.AI;

static class OwnKillTests
{
    static int checks;
    static void Check(bool v,string why) { checks++; if(!v)throw new Exception(why); }
    static (Squad s,WaypointSystem w,RushPlan r) Setup(int size,bool ghost=false,string kind="Spawn")
    {
        Time.time=1;Time.frameCount=0;Singleton<AbstractGame>.Instance=new();
        ServerConfig.Rush=new();ServerConfig.Rush.Average.Chance=1;ServerConfig.Rush.Average.SpawnWeight=1;
        NavMesh.Reachable=NavMesh.SampleOk=true;NavMesh.Route=null;NavMesh.PathQuery=null;NavMesh.SampleQuery=null;
        NavMesh.Result=null;NavMesh.Calls=0;UnityEngine.Random.value=0;
        NavMesh.SampleOffset=default;
        var w=new WaypointSystem();w.Setup([new(){Kind=kind,Id="first",Name="first",X=200,LootX=200,
            Boss="bossSanitar",DoorId="door",SearchSeconds=15}]);
        if(kind=="Marked")w.Door(new(){transform=new(){position=new(200,0,0)}});
        var s=new Squad();for(var i=0;i<size;i++)s.Members.Add(new(){Squad=s,Id=i,IsDormant=ghost});
        s.MainObjectives=[w.RollRushMain(s)];
        for(var i=0;i<8;i++)Tick(s,w);
        return(s,w,s.MainObjectives[0].Rush);
    }
    static bool Tick(Squad s,WaypointSystem w,bool combat=false)
    {Time.time+=.25f;Time.frameCount++;var owns=w.TickRush(s,combat);w.PumpWork();return owns;}
    static Waypoint Corpse()=>new(900,WaypointCategory.Corpse,"M1A",new(80,0,0),1,new(),new(),new MonoBehaviour());
    public static void Run()
    {
        foreach(var kind in new[]{"Spawn","Boss","Marked","Custom"})
        foreach(var size in new[]{1,3})foreach(var ghost in new[]{false,true})
        {
            var(s,w,r)=Setup(size,ghost,kind);var killer=s.Members[^1];var body=Corpse();var anchor=s.Objective.Location;
            Check(anchor!=null,"rush anchor prepared");
            killer.OwnKillCorpseIds.Add(body.Id);w.OwnKills[killer]=body;
            // yojenkz was routed to his body while combat paused the rush; its resume
            // must not replace this order with Follow rush, including queued work.
            killer.Objective.Location=body;killer.Objective.Status=ObjectiveStatus.Moving;
            Check(!Tick(s,w),kind+" corpse approach yields to ordinary strategy");
            Check(r.Status=="looting own kill"&&!r.Main.Completed,"temporary pause, no false completion");
            Check(s.Objective.Location==anchor,"escort has a stable mission anchor");
            Check(killer.Objective.Location==body&&!r.Owns(killer),"killer approach survives");
            w.OwnKills.Clear(); // claim hides the resolver, but current own-body approach remains protected
            for(var i=0;i<10;i++)Tick(s,w);
            Check(killer.Objective.Location==body&&!r.Main.Completed,"claimed own corpse cannot be overwritten");
            killer.InFlight=true;killer.Objective.Status=ObjectiveStatus.Looting;s.CompletedPoiIds.Add(body.Id);
            for(var i=0;i<10;i++)Tick(s,w);
            Check(killer.Objective.Location==body&&r.Status=="looting own kill","transfer protected after consumed marker");
            killer.InFlight=false;killer.Objective.Status=ObjectiveStatus.Finished;
            if(size>1){s.CorpseEscort.Active=true;Tick(s,w);Check(r.Status=="looting own kill","escort completes before resuming");s.CorpseEscort.Active=false;}
            for(var i=0;i<8;i++)Tick(s,w);
            Check(r.Status=="approach"&&!r.Main.Completed,"rush resumes after loot");
            Check(r.Snapshot()[0].State=="current"&&r.Index==0,"same unvisited site retained");
            Check(s.Leader.Objective.Location?.Category==WaypointCategory.Synthetic,"movement order restored");
        }
        foreach(var kind in new[]{"Spawn","Boss","Marked","Custom"})
        foreach(var reason in new[]{"combat","extraction","deadline","unavailable","skipped","disabled"})
        {
            var(s,w,r)=Setup(1,false,kind);var body=Corpse();var a=s.Leader;a.OwnKillCorpseIds.Add(body.Id);w.OwnKills[a]=body;
            if(reason=="combat") {Tick(s,w,true);Check(r.Status=="paused","combat precedes own-kill detour");}
            if(reason=="extraction") {s.ExtractRequested=true;Tick(s,w);Check(r.Main.Completed&&r.Status.Contains("extraction"),"extraction precedes loot");}
            if(reason=="deadline") {Tick(s,w);Singleton<AbstractGame>.Instance.GameTimer.PastTime=TimeSpan.FromSeconds(ServerConfig.Rush.SpawnDeadline+1);Tick(s,w);
                Check(kind=="Spawn"?r.Main.Completed&&r.Status.Contains("window"):!r.Main.Completed,"only Spawn Rush expires during loot at opening deadline");}
            if(reason=="unavailable") {w.OwnKills.Clear();Tick(s,w);Check(r.Status!="looting own kill","unavailable body does not stall rush");}
            if(reason=="skipped") {a.ValueSkippedPoiIds.Add(body.Id);Tick(s,w);Check(r.Status!="looting own kill","full inventory/skip does not stall rush");}
            if(reason=="disabled") {a.LootEnabled=false;Tick(s,w);Check(r.Status!="looting own kill","disabled looting does not stall rush");}
        }
        // Kill arrives while a Spawn route has been queued between strategy ticks.
        foreach(var kind in new[]{"Spawn","Boss","Marked","Custom"})
        {
            var(s,w,r)=Setup(1,false,kind);Tick(s,w,true);var body=Corpse();w.OwnKills[s.Leader]=body;
            Time.time+=1;Time.frameCount++;w.TickRush(s,false);w.PumpWork();
            Check(r.Status=="looting own kill"&&!r.Owns(s.Leader),"inter-frame route never reclaims killer");
        }
        foreach(var ghost in new[]{false,true})foreach(var pending in new[]{false,true})
        {
            var(s,w,r)=Setup(3,ghost,"Marked");
            var loot=new Waypoint(901,WaypointCategory.LooseLoot,"marked item",new(200,0,0),1,new(),new(),new MonoBehaviour());
            w.Loot=loot;w.Exhausted=false;
            for(var i=0;i<150&&s.Leader.Objective.Location!=loot;i++)
            {
                Tick(s,w);
                foreach(var a in s.Members)if(a.Objective.Location is {} p){a.Position=p.Position;a.Objective.Status=ObjectiveStatus.Finished;}
            }
            Check(s.Leader.Objective.Location==loot && r.OwnsMarkedLoot(s.Leader,loot),"marked transfer belongs to the Rush");
            w.TryClaim(loot.Id,s.Leader.Id);s.Leader.InFlight=true;s.Leader.Objective.Status=ObjectiveStatus.Looting;
            var body=Corpse();var killer=s.Members[^1];killer.OwnKillCorpseIds.Add(body.Id);
            if(pending)w.OwnKills[killer]=body;
            for(var i=0;i<10;i++)Tick(s,w);
            Check(r.Status=="looting" && r.OwnsMarkedLoot(s.Leader,loot),"own room transfer never pauses itself as corpse loot");
            Check(w.Claims.TryGetValue(loot.Id,out var owner)&&owner==s.Leader.Id,"room transfer retains its claim");
            s.Leader.InFlight=false;s.Leader.Objective.Status=ObjectiveStatus.Finished;
            Tick(s,w);
            Check(pending?r.Status=="looting own kill":r.Status=="looting","queued kill yields only after current room transfer finishes");
            if(pending)
            {
                Check(!w.Claims.ContainsKey(loot.Id),"finished room claim released for detour");
                w.OwnKills.Clear();w.Loot=null;
                for(var i=0;i<50;i++)Tick(s,w);
                Check(r.CollectingMarkedRoom&&!r.Main.Completed&&r.Status=="looting","same room collection resumes after corpse detour");
            }
        }
        Console.WriteLine($"PASS {checks} own-kill Rush checks");
    }
}
