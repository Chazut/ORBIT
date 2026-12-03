using Comfort.Common;
using EFT;
using Orbit;
using Orbit.Entities;
using Orbit.Helpers;
using Orbit.Navigation;
using Orbit.Settings;
using Orbit.Systems;
using UnityEngine;
using UnityEngine.AI;

internal static class DestinationTests
{
    static int checks;
    static void Check(bool value, string message) { checks++; if (!value) throw new Exception(message); }
    static void Reset()
    {
        Time.time=1; Time.frameCount=0; Singleton<AbstractGame>.Instance=new();
        ServerConfig.Rush=new(); ServerConfig.Rush.Average.Chance=1;
        NavMesh.Reachable=NavMesh.SampleOk=true; NavMesh.SampleOffset=default;
        NavMesh.SampleQuery=null; NavMesh.PathQuery=null; NavMesh.Result=null; NavMesh.Route=null; NavMesh.Calls=0;
        Log.InfoEnabled=true; Log.Messages.Clear();
    }
    internal static void Run()
    {
        foreach (var failure in new[]{"no-sample", "floor", "outside-target"})
        foreach (var expansion in new[]{0,1,2})
        {
            Reset(); var sampled=0; var search=new OperationRouteSearch();
            NavMesh.SampleQuery=(p,r)=>{sampled++; return failure switch {
                "floor" => (true,new(p.x,-41,p.z)), "outside-target" => (true,new(p.x+10,p.y,p.z)), _ => (false,p) };};
            var slices=0;
            do {
                var before=sampled;
                Check(!search.Find(new(-300,-41,100),new(-226.9322f,-5.083f,165.04088f),out _,out _,expansion,
                    floorAware:true,requireLocalDestination:true),"bad destination gives no approach");
                Check(sampled-before<=3,"sample budget respected");
                Check(++slices<10,"malformed target search bounded");
            } while(search.Pending);
            Check(search.InvalidDestination && sampled==20 && NavMesh.Calls==0,"reject after twenty local samples, no distant path work");
            Check(search.Diagnostics.Contains(failure+":20") && search.Diagnostics.Contains("invalidDestination=True"),"precise rejection reason");
            search.Reset();
            Check(!search.InvalidDestination && search.LocalDestinations==0,"reset clears verdict");
            NavMesh.SampleQuery=(p,r)=>(true,new(p.x,-41,p.z));
            Check(search.Find(new(-300,-41,100),new(-226.9322f,-40.985f,163.2f),out _,out var final,requireLocalDestination:true)&&final,"corrected ground point accepted");
        }
        // No direct route to the upper floor: retain staged stairs/detours.
        Reset();
        NavMesh.SampleQuery=(p,r)=>Math.Abs(p.y-10)<3 ? (true,new(p.x,10,p.z)) : (true,new(p.x,0,p.z));
        NavMesh.PathQuery=(a,b,p)=>{p.status=b.y>5?NavMeshPathStatus.PathPartial:NavMeshPathStatus.PathComplete;p.corners=[a,b.y>5?new(20,0,0):b];return true;};
        var upstairs=new OperationRouteSearch();bool found;bool done;int calls=0;
        do {found=upstairs.Find(new(),new(100,10,0),out _,out done,floorAware:true,requireLocalDestination:true);Check(++calls<100,"upstairs search bounded");} while(upstairs.Pending);
        Check(found&&!done&&!upstairs.InvalidDestination&&upstairs.LocalDestinations>0,"valid upstairs can use partial approach");
        // Other route consumers retain their existing local/door semantics.
        Reset();var count=0;
        NavMesh.SampleQuery=(p,r)=>{count++;return (false,p);};
        var legacy=new OperationRouteSearch();
        do {legacy.Find(new(),new(100,0,0),out _,out _);}while(legacy.Pending);
        Check(count==23&&!legacy.InvalidDestination,"opt-in guard preserves other consumers");

        foreach(var mode in new[]{"Search","Camp","Loot","CampThenLoot"}) foreach(var ghost in new[]{false,true})
        {
            Reset();var w=new WaypointSystem();var point=new RushPoint{Id="energy",Name="EnergyBoxCamp",Kind="Custom",CustomMode=mode,
                X=-226.9322f,Y=-5.083f,Z=165.04088f,Radius=3,CampSeconds=400};
            w.Setup([point],"Shoreline");var s=new Squad();
            s.Members.Add(new(){Squad=s,IsDormant=ghost,Position=new(-300,-41,100)});
            s.MainObjectives=[w.RollRushMain(s)];var plan=s.MainObjectives[0].Rush;
            NavMesh.SampleQuery=(p,r)=>(Math.Abs(p.y+41)<=r,new(p.x,-41,p.z));
            for(int i=0;i<100&&!plan.Main.Completed;i++) {Time.time+=.2f;Time.frameCount++;w.TickRush(s,false);w.PumpWork();}
            Check(plan.Main.Completed&&Time.time<10,"bad "+mode+" finishes promptly ghost="+ghost);
            Check(plan.Status=="failed: no NavMesh near configured point","failure visible in telemetry");
            Check(plan.Snapshot()[0].State=="skipped: no NavMesh near configured point","per-point state retained");
            Check(s.Leader.Objective.Location==null,"no stale movement order");
            Check(Log.Messages.Count(m=>m.Contains("RUSH TARGET REJECTED:"))==1,"one bounded diagnostic per target");
            Check(Log.Messages.Any(m=>m.Contains("id=energy mode="+mode)&&m.Contains("no-sample:20")),"identity and geometry diagnostic");
            foreach(var message in Log.Messages) Console.WriteLine(message);
        }
        // Even a retained plan cannot perform its geometry work while paused by combat.
        Reset();var ww=new WaypointSystem();var bad=new RushPoint{Id="bad",Name="bad",Kind="Custom",CustomMode="Camp",X=100,Y=35};
        ww.Setup([bad]);var ss=new Squad();ss.Members.Add(new(){Squad=ss});ss.MainObjectives=[ww.RollRushMain(ss)];int samples=0;
        NavMesh.SampleQuery=(p,r)=>{samples++;return (false,p);};
        for(int i=0;i<30;i++){Time.time+=.2f;Time.frameCount++;ww.TickRush(ss,true);ww.PumpWork();}
        Check(samples==0&&!ss.MainObjectives[0].Completed,"combat pauses validation without failure");
        Console.WriteLine($"PASS {checks} destination checks");
    }
}
