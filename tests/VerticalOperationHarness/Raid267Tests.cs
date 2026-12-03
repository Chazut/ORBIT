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
