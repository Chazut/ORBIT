using EFT.Interactive;
using Orbit.Entities;
using Orbit.Helpers;
using Orbit.Navigation;
using Orbit.Systems;
using UnityEngine;
using UnityEngine.AI;

internal static class Raid255Tests
{
    internal static void Run()
    {
        int checks = 0;
        void Check(bool ok, string why) { checks++; if (!ok) throw new Exception(why); }
        var progress = new OperationProgress();
        var under = new Vector3(0, 0, 0); var urinal = new Vector3(0, 15, 0);
        progress.Observe(under, urinal, 0); progress.ReachedLeg(); progress.ReachedLeg();
        Check(progress.Stalled(100), "old direct-gap timer has expired beside the floor below");
        progress.BeginLeg([under, new(-100,0,0), new(-100,15,0), urinal], 100);
        for (int t = 0; t <= 45; t++)
        {
            var position = new Vector3(-t * 2, 0, 0);
            progress.Observe(position, urinal, 100+t); progress.ObserveLeg(position, 100+t);
            Check(progress.AdvancingAlongLeg(100+t), "walking toward distant stairs remains progress while direct gap grows");
        }
        Check(!progress.AdvancingAlongLeg(160) && progress.Stalled(160), "standing still or jittering cannot extend a detour indefinitely");
        progress.Observe(new(-100,5,0), urinal, 161);
        Check(!progress.Stalled(161), "reaching an intermediate floor is useful even far from the target");

        foreach (var path in D2TransitHints.Paths)
            foreach (var point in path)
            {
                Check(OperationRoutePolicy.InD2Bunker(point), "recorded hints stay in underground floor bounds");
                Check(Vector3.Distance(point,new(-88.22f,-19.28f,149.32f))>1.5f, "raid225 loot-room stopping point excluded");
                Check(Vector3.Distance(point,new(-125.28f,-14.49f,30.46f))>4f, "raid248 command-room loot detour excluded");
            }
        var origin = D2TransitHints.Paths[0][0];
        var target = new Vector3(-116.3f,-18.4f,169.3f);
        NavMesh.SampleQuery = (p,r) => (true,p);
        var desired = D2TransitHints.Paths[1][20];
        NavMesh.PathQuery = (a,b,p) =>
        { p.status = Vector3.Distance(b,desired)<.1f ? NavMeshPathStatus.PathComplete : NavMeshPathStatus.PathPartial; p.corners=[a,b]; return true; };
        var rescue = new RecordedApproach(); bool found; Vector3 chosen;
        do { var before=NavMesh.Calls; found=rescue.Find(origin,target,null,out chosen); Check(NavMesh.Calls-before<=3,"recorded queries paced per frame"); } while(rescue.Pending);
        Check(found && chosen==desired,"fallback selects a reachable transit point");
        rescue.Reset();
        do { found=rescue.Find(origin,target,[desired],out chosen); } while(rescue.Pending);
        Check(!found,"fallback cannot revisit its failed transit point");
        rescue.Reset();
        NavMesh.PathQuery=(a,b,p)=>{p.status=NavMeshPathStatus.PathComplete;p.corners=[a,new(0,10,0),b];return true;};
        do { found=rescue.Find(origin,target,null,out chosen); } while(rescue.Pending);
        Check(!found,"recorded rescue cannot route through the surface");

        foreach (var autonomous in new[]{true,false})
        {
            ServerConfig.MultiStep=new(); Time.time=1; Time.frameCount=0;
            Physics.Blocked=Physics.Roof=false;Physics.BlockQuery=null;Physics.DetailedQuery=null;Physics.HitCollider=null;
            NavMesh.SampleQuery=(p,r)=>(true,p);
            var path = RecordedRouteLibrary.Routes.First(r=>r.Key=="d2-gate");
            var transit = path.Points[^1];
            NavMesh.PathQuery=(a,b,p)=>
            {
                var reachable=autonomous || Vector3.Distance(a,transit)<2 || path.Points.Any(x=>Vector3.Distance(b,x)<.1);
                p.status=reachable?NavMeshPathStatus.PathComplete:NavMeshPathStatus.PathPartial;p.corners=reachable?[a,b]:[a,a];return true;
            };
            var sw=new Switch{Id="00453",transform=new(){position=target+Vector3.up}};
            var definition=new OperationDefinition{Id="d2",MapKey="rezervbase",Power=new Switch{DoorState=EDoorState.Open}};
            definition.Steps.Add(new(){Kind=OperationStepKind.Switch,Label="Bunker power",Object=definition.Power});
            definition.Steps.Add(new(){Kind=OperationStepKind.Switch,Label="D-2 gate button",Object=sw,Underground=true,Entry=origin,SwitchApproach=target});
            var squad=new Squad();squad.Members.Add(new(){Squad=squad,Position=origin});
            var world=new WaypointSystem();var plan=new OperationPlan(definition,false);plan.Main=new();squad.MainObjectives.Add(plan.Main);plan.Begin(squad);
            var initialLog=Orbit.Log.Messages.Count;
            for(int tick=0;tick<6000&&plan.Active;tick++)
            {
                Time.time+=.05f;Time.frameCount++;var calls=NavMesh.Calls;plan.Tick(squad,world,false);world.PumpWork();
                Check(NavMesh.Calls-calls<=3,"autonomous and recorded queries share the frame bound");
                if(squad.Leader.Objective.Location is {} leg){squad.Leader.Position=leg.Position;squad.Leader.Objective.Status=ObjectiveStatus.Finished;}
            }
            Check(plan.Status=="completed"&&sw.Interactions==1,"D2 operation completes through native interaction");
            var rescued=Orbit.Log.Messages.Skip(initialLog).Any(x=>x.Contains("MULTISTEP FALLBACK:"));
            Check(rescued!=autonomous,"recorded route used only after autonomous search failure");
        }
        Console.WriteLine($"PASS {checks} raid255 path progress and D2 rescue checks");
    }
}
