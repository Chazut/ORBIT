using Orbit.Entities;
using Orbit.Navigation;
using Orbit.Systems;
using UnityEngine;
using UnityEngine.AI;

static class Raid246Tests
{
    static Agent Bot(float x, int squad, string name)
    {
        var bot=new EFT.BotOwner { Position=new(x,0,0), Profile=new(){Nickname=name} };
        bot.Mover=new(){_owner=bot};
        return new(){Bot=bot,Player=new(){Owner=bot},IsActive=true,IsDormant=true,Squad=new(){Id=squad}};
    }
    static (MovementSystem System,Agent Self,Agent Human,Agent Other,List<Agent> All) Setup()
    {
        Time.time=31;Time.frameCount++;Physics.Blocked=true;MovementSystem.SourceSafe=true;
        NavMesh.Sample=(p,r)=>p;NavMesh.PathStatus=NavMeshPathStatus.PathPartial;
        NavMesh.PathCalls=0;NavMesh.PathResult=(a,b)=>a.x>=100&&b.x==20?NavMeshPathStatus.PathComplete:NavMeshPathStatus.PathPartial;
        BotGroundPlacement.Supported=p=>true;DangerZones.Contains=p=>false;Log.Lines.Clear();
        var system=new MovementSystem();system._waypointSystem.UseReachableForFrameSearches=false;
        var self=Bot(0,1,"NanamiTV");var human=Bot(-100,0,"Human");var other=Bot(100,2,"External");
        self.Stuck.SpawnIslandSeenAt=1;self.Stuck.SpawnProgress.Observe(self.Position,1);
        self.Stuck.SpawnIslandDisconnectedSince=20;
        self.Stuck.LocalEscape.Active=self.Stuck.LocalEscape.Complete=true;
        self.Stuck.LocalEscape.LastUsed=self.Stuck.LocalEscape.CompletedAt=31;
        system._waypointSystem.Cells[0,0].Waypoints.Add(new(){Id=1,Position=new(20,0,0)});
        system._humanPlayers.Add(human.Player);
        return(system,self,human,other,new(){self,other});
    }
    static void Finish(MovementSystem system,Agent self,List<Agent> all)
    {
        for(var i=0;i<300 && !self.Stuck.SpawnIslandRescued && self.Stuck.SpawnIslandAttempts==0;i++)
        {Time.frameCount++;Time.time+=.001f;system.SpawnTick(self,all);}
    }
    internal static void Run(Action<bool,string> check)
    {
        foreach(var mode in new[]{"partial-human","offmesh-human","invalid-human","no-human","second-bot","second-human","sampled-human"})
        {
            var(s,a,h,b,all)=Setup();
            if(mode=="offmesh-human")NavMesh.Sample=(p,r)=>p.x<0?null:p;
            if(mode=="invalid-human")NavMesh.PathResult=(p,q)=>p.x<0?NavMeshPathStatus.PathInvalid:p.x==100&&q.x==20?NavMeshPathStatus.PathComplete:NavMeshPathStatus.PathPartial;
            if(mode=="no-human")s._humanPlayers.Clear();
            if(mode=="second-bot")
            {
                NavMesh.Sample=(p,r)=>p.x==100?null:p;
                all.Add(Bot(120,3,"Fallback"));
            }
            if(mode=="second-human")
            {
                s._humanPlayers.Add(Bot(-120,0,"Second human").Player);
                NavMesh.PathResult=(p,q)=>p.x==-120&&q.x==20?NavMeshPathStatus.PathComplete:NavMeshPathStatus.PathPartial;
            }
            if(mode=="sampled-human")
            {
                h.Bot.Position=new(-100,.3f,0);
                NavMesh.Sample=(p,r)=>new(p.x,0,p.z);
                NavMesh.PathResult=(p,q)=>p.x==-100&&p.y==0&&q.x==20?NavMeshPathStatus.PathComplete:NavMeshPathStatus.PathPartial;
            }
            s._waypointSystem.Reachable=(p,q)=>NavMesh.PathResult(p,q)==NavMeshPathStatus.PathComplete;
            if(mode!="no-human")
                check(!s.LegacyFind(a,all,h.Position,out _),"legacy sole raw human anchor rejects usable road: "+mode);
            Finish(s,a,all);
            check(a.Player.Teleports==1&&a.Position.x==20,"rescue succeeds through "+mode);
            check(a.Stuck.SpawnIslandRescued&&s.SpawnSearches==0,"completed search removed: "+mode);
            check(s._waypointSystem.CacheClears==1&&a.Squad.Generated==1,"existing squad reset retained: "+mode);
            var expected=mode is "second-human" or "sampled-human" ? "human" : "bot";
            check(Log.Lines.Any(l=>l.Contains("spawn-island reference: selected="+expected)),"selected reference reported: "+mode);
        }

        // The search shares the real queue with unrelated objective planning, not one budget per bot.
        {
            var(s,a,h,b,all)=Setup();NavMesh.PathResult=(p,q)=>NavMeshPathStatus.PathPartial;
            for(int i=2;i<=40;i++)s._waypointSystem.Cells[0,0].Waypoints.Add(new(){Id=i,Position=new(20+i,0,0)});
            var competitor=new CountingSearch();s._waypointSystem.ScheduleFrameSearch(competitor);
            var bots=Enumerable.Range(0,8).Select(i=>Bot(0,20+i,"Stranded"+i)).ToArray();
            all.AddRange(bots);var seen=0;
            for(int frame=0;frame<12;frame++)
            {
                Time.frameCount++;var before=NavMesh.PathCalls;var competitorBefore=competitor.Steps;
                foreach(var bot in bots)s.FindSpawnSlice(bot,all,out _,out _);
                var spent=NavMesh.PathCalls-before+competitor.Steps-competitorBefore;
                check(spent<=4,"eight searches and objective work share four steps per frame");
                var repeated=NavMesh.PathCalls;
                foreach(var bot in bots)s.FindSpawnSlice(bot,all,out _,out _);
                check(NavMesh.PathCalls==repeated,"same frame cannot refill path budget");
                seen+=spent;
            }
            check(seen>0&&competitor.Steps>0,"shared queue makes progress on competing work");
            foreach(var bot in bots)bot.IsActive=false;
            s.SpawnTick(a,all);
            check(s.SpawnSearches<=1,"inactive searches pruned without retaining dead owners");
        }

        foreach(var refusal in new[]{"all-partial","all-invalid","all-offmesh","same-squad","dead-reference","wrong-floor","range","recent","visible","near-human","occupied","unsupported","danger"})
        {
            var(s,a,h,b,all)=Setup();
            if(refusal=="all-partial")NavMesh.PathResult=(p,q)=>NavMeshPathStatus.PathPartial;
            if(refusal=="all-invalid")NavMesh.PathResult=(p,q)=>NavMeshPathStatus.PathInvalid;
            if(refusal=="all-offmesh")NavMesh.Sample=(p,r)=>MathF.Abs(p.x)>=100?null:p;
            if(refusal=="same-squad")b.Squad.Id=a.Squad.Id;
            if(refusal=="dead-reference")b.Player.HealthController.IsAlive=false;
            if(refusal=="wrong-floor")s._waypointSystem.Cells[0,0].Waypoints[0].Position=new(20,4,0);
            if(refusal=="range")s._waypointSystem.Cells[0,0].Waypoints[0].Position=new(90,0,0);
            if(refusal=="recent")a.Stuck.Recovery.RecordLocalRescue(new(20,0,0),a.Position);
            if(refusal=="visible")Physics.Blocked=false;
            if(refusal=="near-human")h.Bot.Position=new(26,0,0);
            if(refusal=="occupied")all.Add(Bot(22,4,"Occupant"));
            if(refusal=="unsupported")BotGroundPlacement.Supported=p=>false;
            if(refusal=="danger")DangerZones.Contains=p=>p.x==20;
            // Direct batch also tests refusal when no live external reference can start the watchdog.
            bool pending;
            var found=false;
            do {Time.frameCount++;found=s.FindSpawnSlice(a,all,out _,out pending);}while(pending);
            if(refusal=="unsupported")
            {
                check(found,"path success alone does not certify physical ground");
                Finish(s,a,all);
            }
            else check(!found,"unsafe/unconnected landing refused: "+refusal);
            check(a.Player.Teleports==0,"no unsafe teleport: "+refusal);
        }

        // Interrupt an unfinished batch or change live safety after the last successful path query.
        foreach(var change in new[]{"combat","under-fire","dead","inactive","body-busy","ghost-fight","looting","extracting","moved","upstairs","timeout","source-visible","destination-visible","occupied","reference-died","reference-moved"})
        {
            var(s,a,h,b,all)=Setup();
            var occupant=Bot(150,4,"New occupant");all.Add(occupant);
            NavMesh.PathResult=(p,q)=>
            {
                if(p.x!=100||q.x!=20)return NavMeshPathStatus.PathPartial;
                switch(change)
                {
                    case "combat":a.Bot.Memory.GoalEnemy=new();break;
                    case "under-fire":a.Bot.Memory.IsUnderFire=true;break;
                    case "dead":a.Bot.IsDead=true;break;
                    case "inactive":a.IsActive=false;break;
                    case "body-busy":a.Player.Busy=true;break;
                    case "ghost-fight":a.Squad.GhostFightUntil=Time.time+10;break;
                    case "looting":a.Objective.Status=ObjectiveStatus.Looting;break;
                    case "extracting":a.Objective.Status=ObjectiveStatus.Extracting;break;
                    case "moved":a.Bot.Position=new(2,0,0);break;
                    case "upstairs":a.Bot.Position=new(0,.8f,0);break;
                    case "timeout":Time.time+=11;break;
                    case "source-visible":MovementSystem.SourceSafe=false;break;
                    case "destination-visible":Physics.Blocked=false;break;
                    case "occupied":occupant.Bot.Position=new(20,0,0);break;
                    case "reference-died":b.Player.HealthController.IsAlive=false;break;
                    // Movement within the query is artificial, so change after completion below instead.
                }
                return NavMeshPathStatus.PathComplete;
            };
            if(change=="reference-moved")
            {
                // Consume the queue budget first to leave the request pending, then complete it
                // without consuming the result through the movement watchdog.
                var blocker=new CountingSearch();s._waypointSystem.ScheduleFrameSearch(blocker);
                s._waypointSystem.PumpFrameSearches();
                s.SpawnTick(a,all);
                for(int i=0;i<10;i++){Time.frameCount++;s._waypointSystem.PumpFrameSearches();}
                b.Bot.Position=new(110,0,0);
                Time.frameCount++;s.SpawnTick(a,all);
            }
            else Finish(s,a,all);
            check(a.Player.Teleports==0,"stale result cannot relocate after "+change);
        }
        Setup();
    }
    sealed class CountingSearch:IFrameSearch
    {
        internal int Steps;
        public bool Step(){Steps++;return true;}
    }
}
