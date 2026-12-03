using Orbit.Entities;
using Orbit.Navigation;
using Orbit.Systems;
using UnityEngine;
using UnityEngine.AI;

internal static class Raid266Tests
{
    private static int _checks;
    private static void Check(bool value, string reason)
    { _checks++; if (!value) throw new Exception("raid266: " + reason); }

    private static (Squad squad, WaypointSystem world, MainObjective main, MainObjectiveApproach plan) Setup()
    {
        Time.time = 1; Time.frameCount = 0;
        NavMesh.SampleQuery = (p, r) => (Math.Abs(p.y + 48.44f) <= r, new(p.x, -48.44f, p.z));
        NavMesh.PathQuery = null; NavMesh.Route = null; NavMesh.Result = null; NavMesh.Reachable = true;
        var squad = new Squad(); squad.Members.Add(new() {Squad=squad, Position=new(296.38f,-50.43f,209.92f)});
        var world = new WaypointSystem(); world.Setup([]);
        var main = new MainObjective {Type=MainObjectiveType.LootValue, Position=new(127.5f,0,147.5f)};
        main.CellCoords = world.WorldToCell(main.Position); squad.MainObjectives.Add(main);
        return (squad,world,main,new());
    }

    private static Waypoint Add(WaypointSystem world, Vector3 at, WaypointCategory category = WaypointCategory.ContainerLoot)
    {
        var point = new Waypoint(world.NewRuntimeWaypointId(),category,"ground",at,1,new(),new(),null);
        world.Add(point); return point;
    }

    private static void Tick(MainObjectiveApproach plan, Squad squad, WaypointSystem world, float dt=.5f, bool combat=false)
    {
        Time.time += dt; Time.frameCount++;
        var before = NavMesh.Calls;
        plan.Tick(squad,world,combat); world.PumpWork();
        Check(NavMesh.Calls-before<=3,"bounded route queries per slice");
    }

    internal static void Run()
    {
        var (s,w,m,p) = Setup();
        var ground = Add(w,new(126.29f,-48.44f,131.55f)); // Recorded ground position in KING's target cell.
        for (var i=0;i<140&&!p.Owns(s.Leader);i++) Tick(p,s,w);
        Check(p.Owns(s.Leader),"KING obtains a verified route to the area");
        Check(s.Leader.Objective.Location.Position==ground.Position,"KING targets real ground instead of Y=0");
        Check(m.Position.y==0&&!m.Completed,"2D main anchor and pending objective preserved");
        s.Leader.Position=ground.Position; Tick(p,s,w);
        Check(!p.Owns(s.Leader)&&!m.Completed,"area entry hands back to ordinary looting");

        (s,w,m,p)=Setup();
        s.Leader.Position=new(0,-50,0);m.Position=new(30,0,0);
        var quest=new MainObjective{Type=MainObjectiveType.Quest,Position=new(40,-50,0)};
        s.MainObjectives.Add(quest);
        Check(p.Select(s)==m,"nearby horizontal area is not penalized by artificial altitude");
        m.Completed=true;Check(p.Select(s)==quest,"completed area gives way to the next main");

        var progress=new OperationProgress();
        var target=new Vector3(127.5f,0,147.5f);
        Check(progress.Observe(new(296.38f,-50.43f,209.92f),target,0,true),"first observation initializes area progress");
        Check(!progress.Observe(new(296.92f,-49.34f,230.03f),target,35,true),"KING's recorded uphill detour is not progress");
        Check(!progress.Observe(new(306.67f,-48.33f,232.79f),target,100,true),"second recorded climb cannot reset stall");
        progress.ReachedLeg(); progress.ReachedLeg();
        Check(progress.Stalled(100),"two detours without horizontal gain remain stalled");
        Check(progress.Observe(new(286.38f,-65,209.92f),target,101,true),"horizontal advance counts even when descending");
        Check(!progress.Stalled(101),"real horizontal gain resets stall");
        progress.Reset(); progress.Observe(new(0,0,0),new(100,15,0),0);
        Check(progress.Observe(new(-5,5,0),new(100,15,0),10),"default vertical objective still recognizes stair detour");
        progress.BeginLeg([new(0,0,0),new(-20,0,0),new(-20,0,20)],10);
        progress.ObserveLeg(new(0,0,0),10);progress.ObserveLeg(new(-5,0,0),12);
        Check(progress.AdvancingAlongLeg(13),"native path detours retain leg progress");

        (s,w,m,p)=Setup();
        Add(w,new(150,-48.44f,150));
        for(var i=0;i<125&&!p.Owns(s.Leader);i++)
        {s.Leader.Position+=new Vector3(0,.025f,0);Tick(p,s,w);}
        Check(p.Owns(s.Leader),"climbing in place cannot indefinitely postpone the approach");

        (s,w,m,p)=Setup();
        Add(w,new(140,-48.44f,140));
        for(var i=0;i<150;i++){s.Leader.Position+=new Vector3(-.11f,0,0);Tick(p,s,w);}
        Check(!p.Owns(s.Leader),"ordinary horizontal progress keeps opportunistic POIs in control");

        (s,w,m,p)=Setup();
        var calls=NavMesh.Calls;
        Check(!w.TryMainApproachDestination(s,m,out _),"empty area does not fabricate a Y=0 destination");
        Add(w,new(180,-48,150),WaypointCategory.Exfil);
        Add(w,new(181,-48,150),WaypointCategory.Quest);
        Add(w,new(182,-48,150),WaypointCategory.Corpse);
        Check(!w.TryMainApproachDestination(s,m,out _),"unrelated exfil, quest and corpse are not travel anchors");
        var blocked=Add(w,new(190,-48,150));w.MainApproachUnreachable.Add(blocked.Id);
        var door=Add(w,new(185,-48,150));w.MainApproachDoorBlocked.Add(door.Id);
        var usable=Add(w,new(160,-48,150),WaypointCategory.Synthetic);
        Check(w.TryMainApproachDestination(s,m,out var dest)&&dest==usable.Position,"known access failures excluded");
        Check(NavMesh.Calls==calls,"destination resolution does not add path queries");
        var before=m.CellCoords;m.CellCoords=new(-1,0);
        Check(!w.TryMainApproachDestination(s,m,out _),"invalid cell handled without scan");m.CellCoords=before;
        w.Cells[before.x,before.y].Waypoints.Clear();
        for(var i=0;i<180;i++)Tick(p,s,w);
        Check(!p.Owns(s.Leader)&&!m.Completed,"missing ground defers without completing or cancelling main");

        foreach(var kind in new[]{MainObjectiveType.Quest,MainObjectiveType.Kills})
        {
            (s,w,m,p)=Setup(); m.Type=kind;m.Position=new(127.5f,15,147.5f);
            m.ZoneFloorId=kind==MainObjectiveType.Kills?"upstairs":null;
            Add(w,new(127.5f,-48,147.5f));
            Check(!m.HasAreaAnchor,"precise quest and scoped kill retain vertical semantics");
            Check(w.TryMainApproachDestination(s,m,out dest)&&dest==m.Position,"precise target is not grounded to another floor");
            NavMesh.SampleQuery=(q,r)=>(true,q);
            s.Leader.Position=new(127.5f,0,147.5f);
            for(var i=0;i<140&&!p.Owns(s.Leader);i++)Tick(p,s,w);
            Check(p.Owns(s.Leader)&&s.Leader.Objective.Location.Position.y==15,"same cell at wrong floor does not end approach");
            Tick(p,s,w,combat:true);Check(!p.Owns(s.Leader)&&!m.Completed,"combat releases travel while retaining objective");
        }
        (s,w,m,p)=Setup();m.Type=MainObjectiveType.Kills;
        Check(m.HasAreaAnchor,"all-floor Kill zone is horizontal even with nonzero native anchor");
        m.Position=new(150,8,150);Check(m.HasAreaAnchor,"area classification does not guess from Y==0");
        m.Operation=new OperationPlan(new(){Id="test"},false);
        Check(!m.HasAreaAnchor,"operation target retains its own interaction navigation");

        // Pending search resumes only on the ordinary strategy cadence. Do not optimize away guards.
        (s,w,m,p)=Setup();Add(w,new(126.29f,-48.44f,131.55f));
        NavMesh.SampleQuery=(q,r)=>(true,q);
        NavMesh.PathQuery=(a,b,path)=>{
            var complete=Vector3.Distance(a,b)<100;
            path.status=complete?NavMeshPathStatus.PathComplete:NavMeshPathStatus.PathPartial;
            path.corners=complete?[a,b]:[a,Vector3.MoveTowards(a,b,70)];return true;
        };
        for(var i=0;i<124;i++)Tick(p,s,w);
        Check(!p.Owns(s.Leader),"first pending search leaves actor available to guard");
        calls=NavMesh.Calls;
        for(var frame=0;frame<20;frame++){Time.time+=.01f;Time.frameCount++;w.PumpWork();}
        Check(NavMesh.Calls==calls&&!p.Owns(s.Leader),"pending search is not accelerated through the frame queue");
        for(var i=0;i<50&&!p.Owns(s.Leader);i++)Tick(p,s,w);
        Check(p.Owns(s.Leader),"normal cadence eventually produces a native leg");
        s.Leader.Position=s.Leader.Objective.Location.Position;s.Leader.Objective.Status=ObjectiveStatus.Finished;
        Tick(p,s,w);Check(!p.Owns(s.Leader),"arrival releases the leg for the next guard pause");
        calls=NavMesh.Calls;
        for(var frame=0;frame<20;frame++){Time.time+=.01f;Time.frameCount++;w.PumpWork();}
        Check(NavMesh.Calls==calls,"between-leg search also keeps its original cadence");
        Console.WriteLine($"PASS {_checks} raid266 checks: real ground, horizontal progress, precise floors and guard cadence");
    }
}

namespace Orbit.Systems
{
    public partial class WaypointSystem
    {
        public readonly HashSet<int> MainApproachUnreachable=new(),MainApproachDoorBlocked=new();
        private bool IsValidCell(Vector2Int c)=>c.x>=0&&c.x<_gridSize.x&&c.y>=0&&c.y<_gridSize.y;
        internal bool IsSquadKnownUnreachable(Squad s,int id)=>MainApproachUnreachable.Contains(id);
        private bool CanSelectMemberDoorTarget(Squad s,Waypoint p)=>!MainApproachDoorBlocked.Contains(p.Id);
    }
}
