using Orbit.Entities;
using Orbit.Helpers;
using Orbit.Navigation;
using Orbit.Systems;
using Orbit.Sain;
using UnityEngine;
using UnityEngine.AI;
using System.Reflection;

internal static class Raid267Tests
{
    static int count;
    static void Check(bool value,string message) { count++; if(!value) throw new Exception(message); }
    internal static void Run()
    {
        Time.time=1;Time.frameCount=100;
        ServerConfig.MainObjectives=new();ServerConfig.PlayerScav=new();ServerConfig.Rush=new(){Enabled=false};
        ServerConfig.MultiStep=new(){Enabled=false};ServerConfig.Ambush=new(){Enabled=false};
        var w=new WaypointSystem();w.Setup([]);
        var s=new Squad{Personality=new(){MainCount=3,MainMixQuestWeight=1,MainMixKillsWeight=0}};
        s.Members.Add(new(){Squad=s});
        for(int i=0;i<102;i++)w.Add(new(i,WaypointCategory.Quest,"Quest"+i,new(110+i/2,0,100),1,new(),new(),null));
        NavMesh.Reachable=false;
        w.QueueMainObjectives(s);
        Check(w.MainObjectivesPending(s)&&w.QuestQueries==0,"creation defers all quest route queries");
        for(int i=0;i<120&&w.MainObjectivesPending(s);i++)
        {
            Time.frameCount++;var before=w.QuestQueries;w.PumpWork();w.PumpWork();
            Check(w.QuestQueries-before<=2,"102 candidates never produce more than two paths per frame");
        }
        Check(!w.MainObjectivesPending(s)&&w.QuestQueries==51,"duplicate positions are queried once, even across repeated rolls");
        Check(s.MainObjectives.Count>0&&s.MainObjectives.All(m=>m.Type!=MainObjectiveType.Quest),"unreachable quests fall back to other mains");
        var old=s.MainObjectives;w.QueueMainObjectives(s);w.CancelMainGeneration(s);Time.frameCount++;w.PumpWork();
        Check(ReferenceEquals(old,s.MainObjectives),"cancelled work cannot overwrite main objectives");
        w.QueueMainObjectives(s);s.ExtractRequested=true;Time.frameCount++;w.PumpWork();
        Check(!w.MainObjectivesPending(s)&&ReferenceEquals(old,s.MainObjectives),"extraction cancels queued generation");
        s.ExtractRequested=false;NavMesh.Reachable=true;w.QueueMainObjectives(s);
        var other=new Squad{Id=s.Id,Personality=s.Personality};other.Members.Add(new(){Squad=other});w.QueueMainObjectives(other);
        w.CancelMainGeneration(s);
        for(int i=0;i<120&&w.MainObjectivesPending(other);i++){Time.frameCount++;w.PumpWork();}
        Check(other.MainObjectives.Any(m=>m.Type==MainObjectiveType.Quest),"recycled squad ID does not cancel new squad work");

        // Customs, 20 December. Nine PMC squads used to scan all 193 positions
        // each, even though only seven rolled a quest and two needed no route.
        var customs = new WaypointSystem();
        customs.Setup([]);
        for(int i=0;i<241;i++)
            customs.Add(new(i,WaypointCategory.Quest,"Customs"+i,new(105+i%193,0,100),1,new(),new(),null));
        var squads = new List<Squad>();
        for(int i=0;i<9;i++)
        {
            var pmc = new Squad { Id=i, Personality=new() { MainCount=1, MainMixQuestWeight=i<7?1:0,
                MainMixKillsWeight=0, MainMixLootValueWeight=i<7?0:1 } };
            pmc.Members.Add(new() { Squad=pmc });
            squads.Add(pmc);
            customs.QueueMainObjectives(pmc);
        }
        int frames=0;
        while(squads.Any(customs.MainObjectivesPending) && frames<20)
        {
            Time.frameCount++;
            int before = customs.QuestQueries;
            customs.PumpWork();
            Check(customs.QuestQueries-before <= 2,"Customs queue respects the shared path budget");
            frames++;
        }
        Check(!squads.Any(customs.MainObjectivesPending) && customs.QuestQueries==7,
            "only seven paths for seven reachable draws, none for loot-only squads");
        Check(squads.Take(7).All(bot=>bot.MainObjectives.Single().Type==MainObjectiveType.Quest)
            && squads.Skip(7).All(bot=>bot.MainObjectives.Single().Type==MainObjectiveType.LootValue),
            "all nine squads receive their requested main objective");
        Console.WriteLine($"Customs with first choices reachable: {customs.QuestQueries} route checks in {frames} frames.");

        // Give every squad a different set of reachable positions and make
        // most of the routes fail. A different spawn cannot reuse a path.
        customs.QuestRoute = (from,to) => (int)(to.x - from.x) % 13 == 0;
        customs.QuestQueries=0;
        foreach(var pmc in squads)
        {
            pmc.SpawnPosition = new(100+pmc.Id,0,100);
            pmc.MainObjectives = null;
            customs.QueueMainObjectives(pmc);
        }
        frames=0;
        while(squads.Any(customs.MainObjectivesPending) && frames<110)
        {
            Time.frameCount++;
            int before = customs.QuestQueries;
            customs.PumpWork();
            Check(customs.QuestQueries-before <= 2,"failed Customs paths respect the shared frame budget");
            frames++;
        }
        Check(!squads.Any(customs.MainObjectivesPending) && customs.QuestQueries>7 && customs.QuestQueries<=7*13,
            "sparse spawns retry only until their first accessible quest point");
        foreach(var bot in squads.Take(7))
        {
            var main = bot.MainObjectives.Single();
            Check(main.Type==MainObjectiveType.Quest && customs.QuestRoute(bot.SpawnPosition, main.Position),
                "each selected quest must be reachable from this squad's spawn");
        }
        Console.WriteLine($"Customs with sparse routes: {customs.QuestQueries} route checks in {frames} frames.");

        var progress=new OperationProgress();progress.Observe(new(0,0,0),new(0,20,0),0);
        Check(!progress.SniperStalled(29),"ordinary approach gets time to find stairs");
        progress.ReachedLeg();progress.ReachedLeg();progress.ReachedLeg();
        Check(progress.SniperStalled(30)&&!progress.Stalled(30),"sniper loops detected sooner without changing extraction policy");
        progress.Observe(new(5,5,0),new(0,20,0),31);
        Check(!progress.SniperStalled(45),"real climbing resets sniper stall detection");

        foreach(bool recorded in new[]{false,true})
        {
            Time.time=1;Time.frameCount++;ServerConfig.Rush=new(){TravelTimeout=1800};
            NavMesh.SampleQuery=(p,r)=>(true,p);NavMesh.PathQuery=null;NavMesh.Reachable=true;NavMesh.SampleOk=true;
            NavMesh.Result=null;NavMesh.Route=null;Physics.Blocked=Physics.Roof=false;Physics.BlockQuery=null;Physics.DetailedQuery=null;
            s=new();s.Members.Add(new(){Squad=s,Position=new(-232.02f,2.09f,-102.06f)});s.Leader.Player.HandsController.Item=new();
            w=new(){RecordedMap="shoreline"};w.Setup([]);
            var plan=new SniperPlan(new(){Id=recorded?"73fd948d52b149b8a0dad648ae5f5b23":"broken-addon",Name="Test roof",Kind="Sniper",X=-233,Y=15,Z=-85,WatchDistance=100,WatchArc=360},new(){SniperHoldMin=60,SniperHoldMax=60});
            var main=new MainObjective();
            void Tick(bool combat=false){Time.time+=1;Time.frameCount++;plan.Tick(s,w,main,combat);w.PumpWork();}
            Tick();
            for(int i=0;i<1500;i++)Tick(true);
            Check(!main.Completed,"combat does not spend approach budget");
            for(int i=0;i<900&&!main.Completed;i++)Tick();
            Check(main.Completed,"unreachable "+(recorded?"recorded":"custom")+" site is bounded even with 1800s setting");
            Check(s.Leader.Objective.Location==null,"expiry releases member order");
            if(recorded)Check(Orbit.Log.Messages.Any(m=>m.Contains("SNIPER FALLBACK:")),"default site tries its recorded rescue before expiry");
        }
        ServerConfig.Rush=new();ServerConfig.Ambush=new();ServerConfig.MainObjectives=new();ServerConfig.MultiStep=new(){Enabled=false};
        NavMesh.SampleQuery=null;NavMesh.PathQuery=null;NavMesh.Reachable=true;
        Console.WriteLine($"PASS {count} raid267 generation and bounded sniper checks");
    }
}
