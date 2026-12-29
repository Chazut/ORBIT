using Orbit.Entities;
using Orbit.Navigation;
using Orbit.Settings;
using Orbit.Zones;
using UnityEngine;
public static class LayersMaskController { public const int HighPolyWithTerrainMask=1,Foliage=2, DoorLayer=4, InteractiveMask=32; }
public enum CoverLevel { Stay,Sit }
public enum CoverType { Wall,Foliage,Other }
namespace UnityEngine
{
    public class Object { public static object[] Scene=[]; public static T[] FindObjectsOfType<T>(bool includeInactive)=>Scene.OfType<T>().ToArray(); }
    public class Coroutine(System.Collections.IEnumerator routine) {
        readonly Stack<System.Collections.IEnumerator> stack=new([routine]); public bool Stopped;
        public void Tick() {while(!Stopped&&stack.Count>0) {var r=stack.Peek();if(!r.MoveNext()){stack.Pop();continue;} if(r.Current is System.Collections.IEnumerator nested){stack.Push(nested);continue;}return;}}
    }
    public class MonoBehaviour { public int GetInstanceID()=>GetHashCode(); public readonly List<Coroutine> Coroutines=new(); public Coroutine StartCoroutine(System.Collections.IEnumerator r){var c=new Coroutine(r);Coroutines.Add(c);c.Tick();return c;} public void StopCoroutine(Coroutine c){c.Stopped=true;} public void RunCoroutines(){foreach(var c in Coroutines.ToArray())c.Tick();} }
    public class Transform { public string name; public Transform parent; public Vector3 position; public object[] Children=[]; public int Scans; public T[] GetComponentsInChildren<T>(bool inactive){Scans++;return Children.OfType<T>().ToArray();} public Matrix4x4 worldToLocalMatrix=>Matrix4x4.identity; public Vector3 TransformPoint(Vector3 p)=>position+p; }
    public class BoxCollider { public Transform transform=new(); public Vector3 center,size; }
    public struct Matrix4x4 { public static Matrix4x4 identity=>new(); public Vector3 MultiplyPoint3x4(Vector3 p)=>p; }
    public struct Bounds(Vector3 center,Vector3 size)
    {
        public Vector3 center=center,size=size;
        public Vector3 extents=>size*.5f; public Vector3 min=>center-extents; public Vector3 max=>center+extents;
        public bool Contains(Vector3 p)=>MathF.Abs(p.x-center.x)<=size.x*.5f && MathF.Abs(p.y-center.y)<=size.y*.5f && MathF.Abs(p.z-center.z)<=size.z*.5f;
    }
    public static class Time { public static float time; public static int frameCount; }
    public struct Vector2(float x,float y) { public float x=x,y=y; public static Vector2 operator *(Vector2 a,float v)=>new(a.x*v,a.y*v); }
    public struct Vector3(float x,float y,float z)
    {
        public float x=x,y=y,z=z;
        public void Normalize() => this = normalized;
        public float magnitude=>MathF.Sqrt(sqrMagnitude);
        public static Vector3 down=>new(0,-1,0);
        public static float Dot(Vector3 a, Vector3 b) => a.x*b.x + a.y*b.y + a.z*b.z;
        public static float Distance(Vector3 a,Vector3 b)=>(a-b).magnitude;
        public static Vector3 MoveTowards(Vector3 a,Vector3 b,float v)=>a+(b-a).normalized*MathF.Min(v,(b-a).magnitude);
        public float sqrMagnitude=>x*x+y*y+z*z;
        public Vector3 normalized=>sqrMagnitude>0?this*(1/MathF.Sqrt(sqrMagnitude)):new();
        public static Vector3 zero=>new();
        public static bool operator ==(Vector3 a,Vector3 b)=>a.x==b.x&&a.y==b.y&&a.z==b.z;
        public static bool operator !=(Vector3 a,Vector3 b)=>!(a==b);
        public override bool Equals(object o)=>o is Vector3 v && this==v;
        public override int GetHashCode()=>HashCode.Combine(x,y,z);
        public static Vector3 up=>new(0,1,0);
        public static Vector3 right=>new(1,0,0);
        public static Vector3 operator +(Vector3 a,Vector3 b)=>new(a.x+b.x,a.y+b.y,a.z+b.z);
        public static Vector3 operator -(Vector3 a,Vector3 b)=>new(a.x-b.x,a.y-b.y,a.z-b.z);
        public static Vector3 operator *(Vector3 a,float b)=>new(a.x*b,a.y*b,a.z*b); public static Vector3 operator /(Vector3 a,float b)=>a*(1/b);
    }
    public record struct Vector2Int(int x,int y) { public int x=x,y=y; public override string ToString()=>$"({x}, {y})"; }
    public static class Mathf
    {
        public const float PI=MathF.PI,Deg2Rad=MathF.PI/180; public static float Sqrt(float v)=>MathF.Sqrt(v);
        public static float Abs(float x)=>MathF.Abs(x);
        public static float Min(float a,float b)=>MathF.Min(a,b);
        public static float Max(float a,float b)=>MathF.Max(a,b);
        public static float DeltaAngle(float a,float b){var d=(b-a)%360;if(d<0)d+=360;return d>180?d-360:d;} public static float Pow(float a,float b)=>MathF.Pow(a,b);
        public static int Min(int a,int b)=>Math.Min(a,b);
        public static float Clamp(float a,float b,float c)=>Math.Clamp(a,b,c);
        public static int Max(int a,int b)=>Math.Max(a,b);
        public static int Clamp(int a,int min,int max)=>Math.Clamp(a,min,max);
        public static int CeilToInt(float x)=>(int)MathF.Ceiling(x);
        public static float Cos(float x)=>MathF.Cos(x); public static float Sin(float x)=>MathF.Sin(x);
    }
    public static class Random
    {
        public static Vector2 insideUnitCircle=>new(.5f,0);
        public static float value=0;
        public static Func<int,int,int> IntRange;
        public static int Range(int a,int b)=>IntRange?.Invoke(a,b)??a;
        public static float Range(float a,float b)=>a;
    }
    public enum QueryTriggerInteraction { Ignore, Collide }
    public class GameObject { public bool activeInHierarchy=true;public int layer; }
    public struct Ray(Vector3 origin,Vector3 direction) { public Vector3 origin=origin,direction=direction; }
    public class Collider {
        public Transform transform = new();
        public object Component; public string name="collider";public bool enabled=true;public GameObject gameObject=new();public Bounds bounds;
        public Func<Ray,float,(bool,Vector3)> Surface; public Func<Vector3,Vector3> Closest; public Vector3 ClosestPoint(Vector3 p)=>Closest?.Invoke(p)??new(Math.Clamp(p.x,bounds.min.x,bounds.center.x+bounds.extents.x),Math.Clamp(p.y,bounds.min.y,bounds.center.y+bounds.extents.y),Math.Clamp(p.z,bounds.min.z,bounds.center.z+bounds.extents.z));
        public bool Raycast(Ray ray,out RaycastHit hit,float distance){var result=Surface?.Invoke(ray,distance)??(true,bounds.center);hit=new(){point=result.Item2,collider=this};return result.Item1;}
        public T GetComponentInParent<T>() where T:class => Component as T;
    }
    public class TerrainCollider : Collider { }
    public struct RaycastHit { public Vector3 normal; public Vector3 point; public float distance; public Collider collider; }
    public static class Physics
    {
        public static bool CheckCapsule(Vector3 a,Vector3 b,float radius,int mask,QueryTriggerInteraction triggers)=>false;
        public static bool CapsuleCast(Vector3 a,Vector3 b,float radius,Vector3 direction,out RaycastHit result,float distance,int mask,QueryTriggerInteraction triggers)
        { result=default; return Blocked; }
        public static bool Blocked,Roof; public static Func<Vector3,Vector3,bool> BlockQuery; public static Collider HitCollider;
        public static float? RoomFloor;
        public static float HitDistance=0;
        public static Func<Vector3,Vector3,float,int,(bool,Collider)> DetailedQuery;
        public static bool Raycast(Vector3 origin,Vector3 direction,out RaycastHit hit,float length,int mask,QueryTriggerInteraction q) {
            if (RoomFloor.HasValue && direction.y == -1)
            {
                hit = new(){ point = new(origin.x, RoomFloor.Value, origin.z), normal = Vector3.up };
                return true;
            }
            Calls++; hit=new(){point=origin+direction*(direction.y == -1 ? 9 : HitDistance),distance=HitDistance};
            if(DetailedQuery!=null){var result=DetailedQuery(origin,direction,length,mask);hit.collider=result.Item2;return result.Item1;}
            hit.collider=HitCollider; return BlockQuery?.Invoke(origin,direction) ?? (direction.y == -1 ? Roof : Blocked);
        }
        public static int Calls;
        public static bool Linecast(Vector3 a,Vector3 b,int mask,QueryTriggerInteraction q=QueryTriggerInteraction.Ignore) { Calls++;return Blocked; }
    }
}
namespace UnityEngine.AI
{
    public enum NavMeshPathStatus { PathComplete,PathPartial,PathInvalid }
    public class NavMeshPath { public int GetCornersNonAlloc(Vector3[] buffer){var n=Math.Min(buffer.Length,corners?.Length??0);Array.Copy(corners??[],buffer,n);return n;} public NavMeshPathStatus status; public Vector3[] corners; }
    public struct NavMeshHit { public Vector3 position; }
    public static class NavMesh
    {
        public const int AllAreas=-1;
        public static Func<Vector3,Vector3[]> Route; public static Func<Vector3,Vector3,NavMeshPath,bool> PathQuery; public static Func<Vector3,float,(bool,Vector3)> SampleQuery;
        public static bool Reachable=true,SampleOk=true;
        public static int Calls;
        public static Vector3 SampleOffset;
        public static bool SamplePosition(Vector3 p,out NavMeshHit h,float r,int areas) { if(SampleQuery!=null){var result=SampleQuery(p,r);h=new(){position=result.Item2};return result.Item1;} h=new(){position=p+SampleOffset};return SampleOk; }
        public static Func<Vector3,NavMeshPathStatus> Result;
        public static bool CalculatePath(Vector3 a,Vector3 b,int areas,NavMeshPath p) { Calls++;if(PathQuery!=null)return PathQuery(a,b,p);p.status=Result?.Invoke(b)??(Reachable?NavMeshPathStatus.PathComplete:NavMeshPathStatus.PathPartial);p.corners=Route?.Invoke(b)??[a,b];return true; }
    }
}
namespace EFT
{
    public enum EExfiltrationStatus { RegularMode,Countdown,NotPresent,Hidden,UncompleteRequirements,AwaitsManualActivation,Pending }
    public static class LayersMaskController { public const int HighPolyWithTerrainMask=1,Foliage=2, DoorLayer=4, InteractiveMask=32; }
    public class Health { public bool IsAlive=true; }
    public class Hands {public EFT.InventoryLogic.Weapon Item;}
    public class Player { public GuardBones PlayerBones = new(); public string ProfileId="test"; public Vector3 Position;public Hands HandsController=new();public Profile Profile=new(); public Health HealthController=new(); }
    public class Memory { public bool HaveEnemy,IsUnderFire; public Enemy GoalEnemy; }
    public enum Role { Pmc, Scav, bossSanitar }
    public class Settings { public Role Role=Role.Pmc; }
    public class Info { public int Level=1; public Settings Settings=new(); }
    public class Profile { public string Id="profile"; public Info Info=new(); public bool PScav; }
    public class Enemy { public bool IsVisible,CanShoot=true; public Player Person=new(); }
    public class Enemies { public Dictionary<string,Enemy> EnemyInfos=new(); }
    public class Sensor { public Vector3 HeadPoint; public bool Visible=true; public bool IsPointInVisibleSector(Vector3 p)=>Visible; }
    public enum EInteractionType { Open }
    public class InteractionResult(EInteractionType t) { }
    public class Reload {public bool Reloading;}
    public class Weapons {public bool HaveBullets=true;public Reload Reload=new();}
    public class BotOwner { public bool IsDead;public Weapons WeaponManager=new();public Enemies EnemiesController=new(); public Sensor LookSensor=new(); public Memory Memory=new(); public Profile Profile=new(); }
    public class Bot : BotOwner { public string ProfileId=>Profile.Id; }
    public class AbstractGame { public RaidTimer GameTimer=new(); }
    public class RaidTimer { public RaidDuration SessionTime=TimeSpan.FromSeconds(3600); public TimeSpan PastTime=TimeSpan.Zero; }
}
namespace EFT.Interactive
{
    public enum EDoorState { Locked,Shut,Interacting,Open,Breaching }
    public class WorldInteractiveObject : MonoBehaviour { public float CurrentAngle=90; public virtual void SetUser(EFT.Player player){InteractingPlayer=player;} public class InteractionState { public bool Break {get;set;} public EDoorState ResultState {get;set;} public float Duration, ResultAngle; } public InteractionState _interaction=new(); public string name;public string Id="object";public Func<Vector3,bool> DirectionAllowed;public bool InteractsFromAppropriateDirection(Vector3 v)=>DirectionAllowed?.Invoke(v)??true;public virtual Vector3 GetViewDirection(Vector3 feet)=>transform.position;public Transform transform=new();public Collider Collider;public EDoorState DoorState=EDoorState.Shut;public bool Operatable=true;public object InteractingPlayer;public int Interactions;public virtual InteractionParams GetInteractionParameters(Vector3 p)=>new(){InteractionPosition=transform.position,ViewTarget=GetViewDirection(p)};public void LockForInteraction(){DoorState=EDoorState.Interacting;} public Action BeforeInteract; public void Interact(EFT.InteractionResult r){Interactions++;BeforeInteract?.Invoke();DoorState=EDoorState.Open;} }
    public class Switch:WorldInteractiveObject {}
    public class KeycardDoor:Door {public bool ScanPrepared; public override void Unlock(){UnlockCalls++;ScanPrepared=DoorState==EDoorState.Interacting;DoorState=ScanPrepared?EDoorState.Open:EDoorState.Locked;} public InteractiveProxy[] Proxies; public override InteractionParams GetInteractionParameters(Vector3 p)=>DoorState==EDoorState.Locked && Proxies?.Length>0 ? new(){InteractionPosition=Proxies[0].GetInteractionPosition(p),ViewTarget=Proxies[0].GetViewDirection(p)} : base.GetInteractionParameters(p);}
    public class Door:WorldInteractiveObject {public string KeyId; public bool Padlocked;public int UnlockCalls;public bool Protected,IsBroken;public float OpenAngle=90, ShutAngle;public float GetAngle(EDoorState s)=>s==EDoorState.Breaching?180:s==EDoorState.Open?OpenAngle:ShutAngle;public virtual void Unlock(){UnlockCalls++;DoorState=EDoorState.Shut;} public virtual System.Collections.IEnumerator UnlockCoroutine(){Unlock();yield break;} }

    public class InteractionParams { public Vector3 InteractionPosition,ViewTarget; }
    public class Corpse:MonoBehaviour { public Transform transform=new(); }
    public class InteractableObject:MonoBehaviour { public Transform transform=new(); }
    public class LootableContainer:InteractableObject { public Owner ItemOwner=new(); }
    public class Owner { public EFT.InventoryLogic.CompoundItem RootItem=new(); }
    public class ExfiltrationPoint:MonoBehaviour { public Collider Trigger; public T GetComponent<T>() where T:class=>Trigger as T; public string name; public ExitSettings Settings=new(); public EFT.EExfiltrationStatus Status=EFT.EExfiltrationStatus.RegularMode; } public enum EExfiltrationType { Individual,SharedTimer } public class ExitSettings {public string Name;public EExfiltrationType ExfiltrationType;}
}
namespace Orbit.Helpers
{
    public static class ServerConfig
    {
        public static RushSettings Rush=new();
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
    public static class PathHelper { public static float TotalLength(Vector3[] corners)=>corners.Zip(corners.Skip(1),(a,b)=>(a-b).magnitude).Sum(); }
}
namespace Orbit { public static class Log { public static bool InfoEnabled=true; public static readonly List<string> Messages=new(); public static void Info(string s)=>Messages.Add(s); public static void Debug(string s)=>Messages.Add(s); public static void Warning(string s)=>Messages.Add(s); } }
namespace Orbit.Entities
{
    public class Squad
    { internal readonly Orbit.Systems.BossRushLoot BossLoot=new();
        public int Id; public Orbit.Sain.PersonalityProfile Personality;
        public Vector3 SpawnPosition=new(100,0,100);
        public readonly List<Agent> Members=new();
        public readonly SquadObjective Objective=new();
        internal Orbit.Systems.OperationPlan Operation;
        internal Orbit.Systems.RushPlan Rush;
        internal readonly Systems.CampPlan Camp=new();
        internal readonly Systems.CorpseEscort CorpseEscort=new();
        public Agent Leader=>Members.FirstOrDefault();
        public int Size=>Members.Count;
        public bool ExtractRequested,SainResolutionPending;public Waypoint NearestExfilCached;public float NearestExfilCachedAt;
        public string ExtractRequestedReason; public object LootExtractSweep; public float TimeExtractThresholdSeconds=float.NaN;
        internal bool RaidTimeDeparture;
        public int CombatCallerMemberIdx=-1;
        public float GhostFightUntil;
        public Vector3? InvestigateNoisePosition;
        public Waypoint PreInterruptObjectiveLocation;
        public List<MainObjective> MainObjectives=new();
        public HashSet<int> CompletedPoiIds=new(); public HashSet<string> FailedOperationExits=new();
        public Dictionary<int,float> RecentlyVisitedPoiCooldowns=new();
    }
    public class Movement { public float Pose; }
    public class Agent
    {
        public Movement Movement = new();
        public int Id;public Waypoint SoloExtractTarget;
        public float LastHpDropTime=-999;public EFT.InventoryLogic.Weapon GhostBestWeapon;
        public Squad Squad;
        public HashSet<int> ValueSkippedPoiIds = new();
        public HashSet<int> OwnKillCorpseIds = new();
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
    public class Guard { public CoverPoint? CoverPoint;public float WatchTimeout; }
    public enum LookType { Position, Direction } public class Look { public Vector3? Target; public LookType Type; }
    public class ArrivalFailures { public void Forget(int id){} }
}
namespace Orbit.Systems
{
    internal static class ExtractCampEligibility { internal static bool Allows(EFT.Interactive.ExfiltrationPoint exit) => true; }



    internal class CorpseEscort { public bool Active; internal static bool InFlight(Agent a)=>a.InFlight; }
    public struct Cell { public List<Waypoint> Waypoints; public bool HasWaypoints => Waypoints.Count > 0; }
    public partial class WaypointSystem
    {
        internal Func<Agent,Vector3[],bool> WalkSaferoom;
        internal List<Waypoint> SaferoomLoot = new();
        private readonly HashSet<SpatialAudioRoom> _mappedLootRooms = new();
        internal void RegisterUnlockedRoom(Agent agent, EFT.Interactive.Door door) { }
        internal void CompleteRushEntry(Agent agent, EFT.Interactive.Door door) { }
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
        private bool _scanAfterStart; private object _lateTriggers; private int _questPointRevision;

        internal string RecordedMap="";
        private readonly FrameSearchQueue _frameSearches=new();
        internal void ScheduleFrameSearch(IFrameSearch search)=>_frameSearches.Add(search);
        internal void CancelFrameSearch(IFrameSearch search)=>_frameSearches.Remove(search);
        internal void PumpFrameSearches()=>_frameSearches.Pump(UnityEngine.Time.frameCount);

        public void PumpWork()=>_objectiveWork.Pump(Time.frameCount);
        private string _mapId="Shoreline", _zoneKey="Shoreline";
        public void Setup(List<RushPoint> points,string map="Shoreline") { _mapId=map.Split('@')[0];_zoneKey=map;_rushPoints=points;_rushDoors=new(); OpenRushDoor=(a,d)=>{d.DoorState=EFT.Interactive.EDoorState.Open;return true;}; }
        public void Door(EFT.Interactive.Door d)=>_rushDoors[d.Id]=d;

        public bool Exhausted=true;
        public Waypoint Loot;
        public Waypoint OwnKill; internal Waypoint TryGetNextOwnKillCorpseForAgent(Squad s, Agent a) => OwnKill;
        public bool ActualRoomSelection;
        private List<EFT.Interactive.Door> _rawLockedDoors;
        private readonly UnityEngine.AI.NavMeshPath _operationPath=new();
        internal Waypoint OperationLoot(Agent a,Vector3 pos,HashSet<int> attempted,out bool exhausted,float radius=15,MarkedRoomScope room=null,MarkedRoomProgress progress=null)
        { if(ActualRoomSelection)return ActualOperationLoot(a,pos,attempted,out exhausted,radius,room,progress); exhausted=Exhausted;return Loot!=null&&!attempted.Contains(Loot.Id)?Loot:null; }
        internal int RemainingMarkedLoot(MarkedRoomScope room,MarkedRoomProgress finalPass=null,Squad squad=null)=>ActualRoomSelection?ActualRemainingMarkedLoot(room,finalPass,squad):0;
        public bool IsUnavailableLooseLoot(Waypoint point)=>point.Target==null || !_cells[WorldToCell(point.Position).x,WorldToCell(point.Position).y].Waypoints.Contains(point);
        public void Consume(Waypoint point)=>_cells[WorldToCell(point.Position).x,WorldToCell(point.Position).y].Waypoints.Remove(point);
        public void Portal(Audio.SpatialSystem.SpatialAudioPortal p)=>_rushPortals[p.DoorID]=p;
        public static MultiStepStyle OperationStyle(Squad squad)=>new();
        internal MainObjective RollOperationMain(Squad squad)=>null;
        private Cell[,] _cells=new Cell[4,4];
        private readonly Vector2Int _gridSize=new(4,4);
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
        public int QuestQueries;
        public Func<Vector3,Vector3,bool> QuestRoute;
        public bool IsReachableFromPosition(Vector3 a,Vector3 b)
        {
            QuestQueries++;
            return QuestRoute?.Invoke(a,b) ?? UnityEngine.AI.NavMesh.Reachable;
        }
        public int CoverQueries;
        public bool HaveCover=true;
        public WaypointSystem() { for(int x=0;x<4;x++)for(int y=0;y<4;y++)_cells[x,y].Waypoints=new(); }
        public Vector2Int WorldToCell(Vector3 p)=>new((int)(p.x/100),(int)(p.z/100));
        public static float XzDistanceSqr(Vector3 a,Vector3 b)=>(a.x-b.x)*(a.x-b.x)+(a.z-b.z)*(a.z-b.z);
        public int NewRuntimeWaypointId()=>_id++;
        private Waypoint AirdropPoint(EFT.Interactive.LootableContainer drop)
        {
            if (!UnityEngine.AI.NavMesh.SamplePosition(drop.transform.position, out var hit, 2f, UnityEngine.AI.NavMesh.AllAreas)) return null;
            return new(NewRuntimeWaypointId(), WaypointCategory.ContainerLoot, "Airdrop", hit.position, 1f, new(), new(), drop) { IsAirdrop=true };
        }
        public readonly Dictionary<int,int> Claims = new();
        public void ReleaseClaim(int id,int agent) { if(Claims.TryGetValue(id,out var owner)&&owner==agent)Claims.Remove(id); }
        public bool IsClaimedByOther(int id,int agent)=>Claims.TryGetValue(id,out var owner)&&owner!=agent;
        public bool TryClaim(int id,int agent) { if(IsClaimedByOther(id,agent))return false;Claims[id]=agent;return true; }
        public bool AddRuntimeWaypoint(Waypoint point) { Add(point);return true; }
        public void Add(Waypoint w) { var c=WorldToCell(w.Position);_cells[c.x,c.y].Waypoints.Add(w); }
        public void ZoneAt(Vector3 p,float force=1,ZoneScope scope=null) { _zones.Add(new(){WorldPosition=p,Force=force,Radius=80,Scope=scope});InvalidateAmbushHotspots(); }
        public bool MatchesZoneFloorAtTarget(string floor,Vector3 target,Vector3 p)=>MatchesZoneFloor(floor,p);
        private bool MatchesZoneFloor(string floor,Vector3 p)=>string.IsNullOrEmpty(floor) || floor=="upstairs" && p.y>=5;
        internal void CollectCorpseEscortCover(Vector3 center,List<CoverPoint> result,bool ambush=false,AmbushSearchBudget diagnostics=null)
        {
            CoverQueries++;result.Clear();
            if(HaveCover)result.Add(new(center,new(1,0,0),CoverCategory.Hard,CoverLevel.Sit));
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

namespace Orbit.Api {
 public sealed class OrbitRushPoint { public string Id,Name,State;public float X,Y,Z,Radius;public int Sequence; }
 public static class OrbitDoorEvents { public static readonly Dictionary<EFT.Interactive.Door,ulong> Revisions=new(); public static ulong Revision(EFT.Interactive.Door d)=>Revisions.GetValueOrDefault(d); public enum Operation{Unlock,Open} public static void Raise(EFT.Interactive.Door d,Operation o){} }
}


namespace Orbit.Helpers { public enum TransitionPhase { StrategyObjectives,SniperPlanning,CampSearch } public static class PerformanceJournal { public static bool Enabled=true; public static void Event(string kind,string profileId=null,string detail=null,int squadId=-1) {} public static IDisposable Measure(TransitionPhase p,string s=null,object o=null,int squad=-1)=>new Timing(); private class Timing:IDisposable { public void Dispose(){} } } }

namespace EFT.InventoryLogic {
 public class SightComponent { public float Zoom=4;public float GetMaxOpticZoom()=>Zoom; }
 public class Weapon { public string WeapClass="assaultRifle"; public List<SightComponent> Sights=new(){new()};public IEnumerable<T> GetItemComponentsInChildren<T>(bool v)=>Sights.Cast<T>(); }
}
namespace Orbit.Systems {
 public static class MovementSystem { internal static void StopSniperPostShift(Orbit.Entities.Agent a){}  public static int Calls;public static void ResetGait(Agent a,float pose){Calls++;} }
 public static class LookSystem {public static void LookToPoint(Agent a,Vector3 v,float speed){Calls++;a.Look.Target=v;a.Look.Type=LookType.Position;} public static int Calls;public static void LookToDirection(Agent a,Vector3 v,float speed){Calls++;a.Look.Target=v;} }
}


namespace Orbit.Api {internal static class OrbitInteractionEvents { internal static void Raise(EFT.Interactive.WorldInteractiveObject o,EFT.EInteractionType t){} } }
namespace Orbit.Systems { public partial class WaypointSystem {internal bool TryPickCorpseEscortPosition(Agent m,Vector3 a,Vector3 b,List<CoverPoint> c,List<Vector3> d,List<Vector3> e,int i,out CoverPoint cover,int budget){cover=default;return false;} } }



namespace Orbit.Navigation { internal static class DangerZones {internal static bool IsInside(Vector3 p)=>false;} }

public class InteractiveProxy { public EFT.Interactive.WorldInteractiveObject Link; public UnityEngine.Transform transform=new(); public UnityEngine.Vector3 ViewOffset; public UnityEngine.Vector3 GetViewDirection(UnityEngine.Vector3 feet)=>transform.position+ViewOffset; public UnityEngine.Vector3 GetInteractionPosition(UnityEngine.Vector3 feet)=>transform.position; }

namespace Orbit.Systems { internal sealed class BossRushLoot { internal bool Pending=>false; internal bool Owns(Orbit.Entities.Agent a)=>false; internal void RememberKill(string role,Orbit.Navigation.Waypoint corpse){} internal bool TryGetKill(string role,out Orbit.Navigation.Waypoint corpse){corpse=null;return false;} internal void Enqueue(Orbit.Entities.Squad s,Orbit.Navigation.Waypoint p){} internal bool Tick(Orbit.Entities.Squad s,WaypointSystem w,bool combat)=>false;} }

namespace Orbit.Helpers
{
    internal static class PadlockBridge
    {
        internal static bool IsPadlocked(EFT.Interactive.Door door) => door?.Padlocked == true;
    }
}
