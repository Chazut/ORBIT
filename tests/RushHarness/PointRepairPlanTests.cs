using Comfort.Common;
using EFT;
using EFT.Interactive;
using Orbit;
using Orbit.Entities;
using Orbit.Helpers;
using Orbit.Navigation;
using Orbit.Settings;
using Orbit.Systems;
using UnityEngine;
using UnityEngine.AI;

internal static class PointRepairPlanTests
{
    internal static void Run()
    {
        foreach (var ghost in new[] { false, true })
        foreach (var reachable in new[] { false, true })
            LibraryCamp(ghost, reachable);
        ReplayMap("Customs","bigmap",new(494.30374f,4.16f,106.07951f),"Loot",20);
        ReplayMap("HiddenHideoutCamp","Woods",new(-511.74313f,12.379f,-390.96237f),"Camp",9);
        foreach(var kind in new[]{"Spawn","Boss","Custom","Marked","Sniper"})
        foreach(var ghost in new[]{false,true})
        {
            Time.time=1;Time.frameCount=0;Singleton<AbstractGame>.Instance=new();
            ServerConfig.Rush=new();var cfg=ServerConfig.Rush;
            cfg.Average.Chance=1;cfg.Average.SpawnWeight=1;cfg.SpawnSectors=1;
            NavMesh.Reachable=NavMesh.SampleOk=true;NavMesh.SampleOffset=default;
            NavMesh.Result=null;NavMesh.PathQuery=null;NavMesh.Route=null;NavMesh.Calls=0;
            Physics.GeometryQuery=null;Physics.Blocked=Physics.Roof=Physics.SphereBlocked=false;
            NavMesh.SampleQuery=(p,r)=>(Math.Abs(p.y-12)<=r,new(p.x,12,p.z));
            Log.InfoEnabled=true;Log.Messages.Clear();
            var site=new RushPoint{Name=kind+" fixture",Id="authored",Kind=kind,X=210,Y=0,Z=0,
                Boss="bossSanitar",DoorId="door",LootX=214,LootY=0,LootZ=0,CustomMode="Loot",
                SearchSeconds=1,LootSeconds=2,Radius=5,WatchArc=90};
            var w=new WaypointSystem();w.Setup([site],kind=="Custom" ? "Woods" : "Shoreline");
            if(kind=="Marked")w.Door(new Door{transform=new(){position=new(210,12,0)}});
            var s=new Squad();s.Members.Add(new(){Squad=s,Position=new(kind=="Sniper"?190:0,12,0),IsDormant=ghost});
            s.Leader.Player.HandsController.Item=new(){WeapClass="assaultRifle",Sights=[new(){Zoom=4}]};
            s.Leader.GhostBestWeapon=s.Leader.Player.HandsController.Item;
            var main=w.RollRushMain(s) ?? throw new Exception("roll "+kind);s.MainObjectives=[main];
            bool held=false;
            for(int i=0;i<2000 && !main.Completed;i++)
            {
                Time.time+=.1f;Time.frameCount++;
                w.TickRush(s,false);w.PumpWork();
                if(s.Leader.Objective.Location is {} goal)
                { s.Leader.Position=goal.Position;s.Leader.Objective.Status=ObjectiveStatus.Finished; }
                if(main.Rush.Status=="holding"){held=true;break;}
            }
            var logs=Log.Messages.Where(l=>l.StartsWith("RUSH POINT REPAIR:")).ToList();
            if(!logs.Any(l=>l.Contains("state=corrected")) || site.Y!=0 || site.LootY!=0 ||
                !(kind=="Sniper" ? held : main.Completed && !main.Rush.Status.StartsWith("failed")) ||
                (kind=="Marked" && (!logs.Any(l=>l.Contains("part=interior state=corrected")) ||
                 !logs.Any(l=>l.Contains("part=approach state=corrected")))) ||
                (kind=="Custom" && Math.Abs(w.LastLootCenter.y-12)>.01f))
                throw new InvalidOperationException(kind+" ghost="+ghost+" "+main.Rush.Status+" "+string.Join(" / ",Log.Messages.TakeLast(25)));
            Console.WriteLine($"PASS {kind} ghost={ghost} state={main.Rush.Status} repairs={logs.Count}");
        }
    }
    private static void LibraryCamp(bool ghost, bool reachable)
    {
        var camp = new Vector3(78.84624f, 1.432f, -156.15479f);
        var spawn = new Vector3(647.48f, 1.80f, 48.37f);
        Time.time=1; Time.frameCount=0; Singleton<AbstractGame>.Instance=new();
        ServerConfig.Rush=new(); ServerConfig.Rush.Average.Chance=1;
        NavMesh.Reachable=NavMesh.SampleOk=true; NavMesh.Result=null; NavMesh.Route=null;
        Physics.GeometryQuery=null; Physics.Blocked=Physics.Roof=Physics.SphereBlocked=false;
        Log.InfoEnabled=true; Log.Messages.Clear();
        NavMesh.SampleQuery=(p, radius) =>
        {
            var y = Vector3.Distance(p,camp)<18 && Math.Abs(p.y-5.4f)<Math.Abs(p.y-camp.y) ? 5.4f : camp.y;
            return (Math.Abs(p.y-y)<=radius, new(p.x,y,p.z));
        };
        NavMesh.PathQuery=(a,b,path) =>
        {
            var complete=b.y<5.4f || reachable && Vector3.Distance(a,camp)<20;
            path.status=complete?NavMeshPathStatus.PathComplete:NavMeshPathStatus.PathPartial;
            path.corners=[a,complete?b:new(b.x,camp.y,b.z)];
            return true;
        };
        var site=new RushPoint { Id="library", Name="LibraryCamp", Kind="Custom", CustomMode="Camp",
            X=camp.x, Y=camp.y, Z=camp.z, Radius=10, FloorId="2nd-floor", CampSeconds=2 };
        var w=new WaypointSystem(); w.Setup([site], "bigmap");
        w.TestShiftCovers=[new(new(camp.x,5.4f,camp.z),new(1,0,0),CoverCategory.Hard,CoverLevel.Sit)];
        var squad=new Squad(); squad.Members.Add(new(){Id=1, Squad=squad,Position=spawn,IsDormant=ghost});
        var main=w.RollRushMain(squad); squad.MainObjectives=[main];
        var legs=new HashSet<Vector3>(); bool camped=false;
        for(int i=0;i<2200 && !main.Completed;i++)
        {
            Time.time+=.1f; Time.frameCount++; w.TickRush(squad,false); w.PumpWork();
            if(main.Rush.Status=="camping")
            {
                if(squad.Leader.Position.y<5.3f) throw new Exception("camping below the target floor");
                camped=true;
            }
            if(squad.Leader.Objective.Location is {} order)
            {
                if(order.Position.y<5.3f) legs.Add(order.Position);
                squad.Leader.Position=order.Position; squad.Leader.Objective.Status=ObjectiveStatus.Finished;
            }
        }
        if(legs.Count<2 || !main.Completed || camped!=reachable || (main.Rush.Status=="completed")!=reachable
            || !Log.Messages.Any(l=>l.Contains("state=leg reason=approaching disconnected destination")))
            throw new Exception($"LibraryCamp ghost={ghost} reachable={reachable} legs={legs.Count} status={main.Rush.Status} "+string.Join(" / ",Log.Messages.TakeLast(10)));
        Console.WriteLine($"PASS LibraryCamp ghost={ghost} reachable={reachable} legs={legs.Count} status={main.Rush.Status}");
    }
    private static void ReplayMap(string name,string map,Vector3 seed,string mode,float radius)
    {
        string file=name=="Customs" ? "work/authored-point-repair/customs-triangles.json" : "work/raid480-hidden-camp/local-navmesh.json";
        var triangles=System.Text.Json.JsonSerializer.Deserialize<float[][][]>(File.ReadAllText(file))!;
        var mesh=triangles.Select(tri=>tri.Select(v=>new System.Numerics.Vector3(v[0],v[1],v[2])).ToArray()).ToArray();
        Time.time=1; Time.frameCount=0; Singleton<AbstractGame>.Instance=new();
        ServerConfig.Rush=new(); ServerConfig.Rush.Average.Chance=1;
        NavMesh.Reachable=NavMesh.SampleOk=true; NavMesh.PathQuery=null; NavMesh.Route=null;NavMesh.Result=null;
        Physics.GeometryQuery=null;Physics.Blocked=Physics.SphereBlocked=Physics.Roof=false;
        Log.InfoEnabled=true;Log.Messages.Clear();
        var actorOrigin=new Vector3(seed.x-100,16,seed.z);
        NavMesh.SampleQuery=(p,r)=>
        {
            if(MathF.Abs(p.x-seed.x)>25 && MathF.Abs(p.y-16)<=r)return (true,new(p.x,16,p.z));
            var query=new System.Numerics.Vector3(p.x,p.y,p.z);
            var best=mesh.Select(tri=>Closest(query,tri[0],tri[1],tri[2])).MinBy(q=>System.Numerics.Vector3.DistanceSquared(q,query));
            return (System.Numerics.Vector3.Distance(best,query)<=r,new(best.X,best.Y,best.Z));
        };
        var site=new RushPoint{Id=name,Name=name,Kind="Custom",X=seed.x,Y=seed.y,Z=seed.z,Radius=radius,
            CustomMode=mode,CampSeconds=2,LootSeconds=2};
        var w=new WaypointSystem(); w.Setup([site],map);
        var squad=new Squad(); squad.Members.Add(new(){Squad=squad,Position=actorOrigin});
        var main=w.RollRushMain(squad); squad.MainObjectives=[main];
        for(int i=0;i<2300&&!main.Completed;i++)
        {
            Time.time+=.1f;Time.frameCount++;w.TickRush(squad,false);w.PumpWork();
            if(squad.Leader.Objective.Location is {} order){squad.Leader.Position=order.Position;squad.Leader.Objective.Status=ObjectiveStatus.Finished;}
        }
        var state=main.Rush.Snapshot()[0];
        if(main.Rush.Status!="completed" || state.Y<15 || state.Y>16.5f || site.Y!=seed.y ||
            Log.Messages.Count(l=>l.StartsWith("RUSH POINT REPAIR:")&&l.Contains("state=corrected"))!=1 ||
            mode=="Loot" && Math.Abs(w.LastLootCenter.y-state.Y)>.01f)
            throw new Exception(name+" "+main.Rush.Status+" "+string.Join(" / ",Log.Messages.TakeLast(8)));
        Console.WriteLine($"{name} {mode} completed on original map sample fixture: ({state.X:F3},{state.Y:F3},{state.Z:F3})");
    }

    private static System.Numerics.Vector3 Closest(System.Numerics.Vector3 p,System.Numerics.Vector3 a,System.Numerics.Vector3 b,System.Numerics.Vector3 c)
    {
        var ab=b-a;var ac=c-a;var ap=p-a;
        float aa=ab.LengthSquared(), bb=System.Numerics.Vector3.Dot(ab,ac), cc=ac.LengthSquared();
        float dd=System.Numerics.Vector3.Dot(ap,ab),ee=System.Numerics.Vector3.Dot(ap,ac),det=aa*cc-bb*bb;
        if(det>1e-8f){float s=(cc*dd-bb*ee)/det,t=(aa*ee-bb*dd)/det;if(s>=0&&t>=0&&s+t<=1)return a+s*ab+t*ac;}
        System.Numerics.Vector3 Edge(System.Numerics.Vector3 v,System.Numerics.Vector3 end)
        {var d=end-v;return v+d*Math.Clamp(System.Numerics.Vector3.Dot(p-v,d)/Math.Max(1e-12f,d.LengthSquared()),0,1);}
        return new[]{Edge(a,b),Edge(b,c),Edge(c,a)}.MinBy(q=>System.Numerics.Vector3.DistanceSquared(q,p));
    }
}
