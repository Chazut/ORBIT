using System;
using System.Linq;
using EFT.Interactive;
using Orbit;
using Orbit.Entities;
using Orbit.Navigation;
using UnityEngine;

internal static class LootAccessTests
{
    internal static void Run(Action<bool,string> check)
    {
        check(LootProximity.WithinReach(default,new Vector3(1,2.1f,0)), "room reach includes a shelf at the limit");
        check(!LootProximity.WithinReach(default,new Vector3(.8f,0,.8f)), "room reach is radial");
        check(!LootProximity.WithinReach(default,new Vector3(0,2.11f,0)), "room reach excludes another floor");
        foreach(var pair in new[]{(WaypointCategory.ContainerLoot,(InteractableObject)new LootableContainer()),
            (WaypointCategory.LooseLoot,(InteractableObject)new LootItem()),(WaypointCategory.Corpse,(InteractableObject)new Corpse())})
        {
            var target=pair.Item2;target.transform.position=new(2,1,2);
            if (target is Corpse body) body.Pelvis = new Transform { position = new(.6f,.1f,0) };
            var test=new Scenario(false,pair.Item1,1,target);test.Bot.Position=new(.5f,0,0);
            Physics.Blocked=true;Physics.FirstHit=new Collider{name="concrete_wall"};
            test.Run(3,false);
            check(test.Bot.Objective.Status!=ObjectiveStatus.Looting,"wall prevents actual loot arrival: "+pair.Item1);
            check((Physics.LastTarget-LootVisibility.Target(target)).sqrMagnitude<.001f,"ray follows actual target, not navmesh floor");
            check(Log.Messages.Count(x=>x.Contains("LOOT APPROACH BLOCKED"))==1,"blocked approach diagnostic does not repeat per tick");
            Physics.FirstHit=new Collider{transform=new Transform{parent=target.transform}};
            test.Run(3,false);
            check(test.Bot.Objective.Status==ObjectiveStatus.Looting,"own collider permits loot: "+pair.Item1);
        }
        var drawer=new LootableContainer{Collider=new Collider{bounds=new Bounds{min=new(5,1,2),max=new(6,2,3)}}};
        check((LootVisibility.Target(drawer)-drawer.Collider.bounds.center).sqrMagnitude==0,"drawer ray uses interaction collider center");
        var bag = new LootableContainer(); bag.transform.position = new(2,1,2);
        var prop = new Transform(); prop.Components[typeof(LODGroup)] = new LODGroup();
        prop.ChildComponents.Add(bag); bag.transform.parent = prop;
        var shell = new Collider { name="scontainer_bag_sport_BALLISTIC_fabric", transform=new Transform { parent=prop } };
        Physics.Blocked = true; Physics.FirstHit = shell;
        check(LootVisibility.Check(Vector3.up,bag,out _),"raid442 sports bag sibling shell is owned by the container");
        shell.name="other_prop_mesh";
        check(LootVisibility.Check(Vector3.up,bag,out _),"ownership does not depend on a hardcoded collider name");
        var bagScenario = new Scenario(false,WaypointCategory.ContainerLoot,1,bag);
        Physics.Blocked=true; Physics.FirstHit=shell;
        bagScenario.Bot.Position=new(.5f,0,0); bagScenario.Run(3,false);
        check(bagScenario.Bot.Objective.Status==ObjectiveStatus.Looting,"sibling shell permits actual loot arrival");
        var bagGuard = new LootAccessGuard();
        check(bagGuard.Check(1,false,Vector3.up,bag,out _),"same wall rule applies during a search");
        Physics.FirstHit = new Collider { name="concrete_wall" };
        check(!bagGuard.Check(2,false,Vector3.up,bag,out _),"external wall still interrupts a bag search");
        Physics.FirstHit = new Collider { name="scontainer_bag_sport_BALLISTIC_fabric", transform=new Transform { parent=new Transform() } };
        check(LootVisibility.Check(Vector3.up,bag,out _),"unrelated prop is not a partition");
        foreach(var distance in new[]{1.3f,1.4f,2.1f})
        foreach(var blocked in new[]{false,true})
        foreach(var floor in new[]{false,true})
        {
            var test=new Scenario(false,WaypointCategory.Synthetic,1);
            test.Bot.Squad.CorpseEscort.Target=test.Bot.Objective.Location;
            test.Bot.Position=new(distance,0,0);test.Bot.Objective.Status=ObjectiveStatus.Moving;
            test.Bot.Movement.Status=MovementStatus.Stopped;test.Waypoints.FloorReached=floor;
            Physics.Blocked=blocked;Physics.FirstHit=blocked?new Collider{name="wall"}:null;
            test.Run(3,false);
            check((test.Bot.Objective.Status==ObjectiveStatus.Finished)==(distance<=2&&!blocked&&floor),
                $"corpse escort stopped {distance}: bounded arrival, clear wall and correct floor");
        }
        Physics.Blocked=false;Physics.FirstHit=null;
        var guard=new LootAccessGuard();var queries=Physics.SightQueries;
        for(var i=0;i<100;i++)check(guard.Check(10,false,Vector3.up,drawer,out _),"session stays accessible");
        check(Physics.SightQueries==queries+2,"one segment checked in both directions per frame across all loot continuations");
        Physics.Blocked=true;Physics.FirstHit=new Collider{name="wall"};
        check(!guard.Check(11,false,Vector3.up,drawer,out _),"wall interrupts next continuation");
        check(!guard.Check(12,true,Vector3.up,drawer,out _),"ghost checks the same wall");
        check(!guard.Check(12,false,Vector3.up,drawer,out _),"awake check also observes the wall");
        Physics.Blocked=false;Physics.FirstHit=null;
        check(guard.Check(13,false,Vector3.up,drawer,out _),"new open session can proceed");
        guard.Reset();queries=Physics.SightQueries;
        check(guard.Check(13,false,Vector3.up,drawer,out _)&&Physics.SightQueries==queries+2,"new session rechecks even in same frame");
        check(!guard.Check(14,false,Vector3.up,null,out _),"missing target cannot pass access guard");
        guard.CompleteLoosePickup(false);
        check(!guard.Check(14,false,Vector3.up,null,out _),"failed transaction cannot bypass missing target");
        guard.CompleteLoosePickup(true);
        check(guard.Consumed && guard.Check(15,false,Vector3.up,null,out _),"successful loose pickup may finish after world object is destroyed");
        guard.Reset();
        check(!guard.Consumed && !guard.Check(15,false,Vector3.up,null,out _),"consumed loose item does not bypass the next session");
        check(guard.Check(16,false,Vector3.up,drawer,out _),"live next target is checked");
        check(!guard.Check(16,false,Vector3.up,null,out _),"target disappearing in same frame invalidates cached access");
    }
}
