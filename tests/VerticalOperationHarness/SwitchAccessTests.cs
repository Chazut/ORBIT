using EFT.Interactive;
using Orbit.Entities;
using Orbit.Navigation;
using Orbit.Systems;
using Orbit.Helpers;
using UnityEngine;
using UnityEngine.AI;

internal static class SwitchAccessTests
{
    internal static void Run()
    {
        int checks=0;
        void Check(bool condition,string message){checks++;if(!condition)throw new Exception(message);}
        void Reset()
        {
            Physics.Blocked=Physics.Roof=false;Physics.BlockQuery=null;Physics.DetailedQuery=null;Physics.HitCollider=null;
            NavMesh.PathQuery=null;NavMesh.Result=null;NavMesh.Route=null;NavMesh.Calls=0;
            NavMesh.SampleQuery=(p,r)=>(true,new(p.x,0,p.z));
            Time.time=1;Time.frameCount=0;ServerConfig.MultiStep=new();
        }
        Reset();
        var cabinet=new Collider{name="green cabinet",gameObject=new(){layer=0}};
        var lever=new Switch{transform=new(){position=new(0,1.4f,.25f)}};
        lever.Collider=new(){Component=lever,bounds=new(new(0,1.4f,.05f),new(.2f,.4f,.1f)),
            Surface=(ray,d)=>(true,new(0,1.4f,ray.origin.z<.05f?0:.1f))};
        Physics.DetailedQuery=(origin,direction,length,mask)=>
        {
            var end=origin+direction*length;
            return (origin.z<.15f && end.z>.15f || origin.z>.15f && end.z<.15f,cabinet);
        };
        var feet=new Vector3(0,0,-1.5f);
        Check(!LegacySwitchReach.CanReach(feet,lever),"old pivot ray reproduces cabinet rejection");
        Check(OperationSwitchReach.CanReach(feet,lever),"exposed interactive surface stops in front of cabinet");
        Check(!OperationSwitchReach.CanReach(new(0,0,1.5f),lever),"back of cabinet still obstructs the interaction");
        var wall=new Collider{name="hut wall",gameObject=new(){layer=0}};
        Physics.DetailedQuery=(a,b,l,m)=>(true,wall);
        var rejected=OperationSwitchReach.Evaluate(feet,lever);
        Check(!rejected.Reachable&&rejected.Diagnostics.Contains("obstructed")&&rejected.Diagnostics.Contains("hut wall"),"solid wall rejected and identified");
        var door=new Collider{name="closed door",gameObject=new(){layer=4}};
        Physics.DetailedQuery=(a,b,l,m)=>((m&(1<<4))!=0,door);
        Check(!OperationSwitchReach.CanReach(feet,lever),"Door layer blocks reach as well as high-poly walls");
        Physics.DetailedQuery=null;
        Check(!OperationSwitchReach.CanReach(feet+Vector3.up*4,lever),"different floor rejected");
        Check(!OperationSwitchReach.CanReach(new(0,0,-5),lever),"physical interaction range retained");
        lever.Collider.enabled=false;
        Check(!OperationSwitchReach.CanReach(feet,lever),"disabled collider cannot grant interaction");
        lever.Collider.enabled=true;
        lever.Collider.Surface=(r,d)=>(false,default);
        Check(OperationSwitchReach.Evaluate(feet,lever).Reason=="no-collider-surface","missing collider surface has diagnostic");
        lever.Collider.Surface=(r,d)=>(true,new(0,1.4f,0));
        Check(OperationSwitchReach.CanReach(feet,new Switch{transform=new(){position=new(0,1.4f,0)}}),"missing collider retains checked pivot fallback");

        // Closed walls with an open entrance, no interactive door. The local endpoint
        // is reachable, but paths straight to the lever end at the outside corner.
        var origin=new Vector3(-8,0,-7);
        Physics.DetailedQuery=(a,d,l,m)=>(Math.Abs(a.x)>1 || a.z>1,wall);
        NavMesh.PathQuery=(a,b,p)=>
        {
            var throughEntrance=Math.Abs(a.x)<1&&a.z<=-3.5f;
            var entrance=Math.Abs(b.x)<1&&b.z<=-3.5f;
            var complete=throughEntrance||entrance;
            p.status=complete?NavMeshPathStatus.PathComplete:NavMeshPathStatus.PathPartial;
            p.corners=complete?[a,b]:[a,new(-4,0,-4)];return true;
        };
        bool Search(bool local,out Vector3 point,out bool final)
        {
            var search=new OperationRouteSearch();bool found;int frames=0;
            do
            {
                var before=NavMesh.Calls;
                found=search.Find(origin,OperationSwitchReach.TargetPosition(lever),out point,out final,0,[],true,
                    finalPoint:p=>OperationSwitchReach.CanReach(p,lever),localAccess:local);
                Check(NavMesh.Calls-before<=3,"local entrance search preserves per-slice path budget");
                Check(++frames<50,"local search is bounded");
            }while(search.Pending);
            return found;
        }
        var oldFound=Search(false,out var oldPoint,out _);
        Check(!oldFound||Math.Abs(oldPoint.x)>1,"old sampling misses the open entrance");
        Check(Search(true,out var point,out var final)&&!final&&Math.Abs(point.x)<1&&point.z<=-3.5f,
            "new local ring finds open entrance instead of a remote detour");

        var squad=new Squad();var actor=new Agent{Squad=squad,Position=origin};squad.Members.Add(actor);
        var waypoints=new WaypointSystem();waypoints.Setup([]);int doorOpens=0;
        waypoints.OpenRushDoor=(a,d)=>{doorOpens++;return false;};
        var definition=new OperationDefinition{Id="hermetic",Power=lever};
        definition.Steps.Add(new(){Label="Hermetic lever",Kind=OperationStepKind.Switch,Object=lever});
        var plan=new OperationPlan(definition,false);plan.Begin(squad);var entered=false;
        var otherPlan=new OperationPlan(definition,false);
        Check(!ReferenceEquals(plan.Current,otherPlan.Current)&&ReferenceEquals(plan.Current.Object,otherPlan.Current.Object),
            "squads share scene switches but not mutable reach diagnostics");
        plan.Current.CanInteract(new(0,0,-1.5f));otherPlan.Current.CanInteract(new(0,20,0));
        Check(plan.Current.ReachDiagnostics!=otherPlan.Current.ReachDiagnostics,"another squad cannot replace this plan's reach evidence");
        for(int i=0;i<500&&plan.Active;i++)
        {
            Time.time+=.05f;Time.frameCount++;var before=NavMesh.Calls;
            plan.Tick(squad,waypoints,false);waypoints.PumpWork();
            Check(NavMesh.Calls-before<=3,"full switch approach shares navigation budget");
            if(actor.Objective.Location is {} leg)
            {
                entered|=Math.Abs(leg.Position.x)<1&&leg.Position.z<=-3.5f;
                Check(Vector3.Distance(leg.Position,lever.transform.position)<9,"nearby switch legs stay local");
                actor.Position=leg.Position;actor.Objective.Status=ObjectiveStatus.Finished;
            }
        }
        Check(entered&&lever.Interactions==1&&plan.Status=="completed"&&doorOpens==0,
            "full Hermetic plan reaches lever through open entrance without inventing a door");

        foreach(var combat in new[]{false,true})
        {
        Reset();lever.DoorState=EDoorState.Shut;lever.Interactions=0;actor.Position=new(-8,0,0);
        actor.Objective.Location=null;actor.Objective.Status=ObjectiveStatus.None;
        NavMesh.PathQuery=(a,b,p)=>{p.status=NavMeshPathStatus.PathComplete;p.corners=[a,b];return true;};
        plan=new(definition,false);plan.Begin(squad);
        for(int i=0;i<100&&actor.Objective.Location==null;i++)
        {Time.time+=.05f;Time.frameCount++;plan.Tick(squad,waypoints,false);waypoints.PumpWork();}
        Check(actor.Objective.Location!=null,"passing-reach case has a live movement order");
        actor.Position=new(0,0,-2.5f);var destination=actor.Objective.Location.Position;
        Check(Vector3.Distance(actor.Position,destination)>1,"bot has not arrived at assigned endpoint");
        Time.time+=.3f;Time.frameCount++;plan.Tick(squad,waypoints,combat);waypoints.PumpWork();
#if SPT5
        Check(lever.Interactions==0,"moving operator outside the awake 1.5 m range must not interact");
#else
        Check(lever.Interactions==(combat ? 0 : 1),"4.1 uses normal switch reach while passing unless in combat");
#endif
        actor.Position=new(0,0,-1.2f);
        Time.time+=.3f;Time.frameCount++;plan.Tick(squad,waypoints,combat);waypoints.PumpWork();
        Check(combat ? lever.Interactions==0 : lever.Interactions==1,
            combat ? "combat pauses even when lever is in reach" : "moving operator uses lever before reaching its endpoint");
        for(int i=0;i<20&&plan.Active;i++)
        {Time.time+=.05f;Time.frameCount++;plan.Tick(squad,waypoints,false);waypoints.PumpWork();}
        Check(lever.Interactions==1,"local reach can finish after combat without walking past lever");
        }
        Reset();
        Console.WriteLine($"PASS {checks} switch collider, open entrance and local approach checks");
    }
}
