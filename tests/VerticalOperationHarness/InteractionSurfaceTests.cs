using EFT.Interactive;
using Orbit.Entities;
using Orbit.Navigation;
using Orbit.Systems;
using Orbit.Helpers;
using UnityEngine;
using UnityEngine.AI;

internal static class InteractionSurfaceTests
{
    private sealed class StandingDoor : Door
    {
        public override InteractionParams GetInteractionParameters(Vector3 feet)
            => new() { InteractionPosition = Vector3.zero, ViewTarget = transform.position };
    }
    static int checks;
    static readonly List<Collider> Walls = new();
    static void Check(bool ok, string message) { checks++; if (!ok) throw new Exception(message); }
    static void Reset()
    {
        OperationSwitchReach.Reset(); Walls.Clear(); Physics.Blocked=Physics.Roof=false;
        Physics.BlockQuery=null; Physics.HitCollider=null; Physics.HitDistance=0;
        Physics.DetailedQuery=(origin,direction,length,mask)=>
        {
            Collider closest=null; float nearest=length;
            foreach(var wall in Walls)
                if((mask&(1<<wall.gameObject.layer))!=0 && BoxHit(wall.bounds,new(origin,direction),length,out var hit)
                    && (hit-origin).magnitude<=nearest)
                { closest=wall; nearest=(hit-origin).magnitude; }
            Physics.HitDistance=nearest;
            return(closest!=null,closest);
        };
        NavMesh.SampleQuery=(p,r)=>(true,p); NavMesh.PathQuery=null;NavMesh.Route=null;NavMesh.Result=null;
        NavMesh.Reachable=NavMesh.SampleOk=true;NavMesh.SampleOffset=default;
        Time.time=1;Time.frameCount=0;ServerConfig.MultiStep=new();Orbit.Log.Messages.Clear();
    }
    static bool BoxHit(Bounds box,Ray ray,float length,out Vector3 point)
    {
        var low=0f; var high=length;
        var origin=new[]{ray.origin.x,ray.origin.y,ray.origin.z};
        var direction=new[]{ray.direction.x,ray.direction.y,ray.direction.z};
        var min=new[]{box.min.x,box.min.y,box.min.z};
        var max=new[]{box.center.x+box.extents.x,box.center.y+box.extents.y,box.center.z+box.extents.z};
        for(int i=0;i<3;i++)
        {
            if(Math.Abs(direction[i])<.00001f) { if(origin[i]<min[i]||origin[i]>max[i]) {point=default;return false;} continue; }
            var a=(min[i]-origin[i])/direction[i];var b=(max[i]-origin[i])/direction[i];
            if(a>b)(a,b)=(b,a);low=Math.Max(low,a);high=Math.Min(high,b);
            if(low>high){point=default;return false;}
        }
        point=ray.origin+ray.direction*low;return high>=0;
    }
    static Collider Box(string name,Vector3 center,Vector3 size,int layer,object owner=null)
    {
        var c=new Collider{name=name,bounds=new(center,size),gameObject=new(){layer=layer},Component=owner};
        c.Surface=(ray,length)=>{var ok=BoxHit(c.bounds,ray,length,out var point);return(ok,point);};
        return c;
    }
    static (Switch,Collider,Vector3) Lever(string id,Vector3 feet)
    {
        var lever=new Switch{Id=id,transform=new(){position=feet+new Vector3(0,1.5f,1)}};
        var interactive=Box("interactive handle",feet+new Vector3(0,1.5f,.65f),new(.45f,.35f,.1f),5,lever);
        var cabinet=Box("reserve_electric_switcher_BASE_BALLISTIC_metalthick",feet+new Vector3(0,1,.95f),new(1,2,.35f),0);
        lever.transform.Children=[cabinet,interactive]; Walls.Add(cabinet);
        return(lever,interactive,feet);
    }
    static (OperationPlan,Squad,WaypointSystem) Plan(WorldInteractiveObject target,Vector3 feet,OperationStepKind kind)
    {
        var squad=new Squad();squad.Members.Add(new(){Squad=squad,Position=feet});
        var waypoints=new WaypointSystem();waypoints.Setup([]);
        var definition=new OperationDefinition{Id="surface-test",Power=target as Switch??new Switch{DoorState=EDoorState.Open}};
        definition.Steps.Add(new(){Label="Local interaction",Kind=kind,Object=target});
        var plan=new OperationPlan(definition,false);squad.Operation=plan;plan.Begin(squad);
        return(plan,squad,waypoints);
    }
    static void Tick(OperationPlan plan,Squad squad,WaypointSystem waypoints,bool combat=false)
    {
        Time.time+=.3f;Time.frameCount++;plan.Tick(squad,waypoints,combat);waypoints.PumpWork();
    }
    internal static void Run()
    {
        // The recorded D2 standing point is valid. A separate Interactive-layer handle
        // sits in front of a sibling ballistic cabinet, while the switch pivot sits inside it.
        foreach(var id in new[]{"autoId_00000_D2_LEVER","00453","autoId_00632_EXFIL","custom_DesignStuff_00034",
            MultiStepCatalog.Mall+"00055",MultiStepCatalog.Mall+"00058",MultiStepCatalog.Mall+"00064",MultiStepCatalog.Mall+"00060"})
        {
            Reset();var(lever,handle,feet)=Lever(id,new(-117.733f,-14.486f,21.860f));
            Check(lever.Collider==null,"native Door-layer field is absent for Interactive-layer controls");
            var before=Beta3SwitchReach.Evaluate(feet,lever);
            Check(!before.Reachable&&before.Diagnostics.Contains("reserve_electric_switcher_BASE_BALLISTIC_metalthick"),"beta3 reproduces the reported cabinet rejection: "+id);
            var result=OperationSwitchReach.Evaluate(feet,lever);
            Check(result.Reachable&&result.Diagnostics.Contains("surface=interactive handle"),"resolve exposed collider for every lever/button: "+id);
            Check((result.Point-feet).magnitude<2,"interaction stays physically local");
            var scans=lever.transform.Scans;
            for(int i=0;i<40;i++){var calls=Physics.Calls;Check(OperationSwitchReach.Evaluate(feet,lever).Reachable,"repeat independent of bot facing");Check(Physics.Calls-calls<=8,"bounded visibility work");}
            Check(lever.transform.Scans==scans,"no per-candidate hierarchy allocations/scans");
            var(plan,squad,waypoints)=Plan(lever,feet,OperationStepKind.Switch);
            Tick(plan,squad,waypoints,true);Check(lever.Interactions==0,"combat still suspends interaction");
            Tick(plan,squad,waypoints);
            Check(lever.Interactions==1&&squad.Leader.Look.Target!=lever.transform.position,"real plan interacts while looking at the surface, not cabinet pivot");
            Check(squad.Leader.Look.Type==LookType.Position,"look uses a world point");
            Tick(plan,squad,waypoints);
            Check(plan.Status=="completed"&&squad.Leader.Look.Target==null,"completion releases interaction-owned look");
        }

        Reset();var(sw,surface,start)=Lever("generic",Vector3.zero);
        var wall=Box("real concrete wall",new(0,1.4f,.3f),new(3,3,.1f),0);Walls.Add(wall);
        Check(!OperationSwitchReach.CanReach(start,sw),"real wall before handle blocks use");
        Walls.Remove(wall);var door=Box("closed door",wall.bounds.center,wall.bounds.size,4);Walls.Add(door);
        Check(!OperationSwitchReach.CanReach(start,sw),"closed door before handle blocks use");Walls.Remove(door);
        Check(!OperationSwitchReach.CanReach(new(0,0,2),sw),"cabinet rear cannot activate front handle");
        Check(!OperationSwitchReach.CanReach(new(0,4,0),sw),"other floor cannot activate handle");
        Check(!OperationSwitchReach.CanReach(new(0,0,-4),sw),"distance limit still applies");
        surface.enabled=false;Check(!OperationSwitchReach.CanReach(start,sw),"disabled Interactive collider never falls back to pivot");surface.enabled=true;
        surface.gameObject.activeInHierarchy=false;Check(!OperationSwitchReach.CanReach(start,sw),"inactive surface cannot activate");surface.gameObject.activeInHierarchy=true;
        sw.DirectionAllowed=v=>v.z<0;Check(OperationSwitchReach.Evaluate(start,sw).Reason=="interaction-side","native allowed interaction side respected");sw.DirectionAllowed=null;
        surface.Component=new Switch();Check(!OperationSwitchReach.CanReach(start,sw),"another object's surface never grants access");surface.Component=sw;
        Walls.Clear();surface.Surface=(r,d)=>(false,default);
        Check(OperationSwitchReach.Evaluate(start,sw).Reason=="no-collider-surface","registered geometry miss cannot bypass via pivot");
        Reset();(sw,surface,start)=Lever("moved",Vector3.zero);
        Check(OperationSwitchReach.CanReach(start,sw),"surface cached for scene object");
        sw.transform.Children=[];OperationSwitchReach.Reset();
        Check(!OperationSwitchReach.CanReach(start,sw),"raid reset discards previous collider cache");
        Reset();(sw,surface,start)=Lever("far",Vector3.zero);
        Check(!OperationSwitchReach.CanReach(new(100,0,0),sw)&&sw.transform.Scans==0,"far checks do not scan scene geometry");

        // A locked door can be far away from its reader. Both approach and activation
        // must test the linked reader's visible surface and its own standing point.
        Reset();var card=new KeycardDoor{DoorState=EDoorState.Locked,transform=new(){position=new(100,0,0)}};
        var proxy=new InteractiveProxy{Link=card,ViewOffset=new(0,1.4f,1)};card.Proxies=[proxy];
        var panel=Box("reader plate",new(0,1.4f,.8f),new(.4f,.4f,.1f),5,proxy);proxy.transform.Children=[panel];
        Walls.Add(Box("reader cabinet",new(0,1.4f,1),new(1,2,.25f),0));
        var step=new OperationStep{Object=card,Kind=OperationStepKind.Access};
        Check(step.CanInteract(Vector3.zero)&&step.InteractionPoint.x<1,"remote door resolves actual local reader");
        Check(!step.CanInteract(new(100,0,0)),"standing at distant door does not scan remote reader");
        var solid=Box("wall before reader",new(0,1.4f,.35f),new(2,3,.1f),0);Walls.Add(solid);
        Check(!step.CanInteract(Vector3.zero)&&!step.InteractionCheck(Vector3.zero),"same obstruction applies to planning and activation");Walls.Remove(solid);
        var(cardPlan,team,world)=Plan(card,Vector3.zero,OperationStepKind.Access);
        Tick(cardPlan,team,world);
        Check(card.UnlockCalls==1&&card.ScanPrepared,"native scan still needs prepared interaction and no inventory card");
        Check(team.Leader.Look.Target is {} looked&&looked.x<1,"look points at reader, never distant door");
        Tick(cardPlan,team,world);Check(cardPlan.Status=="completed"&&team.Leader.Look.Target==null,"card scan completes and clears look");
        card.DoorState=EDoorState.Locked;proxy.Link=new Door();
        Check(OperationSwitchReach.Evaluate(Vector3.zero,card).Reason=="missing-reader","unlinked proxy cannot activate another door");

        // Normal door interactions also use their exposed leaf, preserving locked-door semantics.
        Reset();var normal=new Door{DoorState=EDoorState.Locked,transform=new(){position=new(0,1,1)}};
        normal.Collider=Box("door leaf",new(0,1,1),new(1,2,.15f),4,normal);Walls.Add(normal.Collider);
        var(normalPlan,normalTeam,normalWorld)=Plan(normal,Vector3.zero,OperationStepKind.Access);
        Tick(normalPlan,normalTeam,normalWorld);Check(normal.UnlockCalls==1,"ordinary door unlock remains native");
        for(int i=0;i<30&&normalPlan.Active;i++)Tick(normalPlan,normalTeam,normalWorld);
        Check(normal.DoorState==EDoorState.Open&&normal.Interactions==1&&normalPlan.Status=="completed","unlock then open completes exactly once");

        // Exercise the actual RushPlan and shared approach predicate, awake and dormant.
        foreach(var dormant in new[]{false,true})
        {
            Reset();ServerConfig.Rush=new();
            NavMesh.SampleQuery=(p,r)=>(true,new Vector3(p.x,0,p.z));
            var marked=new StandingDoor{Id="marked-surface",DoorState=EDoorState.Locked,transform=new(){position=new(0,1,1)}};
            marked.Collider=Box("marked leaf",new(0,1,1),new(1,2,.15f),4,marked);Walls.Add(marked.Collider);
            var site=new Orbit.Settings.RushPoint{Id="surface-room",Name="surface room",Kind="Marked",DoorId=marked.Id,X=2.5f,Radius=2,LootZ=2};
            var rush=new RushPlan("Marked",[site],1);var main=new MainObjective{Type=MainObjectiveType.Rush,Rush=rush};rush.Main=main;
            var squad=new Squad();squad.Members.Add(new(){Squad=squad,IsDormant=dormant,Position=new(-5,0,0)});squad.MainObjectives=[main];
            var waypoints=new WaypointSystem();waypoints.Setup([site]);waypoints.Door(marked);
            var calls=LookSystem.Calls;var lookedAtLeaf=false;var testedEarlyArrival=false;
            for(int i=0;i<120&&!main.Completed;i++)
            {
                Time.time+=.25f;Time.frameCount++;rush.Tick(squad,waypoints,false);waypoints.PumpWork();
                if(squad.Leader.Look.Target is {} look)lookedAtLeaf|=(look-marked.transform.position).magnitude>.01f;
                if(squad.Leader.Objective.Location is {} order)
                {
                    if(!testedEarlyArrival && order.RadiusSqr < .1f)
                    {
                        testedEarlyArrival=true;
                        squad.Leader.Position=order.Position+new Vector3(.65f,0,0);
                        squad.Leader.Objective.Status=ObjectiveStatus.None;
                        Time.time+=.25f;Time.frameCount++;rush.Tick(squad,waypoints,false);
                        Check(marked.UnlockCalls==0 && squad.Leader.Objective.Location==order,
                            "door approach continues inside old one-metre disk without interacting or consuming retries");
                    }
                    squad.Leader.Position=order.Position;squad.Leader.Objective.Status=ObjectiveStatus.Finished;
                }
            }
            Check(marked.UnlockCalls==1&&marked.DoorState==EDoorState.Open,"marked-room native unlock and open survive surface checks");
            Check(main.Completed&&rush.Status=="completed"&&lookedAtLeaf,"marked room still reaches interior and finishes; look selects surface");
            Check(dormant?LookSystem.Calls==calls:LookSystem.Calls>calls,"dormant operators do not invoke awake steering");
            Check(squad.Leader.Look.Target==null,"marked completion clears owned look");
            Check(testedEarlyArrival,"marked approach uses a precise interaction arrival radius");
        }
        foreach (var status in new[] { ObjectiveStatus.Finished, ObjectiveStatus.Failed })
            foreach (var obstacle in new[] { "none", "wall", "grill", "wrong-side", "distance", "busy", "stale-user", "already-open", "rejected" })
                MarkedDoorWake(status, obstacle);
        Reset();Physics.DetailedQuery=null;
        Console.WriteLine($"PASS {checks} interaction surface regressions (beta3 cabinet failure, all controls, proxies, blockers, look and budgets)");
    }

    private static void MarkedDoorWake(ObjectiveStatus moverStatus, string obstacle)
    {
        Reset();
        ServerConfig.Rush = new();
        NavMesh.SampleQuery = (p, r) => (true, new Vector3(p.x, 0, p.z));
        var door = new StandingDoor { Id = "dorms314", DoorState = EDoorState.Locked, transform = new() { position = new(0, 1, 1) } };
        door.Collider = Box("door leaf", door.transform.position, new(1, 2, .15f), 4, door);
        Walls.Add(door.Collider);
        var site = new Orbit.Settings.RushPoint { Id = "room", Name = "Dorms 314", Kind = "Marked", DoorId = door.Id, X = 2.5f, Radius = 2, LootZ = 2 };
        var rush = new RushPlan("Marked", [site], 1);
        var team = new Squad();
        var actor = new Agent { Squad = team, IsDormant = true };
        team.Members.Add(actor);
        rush.Main = new() { Type = MainObjectiveType.Rush, Rush = rush };
        team.MainObjectives.Add(rush.Main);
        var world = new WaypointSystem();
        world.Setup([site]);
        world.Door(door);
        int calls = 0;
        world.OpenRushDoor = (op, target) => {
            calls++;
            Check(!op.IsDormant && target == door, "the awake actor opens the same door");
            if (obstacle == "rejected") return false;
            target.DoorState = EDoorState.Interacting;
            return true;
        };
        void Advance()
        {
            Time.time += .25f;
            Time.frameCount++;
            rush.Tick(team, world, false);
            world.PumpWork();
        }
        for (int i = 0; i < 120 && door.UnlockCalls == 0; i++)
        {
            Advance();
            if (actor.Objective.Location is {} order)
            {
                actor.Position = order.Position;
                actor.Objective.Status = ObjectiveStatus.Finished;
            }
        }
        Check(door.UnlockCalls == 1 && calls == 0, "ghost unlock precedes wake");
        var handle = actor.Position;
        actor.IsDormant = false;
        actor.Position = handle + new Vector3(obstacle == "distance" ? 3 : 1.5f, 0, 0);
        actor.Objective.Status = moverStatus;
        // A separate wall must be outside the frame. SPT 5 accepts a door's overlapping metal bars.
        if (obstacle == "grill") Walls.Add(Box("Metal", new(.75f, 1f, .5f), new(.25f, 4f, 2f), 0));
        if (obstacle == "wall") Walls.Add(Box("blocking wall", new(1.2f, 1f, .5f), new(.25f, 4f, 2f), 0));
        if (obstacle == "wrong-side") door.DirectionAllowed = direction => direction.x > -.4f;
        if (obstacle == "already-open") door.DoorState = EDoorState.Open;
        if (obstacle is "busy" or "stale-user") door.InteractingPlayer = new();
        if (obstacle == "busy") door.DoorState = EDoorState.Interacting;
        Advance();
        var blocked = obstacle is "wall" or "distance" or "wrong-side";
#if SPT5
        if (obstacle == "grill")
            Check(Orbit.Log.Messages.Any(line => line.Contains("reason=door-own-geometry")), "the door grill is recognized");
#else
        // On 4.1, a collider without a door owner is a separate obstacle.
        blocked |= obstacle == "grill";
#endif
        if (obstacle == "already-open")
        {
            Check(calls == 0 && rush.Status == "entering room", "observe externally opened door without reissuing open");
            return;
        }
        if (obstacle == "busy")
        {
            Check(calls == 0 && rush.Status == "unlocking door", "respect another user's native interaction");
            door.DoorState = EDoorState.Shut;
            // EFT may retain InteractingPlayer after the animation finishes.
            Advance();
        }
        if (blocked)
        {
            Check(calls == 0 && actor.Objective.Location == null && rush.Status == "approach", $"reroute blocked or out-of-range actor ({obstacle}, {moverStatus})");
            string diagnostic = obstacle switch {
                "grill" => "blocker=Metal", "wall" => "blocker=blocking wall",
                "wrong-side" => "reason=interaction-side", _ => "reason=interaction-position"
            };
            Check(Orbit.Log.Messages.Any(l => l.Contains(diagnostic)), "log the physical rejection");
            // Only the original handle position is reachable on this narrow landing.
            NavMesh.SampleQuery = (p, r) => (true, handle);
            for (int i = 0; i < 100 && calls == 0; i++)
            {
                Advance();
                if (actor.Objective.Location is {} order)
                {
                    Check(order.Position == handle, "valid handle remains eligible on retry");
                    actor.Position = order.Position;
                    actor.Objective.Status = ObjectiveStatus.Finished;
                }
            }
        }
        Check(calls == 1 && door.UnlockCalls == 1, "open from real reachable position without a duplicate unlock");
        if (obstacle == "rejected")
        {
            for (int i = 0; i < 12; i++) Advance();
            Check(calls == 1, "rejected native open keeps its retry cooldown after wake");
            return;
        }
        if (obstacle is "none" or "busy")
            Check(Orbit.Log.Messages.Count(l => l.Contains("open-requested") && l.Contains("ghost=False")) == 1, "one diagnostic for an accepted off-anchor request");
        for (int i = 0; i < 25; i++) Advance();
        Check(calls == 1 && rush.Status == "opening door", "wait for the native opening animation");
        door.DoorState = EDoorState.Open;
        Advance();
        Check(rush.Status == "entering room" && !rush.Main.Completed, "enter only after observing open state");
    }
}
