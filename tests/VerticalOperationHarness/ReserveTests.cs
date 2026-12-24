using EFT.Interactive;
using Orbit.Entities;
using Orbit.Helpers;
using Orbit.Navigation;
using Orbit.Systems;
using UnityEngine;
using UnityEngine.AI;

internal static class ReserveTests
{
    internal static void Run()
    {
        var checks = 0;
        void Check(bool ok, string message) { checks++; if (!ok) throw new Exception(message); }
        var origin = new Vector3(-117.48f, -14.51f, 22.38f);
        var gate = new Vector3(-117.45f, -16.98f, 168.55f);
        var surface = new Vector3(-114.97f, 3.34f, 152.98f);
        bool Search(OperationRouteSearch search, out Vector3 point, out bool final, int expansion = 0,
            Func<Vector3, bool> finish = null)
        {
            var slices = 0; bool result;
            do
            {
                var before = NavMesh.Calls;
                result = search.Find(origin, gate, out point, out final, expansion, floorAware: true,
                    allowedPoint: OperationRoutePolicy.D2, finalPoint: finish);
                Check(NavMesh.Calls - before <= 3, "scope queries remain within shared slice");
                Check(++slices < 400, "search terminates");
            } while (search.Pending);
            return result;
        }
        void Reset()
        {
            Time.time = 1; Time.frameCount = 0; ServerConfig.MultiStep = new();
            Physics.Blocked = Physics.Roof = false; Physics.BlockQuery = null; Physics.HitCollider = null;
            NavMesh.Route = null; NavMesh.Result = null; NavMesh.Calls = 0;
            NavMesh.SampleQuery = (p, r) => (true, p + Vector3.down * 1.5f);
        }
        Reset();
        Check(OperationRoutePolicy.InD2Bunker(origin), "recorded power room is underground");
        Check(OperationRoutePolicy.InD2Bunker(gate + Vector3.down * 1.4f), "recorded D2 switch ground is underground");
        Check(!OperationRoutePolicy.InD2Bunker(surface), "recorded erroneous approach is surface");
        Check(!OperationRoutePolicy.InD2Bunker(new(-120.3f, 3.94f, 154.2f)), "recorded later surface stop rejected");
        Check(OperationRoutePolicy.AllowsPath([origin, new(-117, -8.5f, 80), gate], OperationRoutePolicy.D2),
            "underground stairs and different heights remain usable");
        Check(!OperationRoutePolicy.AllowsPath([origin, surface, gate], OperationRoutePolicy.D2),
            "underground endpoint does not allow surface detour");
        Check(!OperationRoutePolicy.AllowsPath([new(-150,-8,100),new(-30,-8,175)], OperationRoutePolicy.D2),
            "floor constraint checks gaps between corners");
        NavMesh.PathQuery = (a,b,p) =>
        {
            var partial=b.z>145 && Vector3.Distance(b,surface)>.01f;
            p.status=partial?NavMeshPathStatus.PathPartial:NavMeshPathStatus.PathComplete; p.corners=partial?[a,surface]:[a,b];return true;
        };
        var unconstrained=new OperationRouteSearch();bool previousResult;
        do {previousResult=unconstrained.Find(origin,gate,out var oldPoint,out _,floorAware:true);
            if(previousResult)Check(Vector3.Distance(oldPoint,origin)>3,"unconstrained route still returns a useful intermediate");
        } while(unconstrained.Pending);
        Check(previousResult,"unconstrained search finds an intermediate");
        var route = new OperationRouteSearch();
        Check(Search(route,out var point,out var final) && !final && OperationRoutePolicy.InD2Bunker(point),
            "Kiborg surface endpoint replaced with underground intermediate");
        Check(!route.Diagnostics.Contains("scope:0,"), "surface rejection is visible in diagnostics");
        NavMesh.PathQuery = (a,b,p) => {p.status=NavMeshPathStatus.PathComplete;p.corners=[a,surface,b];return true;};
        Check(!Search(new(),out _,out _,1), "complete paths through surface rejected too");
        NavMesh.PathQuery = (a,b,p) => {p.status=NavMeshPathStatus.PathComplete;p.corners=[a,b];return true;};
        Check(Search(new(),out _,out final) && final, "connected underground final path accepted");

        var power = new Switch {DoorState=EDoorState.Open,transform=new(){position=new(-117.18f,-12.95f,22.67f)}};
        var sw = new Switch {transform=new(){position=gate}};
        var step = new OperationStep {Kind=OperationStepKind.Switch,Object=sw,Underground=true,Entry=power.transform.position};
        var squad = new Squad(); var actor = new Agent {Squad=squad,Position=new(-150,-7,0)};squad.Members.Add(actor);
        var waypoints = new WaypointSystem();
        Check(waypoints.TryOperationPoint(actor,step,new(),out point,out final,0,[]) && !final && point.z<30,
            "already-powered D2 routes an outside bot to bunker power area first");
        actor.Position=point;
        Check(waypoints.TryOperationPoint(actor,step,new(),out point,out final,0,[]) && final && point.z>160,
            "after entering bunker the next target is the actual gate");

        // Full plan includes a partial first leg, then a connected underground approach.
        foreach(var outside in new[]{false,true})
        {
            Reset();sw.DoorState=EDoorState.Shut;sw.Interactions=0;
            actor.Position=outside?new(-150,-7,0):origin;actor.Objective.Location=null;
            NavMesh.PathQuery=(a,b,p)=>
            {
                var partial=a.z<80 && b.z>145 && Vector3.Distance(b,surface)>.01f;
                p.status=partial?NavMeshPathStatus.PathPartial:NavMeshPathStatus.PathComplete;
                p.corners=partial?[a,surface]:[a,b];return true;
            };
            var d2=new OperationDefinition{Id="d2",Power=power};d2.Steps.Add(step);
            var d2Plan=new OperationPlan(d2,false);d2Plan.Begin(squad);var entered=!outside;
            for(var i=0;i<1000&&d2Plan.Active;i++)
            {
                var before=NavMesh.Calls;Time.time+=.05f;Time.frameCount++;
                d2Plan.Tick(squad,waypoints,false);waypoints.PumpWork();
                Check(NavMesh.Calls-before<=3,"full D2 plan keeps path budget");
                if(actor.Objective.Location is {} leg)
                {
                    if(entered)Check(OperationRoutePolicy.InD2Bunker(leg.Position),"full D2 plan never returns to surface");
                    actor.Position=leg.Position;actor.Objective.Status=ObjectiveStatus.Finished;
                    entered|=OperationRoutePolicy.InD2Bunker(actor.Position);
                }
            }
            Check(!d2Plan.Active&&d2Plan.Status=="completed"&&sw.Interactions==1,"full D2 plan completes from "+(outside?"outside":"inside"));
        }

        Reset();
        var lever = new Switch {transform=new(){position=new(-60.76f,-5.55f,78.23f)}};
        var feet = new Vector3(-60.3f,-7.02f,76.8f);
        Check(OperationSwitchReach.CanReach(feet,lever), "wall lever height does not imply another floor");
        Check(!OperationSwitchReach.CanReach(feet+Vector3.up*10,lever), "switch cannot be operated across floors");
        Physics.Blocked=true;
        Check(!OperationSwitchReach.CanReach(feet,lever), "wall blocks final interaction");
        Physics.HitCollider=new(){Component=lever};
        Check(OperationSwitchReach.CanReach(feet,lever), "switch's own collider is a valid hit");
        Physics.HitCollider=null;

        // A complete NavMesh path alone must not permit activation through the hut wall.
        NavMesh.SampleQuery=(p,r)=>(true,new(p.x,-7.02f,p.z));
        NavMesh.PathQuery=(a,b,p)=>{p.status=NavMeshPathStatus.PathComplete;p.corners=[a,b];return true;};
        actor.Position=feet;
        step=new(){Kind=OperationStepKind.Switch,Object=lever};
        route=new();bool found;
        do {found=waypoints.TryOperationPoint(actor,step,route,out point,out final,0,[]);} while(route.Pending);
        Check((!found || !final) && lever.Interactions==0, "no final switch point behind a wall; local approach remains allowed");

        // Reuse the normal door opener. Wait for animation, then recalculate without moving through it.
        Reset();
        actor.Position=feet; lever.DoorState=EDoorState.Shut;
        waypoints.Setup([]);
        var door=new Door {Id="hut",transform=new(){position=feet+new Vector3(1,1,0)},CurrentAngle=0};
        waypoints.Door(door); var opened=0;
        waypoints.OpenRushDoor=(a,d)=>{opened++;d.DoorState=EDoorState.Interacting;return true;};
        Physics.BlockQuery=(p,d)=>door.DoorState!=EDoorState.Open;
        Physics.HitCollider=new(){Component=door};
        NavMesh.SampleQuery=(p,r)=>(true,new(p.x,-7.02f,p.z));
        NavMesh.PathQuery=(a,b,p)=>{p.status=NavMeshPathStatus.PathComplete;p.corners=[a,b];return true;};
        var definition=new OperationDefinition{Id="hermetic",Power=lever};definition.Steps.Add(step);
        var plan=new OperationPlan(definition,false);plan.Begin(squad);
        for(var i=0;i<300&&opened==0;i++) {Time.time+=.05f;Time.frameCount++;plan.Tick(squad,waypoints,false);waypoints.PumpWork();}
        Check(opened==1&&lever.Interactions==0,"closed hut door opened before lever");
        for(var i=0;i<10;i++) {Time.time+=.05f;Time.frameCount++;plan.Tick(squad,waypoints,false);}
        Check(opened==1&&lever.Interactions==0,"animation wait prevents repeated opens and remote lever use");
        door.DoorState=EDoorState.Open;door.CurrentAngle=90;
        // The recorded feet are 1.502 m from the lever. SPT 5 waits for the awake bot to step closer.
        plan.Tick(squad,waypoints,false);waypoints.PumpWork();
        Check(lever.Interactions==0,"awake operator still outside 1.5 m after the door opens");
        actor.Position=feet+new Vector3(0,0,.2f);
        for(var i=0;i<30&&plan.Active;i++) {Time.time+=.05f;Time.frameCount++;plan.Tick(squad,waypoints,false);waypoints.PumpWork();}
        Check(lever.Interactions==1&&!plan.Active&&plan.Status=="completed",$"lever operated after ordinary access door opened {lever.Interactions} {plan.Active} {plan.Status}");
        foreach(var state in new[]{EDoorState.Locked,EDoorState.Shut})
        {
            door.DoorState=state;if(state==EDoorState.Shut)MultiStepAccess.Protect(door,lever);Physics.BlockQuery=null;Physics.Blocked=false;
            Check(waypoints.OperationAccessDoor(actor,step)==null,"locked or powered doors cannot be bypassed");
        }

        var progress=new OperationProgress();
        Check(progress.Observe(new(0,0,0),new(100,0,0),0),"initialize progress");
        progress.Observe(new(80,0,0),new(100,0,0),10);
        for(var i=0;i<6;i++) {progress.Observe(new(60+i,0,0),new(100,0,0),20+i);progress.ReachedLeg();}
        Check(progress.Stalled(25),"repeated detours cannot reset best progress");
        Check(progress.Observe(new(95,0,0),new(100,0,0),30)&&!progress.Stalled(30),"real approach improvement permits continuation");
        progress.ReachedLeg();progress.ReachedLeg();
        Check(!progress.Stalled(31)&&progress.Stalled(121),"bounded active time after repeated failed approaches");
        progress.Reset();progress.Observe(origin,gate,0);
        Check(!progress.Stalled(180),"one long connected route is not cut off as a repeated detour");

        // Each proposed leg is reachable, but all go around the target at the same distance.
        Reset();
        var inaccessible=new Switch {transform=new(){position=new(0,1.4f,0)}};
        var loopDefinition=new OperationDefinition{Id="hermetic",Power=inaccessible};
        loopDefinition.Steps.Add(new(){Kind=OperationStepKind.Switch,Object=inaccessible});
        actor.Position=new(40,0,0);actor.Objective.Location=null;
        NavMesh.SampleQuery=(p,r)=>(true,new(p.x,0,p.z));
        NavMesh.PathQuery=(a,b,p)=>
        {
            const float angle=25*MathF.PI/180;
            var next=new Vector3(a.x*MathF.Cos(angle)-a.z*MathF.Sin(angle),0,a.x*MathF.Sin(angle)+a.z*MathF.Cos(angle));
            var complete=Vector3.Distance(b,next)<.01f;
            p.status=complete?NavMeshPathStatus.PathComplete:NavMeshPathStatus.PathPartial;
            p.corners=[a,complete?b:next];return true;
        };
        var loopPlan=new OperationPlan(loopDefinition,false);loopPlan.Begin(squad);var paused=false;
        for(var i=0;i<3000&&loopPlan.Active;i++)
        {
            Time.time+=.05f;Time.frameCount++;loopPlan.Tick(squad,waypoints,false);waypoints.PumpWork();
            if(actor.Objective.Location is {} leg)
            {
                actor.Position=leg.Position;actor.Objective.Status=ObjectiveStatus.Finished;
                if(!paused)
                {
                    paused=true;Time.time+=600;Time.frameCount++;loopPlan.Tick(squad,waypoints,true);
                    Check(loopPlan.Active,"combat time does not consume navigation progress timeout");
                }
            }
        }
        Check(!loopPlan.Active&&loopPlan.Status=="no advancing route"&&inaccessible.Interactions==0,
            "full operation stops repeated reachable detours before step timeout");
        Reset();NavMesh.PathQuery=null;NavMesh.SampleQuery=null;
        Console.WriteLine($"PASS {checks} Reserve scope, switch access, door animation and progress checks");
    }
}
