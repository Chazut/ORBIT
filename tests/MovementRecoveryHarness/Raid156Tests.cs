using Orbit.Entities;
using Orbit.Navigation;
using Orbit.Systems;
using UnityEngine;
using UnityEngine.AI;

static class Raid156Tests
{
    static Agent Bot(Vector3 position, int group=1)
    {
        var bot=new EFT.BotOwner{Position=position};bot.Mover=new(){_owner=bot};
        return new(){Bot=bot,Player=new(){Owner=bot},IsActive=true,IsDormant=true,Squad=new(){Id=group}};
    }
    static void Reset()
    {
        Time.time=0;Physics.Blocked=true;MovementSystem.SourceSafe=true;
        NavMesh.Calls=NavMesh.PathCalls=0;NavMesh.PathResult=null;
        NavMesh.PathStatus=NavMeshPathStatus.PathPartial;
        BotGroundPlacement.Supported=p=>true;DangerZones.Contains=p=>false;
    }
    internal static void Run(Action<bool,string> check, bool upstairsOnly=false)
    {
        foreach(var ghost in upstairsOnly?Array.Empty<bool>():new[]{true,false})
        {
            Reset();
            var origin=new Vector3(-192.78f,3.46f,328.64f);
            var kiki=Bot(origin);kiki.IsDormant=ghost;kiki.Squad.ExtractRequested=true;
            var goal=kiki.Objective.Location;goal.Category=WaypointCategory.Exfil;goal.ExfilInteriorPosition=new(-44.47f,9.64f,-72.32f);
            goal.Position=goal.ExfilInteriorPosition.Value;
            var reference=Bot(new(-120,2.46f,300),2);
            var system=new MovementSystem();system.SetAgents(new(){kiki,reference});
            system._waypointSystem.Cells[0,0].Waypoints.Add(new(){Id=10,Position=new(-180.9f,2.8f,267.62f)});
            system._humanPlayers.Add(reference.Player);
            NavMesh.Sample=(p,r)=>p;
            // The final exit has a broken route. An actual close point across the wall connects to
            // the sampled external reference, independent of POI presence on this road.
            NavMesh.PathResult=(a,b)=>b.y<5 && a.x>origin.x+2.5f
                ? NavMeshPathStatus.PathComplete : NavMeshPathStatus.PathPartial;
            kiki.Stuck.SpawnIslandSeenAt=1;kiki.Stuck.SpawnIslandPos=origin;
            kiki.Stuck.SpawnProgress.Observe(origin,1);kiki.Stuck.SpawnIslandDisconnectedSince=20;
            kiki.Stuck.SpawnIslandWaypointCursor=260;
            for(var t=31f;t<36f && kiki.Player.Teleports==0;t+=.25f)
            {Time.time=t;system.Spawn(kiki,new(){kiki,reference});}
            check(kiki.Player.Teleports==1,"Kiki: local escape succeeds despite partial final extraction path");
            check(Vector3.Distance(origin,kiki.Position)<5,"Kiki: choose road within5m before62m POI");
            check(system._waypointSystem.ReachChecks==0,"nearby NavMesh must run before the distant waypoint fallback");
            check(kiki.Objective.Location==goal && kiki.Squad.ExtractRequested,"Kiki: keep selected extraction");
            check(system._moveJobs.Last().Job.Target.Equals(goal.ExfilInteriorPosition.Value),"Kiki: new route keeps underground/interior target");
            check(kiki.IsDormant==ghost,"recovery does not alter awake/Ghost state");
        }
        foreach(var noObjective in new[]{false,true})
        {
            Reset();var system=new MovementSystem();var squad=new Squad{ConsecutiveDispatchFailures=8};
            var all=new List<Agent>();
            for(int i=0;i<4;i++)
            {
                var a=Bot(new(195.84f,6.37f,182.07f));a.Squad=squad;
                a.Stuck.SpawnIslandRescued=true;
                a.Objective.Location.Position=new(400,6.37f,400);
                all.Add(a);squad.Members.Add(a);
            }
            var reference=Bot(new(180,1.5f,140),2);all.Add(reference);system.SetAgents(all);
            system._humanPlayers.Add(reference.Player);
            NavMesh.Sample=(p,r)=>MathF.Abs(p.y-6.37f)<=r?new(p.x,6.37f,p.z)
                :MathF.Abs(p.y-1.5f)<=r?new(p.x,1.5f,p.z):null;
            NavMesh.PathResult=(a,b)=>a.y<3 && b.y<3 ? NavMeshPathStatus.PathComplete : NavMeshPathStatus.PathPartial;
            for(var tick=0;tick<220;tick++)
            {
                Time.time=tick*.25f;
                foreach(var a in squad.Members)
                {
                    if(a.Player.Teleports>0)continue;
                    if(noObjective)a.Objective.Location=null;
                    a.Objective.Status=tick%80<4?ObjectiveStatus.Moving:tick%2==0?ObjectiveStatus.Failed:ObjectiveStatus.None;
                    system.Idle(a);
                }
            }
            check(squad.Members.All(a=>a.Player.Teleports==1),"rzambol4: persistent stall survives long null/failed dispatch gaps");
            check(squad.Members.All(a=>a.Position.y<3),"rzambol4: nearby supported lower floor available after upper-floor search fails");
            check(squad.Members.All(a=>Vector3.Distance(a.Position,new(195.84f,6.37f,182.07f))<10),"rzambol4: no distant squad relocation");
            check(squad.Members.All(a=>a.Stuck.SpawnIslandRescued),"post-spawn rescue works independently of resolved spawn flag");
        }
        if(upstairsOnly)return;
        {
            Reset();var system=new MovementSystem();var bot=Bot(default);var reference=Bot(new(100,0,0),2);
            bot.Stuck.SpawnIslandSeenAt=1;bot.Stuck.SpawnProgress.Observe(default,1);bot.Stuck.SpawnIslandDisconnectedSince=20;
            var originQueries=0;NavMesh.Sample=(p,r)=>p;
            NavMesh.PathResult=(a,b)=>{if(a.Equals(default(Vector3)))originQueries++;return NavMeshPathStatus.PathPartial;};
            for(int i=0;i<4;i++){Time.time=31+i*.25f;system.Spawn(bot,new(){bot,reference});}
            check(!bot.Stuck.LocalEscape.Complete,"spawn nearby search can span several shared budget windows");
            check(originQueries==1,"pending spawn search does not repeat cross-map disconnection queries");
            check(system._waypointSystem.ReachChecks==0,"unfinished near search cannot fall through to distant POIs");
        }
        foreach(var trigger in new[]{"hard-stuck","invalid-ghost-path"})
        {
            Reset();var system=new MovementSystem();var bot=Bot(default);var reference=Bot(new(100,0,0),2);
            system.SetAgents(new(){bot,reference});system._humanPlayers.Add(reference.Player);
            bot.Squad.ExtractRequested=true;bot.Objective.Location.Category=WaypointCategory.Exfil;
            bot.Objective.Location.ExfilInteriorPosition=new(300,0,0);bot.Objective.Location.Position=new(200,0,0);
            NavMesh.Sample=(p,r)=>p;
            NavMesh.PathResult=(a,b)=>a.x>2.5f&&b.x==100?NavMeshPathStatus.PathComplete:NavMeshPathStatus.PathInvalid;
            var hard=new MovementSystem.HardStuckRemediation(system,system._humanPlayers);
            bot.Stuck.Hard.TeleportCount=3;bot.Stuck.Hard.LastTeleportPos=default;
            var invalid=new NavJob(default,new(300,0,0));invalid.Status=NavMeshPathStatus.PathInvalid;
            for(int i=0;i<60&&bot.Player.Teleports==0;i++)
            {Time.time=i*.25f;if(trigger=="hard-stuck")hard.Attempt(bot);else system.InvalidPath(bot,invalid);}
            check(bot.Player.Teleports==1&&Vector3.Distance(bot.Position,default)<5,"nearby road wins through actual "+trigger);
            check(bot.Squad.ExtractRequested&&system._moveJobs.Last().Job.Target.x==300,"same interior extraction preserved through "+trigger);
        }
        foreach(var reason in new[]{"unsupported","visible","danger","occupied","no-route"})
        {
            Reset();var system=new MovementSystem();var a=Bot(default);var reference=Bot(new(100,0,0),2);
            system._humanPlayers.Add(reference.Player);system.SetAgents(new(){a,reference});
            NavMesh.Sample=(p,r)=>p;NavMesh.PathStatus=NavMeshPathStatus.PathComplete;
            if(reason=="unsupported")BotGroundPlacement.Supported=p=>false;
            if(reason=="visible")Physics.Blocked=false;
            if(reason=="danger")DangerZones.Contains=p=>true;
            if(reason=="no-route")NavMesh.PathStatus=NavMeshPathStatus.PathPartial;
            if(reason=="occupied")
            {
                // Only one local surface exists, and another live bot occupies it.
                NavMesh.Sample=(p,r)=>p.x>50?p:Vector3.Distance(p,new(2,0,0))<=r?new(2,0,0):null;
                system.SetAgents(new(){a,reference,Bot(new(2,0,0),3)});
            }
            // Stop before the wider legacy recovery runs, testing every new nearby candidate.
            a.Stuck.IdleRescueSince=0;a.Stuck.IdleRescueIntent=true;a.Stuck.IdleRescueLastObservedAt=25;
            for(int i=0;i<40 && !a.Stuck.LocalEscape.Complete;i++)
            {Time.time=25+i*.25f;system.NearbyOnly(a);}
            check(a.Player.Teleports==0,"local candidate remains rejected: "+reason);
        }
        Reset();
        {
            var system=new MovementSystem();var bots=Enumerable.Range(0,20).Select(i=>Bot(new(i*20,0,0),i)).ToList();
            system.SetAgents(bots);NavMesh.Sample=(p,r)=>p;NavMesh.PathStatus=NavMeshPathStatus.PathPartial;
            Time.time=30;
            foreach(var bot in bots)system.NearbyOnly(bot);
            check(NavMesh.PathCalls<=32,"twenty simultaneous recoveries share a32-path budget");
            var before=NavMesh.PathCalls;
            foreach(var bot in bots)system.NearbyOnly(bot);
            check(NavMesh.PathCalls==before,"no extra path work until shared budget window advances");
            Time.time+=.25f;foreach(var bot in bots)system.NearbyOnly(bot);
            check(NavMesh.PathCalls<=64,"next window remains bounded");
        }
        Reset();
        foreach(var state in new[]{ObjectiveStatus.Finished,ObjectiveStatus.Looting,ObjectiveStatus.Extracting})
        {
            var bot=Bot(default);var system=new MovementSystem();bot.Squad.ConsecutiveDispatchFailures=100;
            bot.Objective.Status=state;NavMesh.Sample=(p,r)=>p;NavMesh.PathStatus=NavMeshPathStatus.PathComplete;
            for(int i=0;i<200;i++){Time.time=i*.25f;system.Idle(bot);}
            check(bot.Player.Teleports==0,"intentional work remains protected: "+state);
        }
        {
            Reset();var bot=Bot(default);var system=new MovementSystem();bot.Objective.Location=null;bot.Objective.Status=ObjectiveStatus.None;
            for(int i=0;i<200;i++){Time.time=i*.25f;system.Idle(bot);}
            check(bot.Player.Teleports==0&&!bot.Stuck.IdleRescueIntent,"no movement intent and no failed dispatch cannot invent a rescue");
        }
        Reset();
    }
}
