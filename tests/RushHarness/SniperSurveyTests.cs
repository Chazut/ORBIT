using Comfort.Common;
using EFT;
using Orbit;
using Orbit.Entities;
using Orbit.Helpers;
using Orbit.Navigation;
using Orbit.Settings;
using Orbit.Systems;
using Orbit.Zones;
using UnityEngine;
using UnityEngine.AI;
using System.Text.Json.Nodes;

static class SniperSurveyTests
{
    static int checks;
    static readonly List<string> evidence = new();
    static void Check(bool value, string why) { checks++; if (!value) throw new Exception(why); }
    static Vector3 Down(float angle=-5) => new(0, MathF.Sin(angle*MathF.PI/180), MathF.Cos(angle*MathF.PI/180));
    static RaycastHit Hit(Vector3 o,Vector3 d,float distance,Vector3 normal,string name="ground")
        => new(){point=o+d*distance,distance=distance,normal=normal,collider=new(){name=name,transform=new(){parent=new(){name="building"}},gameObject=new(){layer=12}}};
    static (bool,RaycastHit) Ground(Vector3 o,Vector3 d)
        => d.y<-.001f ? (true,Hit(o,d,-o.y/d.y,Vector3.up)) : (false,default);
    static void Reset()
    {
        evidence.AddRange(Log.Messages); Log.Messages.Clear(); Log.InfoEnabled=true; PerformanceJournal.Enabled=true;
        Time.time=10;Time.frameCount=0;Singleton<AbstractGame>.Instance=new();ServerConfig.Rush=new();SniperCombat.Clear();
        ServerConfig.Rush.Average.Chance=1;ServerConfig.Rush.Average.SniperHoldMin=ServerConfig.Rush.Average.SniperHoldMax=120;
        NavMesh.Reachable=NavMesh.SampleOk=true;NavMesh.SampleOffset=default;NavMesh.Route=null;NavMesh.PathQuery=null;NavMesh.SampleQuery=null;NavMesh.Result=null;NavMesh.Calls=0;
        Physics.GeometryQuery=null;Physics.Blocked=Physics.Roof=false;Physics.HitDistance=0;Physics.Calls=0;UnityEngine.Random.value=0;
    }
    static (Squad,WaypointSystem,MainObjective) Setup(bool ghost=false,RushPoint point=null)
    {
        var s=new Squad();s.Members.Add(new(){Squad=s,Position=new(0,0,0),IsDormant=ghost});
        s.Leader.Player.HandsController.Item=new(){WeapClass="assaultRifle",Sights=[new(){Zoom=4}]};
        s.Leader.GhostBestWeapon=s.Leader.Player.HandsController.Item;
        point??=new(){Id="watch",Name="Watch",Kind="Sniper",X=10,Y=0,Radius=1,WatchPitch=-5,WatchDistance=150,WatchArc=120};
        var w=new WaypointSystem();w.Setup([point]);w.RecordedMap="bigmap";
        var m=w.RollRushMain(s);Check(m!=null,"sniper selected");s.MainObjectives=[m];return(s,w,m);
    }
    static void Tick(Squad s,WaypointSystem w)
    {
        Time.time+=.25f;Time.frameCount++;var before=NavMesh.Calls;var physics=Physics.Calls;
        w.TickRush(s,false);w.PumpWork();
        Check(NavMesh.Calls-before<=1,"one path per shared work slot");
        Check(Physics.Calls-physics<=21,"bounded ray work including optional roof ray");
        if(s.Leader.Objective.Location is {} goal){s.Leader.Position=goal.Position;s.Leader.Objective.Status=ObjectiveStatus.Finished;}
    }
    static void FinishSurvey(Squad s,WaypointSystem w,MainObjective m)
    {for(int i=0;i<600&&!m.Completed&&m.Rush.Status!="holding";i++)Tick(s,w);}
    internal static void Run()
    {
        Reset();Physics.GeometryQuery=Ground;
        var head=new Vector3(0,1.25f,0);var preferred=Down();var oldHit=Ground(head,preferred).Item2;
        Check(oldHit.distance<15,"old downward ray meets flat ground at only 14.34m");
        var result=SniperSightline.Probe(head,preferred,150,60);
        Check(result.Usable&&result.LevelTried&&result.Direction.y==0,"clear horizontal view rescues tilted ground ray");
        Check(Physics.Calls==2,"only one alternative probe");
        Physics.GeometryQuery=(o,d)=>d.y<0?Ground(o,d):(true,Hit(o,d,30,new(0,0,-1),"wall"));
        result=SniperSightline.Probe(head,preferred,150,60);
        Check(!result.Usable&&result.LevelTried&&result.LevelHit.collider.name=="wall","wall behind ground still blocks");
        foreach(var normal in new[]{new Vector3(0,0,-1),new Vector3(0,.64f,0),new Vector3(0,-1,0)})
        {
            Physics.Calls=0;Physics.GeometryQuery=(o,d)=>(true,Hit(o,d,10,normal));
            result=SniperSightline.Probe(head,preferred,150,60);
            Check(!result.Usable&&!result.LevelTried&&Physics.Calls==1,"no retry through wall/ceiling/steep slope");
        }
        foreach(var pitch in new[]{0f,5f,90f,-90f})
        {
            Physics.GeometryQuery=(o,d)=>(true,Hit(o,d,10,Vector3.up));
            result=SniperSightline.Probe(head,Down(pitch),150,60);
            Check(!result.Usable&&!result.LevelTried,"no unsupported pitch adjustment: "+pitch);
        }
        Physics.GeometryQuery=(o,d)=>(true,Hit(o,d,60,new(0,0,-1)));
        result=SniperSightline.Probe(head,preferred,150,60);
        Check(result.Usable&&!result.LevelTried,"distant obstacle is a valid view at exact threshold");
        Physics.GeometryQuery=(o,d)=>(true,Hit(o,d,30,new(0,0,-1)));
        Check(SniperSightline.Probe(head,preferred,30,60).Usable,"short watch distance clamps threshold");
        Physics.GeometryQuery=(o,d)=>(false,default);
        Check(SniperSightline.Probe(head,preferred,150,60).Direction==preferred,"clear authored pitch preserved");

        foreach(var ghost in new[]{false,true})
        {
            Reset();Physics.GeometryQuery=Ground;var(s,w,m)=Setup(ghost);FinishSurvey(s,w,m);
            Check(m.Rush.Status=="holding"&&!m.Completed,"flat-ground post reaches hold: "+ghost);
            Check(Log.Messages.Any(x=>x.Contains("SNIPER POST:")&&x.Contains("representative=level-after-ground")&&x.Contains("adjustedViews=5")),"accepted correction logged");
            var views=(List<Vector3>)typeof(SniperPlan).GetField("_watchDirections",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).GetValue(m.Rush.Sniper);
            Check(views.All(v=>v.y==0),"bot watches validated direction rather than original ground ray");
            for(int i=0;i<260&&!m.Rush.Sniper.IsPostShift(s.Leader);i++)Tick(s,w);
            Check(Log.Messages.Any(x=>x.Contains("stage=reposition")&&x.Contains("result=usable view and local route")&&x.Contains("representative=level-after-ground")),"same fix used by optional reposition");
        }
        foreach (var ghost in new[]{false,true})
        {
            Reset(); var point=new RushPoint{Id="hill",Name="SawMillViewpoint copy",Kind="Sniper",X=10,Y=0,Radius=30,WatchPitch=-4};
            var(s,w,m)=Setup(ghost,point); s.Leader.Position=new(10,6,0);
            NavMesh.SampleQuery=(p,r)=>(MathF.Abs(p.y-6)<.01f,p);
            Physics.GeometryQuery=(o,d)=>d.y<-.99f
                ? (true,new RaycastHit{point=new(o.x,6,o.z),normal=Vector3.up,collider=new TerrainCollider{name="terrain"}})
                : (false,default);
            FinishSurvey(s,w,m);
            Check(m.Rush.Status=="holding","bad outdoor Y recovers on terrain: "+ghost);
            Check(Log.Messages.Any(x=>x.Contains("stage=terrain-projection")&&x.Contains("heightDelta=6.000")),"actual terrain height is recorded");
            Check(MathF.Abs(s.Leader.Position.y-6)<.01f,"bot reaches actual terrain height");
        }
        foreach (var protectedSurface in new[]{"floor","roof","building"})
        {
            Reset(); var point=new RushPoint{Id="protected",Name=protectedSurface,Kind="Sniper",X=10,Y=0,
                FloorId=protectedSurface=="floor"?"2nd-floor":null,Elevated=protectedSurface=="roof"};
            var(s,w,m)=Setup(point:point); s.Leader.Position=new(10,6,0);
            NavMesh.SampleQuery=(p,r)=>(MathF.Abs(p.y-6)<.01f,p);
            Physics.GeometryQuery=(o,d)=>d.y<-.99f
                ? (true,new RaycastHit{point=new(o.x,6,o.z),normal=Vector3.up,collider=protectedSurface=="building"?new Collider():new TerrainCollider()})
                : (false,default);
            FinishSurvey(s,w,m);
            Check(protectedSurface=="roof" ? m.Rush.Status=="holding" : m.Completed,"protected post keeps native floor/roof behavior: "+protectedSurface);
            Check(!Log.Messages.Any(x=>x.Contains("stage=terrain-projection")),"no terrain recovery onto wrong surface: "+protectedSurface);
            if(protectedSurface!="roof")Check(Log.Messages.Any(x=>x.Contains("terrainRecovery="+(protectedSurface=="floor"?"authored-height":"not-terrain"))),"terrain rejection explained: "+protectedSurface);
        }
        foreach(var failure in new[]{"wall","ground-wall","mesh","height","roof","floor"})
        {
            Reset();var point=new RushPoint{Id="watch",Name="OverseeScavBase",Kind="Sniper",X=321.36f,Y=1.128f,Z=-90.85997f,Radius=20,FloorId="2nd-floor",WatchPitch=-5,Elevated=failure=="roof"};
            var(s,w,m)=Setup(point:point);s.Leader.Position=new(point.X,point.Y,point.Z);
            if(failure=="mesh")NavMesh.SampleOk=false;
            else if(failure=="height")NavMesh.SampleOffset=new(0,3,0);
            else if(failure=="wall"||failure=="floor")Physics.GeometryQuery=(o,d)=>(true,Hit(o,d,5,new(0,0,-1),"solid-wall"));
            else if(failure=="ground-wall")Physics.GeometryQuery=(o,d)=>d.y<0?Ground(o,d):(true,Hit(o,d,30,new(0,0,-1),"wall-behind-ground"));
            FinishSurvey(s,w,m);
            var reason=failure=="mesh"?"post mesh missing":failure=="height"?"post height mismatch":failure=="roof"?"roof missing":"sightline blocked";
            Check(m.Completed&&m.Rush.Status.Contains(reason),"specific rejection: "+failure);
            var details=Log.Messages.Where(x=>x.StartsWith("SNIPER POST:")).ToArray();
            Check(details.Length==25,"exactly one record per rejected candidate");
            Check(details.All(x=>x.Contains("labelMismatch=True")&&x.Contains("labelFloor=2nd-floor")&&x.Contains("seed=(321.360,1.128,-90.860)")),"authored floor mismatch diagnosed without silently moving point");
            if(failure is "wall" or "ground-wall")Check(details.All(x=>x.Contains("distance=")&&x.Contains("normal=")&&x.Contains("building/")&&x.Contains("required=")),"geometry and threshold captured");
            if(failure=="ground-wall")Check(details.All(x=>x.Contains("representative=level-blocked")&&x.Contains("wall-behind-ground")),"both ground and obstruction captured");
        }
        {
            Reset();var(s,w,m)=Setup();Physics.GeometryQuery=(o,d)=>o.y<1.5?(true,Hit(o,d,2,new(0,0,-1),"parapet")):(false,default);
            FinishSurvey(s,w,m);Check(m.Rush.Status=="holding","standing over low parapet accepted");
            Check(Log.Messages.Any(x=>x.Contains("eye=(10.000,1.650,0.000)")&&x.Contains("usableViews=5")),"standing eye used");
        }
        {
            Reset();var(s,w,m)=Setup(point:new(){Id="watch",Name="roof",Kind="Sniper",X=10,Elevated=true,WatchPitch=-5});
            Physics.GeometryQuery=(o,d)=>(true,Hit(o,d,12.5f,Vector3.up,"low-roof"));NavMesh.SampleOffset=new(0,-1,0);
            FinishSurvey(s,w,m);
            Check(m.Completed&&m.Rush.Status.Contains("post below roof band"),"small snap cannot fall below elevated roof band");
            Check(Log.Messages.Count(l=>l.Contains("SNIPER POST:")&&l.Contains("result=post below roof band"))==25,"roof-band refusals logged individually");
        }
        {
            Reset();Physics.GeometryQuery=Ground;var(s,w,m)=Setup(point:new(){Id="watch",Name="around",Kind="Sniper",X=10,WatchArc=360,WatchPitch=-5});
            FinishSurvey(s,w,m);Check(m.Rush.Status=="holding","full-circle view works");
            Check(Log.Messages.Any(l=>l.Contains("SNIPER POST:")&&l.Contains("rays=8 usableViews=4 adjustedViews=4")),"four unique full-circle directions with bounded retries");
        }
        {
            Reset();Log.InfoEnabled=false;PerformanceJournal.Enabled=false;Physics.GeometryQuery=Ground;var(s,w,m)=Setup();FinishSurvey(s,w,m);
            Check(!Log.Messages.Any(x=>x.StartsWith("SNIPER POST:")),"quiet mode avoids detail construction and output");
        }
        Check(!FloorCatalog.Matches("bigmap","2nd-floor",321.36f,1.128f,-90.85997f),"old height is ground floor");
        Check(FloorCatalog.Matches("bigmap","2nd-floor",321.36f,9.46f,-90.85997f),"measured NavMesh height is second floor");
        evidence.AddRange(Log.Messages);File.WriteAllLines(OrbitTestPaths.Output("work/sniper-survey-20261110/harness.log"),evidence);
        Console.WriteLine($"PASS {checks} sniper survey checks (real planner, ground/wall, stances, shifts, floor diagnostics, budgets, Ghost and quiet logging)");
    }
    internal static void FloorAudit()
    {
        var config=JsonNode.Parse(File.ReadAllText(OrbitTestPaths.Spt("SPT_Runtime/user/mods/ORBIT/config.json")), documentOptions: new()
            { AllowTrailingCommas = true, CommentHandling = System.Text.Json.JsonCommentHandling.Skip }).AsObject();
        var report=new JsonArray();
        foreach(var pair in (JsonObject)config["rush"]["maps"])
        foreach(var p in pair.Value.AsArray())
        {
            if((string)p["kind"]!="Sniper")continue;
            var map=FloorCatalog.For(pair.Key);var x=(float)p["x"];var y=(float)p["y"];var z=(float)p["z"];var floor=(string)p["floor_id"];
            report.Add(new JsonObject{["map"]=pair.Key,["id"]=(string)p["id"],["name"]=(string)p["name"],["position"]=new JsonArray(x,y,z),["floor"]=floor,["resolved"]=map?.Resolve(x,y,z),["elevated"]=(bool)p["elevated"],["mismatch"]=floor!=null&&map!=null&&!map.Matches(floor,x,y,z)});
        }
        File.WriteAllText(OrbitTestPaths.Output("work/sniper-survey-20261110/floor-audit.json"),report.ToString());Console.WriteLine(report);
    }
}
