using System.Reflection;
using EFT;
using Orbit.Helpers;
using Orbit.Entities;
using Orbit.Navigation;
using Orbit.Settings;
using Orbit.Systems;
using UnityEngine;
using UnityEngine.AI;

internal static class MasakiTests
{
    static int checks;
    static void Check(bool ok, string why) { checks++; if (!ok) throw new Exception(why); }
    static readonly Vector3 Origin = new(-232.02f, 2.09f, -102.06f);
    static readonly RecordedRoute West = RecordedRouteLibrary.Routes.First(r => r.Key == "west:up");
    static void Reset()
    {
        Time.time=1; Time.frameCount=0; ServerConfig.Rush=new(); ServerConfig.MultiStep=new();
        NavMesh.SampleQuery=(p,r)=>(true,p); NavMesh.SampleOffset=default; NavMesh.SampleOk=NavMesh.Reachable=true;
        NavMesh.PathQuery=null; NavMesh.Route=null; NavMesh.Result=null; NavMesh.Calls=0;
        Physics.Blocked=Physics.Roof=false; Physics.BlockQuery=null; Physics.DetailedQuery=null;
        Orbit.Log.Messages.Clear();
    }
    static bool Find(RecordedSniperRoute r,Vector3 from,out Vector3 to)
    {var n=NavMesh.Calls;var ok=r.Find(from,out to);Check(NavMesh.Calls-n<=3,"shared slice <=3 path calls");return ok;}
    internal static void Run()
    {
        Reset();var old=new RecordedRouteSearch();old.Enable("shoreline","west:up",Origin);
        Check(old.Target.y-Origin.y>4,"old masaki join reproduction picks roof through ceiling");
        var r=new RecordedSniperRoute();Check(r.Enable("shoreline","west:up",Origin),"record exists");
        Check(NavMesh.Calls==0&&!r.HasTarget,"Enable does not do navigation outside queue");
        Check(Find(r,Origin,out var entry)&&Math.Abs(entry.y-Origin.y)<=1.25f,"reachable entry on masaki floor");
        Check(r.Cursor==10,"nearest stair landing chosen, not roof cursor34");
        Console.WriteLine($"Masaki join: {entry}, {r.Diagnostics}");
        // A nearest but disconnected entry must not prevent trying the next landing.
        Reset();r=new();r.Enable("shoreline","west:up",Origin);
        NavMesh.PathQuery=(a,b,p)=>{p.status=b==West.Points[10]?NavMeshPathStatus.PathPartial:NavMeshPathStatus.PathComplete;p.corners=[a,b];return true;};
        Check(Find(r,Origin,out entry)&&entry!=West.Points[10]&&Math.Abs(entry.y-Origin.y)<=1.25f,"reject disconnected nearest entry");
        // Exhausted entry search retries forever, with no target or teleport through another floor.
        Reset();r=new();r.Enable("shoreline","west:up",Origin);
        NavMesh.PathQuery=(a,b,p)=>{p.status=NavMeshPathStatus.PathInvalid;p.corners=[];return false;};
        for(int i=0;i<250;i++){Check(!Find(r,Origin,out _),"all invalid stays pending/retry");Check(r.Active&&!r.HasTarget,"no abandonment or unverified target");r.ResetSearch();}
        NavMesh.PathQuery=null;for(int i=0;i<100&&!r.HasTarget;i++)Find(r,Origin,out _);
        Check(r.HasTarget,"connectivity restored after failures");
        // Every authored up/down route works, joining midway and preserving direction across retries.
        foreach(var route in RecordedRouteLibrary.Routes.Where(x=>x.Key.EndsWith(":up")||x.Key.EndsWith(":down")))
        {
            Reset();r=new();var at=route.Points[route.Points.Length/2];r.Enable(route.Map,route.Key,at);
            for(int i=0;i<400&&!r.Complete;i++)
            {
                var cursor=r.Cursor;var hadTarget=r.HasTarget;
                if(Find(r,at,out var leg))at=leg;
                if(hadTarget)Check(r.Cursor>=cursor,"cursor never rewinds on ordinary movement/retry");
                r.Observe(at,.25f);r.ResetSearch();
            }
            Check(r.Complete,route.Key+" reaches recorded end");
            Check(!r.Enable("other map",route.Key,at),"unrecorded map cannot borrow route");
        }
        // Exact roof seam: returning via the lower floor is forbidden, but descent recordings remain usable.
        Reset();var start=West.Points[18];r=new();r.Enable("shoreline","west:up",start);Find(r,start,out _);r.Observe(start,0);
        var cursorBefore=r.Cursor;
        NavMesh.PathQuery=(a,b,p)=>{p.status=NavMeshPathStatus.PathComplete;p.corners=[a,new(a.x,2.09f,a.z),b];return true;};
        Check(!Find(r,start,out _),"reject complete path that descends off the recorded segment");
        Check(r.Diagnostics.Contains("outside recorded segment"),"rejection explains downstairs loop");
        for(int i=0;i<80;i++){r.Observe(start+new Vector3(i%2==0?1.1f:-1.1f,0,0),.25f);r.ResetSearch();}
        Check(r.StalledFor>=12&&r.Cursor==cursorBefore,"circling counts as stalled despite moving each observation");
        r.RememberPartialLeg();r.ResetSearch();Check(r.StalledFor>=12,"retry cannot reset stalled clock");
        r.Suspend();Check(r.StalledFor==0&&r.Cursor==cursorBefore,"combat suspends clock without losing cursor");
        // Partial endpoints have to be verified and remembered after a failed leg.
        Reset();r=new();r.Enable("shoreline","west:up",start);Find(r,start,out _);r.Observe(start,0);
        var next=r.Target;var end=Vector3.MoveTowards(start,next,1.6f);
        NavMesh.PathQuery=(a,b,p)=>{p.status=Vector3.Distance(b,end)<.1f?NavMeshPathStatus.PathComplete:NavMeshPathStatus.PathPartial;p.corners=[a,end];return true;};
        Check(Find(r,start,out var partial)&&partial==end,"verified advancing partial endpoint");
        r.RememberPartialLeg();r.ResetSearch();Check(!Find(r,start,out _),"failed partial endpoint not offered again");
        Check(r.Cursor==cursorBefore,"failed partial endpoint does not skip cursor");
        Reset();r=new();r.Enable("shoreline","west:up",start);Find(r,start,out _);r.Observe(start,0);
        NavMesh.SampleQuery=(p,radius)=>(true,p+new Vector3(.65f,0,0));
        Check(Find(r,start,out var offset),"sampled footsteps use nearby mesh");
        Check(r.TransitTarget==offset&&Vector3.Distance(offset,r.Target)>.5f,"transit uses verified mesh rather than airborne or offset footsteps");
        // Production plan + queue: movement in a loop triggers transit, combat pauses do not.
        foreach(var ghost in new[]{false,true})
        {
            Reset();ServerConfig.Rush.TravelTimeout=30;
            var s=new Squad();var a=new Agent{Squad=s,Position=start,IsDormant=ghost};s.Members.Add(a);a.Player.HandsController.Item=new();
            var w=new WaypointSystem{RecordedMap="shoreline"};w.Setup([]);
            var plan=new SniperPlan(new(){Id="73fd948d52b149b8a0dad648ae5f5b23",Name="West",Kind="Sniper",X=-233.966f,Y=6.884f,Z=-85.53f,Elevated=true,WatchDistance=100,WatchArc=360},new(){SniperHoldMin=60,SniperHoldMax=60});
            var main=new MainObjective();int transits=0;
            w.TrySniperTransit=(agent,to)=>{transits++;agent.Position=to;return true;};
            void Tick(bool combat=false)
            {Time.time+=.25f;Time.frameCount++;var n=NavMesh.Calls;plan.Tick(s,w,main,combat);w.PumpWork();Check(NavMesh.Calls-n<=3,"full planner shares work budget");}
            Tick();
            typeof(SniperPlan).GetField("_travel",BindingFlags.Instance|BindingFlags.NonPublic)!.SetValue(plan,31f);
            Tick();
            for(int i=0;i<20;i++)Tick(); // select verified entry
            var recorded=(RecordedSniperRoute)typeof(SniperPlan).GetField("_recorded",BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(plan)!;
            Check(recorded.HasTarget,"planner enables recorded route after native travel timeout");
            NavMesh.PathQuery=(from,to,p)=>{p.status=NavMeshPathStatus.PathPartial;p.corners=[from];return true;};
            for(int i=0;i<24;i++){a.Position=start+new Vector3(i%2==0?1.1f:-1.1f,0,0);Tick();}
            for(int i=0;i<120;i++)Tick(true);
            Check(transits==0,"no recovery during combat");
            for(int i=0;i<40;i++){a.Position=start+new Vector3(i%2==0?1.1f:-1.1f,0,0);Tick();}
            Check(transits==0,"fresh safe stall interval after combat");
            for(int i=0;i<40&&transits==0;i++){a.Position=start+new Vector3(i%2==0?1.1f:-1.1f,0,0);Tick();}
            Check(transits==1&&!main.Completed,"circling recovers while retaining main "+ghost);
            NavMesh.PathQuery=null;
            for(int i=0;i<500&&plan.Status!="holding";i++){Tick();if(a.Objective.Location is{} leg){a.Position=Vector3.MoveTowards(a.Position,leg.Position,.75f);a.Objective.Status=(a.Position-leg.Position).sqrMagnitude<=leg.RadiusSqr?ObjectiveStatus.Finished:ObjectiveStatus.Moving;}}
            Check(plan.Status=="holding","recovered planner reaches sniper holding "+ghost);
            Check(Orbit.Log.Messages.Any(x=>x.Contains("recorded transit attempt")&&x.Contains("cursor=")),"recovery diagnostics include cursor");
        }
        Console.WriteLine($"PASS {checks} Masaki recorded sniper regressions");
    }
}
