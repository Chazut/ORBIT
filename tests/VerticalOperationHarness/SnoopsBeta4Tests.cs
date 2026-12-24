using System.Reflection;
using EFT.Interactive;
using Orbit.Entities;
using Orbit.Helpers;
using Orbit.Navigation;
using Orbit.Systems;
using UnityEngine;
using UnityEngine.AI;

static class SnoopsBeta4Tests
{
    static int checks;
    static void Check(bool value, string message) { checks++; if (!value) throw new Exception(message); }
    static void Set(object value, string name, object content) => value.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(value, content);
    static void Reset()
    {
        Time.time=1; Time.frameCount=0; ServerConfig.MultiStep=new();
        Physics.Blocked=false; Physics.Roof=false; Physics.BlockQuery=null; Physics.DetailedQuery=null; Physics.HitCollider=null;
        NavMesh.SampleQuery=(p,r)=>(true,p); NavMesh.SampleOffset=default; NavMesh.PathQuery=null;
        NavMesh.Route=null; NavMesh.Result=null; NavMesh.SampleOk=true; NavMesh.Reachable=true;
        Orbit.Log.Messages.Clear();
    }
    static (OperationPlan plan, Squad squad, WaypointSystem waypoints, Switch lever) Create(string id="autoId_00632_EXFIL")
    {
        var lever=new Switch{Id=id,transform=new(){position=new(-60.7597275f,-5.55217171f,78.22821f)}};
        var def=new OperationDefinition{Id="hermetic",MapKey="rezervbase",Power=lever};
        def.Steps.Add(new(){Label="Hermetic lever",Kind=OperationStepKind.Switch,Object=lever,SwitchApproach=new(-61.331f,-6.984f,77.600f)});
        var squad=new Squad(); squad.Members.Add(new(){Squad=squad,Position=new(-63.36955f,-7.02789f,74.48199f)});
        var waypoints=new WaypointSystem(); waypoints.Setup([]);
        var plan=new OperationPlan(def,false); squad.Operation=plan; plan.Begin(squad);
        return(plan,squad,waypoints,lever);
    }
    static void Tick(OperationPlan p, Squad s, WaypointSystem w, bool combat=false)
    {
        Time.time+=.25f; Time.frameCount++; var before=NavMesh.Calls;
        p.Tick(s,w,combat); w.PumpWork();
        Check(NavMesh.Calls-before<=3,"recovery keeps the shared navigation work budget");
    }
    internal static void Run()
    {
        Reset();
        var progress=new OperationProgress(); progress.Observe(default,new(10,0,0),0); progress.BeginLeg([default,new(10,0,0)],0);
        Check(!progress.Stalled(29,true)&&progress.Stalled(30,true),"first stuck interaction leg no longer waits600s");
        Check(!progress.Stalled(30),"ordinary hold/loot policy remains unchanged");
        progress.ReachedLeg(); Check(progress.Stalled(31,true),"one completed leg also detects stagnation");
        progress.Reset(); progress.Observe(default,new(10,0,0),0); progress.BeginLeg([default,new(10,0,0)],0);
        progress.ObserveLeg(default,0); progress.ObserveLeg(new(3,0,0),29);
        Check(progress.AdvancingAlongLeg(30),"real travel along a detour protects navigation from stall handling");

        // Replay the recorded Finished state with the actual1.213m final displacement.
        Reset(); Physics.Blocked=true;
        var (plan,squad,waypoints,lever)=Create(); var actor=squad.Leader;
        var anchor=new Vector3(-63.0375137f,-7.063904f,75.648f);
        var order=new Waypoint(8123,WaypointCategory.Synthetic,"Hermetic lever",anchor,1,new(),new(),null);
        Set(plan,"_actor",actor); Set(plan,"_anchor",anchor); Set(plan,"_approachOnly",true); Set(plan,"_approachRadiusSqr",1f);
        Set(plan,"_nextReachCheck",100f);
        var orders=(Dictionary<Agent,Waypoint>)plan.GetType().GetField("_orders",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(plan);
        orders.Add(actor,order); actor.Objective.Location=order; actor.Objective.Status=ObjectiveStatus.Finished;
        Tick(plan,squad,waypoints);
        Check(actor.Objective.Location!=order&&plan.Active&&lever.Interactions==0,"Snoops position releases completed leg immediately without activating a blocked lever");
        Check(Orbit.Log.Messages.Any(x=>x.Contains("MULTISTEP ARRIVAL:")),"arrival recovery is observable");

        // No route through the hut at all: the authorized local fallback must still finish.
        Reset(); Physics.Blocked=true; (plan,squad,waypoints,lever)=Create();
        NavMesh.PathQuery=(a,b,p)=>{p.status=NavMeshPathStatus.PathInvalid;p.corners=[];return false;};
        for(int i=0;i<220&&plan.Active;i++)
        {
            Tick(plan,squad,waypoints);
            if(Time.time<21)Check(lever.Interactions==0,"no premature through-wall interaction");
        }
        Check(lever.Interactions==1&&plan.Status=="completed","local Hermetic fallback calls the native interaction and completes");
        Check(Orbit.Log.Messages.Any(x=>x.Contains("MULTISTEP LOCAL RECOVERY:")),"fallback has a distinct diagnostic");

        Reset(); Physics.Blocked=true; (plan,squad,waypoints,lever)=Create();
        NavMesh.PathQuery=(a,b,p)=>{p.status=NavMeshPathStatus.PathInvalid;p.corners=[];return false;};
        for(int i=0;i<60;i++)Tick(plan,squad,waypoints);
        for(int i=0;i<120;i++)Tick(plan,squad,waypoints,true);
        Check(lever.Interactions==0,"full plan never uses Hermetic rescue during combat");
        for(int i=0;i<60;i++)Tick(plan,squad,waypoints);
        Check(lever.Interactions==0,"combat discards the previous partial local hold");
        for(int i=0;i<120&&plan.Active;i++)Tick(plan,squad,waypoints);
        Check(lever.Interactions==1&&plan.Status=="completed","rescue resumes only after a fresh peaceful hold");

        var recovery=new HermeticSwitchRecovery(); var who=new object(); var target=new Vector3(0,1.5f,0); var feet=new Vector3(3,0,0);
        bool Ready(float time, Vector3? position=null, string operation="hermetic", string id="autoId_00632_EXFIL", Vector3? floor=null, object person=null)
            => recovery.Ready(person??who,operation,id,position??feet,target,floor??Vector3.zero,time);
        Check(!Ready(0)&&!Ready(19.9f)&&Ready(20),"local rescue requires20active seconds");
        Check(!Ready(21,operation:"d2")&&!Ready(50,id:"00453"),"D2 and every other switch keep physical reach requirements");
        Check(!Ready(51,new(3,3,0))&&!Ready(80,new(6,0,0)),"other floors and distant bots cannot bypass geometry");
        Check(!Ready(81)&&!Ready(100)&&Ready(101),"leaving local bounds starts a fresh hold");
        Check(!Ready(102,new(1,0,0))&&!Ready(121,new(1,0,0))&&Ready(122,new(1,0,0)),"useful approach progress renews the grace window");
        Check(!Ready(123,person:new object()),"another operator cannot inherit a completed hold");
        recovery.Reset(); Check(!Ready(200)&&!Ready(219),"combat reset prevents using combat time");
        Check(!recovery.Ready(who,"hermetic","autoId_00632_EXFIL",feet,target,null,250),"missing standing-floor reference refuses recovery");

        // NavMesh projects every interior hint to the same exterior endpoint.
        Reset(); var recorded=new RecordedRouteSearch(); var origin=new Vector3(-63.0375137f,-7.063904f,75.648f);
        Check(recorded.Enable("rezervbase","hermetic-lever",origin),"real Hermetic recording is available");
        NavMesh.SampleQuery=(p,r)=>(true,origin);
        NavMesh.PathQuery=(a,b,p)=>{p.status=NavMeshPathStatus.PathComplete;p.corners=[a,b];return true;};
        bool found=false;
        for(int i=0;i<100;i++)
        { found=recorded.Find(origin,out _); if(!recorded.Pending)break; }
        Check(!found,"recorded interior hint cannot report progress from an unchanged exterior point");
        Reset(); Console.WriteLine($"PASS Snoops beta4 recovery {checks} checks");
    }
}
