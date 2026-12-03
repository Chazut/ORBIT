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

internal static class CustomCampFloorTests
{
    static int checks;
    static readonly Vector3 Center = new(175.70857f,6.011f,186.71065f);
    static readonly Vector3 Landing = new(176.40001f,4.45f,186.90001f);
    static readonly Vector3 Cover = new(177.5f,5.86f,183f);
    static readonly List<string> Logs = new();
    static void Check(bool ok,string why) { checks++; if(!ok) throw new Exception(why); }
    static (Squad s,WaypointSystem w,RushPoint p,RushPlan r) Setup(string mode="Camp",bool ghost=false)
    {
        Logs.AddRange(Log.Messages); Log.Messages.Clear(); Log.InfoEnabled=true;
        Time.time=1;Time.frameCount=0;Singleton<AbstractGame>.Instance=new();
        ServerConfig.Rush=new();ServerConfig.Rush.Average.Chance=1;
        NavMesh.Reachable=NavMesh.SampleOk=true;NavMesh.SampleOffset=default;
        NavMesh.SampleQuery=null;NavMesh.PathQuery=null;NavMesh.Result=null;NavMesh.Route=null;NavMesh.Calls=0;
        Physics.GeometryQuery=null;Physics.Blocked=Physics.Roof=false;
        UnityEngine.Random.value=0;UnityEngine.Random.IntRange=null;UnityEngine.Random.CircleQuery=null;
        var p=new RushPoint {Id="marked-camp",Name="MarkedRoomCamp",Kind="Custom",CustomMode=mode,
            X=Center.x,Y=Center.y,Z=Center.z,FloorId="3rd-floor",Radius=9,CampSeconds=2,SearchSeconds=1,LootSeconds=2};
        var s=new Squad();s.Members.Add(new(){Id=1,Squad=s,Position=new(359.96f,11.31f,154.31f),IsDormant=ghost});
        var w=new WaypointSystem();w.Setup([p],"bigmap");w.Exhausted=false;
        w.TestShiftCovers=[new(Cover,new(1,0,0),CoverCategory.Hard,CoverLevel.Sit)];
        s.MainObjectives=[w.RollRushMain(s)];
        return(s,w,p,s.MainObjectives[0].Rush);
    }
    static (bool,Vector3) DormsMesh(Vector3 p,float radius)
    {
        if(p.x>200) return(true,p);
        var top=new Vector3(Math.Clamp(p.x,176.4f,183f),5.86f,Math.Clamp(p.z,178f,185.1f));
        var nearest=Vector3.Distance(p,top)<Vector3.Distance(p,Landing)?top:Landing;
        return(Vector3.Distance(p,nearest)<=radius,nearest);
    }
    static void Tick(Squad s,WaypointSystem w,bool move=true)
    {
        Time.time+=.1f;Time.frameCount++;var before=NavMesh.Calls;
        w.TickRush(s,false);w.PumpWork();
        Check(NavMesh.Calls-before<=3,"bounded route/cover work per frame");
        if(move)foreach(var a in s.Members)if(a.Objective.Location is {} target)
        {a.Position=target.Position;a.Objective.Status=ObjectiveStatus.Finished;}
    }
    static CoverPoint? Pick(Squad s,WaypointSystem w,RushPoint p)
    {
        using var it=w.SearchCustomCamp(s.Leader,p,new()).GetEnumerator();
        int steps=0;
        while(true)
        {
            var before=NavMesh.Calls;var more=it.MoveNext();
            Check(NavMesh.Calls-before<=1,"one path query per cover slice");
            Check(++steps<500,"cover search bounded");
            if(!more)return null;
            if(it.Current.HasValue)return it.Current;
        }
    }
    internal static void Run()
    {
        foreach(var mode in new[]{"Camp","CampThenLoot","Search","Loot"}) foreach(var ghost in new[]{false,true}) foreach(var autoFloor in new[]{false,true})
        {
            var(s,w,p,r)=Setup(mode,ghost);NavMesh.SampleQuery=DormsMesh;
            if(autoFloor)p.FloorId=null;
            bool camp=false,loot=false;
            for(int i=0;i<1500&&!r.Main.Completed;i++)
            {
                Tick(s,w);
                if(r.Status is "finding camp cover" or "camping" or "searching" or "looting area")
                    Check(s.Leader.Position.y>=5.7f,"Naisi: activity cannot begin on lower landing");
                if(s.Leader.Objective.Location is {} point)
                    Check(point.Position.y>=5.7f,"Naisi: final destination on authored third floor");
                if(r.Status=="camping") {camp=true;Check(s.Leader.Position==Cover,"camp uses cover, not center");}
                if(r.Status=="looting area") {loot=true;if(mode=="CampThenLoot")Check(camp,"camp happens before loot");}
            }
            Check(r.Main.Completed&&r.Status=="completed","upper-floor objective completes "+mode+" ghost="+ghost);
            if(mode is "Camp" or "CampThenLoot")Check(camp,"camp timer actually starts");
            if(mode is "Loot" or "CampThenLoot")Check(loot,"loot phase reached");
            Check(Log.Messages.Any(x=>x.Contains("RUSH CUSTOM APPROACH:")&&x.Contains("state=final")),"final floor diagnostic");
        }
        foreach(var mode in new[]{"Camp","CampThenLoot"})
        {
            var(s,w,p,r)=Setup(mode);var available=Center+new Vector3(6,-.151f,0);
            // Only a patch away from the center is navigable; it is still in the zone.
            NavMesh.SampleQuery=(v,d)=> { if(v.x>200)return(true,v); var hit=new Vector3(Math.Clamp(v.x,available.x-1,available.x+1),available.y,Math.Clamp(v.z,available.z-1,available.z+1)); return(Vector3.Distance(v,hit)<=d,hit); };
            w.TestShiftCovers=[new(available,new(1,0,0),CoverCategory.Hard,CoverLevel.Sit)];
            for(int i=0;i<1000&&!r.Main.Completed;i++)Tick(s,w);
            Check(r.Main.Completed&&r.Status=="completed","whole zone searched when center has no mesh "+mode+" status="+r.Status+" logs="+string.Join("\n",Log.Messages.TakeLast(5)));

            (s,w,p,r)=Setup(mode);NavMesh.SampleQuery=DormsMesh;
            for(int i=0;i<1000&&!r.Main.Completed;i++)
            {
                Tick(s,w,false);
                if(s.Leader.Objective.Location!=null){s.Leader.Position=Landing;s.Leader.Objective.Status=ObjectiveStatus.Finished;}
                Check(r.Status!="camping"&&r.Status!="looting area","false arrival cannot count camp or loot time");
            }
            Check(r.Main.Completed&&r.Status.Contains("arrival outside zone or floor"),"wrong-floor mover stops after bounded retries");
            Check(Log.Messages.Count(x=>x.Contains("RUSH CUSTOM APPROACH:")&&x.Contains("state=rejected"))==3,"one diagnostic per wrong-floor retry");
        }
        foreach(var mode in new[]{"Camp","CampThenLoot"}) foreach(var ghost in new[]{false,true})
        {
            var(s,w,p,r)=Setup(mode,ghost);NavMesh.SampleQuery=DormsMesh;
            for(int i=2;i<=3;i++)s.Members.Add(new(){Id=i,Squad=s,Position=s.Leader.Position,IsDormant=ghost});
            w.TestShiftCovers=[new(Cover,new(1,0,0),CoverCategory.Hard,CoverLevel.Sit),new(new(180,5.86f,183),new(1,0,0),CoverCategory.Hard,CoverLevel.Sit),new(new(180,5.86f,180),new(1,0,0),CoverCategory.Hard,CoverLevel.Sit)];
            bool camp=false;
            for(int i=0;i<1500&&!r.Main.Completed;i++)
            {
                Tick(s,w);
                if(r.Status!="camping")continue;
                camp=true;
                Check(s.Members.All(a=>a.Position.y>=5.7f),"whole squad on correct floor before hold");
                Check(s.Members.Select(a=>a.Position).Distinct().Count()==3,"three distinct upper-floor cover positions");
            }
            Check(camp&&r.Main.Completed&&r.Status=="completed","squad camp completes "+mode+" ghost="+ghost);
        }
        {
            var(s,w,p,r)=Setup();NavMesh.SampleQuery=DormsMesh;
            for(int i=0;i<1000&&r.Status!="camping";i++)Tick(s,w);
            Check(r.Status=="camping","wrong-floor recovery test reaches camp first");
            s.Leader.Position=Landing;s.Leader.Objective.Status=ObjectiveStatus.Finished;
            Tick(s,w,false);
            Check(r.Status=="returning to camp"&&!r.Main.Completed,"wrong-floor finished member cannot continue camping");
            Check(Log.Messages.Any(x=>x.Contains("state=rejected")&&x.Contains("camp member=")),"camp member rejection logged before resetting mover");
        }
        // A narrow current landing is a valid fallback even when distributed samples miss it.
        {
            var(s,w,p,r)=Setup();w.HaveCover=false;w.TestShiftCovers=[];s.Leader.Position=Cover;
            NavMesh.SampleQuery=(v,d)=>(Vector3.Distance(v,Cover)<=d,Cover);
            Check(Pick(s,w,p)?.Position==Cover,"reachable current post survives sparse mesh");
            Check(Log.Messages.Any(x=>x.Contains("source=random")),"fallback is explicit");
        }
        foreach(var failure in new[]{"floor","no-mesh","path-query","path-PathPartial","path-endpoint","path-too-long","source-mesh"})
        {
            var(s,w,p,r)=Setup();s.Leader.Position=Cover;
            NavMesh.SampleQuery=DormsMesh;
            if(failure=="floor")NavMesh.SampleQuery=(v,d)=>(true,new(v.x,4.45f,v.z));
            if(failure=="no-mesh")NavMesh.SampleQuery=(v,d)=>(false,v);
            if(failure=="source-mesh")NavMesh.SampleQuery=(v,d)=>v==Cover&&d==1.25f?(false,v):DormsMesh(v,d);
            if(failure.StartsWith("path"))NavMesh.PathQuery=(a,b,path)=>
            {
                path.status=failure=="path-PathPartial"?NavMeshPathStatus.PathPartial:NavMeshPathStatus.PathComplete;
                path.corners=failure=="path-endpoint"?[a,Landing]:failure=="path-too-long"?[a,new(900,5.86f,183),b]:[a,b];
                return failure!="path-query";
            };
            Check(!Pick(s,w,p).HasValue,"invalid post is not accepted: "+failure);
            Check(Log.Messages.Any(x=>x.Contains("RUSH CAMP SEARCH:")&&x.Contains("state=failed")&&x.Contains(failure)),"rejection diagnostic: "+failure);
        }
        // Standing origins above mesh and genuine stair detours are supported.
        {
            var(s,w,p,r)=Setup();s.Leader.Position=Landing;
            NavMesh.SampleQuery=DormsMesh;
            NavMesh.PathQuery=(a,b,path)=>{path.status=NavMeshPathStatus.PathComplete;path.corners=[a,new(200,4.45f,183),b];return true;};
            Check(Pick(s,w,p).HasValue,"nearby member below floor can walk a real stair detour");
            s.Leader.Position=Cover+Vector3.up*.8f;NavMesh.PathQuery=null;
            Check(Pick(s,w,p).HasValue,"source slightly above ground projected locally");
        }
        {
            var(s,w,p,r)=Setup();s.Leader.Position=Cover;NavMesh.SampleQuery=DormsMesh;
            Log.InfoEnabled=false;PerformanceJournal.Enabled=false;
            Check(Pick(s,w,p).HasValue,"quiet mode keeps cover selection functional");
            NavMesh.Reachable=false;
            Check(!Pick(s,w,p).HasValue,"quiet mode keeps path rejection functional");
            Check(!Log.Messages.Any(x=>x.StartsWith("RUSH CAMP")),"quiet plus perf OFF omits camp diagnostics");
            Log.InfoEnabled=true;PerformanceJournal.Enabled=true;
        }
        Logs.AddRange(Log.Messages);
        System.IO.Directory.CreateDirectory("work/custom-camp-floor");
        System.IO.File.WriteAllLines("work/custom-camp-floor/harness.log",Logs);
        Console.WriteLine($"PASS {checks} custom camp floor checks");
    }
}
