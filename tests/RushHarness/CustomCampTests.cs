using Comfort.Common;
using EFT;
using Orbit.Entities;
using Orbit.Helpers;
using Orbit.Navigation;
using Orbit.Settings;
using Orbit.Systems;
using UnityEngine;
using UnityEngine.AI;

internal static class CustomCampTests
{
    private static int checks;
    private static readonly List<string> diagnostics = new();
    private static void Check(bool ok, string message) { checks++; if (!ok) throw new Exception(message); }
    private static void Reset()
    {
        Time.time=1; Time.frameCount=0; Singleton<AbstractGame>.Instance=new();
        ServerConfig.Rush=new(); ServerConfig.Rush.Average.Chance=1;
        NavMesh.SampleOk=NavMesh.Reachable=true; NavMesh.SampleOffset=default;
        NavMesh.SampleQuery=null; NavMesh.PathQuery=null; NavMesh.Route=null; NavMesh.Result=null;
        Physics.Blocked=Physics.Roof=false; Physics.GeometryQuery=null;
        UnityEngine.Random.IntRange=null; UnityEngine.Random.value=0;
        var random=new System.Random(42);
        UnityEngine.Random.CircleQuery=()=> { var a=random.NextDouble()*Math.PI*2; var r=Math.Sqrt(random.NextDouble()); return new((float)(Math.Cos(a)*r),(float)(Math.Sin(a)*r)); };
        diagnostics.AddRange(Orbit.Log.Messages);
        Orbit.Log.Messages.Clear();
    }
    private static CoverPoint? Pick(WaypointSystem w, Agent a, RushPoint site, List<Vector3> occupied=null)
    {
        CoverPoint? found=null; int steps=0;
        using var search=w.SearchCustomCamp(a,site,occupied??new()).GetEnumerator();
        while (true)
        {
            var paths=NavMesh.Calls;
            var more=search.MoveNext();
            Check(NavMesh.Calls-paths<=1,"at most one path query per search slice");
            Check(++steps<500,"bounded search ends");
            if(!more)break;
            if(search.Current.HasValue){found=search.Current;break;}
        }
        return found;
    }
    private static (Squad s,WaypointSystem w,RushPoint p,RushPlan r) Setup(bool ghost=false, string mode="Camp", int count=1)
    {
        Reset(); var s=new Squad();
        for(int i=0;i<count;i++)s.Members.Add(new(){Id=i,Squad=s,IsDormant=ghost});
        var p=new RushPoint{Id="camp",Name="Custom camp",Kind="Custom",CustomMode=mode,X=40,Radius=12,CampSeconds=3,LootSeconds=5};
        var w=new WaypointSystem();w.Setup([p]);s.MainObjectives=[w.RollRushMain(s)];
        return(s,w,p,s.MainObjectives[0].Rush);
    }
    private static void Tick(Squad s,WaypointSystem w,bool move=true,bool combat=false)
    {
        Time.time+=.1f;Time.frameCount++;
        var paths=NavMesh.Calls;w.TickRush(s,combat);w.PumpWork();
        Check(NavMesh.Calls-paths<=1,"custom camp shares the existing work budget");
        if(move && !combat) foreach(var a in s.Members)if(a.Objective.Location is {} target && a.IsActive && !a.Bot.IsDead)
        {a.Position=target.Position;a.Objective.Status=ObjectiveStatus.Finished;}
    }
    private static void Until(Squad s,WaypointSystem w,Func<bool> condition)
    { for(int i=0;i<1500&&!condition();i++)Tick(s,w); Check(condition(),"expected custom camp phase reached"); }
    internal static void Run()
    {
        var(s,w,p,r)=Setup();var a=s.Leader;
        w.TestShiftCovers=[new(new(43,0,0),new(1,0,0),CoverCategory.Soft,CoverLevel.Sit),
            new(new(45,0,0),new(0,0,1),CoverCategory.Hard,CoverLevel.Sit)];
        Check(Pick(w,a,p)?.Position==new Vector3(45,0,0),"native hard cover preferred to foliage and center");
        NavMesh.Result=target=>target.x==45?NavMeshPathStatus.PathPartial:NavMeshPathStatus.PathComplete;
        Check(Pick(w,a,p)?.Position==new Vector3(43,0,0),"reachable soft cover beats disconnected hard cover");
        NavMesh.Result=null;
        Check(Pick(w,a,p,[new(45,0,0)])?.Position==new Vector3(43,0,0),"squad member spacing excludes occupied cover");
        a.Position=new(-200,0,0);
        Check(Pick(w,a,p)?.Position==new Vector3(45,0,0),"a trailing member can reach cover without an artificial distance rejection");

        foreach(var failure in new[]{"outside radius","other floor","mesh drift","excessive route"})
        {
            (s,w,p,r)=Setup();a=s.Leader;
            var bad=failure=="outside radius"?new Vector3(70,0,0):failure=="other floor"?new Vector3(45,4,0):new Vector3(45,0,0);
            w.TestShiftCovers=[new(bad,new(1,0,0),CoverCategory.Hard,CoverLevel.Sit)];
            if(failure=="mesh drift")NavMesh.SampleQuery=(point,range)=>(true,point.x==45?point+new Vector3(30,0,0):point);
            if(failure=="excessive route")NavMesh.Route=target=>target.x==45?[default,new(900,0,0),target]:[default,target];
            var chosen=Pick(w,a,p);
            Check(chosen.HasValue && chosen.Value.Category==CoverCategory.None,"invalid cover uses random fallback: "+failure);
            Check(Math.Abs(chosen.Value.Position.y-p.Y)<=2 && (chosen.Value.Position-new Vector3(p.X,p.Y,p.Z)).sqrMagnitude<=p.Radius*p.Radius,"fallback remains inside authored zone and floor");
            Check(chosen.Value.Position!=new Vector3(p.X,p.Y,p.Z),"fallback is not forced to the center");
        }
        (s,w,p,r)=Setup();w.HaveCover=false;
        Physics.GeometryQuery=(origin,direction)=>(true,new RaycastHit{point=origin+direction*3,normal=direction*-1,collider=new(){gameObject=new(){layer=0}}});
        Check(Pick(w,s.Leader,p)?.Category==CoverCategory.Hard,"physical wall or door shelter works without baked cover");
        Check(Orbit.Log.Messages.Any(l=>l.Contains("source=geometry")),"physical shelter has explicit diagnostics");
        Physics.GeometryQuery=null;NavMesh.Reachable=false;
        Check(!Pick(w,s.Leader,p).HasValue,"no reachable fallback never invents a position");

        foreach(var ghost in new[]{false,true}) foreach(var mode in new[]{"Camp","CampThenLoot"})
        {
            (s,w,p,r)=Setup(ghost,mode,3); w.HaveCover=false;
            Until(s,w,()=>r.Status=="camping");
            var orders=s.Members.Select(x=>x.Objective.Location).ToArray();
            Check(orders.Select(x=>x.Position).Distinct().Count()==3,"all members get distinct random points");
            Check(orders.All(x=>x.Position!=new Vector3(p.X,p.Y,p.Z)),"no forced center camp");
            var coverQueries=w.CoverQueries;var paths=NavMesh.Calls;
            for(int i=0;i<10;i++)Tick(s,w);
            Check(w.CoverQueries==coverQueries && NavMesh.Calls==paths,"holding reuses stable positions without rescanning");
            Check(s.Members.Select(x=>x.Objective.Location).SequenceEqual(orders),"no camp position jitter");
            for(int i=0;i<50;i++)Tick(s,w,combat:true);
            Check(!r.Main.Completed && s.Members.All(x=>x.Guard.CoverPoint==null),"combat clears cover and pauses duration");
            Until(s,w,()=>r.Status=="camping");
            Check(!r.Main.Completed,"combat time cannot complete camp");
            w.Exhausted=true;Until(s,w,()=>r.Main.Completed);
            Check(r.Status=="completed","camp and camp-then-loot finish in awake and Ghost modes");
        }
        (s,w,p,r)=Setup();w.TestShiftCovers=[new(new(47,0,0),new(1,0,0),CoverCategory.Hard,CoverLevel.Sit)];
        Until(s,w,()=>r.Status=="finding camp cover");
        for(int i=0;i<100;i++)Tick(s,w,move:false);
        Check(!r.Main.Completed && r.Status=="approaching camp cover","walking to cover is not counted as camp time");
        Until(s,w,()=>r.Status=="camping");
        var chosenOrder=s.Leader.Objective.Location;
        Tick(s,w,combat:true);w.TestShiftCovers=[new(new(33,0,0),new(1,0,0),CoverCategory.Hard,CoverLevel.Sit)];
        Until(s,w,()=>r.Status=="camping");
        Check(s.Leader.Objective.Location!=chosenOrder && s.Leader.Objective.Location.Position.x==33,"combat cancels stale search and orders");
        s.ExtractRequested=true;Tick(s,w);Check(r.Main.Completed&&s.Leader.Guard.CoverPoint==null,"extraction cancels camp cleanly");

        (s,w,p,r)=Setup(count:2);w.HaveCover=false;
        Until(s,w,()=>r.Status=="finding camp cover");
        var dead=s.Leader;dead.Bot.IsDead=true;
        Until(s,w,()=>r.Status=="camping");
        Check(dead.Guard.CoverPoint==null && s.Members[1].Guard.CoverPoint.HasValue,"actor loss cancels pending work and hands camp to a survivor");

        (s,w,p,r)=Setup();w.HaveCover=false;
        Until(s,w,()=>r.Status=="finding camp cover");
        s.ExtractRequested=true;Tick(s,w);
        for(int i=0;i<10;i++)Tick(s,w);
        Check(r.Main.Completed && s.Leader.Objective.Location==null && !Orbit.Log.Messages.Any(l=>l.StartsWith("RUSH CAMP:")),"cancelled pending search cannot issue late camp orders");

        (s,w,p,r)=Setup();
        w.TestShiftCovers=[new(new(47,0,0),new(1,0,0),CoverCategory.Hard,CoverLevel.Sit)];
        for(int retry=0;retry<3;retry++)
        {
            Until(s,w,()=>r.Status=="camping");
            s.Leader.Objective.Status=ObjectiveStatus.Failed;Tick(s,w);
        }
        Check(r.Main.Completed && r.Status.Contains("camp position unreachable"),"repeated movement failure stops after bounded retries");

        (s,w,p,r)=Setup();w.HaveCover=false;
        Until(s,w,()=>r.Status=="finding camp cover");
        NavMesh.Reachable=false;Until(s,w,()=>r.Main.Completed);
        Check(r.Status.Contains("no reachable camp position"),"unreachable area fails explicitly without fake success");
        System.IO.Directory.CreateDirectory("work/custom-camp-cover-20261028");
        diagnostics.AddRange(Orbit.Log.Messages);
        System.IO.File.WriteAllLines("work/custom-camp-cover-20261028/harness-log.txt",diagnostics);
        UnityEngine.Random.CircleQuery=null;Physics.GeometryQuery=null;NavMesh.Reachable=true;
        Console.WriteLine($"PASS {checks} custom camp cover checks");
    }
}
