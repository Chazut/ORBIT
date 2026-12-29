using Orbit.Entities;
using Orbit.Navigation;
using Orbit.Settings;
using Orbit.Zones;
using UnityEngine;
public enum CoverLevel { Stay,Sit }
public enum CoverType { Wall,Foliage,Other }
namespace UnityEngine
{
    public class MonoBehaviour { public int GetInstanceID()=>GetHashCode(); }
    public class Transform { public Vector3 position; }
    public static class Time { public static float time; public static int frameCount; }
    public struct Vector2(float x,float y) { public float x=x,y=y; }
    public struct Vector3(float x,float y,float z)
    {
        public float x=x,y=y,z=z;
        public void Normalize() => this = normalized;
        public float magnitude=>MathF.Sqrt(sqrMagnitude);
        public static Vector3 down=>new(0,-1,0);
        public static float Dot(Vector3 a, Vector3 b) => a.x*b.x + a.y*b.y + a.z*b.z;
        public static float Distance(Vector3 a,Vector3 b)=>(a-b).magnitude;
        public static Vector3 MoveTowards(Vector3 a,Vector3 b,float d)=>a+(b-a).normalized*MathF.Min(d,(b-a).magnitude);
        public float sqrMagnitude=>x*x+y*y+z*z;
        public Vector3 normalized=>sqrMagnitude>0?this*(1/MathF.Sqrt(sqrMagnitude)):new();
        public static Vector3 zero=>new();
        public static bool operator ==(Vector3 a,Vector3 b)=>a.x==b.x&&a.y==b.y&&a.z==b.z;
        public static bool operator !=(Vector3 a,Vector3 b)=>!(a==b);
        public override bool Equals(object o)=>o is Vector3 v && this==v;
        public override int GetHashCode()=>HashCode.Combine(x,y,z);
        public static Vector3 up=>new(0,1,0);
        public static Vector3 operator +(Vector3 a,Vector3 b)=>new(a.x+b.x,a.y+b.y,a.z+b.z);
        public static Vector3 operator -(Vector3 a,Vector3 b)=>new(a.x-b.x,a.y-b.y,a.z-b.z);
        public static Vector3 operator *(Vector3 a,float b)=>new(a.x*b,a.y*b,a.z*b);
    }
    public struct Vector2Int(int x,int y) { public int x=x,y=y; public override string ToString()=>$"({x}, {y})"; }
    public static class Mathf
    {
 public static float Sqrt(float v)=>MathF.Sqrt(v);
        public const float PI=MathF.PI;
        public static float Abs(float x)=>MathF.Abs(x);
        public static float Min(float a,float b)=>MathF.Min(a,b);
        public static float Max(float a,float b)=>MathF.Max(a,b);
        public static int Max(int a,int b)=>Math.Max(a,b);
        public static float Clamp(float a,float b,float c)=>Math.Clamp(a,b,c);
        public static int Clamp(int a,int min,int max)=>Math.Clamp(a,min,max);
        public static int CeilToInt(float x)=>(int)MathF.Ceiling(x);
        public static float Cos(float x)=>MathF.Cos(x); public static float Sin(float x)=>MathF.Sin(x);
    }
    public static class Random
    {
        public static float value=0;
        public static int Range(int a,int b)=>a;
        public static float Range(float a,float b)=>a;
    }
    public enum QueryTriggerInteraction { Ignore, Collide }
    public class GameObject { public int layer; }
    public class Collider { public GameObject gameObject=new(); }
    public struct RaycastHit { public Vector3 point,normal; public Collider collider; }
    public static class Physics
    {
        public static bool Blocked;
        public static Func<Vector3,Vector3,bool> LinecastQuery;
        public static Func<Vector3,Vector3,(bool,RaycastHit)> GeometryQuery;
        public static bool Raycast(Vector3 origin,Vector3 dir,out RaycastHit hit,float length,int mask,QueryTriggerInteraction query) { Calls++;var r=GeometryQuery?.Invoke(origin,dir)??(false,default(RaycastHit));hit=r.Item2;return r.Item1;}
        public static int Calls;
        public static bool Linecast(Vector3 a,Vector3 b,int mask,QueryTriggerInteraction triggers) => Linecast(a,b,mask);
        public static bool Linecast(Vector3 a,Vector3 b,int mask) { Calls++;return LinecastQuery?.Invoke(a,b) ?? Blocked; }
    }
}
namespace UnityEngine.AI
{
    public enum NavMeshPathStatus { PathComplete,PathPartial,PathInvalid }
    public class NavMeshPath { public NavMeshPathStatus status; public Vector3[] corners; }
    public struct NavMeshHit { public Vector3 position; }
    public static class NavMesh
    {
        public const int AllAreas=-1;
        public static bool Reachable=true,SampleOk=true;
        public static int Calls;
        public static Vector3 SampleOffset;
        public static Func<Vector3,float,(bool,Vector3)> SampleQuery;
        public static bool SamplePosition(Vector3 p,out NavMeshHit h,float r,int areas) { var result=SampleQuery?.Invoke(p,r)??(SampleOk,p+SampleOffset);h=new(){position=result.Item2};return result.Item1; }
        public static Func<Vector3,Vector3,NavMeshPath,bool> Route;
        public static bool CalculatePath(Vector3 a,Vector3 b,int areas,NavMeshPath p) { Calls++;if(Route!=null)return Route(a,b,p);p.status=Reachable?NavMeshPathStatus.PathComplete:NavMeshPathStatus.PathPartial;p.corners=[a,b];return true; }
    }
}
namespace EFT
{
    public enum EExfiltrationStatus { RegularMode,Countdown,NotPresent,Hidden,UncompleteRequirements,AwaitsManualActivation,Pending }
    public static class LayersMaskController { public const int HighPolyWithTerrainMask=1,Foliage=2; }
    public class Health { public bool IsAlive=true; }
    public class Player { public GuardBones PlayerBones = new(); public Health HealthController=new(); }
    public class Memory { public bool HaveEnemy,IsUnderFire; }
    public enum Role { Pmc, Scav }
    public class Settings { public Role Role=Role.Pmc; }
    public class Info { public int Level=1; public Settings Settings=new(); }
    public class Profile { public string Id="profile"; public Info Info=new(); public bool PScav; }
    public class BotOwner { public Memory Memory=new(); public Profile Profile=new(); }
    public class Bot : BotOwner { }
    public class AbstractGame { public RaidTimer GameTimer=new(); }
    public class RaidTimer { public RaidDuration SessionTime=TimeSpan.FromSeconds(3600); public TimeSpan PastTime=TimeSpan.Zero; }
}
namespace EFT.Interactive
{
    public class Door { }
    public class LootableContainer:MonoBehaviour { public Transform transform=new(); }
    public enum EExfiltrationType { Individual,SharedTimer }
    public class ExfilSettings { public string Name; public EExfiltrationType ExfiltrationType; }
    public class ExfiltrationPoint:MonoBehaviour { public string name; public ExfilSettings Settings=new(); public bool Conditional; public ExfiltrationRequirement[] Requirements; public EFT.EExfiltrationStatus Status=EFT.EExfiltrationStatus.RegularMode; }
}
namespace Orbit.Helpers
{
    public static class ServerConfig
    {
        public static AmbushSettings Ambush=new();
        public static MultiStepSettings MultiStep=new() { Enabled=false };
        public static MainSettings MainObjectives=new();
        public static LootSettings Loot=new();
        public class LootSettings { public ExtractFaction ExtractAllowedFor=ExtractFaction.Pmc|ExtractFaction.PlayerScav; }
        public static PlayerScavSettings PlayerScav=new();
        public static ZoneSettings Zones=new();
        public class MainSettings { public Vector2 TimeExtractWindow=new(10,10); public bool Enabled=true,EnabledForPmc=true; public float FullLootSweepChance; public float QuestWeightScale=1,KillsWeightScale=1,LootWeightScale=1; }
        public class PlayerScavSettings { public Vector2 TimeExtractWindow=new(10,10); public bool Enabled=true; public int MainCountMin=1,MainCountMax=1; public float MainMixQuest=0,MainMixKills=1,MainMixLootValue=0; }
        public class ZoneSettings { public float ZoneRadiusScale=1,ZoneForceScale=1; }
    }
    public static class PathHelper { public static float TotalLength(Vector3[] corners)=>MathF.Sqrt((corners[1]-corners[0]).sqrMagnitude); }
}
namespace Orbit { public static class Log { public static bool InfoEnabled=true; public static readonly List<string> Messages=new(); public static void Info(string s)=>Messages.Add(s); public static void Debug(string s)=>Messages.Add(s); public static void Warning(string s)=>Messages.Add(s); } }
namespace Orbit.Entities
{
    public class Squad
    {
 public int Id=1;
        public Orbit.Sain.PersonalityProfile Personality;
        public Vector3 SpawnPosition=new(100,0,100);
        public readonly List<Agent> Members=new();
        public readonly SquadObjective Objective=new();
        internal Orbit.Systems.OperationPlan Operation;
        internal readonly Systems.CampPlan Camp=new();
        internal readonly Systems.CorpseEscort CorpseEscort=new();
        public Agent Leader=>Members.FirstOrDefault();
        public int Size=>Members.Count;
        public bool ExtractRequested,SainResolutionPending;
        public string ExtractRequestedReason; public object LootExtractSweep; public float TimeExtractThresholdSeconds=float.NaN;
        internal bool RaidTimeDeparture;
        public int CombatCallerMemberIdx=-1;
        public float GhostFightUntil;
        public Vector3? InvestigateNoisePosition;
        public Waypoint PreInterruptObjectiveLocation;
        public List<MainObjective> MainObjectives=new();
        public HashSet<int> CompletedPoiIds=new();
        public Dictionary<int,float> RecentlyVisitedPoiCooldowns=new();
    }
    public class Movement { public float Pose; }
    public class Agent
    {
        public Movement Movement = new();
        public readonly List<int> OwnKillCorpseIds = new();
        public int Id;
        public Squad Squad;
        public HashSet<int> ValueSkippedPoiIds = new();
        public bool LootEnabled = true;
        public bool IsActive=true,SoloExtractRequested,InFlight,IsDormant;
        public string BotCategory="PMC";
        public EFT.Player Player=new();
        public EFT.Bot Bot=new();
        public object LootExtractSweep;
        public Vector3 Position;
        public readonly Objective Objective=new();
        public readonly Guard Guard=new();
        public readonly Look Look=new();
        public readonly ArrivalFailures ArrivalFailures=new();
    }
    public class Guard { public CoverPoint? CoverPoint; public float WatchTimeout; }
    public enum LookType { Position, Direction }
    public class Look { public LookType Type; public Vector3? Target; }
    public class ArrivalFailures { public void Forget(int id){} }
}
namespace Orbit.Systems
{
    internal class RushPlan { }
    internal class OperationPlan { public bool Active; public OperationDefinition Definition=new(); }
    internal class OperationDefinition { public string Id; }
    internal class CorpseEscort { public bool Active; internal static bool InFlight(Agent a)=>a.InFlight; }
    public struct Cell { public List<Waypoint> Waypoints; public bool HasWaypoints => Waypoints.Count > 0; }
    public partial class WaypointSystem
    {
        internal Orbit.Sain.QuestMainPool BuildQuestDraw(Squad squad, List<Waypoint> points, ISet<int> reachable)
        {
            var spawn = squad.SpawnPosition;
            var pool = new Orbit.Sain.QuestMainPool(4f, reachable != null || spawn == Vector3.zero
                ? null : position => IsReachableFromPosition(spawn, position));
            foreach (var point in points)
                if (reachable == null || reachable.Contains(point.Id))
                    pool.Add(point, null, false);
            return pool;
        }

        public Waypoint PendingKill;
        internal Waypoint TryGetNextOwnKillCorpseForAgent(Squad squad, Agent agent)
            => PendingKill != null && agent.OwnKillCorpseIds.Contains(PendingKill.Id)
               && !squad.CompletedPoiIds.Contains(PendingKill.Id) ? PendingKill : null;
        internal string RecordedMap="";
        private readonly FrameSearchQueue _frameSearches=new();
        internal void ScheduleFrameSearch(IFrameSearch search)=>_frameSearches.Add(search);
        internal void CancelFrameSearch(IFrameSearch search)=>_frameSearches.Remove(search);
        internal void PumpFrameSearches()=>_frameSearches.Pump(UnityEngine.Time.frameCount);

        public void PumpWork()=>_objectiveWork.Pump(Time.frameCount);
        public static MultiStepStyle OperationStyle(Squad squad)=>new();
        internal MainObjective RollOperationMain(Squad squad)=>null;
        internal MainObjective RollRushMain(Squad squad)=>null;
        private Cell[,] _cells=new Cell[12,12];
        private readonly Vector2Int _gridSize=new(12,12);
        private const float _cellSize=100;
        private readonly List<Zone> _zones=new();
        private int _id=10000;
        public Cell[,] Cells=>_cells;
        public Vector2Int GridSize=>_gridSize;
        public readonly struct ZoneAnchor(Vector3 position,string floorId,Vector3 center=default,float radius=80) { public readonly Vector3 Position=position,Center=center;public readonly string FloorId=floorId;public readonly float Radius=radius; }
        public List<ZoneAnchor> Anchors=new(){new(new(120,0,100),null,new(120,0,100),80)};
        public IEnumerable<bool> ProbeZoneAnchors(Squad squad,List<ZoneAnchor> result)
        { foreach(var anchor in Anchors){result.Add(anchor);yield return true;} }
        public List<Vector2Int> GetTopLootCells()=>[new(1,1)];
        public Vector3 CellToWorld(Vector2Int c)=>new(c.x*100,0,c.y*100);
        public float SumCellLootValue(Vector2Int c)=>100;
        public int ReachabilityQueries; public bool IsReachableFromPosition(Vector3 a,Vector3 b){ReachabilityQueries++;return UnityEngine.AI.NavMesh.Reachable;}
        public int CoverQueries;
        public bool HaveCover=true;
        public WaypointSystem() { for(int x=0;x<12;x++)for(int y=0;y<12;y++)_cells[x,y].Waypoints=new(); }
        public Vector2Int WorldToCell(Vector3 p)=>new((int)(p.x/100),(int)(p.z/100));
        private static float XzDistanceSqr(Vector3 a,Vector3 b)=>(a.x-b.x)*(a.x-b.x)+(a.z-b.z)*(a.z-b.z);
        public int NewRuntimeWaypointId()=>_id++;
        private readonly Dictionary<EFT.Interactive.LootableContainer, Waypoint> _landedPoints = new();
        private Waypoint AirdropPoint(EFT.Interactive.LootableContainer drop)
        {
            if (_landedPoints.TryGetValue(drop, out var point)) return point;
            if (!UnityEngine.AI.NavMesh.SamplePosition(drop.transform.position, out var hit, 2f, UnityEngine.AI.NavMesh.AllAreas)) return null;
            return _landedPoints[drop] = new(NewRuntimeWaypointId(), WaypointCategory.ContainerLoot, "Airdrop", hit.position, 1f, new(), new(), drop) { IsAirdrop=true };
        }
        public readonly Dictionary<int,int> Claims = new();
        public void ReleaseClaim(int id,int agent) { if(Claims.TryGetValue(id,out var owner)&&owner==agent)Claims.Remove(id); }
        public bool IsClaimedByOther(int id,int agent)=>Claims.TryGetValue(id,out var owner)&&owner!=agent;
        public bool TryClaim(int id,int agent) { if(IsClaimedByOther(id,agent))return false;Claims[id]=agent;return true; }
        public bool AddRuntimeWaypoint(Waypoint point) { Add(point);return true; }
        public void Add(Waypoint w) { var c=WorldToCell(w.Position);_cells[c.x,c.y].Waypoints.Add(w); }
        public void ZoneAt(Vector3 p,float force=1,ZoneScope scope=null) { _zones.Add(new(){WorldPosition=p,Force=force,Radius=80,Scope=scope});InvalidateAmbushHotspots(); }
        private bool MatchesZoneFloor(string floor,Vector3 p)=>string.IsNullOrEmpty(floor) || floor=="upstairs" && p.y>=5;
        public Func<Vector3,List<CoverPoint>> CoverQuery;
        private void CollectCorpseEscortCover(Vector3 center,List<CoverPoint> result,bool ambush=false,AmbushSearchBudget diagnostics=null)
        {
            CoverQueries++;result.Clear();
            if(diagnostics!=null)diagnostics.NativeQueries++;
            if(CoverQuery!=null)result.AddRange(CoverQuery(center));
            else if(HaveCover)result.Add(new(center,new(1,0,0),CoverCategory.Hard,CoverLevel.Sit));
        }
        private class Zone { public float Force,Radius;public Vector3 WorldPosition;public ZoneScope Scope; }
    }
}

namespace Orbit.Tasks.Actions { internal static class GotoObjectiveAction { internal static bool IsLootableForAgent(Agent agent,Waypoint point)=>agent.LootEnabled&&point.Target!=null; } }

namespace Orbit.Api { public static class OrbitTelemetry { public static int MainObjectivesRevision; } }
namespace Orbit.Api { public class OrbitMainObjective { public string Type,AirdropStage,AirdropId; public float X,Y,Z,CampElapsed,CampTargetDuration; public bool AirdropLanded,CampHolding; } }
namespace Orbit.Helpers { public static class RoleExtensions { public static bool IsPMC(this EFT.Role r)=>r==EFT.Role.Pmc; public static bool WillBeAPlayerScav(this EFT.Profile p)=>p.PScav; } }
namespace Orbit.Sain {
 public enum PersonalityArchetype { Timmy,Cautious,Average,Aggressive,VeryAggressive }
 public class PersonalityProfile { public PersonalityArchetype Archetype;public float MainMixQuestWeight,MainMixKillsWeight=1,MainMixLootValueWeight;public int MainCount=1,TopLootCellsMax=10;public Vector2 KillsRoamDuration=new(60,60); }
 public static class PersonalityFallback { public static int PmcMainCountMin=1,PmcMainCountMax=1;public static float PmcMixQuest=0,PmcMixKills=1,PmcMixLootValue=0;public static Vector2 KillsRoamDuration=new(60,60); }
}


namespace Comfort.Common { public static class Singleton<T> where T:new() { public static T Instance=new(); } }
namespace Orbit.Helpers {
 [Flags] public enum ExtractFaction { None=0,Pmc=1,PlayerScav=2 }
 public static class ExtractRole { public static bool IsBotEnabled(this ExtractFaction f,EFT.Role r)=>r==EFT.Role.Pmc&&(f&ExtractFaction.Pmc)!=0; }
}

namespace EFT.InventoryLogic { public enum EquipmentSlot {Backpack,ArmorVest,FirstPrimaryWeapon} }
namespace EFT.Interactive {
 public enum ERequirementState { None,Empty,EmptyOrSize,HasItem,Reference,WorldEvent,ScavCooperation,TransferItem,SecretTransferItem,WearsItem,Train,SkillLevel,NotEmpty }
 public class ExfiltrationRequirement {public EFT.InventoryLogic.EquipmentSlot RequiredSlot;public ERequirementState Requirement;public string Id;}
}

namespace Orbit.Systems {
 internal static class MultiStepAccess {
  internal static bool IsConditional(EFT.Interactive.ExfiltrationPoint exit)=>exit.Conditional;
  internal static bool ExitActive(EFT.Interactive.ExfiltrationPoint exit)=>exit.Status is EFT.EExfiltrationStatus.RegularMode or EFT.EExfiltrationStatus.Countdown;
 }
}

namespace Orbit.Helpers { public enum TransitionPhase {CampSearch} public static class PerformanceJournal { public static IDisposable Measure(TransitionPhase p,string kind=null,object details=null,int squad=-1)=>new Timer(); private sealed class Timer:IDisposable {public void Dispose(){}} public static bool Enabled=true; public static readonly List<string> Events=new(); public static void Event(string kind,string profileId=null,string detail=null,int squadId=-1) { if(Enabled)Events.Add(detail); } } }

namespace Orbit.Systems
{
    internal static class MovementSystem
    {
        internal static void ResetGait(Orbit.Entities.Agent agent, float pose) => agent.Movement.Pose = pose;
    }
    internal static class LookSystem
    {
        internal static void LookToDirection(Orbit.Entities.Agent agent, Vector3 direction, float speed)
        {
            agent.Look.Type = Orbit.Entities.LookType.Direction;
            agent.Look.Target = direction;
        }
    }
}
