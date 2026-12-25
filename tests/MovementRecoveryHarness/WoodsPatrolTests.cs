using Orbit.Entities;
using Orbit.Navigation;
using Orbit.Systems;
using UnityEngine;
using UnityEngine.AI;

namespace EFT
{
    public class PatrolPoint(Vector3 position) { public Vector3 Position = position; }
    public enum PatrolType { reserved, patrolling }
    public class PatrolWay { public PatrolType PatrolType; public PatrolPoint[] Points = []; }
    public class PatrolZone { public PatrolWay[] PatrolWays = []; public PatrolPoint[] SpawnPoints = []; }
    public partial class Profile { public bool PlayerScav; public bool WillBeAPlayerScav() => PlayerScav; }
    public partial class BotOwner { public PatrolZone SpawnBotZone = new(); }
}

namespace Orbit.Entities
{
    public partial class Agent { public class Loot { public bool LootTaskRunning; } public Loot LootHandler = new(); }
}

namespace Orbit.Navigation
{
    public static class LockedDoorPath
    {
        public static bool Crosses(int door, Vector3[] corners) => door == 1;
    }
}

namespace Orbit.Systems
{
    public partial class WaypointSystem
    {
        private class DispatchSearch
        {
            public Agent Leader;
            public Squad Squad;
            public bool LocalPatrol;
            public int Queries;
            public Vector3 Origin;
        }
        private readonly NavMeshPath _reachabilityScratchPath = new();
        internal bool Door, WrongFloor;
        internal Vector3 LockedDoor;
        private List<int> CollectNearbyLockedDoors(Vector3 point, float radius)
            => Door && (point - LockedDoor).sqrMagnitude <= radius * radius ? [1] : null;
        private static bool IsSquadIslanded(Squad squad) => squad.ConsecutiveDispatchFailures >= 3;
        private static bool IsValidCell((int,int) cell) => true;
        private static Waypoint CreateVirtualWaypoint(Vector3 point, string tag) => new() { Position = point, Name = tag };
        internal Func<Vector3,Vector3,Vector3[]> Route = (a,b) => [a,b];
        internal string Preference, _mapId = "Interchange";
        private string ZoneFloorForCell(Squad squad, (int,int) coords) => Preference;
        private bool MatchesDestinationFloor(string floor, Waypoint point) => !WrongFloor
#if SPT5
            && Orbit.Zones.FloorCatalog.Matches(_mapId, floor, point.Position.x, point.Position.y, point.Position.z)
#endif
            ;
        internal Waypoint Patrol(Agent bot)
        {
            var search = new DispatchSearch{Leader=bot,Squad=bot.Squad,Origin=bot.Position};
            if (!CanPatrolLocally(search)) return null;
            var result = SearchLocalPatrol(search).FirstOrDefault(point => point != null);
            return search.LocalPatrol ? result : null;
        }
    }
}

internal static class WoodsPatrolTests
{
    internal static void Run(Action<bool,string> check)
    {
        Vector3 start = new(-704.72f, 8.10f, 102.04f);
        Vector3 point = new(-678.98f, 8.27f, 106.48f);
        Agent Bot(Vector3 p, int id)
        {
            var owner = new EFT.BotOwner { Position = p };
            var bot = new Agent { Bot = owner, Player = new(){Owner=owner}, IsActive=true,
                Squad = new(){Id=id,ConsecutiveDispatchFailures=3} };
            bot.Squad.Members.Add(bot);
            bot.Objective.Location = null;
            owner.SpawnBotZone.SpawnPoints = [new(start),new(point)];
            return bot;
        }
        Time.time=40;
        NavMesh.Sample=(p,r)=>p;
        DangerZones.Contains=_=>false;
        var system=new WaypointSystem();
        var scav=Bot(start,5);
        foreach (bool ghost in new[]{true,false})
        {
            scav.IsDormant=ghost;
            check(system.Patrol(scav)?.Position.Equals(point)==true, "Walk to a local ZoneDepo spawn in either mode");
            check(scav.Player.Teleports==0,"A local patrol cannot teleport");
        }
        foreach (Action<Agent> veto in new Action<Agent>[] {
            a=>a.Squad.ConsecutiveDispatchFailures=2, a=>a.Squad.ExtractRequested=true,
            a=>a.SoloExtractRequested=true, a=>a.Bot.Profile.PlayerScav=true, a=>a.Bot.SpawnBotZone=null,
            a=>a.PatrolCare.Surgery.Requested=true, a=>a.Bot.Memory=null,
            a=>a.Bot.Memory.IsUnderFire=true, a=>a.Bot.Memory.GoalEnemy=new(), a=>a.Squad.GhostFightUntil=60,
            a=>a.Objective.Status=ObjectiveStatus.Looting, a=>a.LootHandler.LootTaskRunning=true,
            a=>a.Squad.Members.Add(scav) })
        {
            var agent=Bot(start,1);veto(agent);
            check(system.Patrol(agent)==null,"Do not override an existing role, activity or squad");
        }
        var patrol = Bot(start, 6);
        patrol.Bot.SpawnBotZone.SpawnPoints = [];
        var way = new EFT.PatrolWay { PatrolType = EFT.PatrolType.reserved, Points = [new(point)] };
        patrol.Bot.SpawnBotZone.PatrolWays = [way];
        check(system.Patrol(patrol)==null,"Do not borrow a reserved patrol");
        way.PatrolType = EFT.PatrolType.patrolling;
        Time.time+=5;
        check(system.Patrol(patrol)?.Position.Equals(point)==true,"Allow ordinary zone patrols");
        system.Door=true;
        system.LockedDoor = start + new Vector3(3,0,0);
        check(system.Patrol(Bot(start,1))==null,"Never bypass a lock to start a patrol");
        system.Door=false;system.WrongFloor=true;
        check(system.Patrol(Bot(start,1))==null,"Respect zone floor");
        system.WrongFloor=false;
        DangerZones.Contains=p=>p.x>-701 && p.x< -695;
        check(system.Patrol(Bot(start,1))==null,"Reject a path through a hazard");
        DangerZones.Contains=_=>false;
        check(!ScavPatrol.WithinZone(start,start+Vector3.up*3+new Vector3(15,0,0)),"No floor jump");
        check(!ScavPatrol.SafeRoute(start,point,[start,point+Vector3.up*2]),"Reject snapped endpoint");
        check(!ScavPatrol.SafeRoute(start,point,[start,start+new Vector3(0,0,40),point]),"Avoid long detours");
        var last=Bot(start,1);
        last.Bot.SpawnBotZone.SpawnPoints=Enumerable.Range(0,9)
            .Select(i=>new EFT.PatrolPoint(start+new Vector3(15+i,0,0))).ToArray();
        system.ReachChecks=0;
        system.Reachable=(a,b)=>b.x>=start.x+23;
        check(system.Patrol(last)==null && system.ReachChecks==8,"Bound the number of paths in a failed dispatch");
        check(system.Patrol(last)==null && system.ReachChecks==8,"No checks during retry delay");
        Time.time+=5;
        check(system.Patrol(last)!=null && system.ReachChecks==9,"Advance beyond failed candidates");

#if SPT5
        // Interchange, cell (9,5). All 48 native zone points were outside patrol range.
        var savedTime = Time.time;
        Vector3 mall = new(273.33f, 21.325f, -46f);
        var local = new WaypointSystem {
            CellAt = p => ((int)((p.x+433f)/75f), (int)((p.z+442f)/75f))
        };
        Agent EmptyArea()
        {
            var bot = Bot(mall, 6);
            bot.Bot.SpawnBotZone.SpawnPoints = Enumerable.Range(0,48)
                .Select(i => new EFT.PatrolPoint(mall + new Vector3(45+i,0,0))).ToArray();
            return bot;
        }
        foreach (bool ghost in new[] { false, true })
        {
            var idle = EmptyArea();
            idle.IsDormant = ghost;
            check(local.Patrol(idle)==null, "Give the native zone its first attempt");
            Time.time += 5;
            var target = local.Patrol(idle);
            check(target?.Name==ScavPatrol.Tag && Vector3.Distance(mall,target.Position) is >=16 and <=22
                && local.WorldToCell(target.Position)==(9,5), "An exhausted zone can issue a short same-cell patrol");
            check(idle.Player.Teleports==0, "A radial patrol never relocates its owner");
        }

        var stalled = EmptyArea();
        var native = mall + new Vector3(15,0,0);
        stalled.Bot.SpawnBotZone.SpawnPoints = Enumerable.Range(0,8).Select(_ => new EFT.PatrolPoint(native)).ToArray();
        var probes = new List<Vector3>();
        local.Reachable = (_,b) => { probes.Add(b); return false; };
        for (int i=0; i<2; i++)
        {
            probes.Clear();
            check(local.Patrol(stalled)==null && probes.Count==8 && probes.All(p=>p.Equals(native)),
                "Try the native routes before adding radial probes");
            Time.time += 5;
        }
        probes.Clear();
        check(local.Patrol(stalled)==null && probes.Count==8 && probes.Take(4).All(p=>p.Equals(native))
            && probes.Skip(4).All(p=>!p.Equals(native)), "Native and radial probes share one eight-path budget");
        probes.Clear();
        Time.time += 14;
        check(local.Patrol(stalled)==null && probes.Count==0, "Failed radial probes respect the longer retry delay");
        Time.time += 1;
        local.Reachable = (_,b) => !b.Equals(native);
        check(local.Patrol(stalled)!=null, "Repeatedly blocked native patrols can recover with a short route");

        var guarded = EmptyArea();
        local.Patrol(guarded);
        Time.time += 5;
        var homeCell = local.CellAt;
        local.CellAt = p => p.Equals(mall) ? (9,5) : (9,6);
        local.ReachChecks = 0;
        check(local.Patrol(guarded)==null && local.ReachChecks==0, "Reject another cell before testing its route");
        local.CellAt = homeCell;
        Time.time += 5;
        local.Door = true;
        local.LockedDoor = mall;
        check(local.Patrol(guarded)==null && local.ReachChecks==4, "No radial route through a locked door");
        local.Door = false;
        Time.time += 15;
        DangerZones.Contains = p => Vector3.Distance(mall,p) is >3 and <7;
        check(local.Patrol(guarded)==null, "Reject intermediate hazards on a radial route");
        DangerZones.Contains = _ => false;

        // Interchange, cell (5,5). A third-floor hotspot covered a Scav on the second floor.
        var lobby = new Vector3(-24.221f,27.09f,-.748f);
        var hotspot = new WaypointSystem { Preference = "3rd-floor", CellAt = homeCell };
        Agent Downstairs(Vector3 origin, bool empty = false)
        {
            var bot = Bot(origin,11);
            bot.Bot.SpawnBotZone.SpawnPoints = empty ? [] : [new(origin + new Vector3(15,0,0))];
            for (int i=0; i<2; i++)
            {
                check(hotspot.Patrol(bot)==null, "The first two patrols respect the destination floor");
                Time.time+=5;
            }
            return bot;
        }
        var lower = Downstairs(lobby);
        var recovery = hotspot.Patrol(lower);
        check(recovery?.RecoveryPatrolFloor=="2nd-floor" && recovery.Name==ScavPatrol.Tag
            && hotspot.WorldToCell(recovery.Position)==hotspot.WorldToCell(lobby)
            && Vector3.Distance(lobby,recovery.Position)>16f, "Only the private radial fallback may stay downstairs");
        check(lower.Player.Teleports==0,"A scoped recovery still requires normal movement");
        var noNative = Downstairs(lobby, empty:true);
        check(hotspot.Patrol(noNative)?.RecoveryPatrolFloor=="2nd-floor", "Empty zones also wait for two failed patrols");
        var main = Downstairs(lobby);
        main.Squad.MainObjectives.Add(new());
        check(hotspot.Patrol(main)==null, "An unfinished main keeps its floor priority");
        var nativeOnly = Downstairs(lobby);
        hotspot.Reachable = (a,b) => Vector3.Distance(a,b)<16f;
        check(hotspot.Patrol(nativeOnly)==null, "A native patrol never bypasses the selected floor");
        hotspot.Reachable = (a,b) => true;
        hotspot.Preference = "3rd-floor|unknown";
        check(hotspot.Patrol(Downstairs(lobby))==null, "Invalid hotspot floors do not allow local recovery");
        hotspot.Preference = "base";
        var boundary = new Vector3(-24,33.5f,-1);
        var otherFloor = Downstairs(boundary);
        NavMesh.Sample = (p,r) => p+Vector3.up;
        check(hotspot.Patrol(otherFloor)==null, "A small height difference cannot hide a floor change");
        NavMesh.Sample = (p,r) => p;
        hotspot.Route = (a,b) => [a, Vector3.Lerp(a,b,.5f)+Vector3.up, b];
        check(hotspot.Patrol(Downstairs(boundary))==null, "A detour through another storey is not an in-place recovery");
        Time.time = savedTime;
#endif

        var external=new List<Agent>{scav,Bot(point,7),Bot(point+new Vector3(10,0,0),8)};
        var progress=scav.Stuck.SpawnProgress;
        var path=new NavMeshPath();
        NavMesh.PathCalls=0;
        NavMesh.PathResult=(a,b)=>b.Equals(point)?NavMeshPathStatus.PathComplete:NavMeshPathStatus.PathPartial;
        Time.frameCount++;
        check(!progress.ProbeComplete(scav,external,225,path,out _),"First partial route cannot authorize a teleport");
        check(!progress.ProbeComplete(scav,external,225,path,out _) && NavMesh.PathCalls==1,"One external path per frame");
        Time.frameCount++;
        check(progress.ProbeComplete(scav,external,225,path,out var ok) && ok,"Last reference can prove connectivity");
        var many = new List<Agent>{external[1]};
        for(int i=0;i<8;i++) many.Add(Bot(point+new Vector3(i+1,0,0),100+i));
        for(int i=0;i<9;i++)
        {
            Time.time+=.75f;Time.frameCount++;
            bool done=progress.ProbeComplete(scav,many,225,path,out var found);
            check(i<8 ? !done : done && found,"Slow scans still reach the last reference");
        }
        NavMesh.PathResult=null;
        var stuck=Bot(start,5);
        var movement=new MovementSystem();
        stuck.IsDormant=true;
        movement.SetAgents(new(){stuck,external[1]});
        // The live reference is valid but disconnected. Let all local landing
        // candidates fail, keeping a count separate from the wider POI search.
        int samples = 0;
        NavMesh.Sample=(p,r)=>
        {
            if (r==.75f && p.Equals(point)) return point;
            if (r==1f || r==1.75f) samples++;
            return null;
        };
        NavMesh.PathStatus=NavMeshPathStatus.PathPartial;
        Physics.Blocked=true;MovementSystem.SourceSafe=true;
        var guarding=Bot(start,15);
        guarding.IsDormant=true;
        guarding.Stuck.SpawnIslandSeenAt=1;
        guarding.Stuck.SpawnIslandPos=start;
        guarding.Bot.Position=start+new Vector3(13,0,0);
        guarding.Objective.Location=new(){Category=WaypointCategory.Synthetic,Name=ScavPatrol.Tag,
            Position=guarding.Position, RadiusSqr=16};
        guarding.Objective.Status=ObjectiveStatus.Finished;
        for(int i=0;i<120;i++)
        {
            Time.time+=1;Time.frameCount++;
            movement.SpawnTick(guarding,[guarding,external[2]]);
        }
        check(guarding.Stuck.SpawnIslandAttempts==0 && !guarding.Stuck.SpawnIslandRescued
            && guarding.Player.Teleports==0,"A completed short patrol can pause without a rescue");
        for (int tick=0;tick<35*60*4;tick++)
        {
            Time.time=1+tick*.25f;
            Time.frameCount++;
            movement.Idle(stuck);
            movement.SpawnTick(stuck,[stuck,external[1]]);
        }
        int failures=stuck.Stuck.SpawnIslandAttempts;
        check(failures is >=8 and <36,"Bound unsuccessful searches over a full Woods raid");
        check(samples is >=160 and <=5760,"Local and distant checks share the retry delay");
        check(stuck.Player.Teleports==0,"Disconnected island stays in place without safe ground");
        stuck.Bot.Position=point;
        Time.time+=1f;Time.frameCount++;
        movement.SpawnTick(stuck,[stuck,external[1]]);
        check(stuck.Stuck.SpawnIslandRescued && stuck.Stuck.SpawnIslandAttempts==0,"Movement clears stale backoff");
        Console.WriteLine($"35 minute island simulation: {failures} exhausted rescues, {samples} local samples");
    }
}
