using HarmonyLib;
using Orbit.Helpers;
using UnityEngine;
using System.Reflection;
namespace UnityEngine
{
    public struct Vector2(float x,float y) {public static Vector2 operator -(Vector2 a,Vector2 b)=>new(a.x-b.x,a.y-b.y);
        public float x=x,y=y;public Vector2 normalized {get {var m=MathF.Sqrt(x*x+y*y);return m>0?new(x/m,y/m):default;}}public static Vector2 zero=>default;}
    public enum QueryTriggerInteraction { Ignore }
    public struct RaycastHit {public Vector3 point,normal;}
    public enum CollisionFlags { None, Sides, Above, Below }
    public static class Time { public static float time; public static int frameCount; }
    public static class Mathf { public static float Abs(float v)=>MathF.Abs(v);public static float Min(float a,float b)=>MathF.Min(a,b);public static float Max(float a,float b)=>MathF.Max(a,b);public static int Max(int a,int b)=>Math.Max(a,b);public static int Min(int a,int b)=>Math.Min(a,b);public static int CeilToInt(float n)=>(int)MathF.Ceiling(n);public static int Clamp(int n,int a,int b)=>Math.Clamp(n,a,b);public static float Atan2(float y,float x)=>MathF.Atan2(y,x);public const float PI=MathF.PI;public static float Cos(float v)=>MathF.Cos(v);public static float Sin(float v)=>MathF.Sin(v); }
    public struct Vector3(float x,float y,float z)
    {
        public static Vector3 Lerp(Vector3 a, Vector3 b, float t) => a + (b-a) * Math.Clamp(t,0f,1f);
        public float x=x,y=y,z=z;
        public float sqrMagnitude=>x*x+y*y+z*z;
        public float magnitude=>MathF.Sqrt(sqrMagnitude);
        public void Normalize(){var m=MathF.Sqrt(sqrMagnitude);if(m>0){x/=m;y/=m;z/=m;}}
        public static float Dot(Vector3 a,Vector3 b)=>a.x*b.x+a.y*b.y+a.z*b.z;
        public static Vector3 down=>new(0,-1,0);
        public static Vector3 operator +(Vector3 a,Vector3 b)=>new(a.x+b.x,a.y+b.y,a.z+b.z);
        public static Vector3 operator -(Vector3 a,Vector3 b)=>new(a.x-b.x,a.y-b.y,a.z-b.z);
        public static Vector3 operator *(Vector3 a,float n)=>new(a.x*n,a.y*n,a.z*n);
        public static Vector3 forward=>new(0,0,1); public string ToString(string format)=>ToString();public static Vector3 zero=>default;public static float Distance(Vector3 a,Vector3 b)=>MathF.Sqrt((a-b).sqrMagnitude);public static Vector3 up=>new(0,1,0);
    }
    public struct LayerMask { public int value; }
    public static class Physics { public static Func<Vector3,Vector3,bool> RescueWall = (a,b) => false;
        public static bool Linecast(Vector3 a,Vector3 b,int mask,QueryTriggerInteraction query)
            => mask==LayersMaskController.RescueMask ? RescueWall(a,b) : Blocked; public static bool Blocked=true; public static bool Linecast(Vector3 a,Vector3 b,out object hit,int mask){hit=null;return Blocked;}
        public static int RayCalls; public static Func<Vector3,float,RaycastHit?> Floor=(p,r)=>new(){point=new(p.x,0,p.z),normal=Vector3.up};
        public static bool Raycast(Vector3 p,Vector3 d,out RaycastHit hit,float r,int mask,QueryTriggerInteraction q){RayCalls++;var h=Floor(p,r);hit=h??default;return h.HasValue;}
    }
}
namespace UnityEngine.AI
{
    public enum NavMeshPathStatus { PathComplete,PathPartial,PathInvalid }
    public class NavMeshPath { public NavMeshPathStatus status; public Vector3[] corners; }
    public struct NavMeshHit { public Vector3 position; }
    public static class NavMesh
    {
        public static bool Edge;
        public static bool Raycast(Vector3 a,Vector3 b,out NavMeshHit hit,int mask){hit=default;return Edge;}
        public const int AllAreas=-1;
        public static Func<Vector3,Vector3,NavMeshPathStatus> PathResult; public static int Calls,PathCalls;public static NavMeshPathStatus PathStatus=NavMeshPathStatus.PathComplete;
        public static bool CalculatePath(Vector3 a,Vector3 b,int areas,NavMeshPath path){PathCalls++;path.status=PathResult?.Invoke(a,b)??PathStatus;path.corners=new[]{a,b};return path.status!=NavMeshPathStatus.PathInvalid;}
        public static Func<Vector3,float,Vector3?> Sample=(p,r)=>MathF.Abs(p.y)<=r?new(p.x,0,p.z):null;
        public static bool SamplePosition(Vector3 p,out NavMeshHit hit,float radius,int areas)
        {Calls++;var result=Sample(p,radius);hit=new(){position=result??default};return result.HasValue;}
    }
}
namespace EFT
{
    public partial class Profile {public string Nickname="Test";}
    public class TestBrain { public object BaseBrain = new(); }
    public partial class BotOwner { public TestBrain Brain=new(); public Lay BotLay=new();public AIData AIData=new();public AimManager AimingManager=new();public void SetPose(float p)=>GetPlayer.PoseLevel=p; public Profile Profile=new();public int Id;public bool IsDead; public Transform Transform=new();public Vector3 Position {get=>Transform.position;set=>Transform.position=value;} public BotMover Mover; private Player _player;public Player GetPlayer=>_player??=new(){Owner=this};public void SetPlayer(Player p)=>_player=p; public Memory Memory=new(); }
    public class Memory { public bool IsUnderFire; public object GoalEnemy; }
    public class Health { public bool IsAlive=true; }
    public class Transform { public Vector3 position; public Vector3 forward=new(0,0,1); }
    public class Bone { public Transform Original=new(); }
    public class Bones { public Bone Head=new(); }
    public class Player
    {
        public Profile Profile => Owner.Profile;
        public float PoseLevel=1,Speed=1;public Vector2 Rotation;public MovementContext MovementContext=new(); public Physical Physical=new(); public Controller CharacterController=new(); public Vector2 InputDirection;public int MoveCalls;
        public MovementState CurrentManagedState=new();public int SprintRequests,SprintStops;public bool RejectSprint;
        public void Move(Vector2 dir){InputDirection=dir;MoveCalls++;}public void EnableSprint(bool on){if(on)SprintRequests++;else SprintStops++;Physical.Sprinting=on && Physical.CanSprint && !RejectSprint;}
        private BotOwner _owner;public BotOwner Owner{get=>_owner;set{_owner=value;value.SetPlayer(this);}} public Vector3 Position=>Owner.Position;
        public Transform Transform=>Owner.Transform;public Health HealthController=new();public Bones PlayerBones=new();public bool Busy;public int Teleports;
        public void Teleport(Vector3 position){Owner.Position=position;Teleports++;}
    }
    public class MovementState {public EPlayerState Name=EPlayerState.Run;}
    public class MovementContext {public float FreefallTime;public int GroundMask=1;public bool IsGrounded=true,CanWalk=true;public bool Vaulting;public bool PlayerAnimatorGetIsVaulting()=>Vaulting;public float CharacterMovementSpeed=1;public int JumpRequests,VaultRequests;public Action OnJump;public void TryJump(){JumpRequests++;OnJump?.Invoke();}public void TryVaulting(){VaultRequests++;}}
    public class Physical {public bool Sprinting;public bool CanSprint=true;}
    public class Controller {public Vector3 Direction;public void SetSteerDirection(Vector3 direction)=>Direction=direction;}
}
public enum EBotLinkResult {fail,superFail,complete,extraConnect}
public enum EPlayerState {None,Run,Sprint,Jump,FallDown,JumpLanding,ClimbOver,ClimbUp,VaultingFallDown,VaultingLanding}
public class BotMover
{
    public bool Sprinting;public void SetTargetMoveSpeed(float s)=>_owner.GetPlayer.Speed=s;public bool _linkedToNavmeshInitially;public Vector3 _positionOnWayCasted,_prevOffsetGoodCasted;public float _prevOffsetGoodCastedTime;
    public EFT.BotOwner _owner;public bool Pause;public void Stop(){}
    public Vector3 _lastGoodCastPoint,_prevSuccessLinkedFrom,_prevLinkPos,PositionOnWayInner;
    public float _lastGoodCastPointTime,_prevPosLinkedTime;
}
public class BotMoverImpostor:BotMover
{
#if SPT5
    public bool _isWorks;
#else
    public bool _isImpostorWorks;
#endif
    public CollisionFlags _lastFlags;
    public int Calls;
    public Vector3 Direction=new(-0.04637916f,0.37098046f,-0.92748179f);
    // Model the observed result: validation uses the navmesh, movement uses the original candidate.
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    public void OnMotionApplied(CollisionFlags flags=CollisionFlags.None)
    {
        Calls++;
        var candidate=_prevSuccessLinkedFrom+Direction;
        if (!UnityEngine.AI.NavMesh.SamplePosition(candidate, out _, 100f, -1)) return;
        _owner.Position = candidate;
    }
}
namespace Orbit.Entities
{
    public enum SoftStuckStatus {None,Vaulting,Jumping,Failed}
    public enum HardStuckStatus {None} public class Counter {public void Reset(){}} public class SoftStuck {public float StillSince=-1,DoorWindow;public Vector3 StillOrigin;public float NextEscapeAt,EscapeCheckAt=-1;public int EscapeTries;public Vector3 EscapeFrom,EscapeLanding;public Vector3 LastPosition;public float LastSpeed,LastUpdate,Timer;public SoftStuckStatus Status;public void Reset(){Status=SoftStuckStatus.None;Timer=0;}} public class HardStuck { public HardStuckStatus Status; public float Timer;public Counter AverageSpeed=new(),PositionHistory=new();public int TeleportCount,RescueStreak;public Vector3 LastTeleportPos; }
    public enum MovementStatus {Stopped,Moving,Failed} public enum MovementUrgency {Low,Medium,High}
    public class Movement {
        public ulong HeldCorners;
        public bool IsHeldCorner(int corner) => corner is >= 0 and < 64 && (HeldCorners & (1UL << corner)) != 0;
         internal readonly Orbit.Systems.SquadTravelMotion SquadTravel=new(); internal readonly Orbit.Systems.AwakeMotion AwakeMotion=new(); internal readonly Orbit.Systems.SprintControl SprintControl=new(); public Pacing VoxelUpdatePacing=new(); internal Orbit.Systems.TravelMotion Travel; internal readonly Orbit.Systems.MovementFailureHistory Failures=new(); public Vector3[] Path;public int CurrentCorner,Retry,PathRevision;public Vector3 Target; public bool HasPath=>Path is {Length:>0};public MovementStatus Status;public float DoorInteractHoldUntil,NextGhostDoorCheck,Pose=1,Speed=1;public bool Sprint,Prone;public MovementUrgency Urgency; }
    public class Stuck {public float AvoidPinnedAt=-1; public bool IdleRescueNotStranded; internal readonly Orbit.Systems.TravelProgressWatch TravelProgress=new();internal Orbit.Systems.LocalEscapeSearch LocalEscape=new();public float IdleRescueLastObservedAt=-1;public bool IdleRescueIntent;internal readonly Orbit.Systems.SpawnRescueProgress SpawnProgress=new();public float SpawnIslandDisconnectedSince=-1;public float SpawnIslandSeenAt,SpawnIslandNextProbeAt;public bool SpawnIslandRescued;public int SpawnIslandAttempts;public int GhostInvalidPathStreak,SpawnIslandWaypointCursor;public Vector3 SpawnIslandPos;public SoftStuck Soft=new(); public HardStuck Hard=new(); internal Orbit.Systems.OrbitMovementRecovery Recovery=new();public Vector3 IdleRescueAnchor;public float IdleRescueSince=-1,IdleRescueLastMovingAt=-1;public bool IdleRescued; }
    public enum ObjectiveStatus { None,Moving,Failed,Finished,Looting,Extracting }
    public class WallState {public Vector3? Stand;} public class Objective {public WallState WallApproach;public Vector3[] ArrivalPath; public ObjectiveStatus Status=ObjectiveStatus.Moving;public Location Location=new(); }
    public class Location { public int Id;public string Name;public float RadiusSqr;public Orbit.Navigation.WaypointCategory Category;public Vector3? ExfilInteriorPosition;public bool InterchangeWalk;public Vector3 Position=new(200,0,0); }
    public enum SquadObjectiveState{Wait} public class SquadObjective {public Orbit.Navigation.Waypoint Location,LocationPrevious; public bool RepickRequested;public SquadObjectiveState Status;public float StartTime,Duration;public bool DurationAdjusted;} public class MainObjective { public bool Completed; }
    public class Squad {public List<MainObjective> MainObjectives=[];public Agent Leader;public HashSet<int> CompletedPoiIds=new();public int Size => Members.Count;public Orbit.Systems.RushStub Rush;public int ConsecutiveDispatchFailures;public float NextDispatchAttemptAt; public float GhostFightUntil;public int Id,Generated;public bool ExtractRequested,SpawnIslandRelocated;public Vector3 SpawnPosition;public SquadObjective Objective=new(); public List<Agent> Members=new(); }
    public class Look {public object Target;}
    public class PatrolCareDouble
    {
        public bool OwnsTreatment;
        public SurgeryDouble Surgery = new();
    }
    public class SurgeryDouble { public bool Requested; }
    public class GuardDouble { public object CoverPoint; }
    public partial class Agent {public GuardDouble Guard = new(); public object UnlockedRooms; public PatrolCareDouble PatrolCare = new(); public GrenadeMemory GrenadeInterruptions; public Look Look=new(); public Orbit.Navigation.ArrivalFailureHistory ArrivalFailures=new();public bool IsDormant,SoloExtractRequested;public Movement Movement=new();public Objective Objective=new();public Squad Squad=new(); public EFT.BotOwner Bot; public bool IsActive; public Stuck Stuck=new();public EFT.Player Player; public Vector3 Position=>Bot.Position; public bool PathReset=>Movement.PathRevision>0; }
}
namespace Orbit.Systems
{
    public static class GhostBodyTransition { public static bool Busy(EFT.Player player)=>player.Busy; }
    public static class Log
    {
        public static List<string> Lines = new();
        public static bool DebugEnabled = true;
        public static void Always(string message) => Lines.Add(message);
        public static void Warning(string message) => Lines.Add(message);
        public static void Info(string message) => Lines.Add(message);
        public static void Debug(string message) { if (DebugEnabled) Lines.Add(message); }
    }
    public partial class MovementSystem
    {
        private const float TargetEps=1.5f,SpawnIslandBotSafetyRadiusSqr=25;
        private const float SpawnIslandGraceSeconds=30,SpawnIslandMoveRadiusSqr=400,SpawnIslandMinReferenceDistSqr=225,SpawnIslandWaypointSearchRadius=80,PostIslandRescueCooldownSeconds=5;
        private static float SpawnIslandRetryDelay(int attempts)=>attempts<10?3:attempts<20?5:10;
        internal void Spawn(Orbit.Entities.Agent a,List<Orbit.Entities.Agent> all)=>SpawnCore(a,all);
        private void SpawnCore(Orbit.Entities.Agent a,List<Orbit.Entities.Agent> all)
        {
            SpawnTick(a,all);
            for(int i=0;i<1000 && _spawnWaypointSearches.ContainsKey(a);i++)
            {Time.frameCount++;TrySpawnIslandRescue(a,all);}
        }
        internal void SpawnTick(Orbit.Entities.Agent a,List<Orbit.Entities.Agent> all)
        {_recoveryAgents=all;PruneSpawnWaypointSearches();TrySpawnIslandRescue(a,all);}
        internal int SpawnSearches=>_spawnWaypointSearches.Count;
        internal bool FindSpawnSlice(Orbit.Entities.Agent a,List<Orbit.Entities.Agent> all,out Vector3 p,out bool pending)
        {_recoveryAgents=all;return TryFindReachableWaypoint(a,all,a.Position,80,out p,out pending);}
        internal readonly Orbit.Navigation.NavJobExecutor _navJobExecutor=new(100);
        internal readonly Queue<(Orbit.Entities.Agent Agent,Orbit.Navigation.NavJob Job,int Revision)> _moveJobs=new();
        internal readonly WaypointSystem _waypointSystem=new();internal readonly List<Orbit.Navigation.Waypoint> _wpScratch=new();
        private const int GhostInvalidPathRescueStreak=3;
        internal void InvalidPath(Orbit.Entities.Agent a,Orbit.Navigation.NavJob j)=>TrackGhostPathInvalid(a,j);
        internal void Jobs()=>ProcessMoveJobs();internal void Rescue(Orbit.Entities.Agent a,Vector3 p)=>CompleteLocalRescue(a,p);
        internal bool FindSpawn(Orbit.Entities.Agent a,out Vector3 p)
        {
            var bot=new EFT.BotOwner { Position=new(100,0,0) };
            var reference=new Orbit.Entities.Agent {Bot=bot,Player=new(){Owner=bot},Squad=new(){Id=999}};
            _recoveryAgents=new(){a,reference};
            bool found,pending;var steps=0;
            do {Time.frameCount++;found=TryFindReachableWaypoint(a,_recoveryAgents,a.Position,80,out p,out pending);}
            while(pending&&++steps<1000);
            return found;
        }
        internal List<EFT.Player> _humanPlayers=new();internal static bool SourceSafe=true;
        private static UnityEngine.LayerMask TeleportVisLayerMask=new(){value=1};
        private static bool TeleportSafe(Orbit.Entities.Agent agent,List<EFT.Player> players)=>SourceSafe;

        private const float IdleRescueNoMoveRadiusSqr=9,IdleRescueThresholdSeconds=25,IdleRescueMinObjectiveDistSqr=144;
        private static readonly float[] IdleRescueRingRadii={4,8,16,28,45};
        private readonly UnityEngine.AI.NavMeshPath _rescuePath=new();
        private readonly UnityEngine.AI.NavMeshPath _rescueLegPath=new();private UnityEngine.AI.NavMeshPathStatus _rescueStatus;private int _rescueQueries;private UnityEngine.Vector3[] _rescueCorners;
        internal void Verify(Orbit.Entities.Agent a,bool paused=false)=>ObserveRescueProgress(a,paused);
        internal void Idle(Orbit.Entities.Agent a){ObserveRescueProgress(a);TryIdleIslandRescue(a);}
        internal static void StopInput(Orbit.Entities.Agent a)=>StopAwakeInput(a);
        internal static void ClearPath(Orbit.Entities.Agent a)=>ResetPath(a);
        internal void SetAgents(List<Orbit.Entities.Agent> agents)=>_recoveryAgents=agents;
        internal void NearbyOnly(Orbit.Entities.Agent a){if(TryNearbyEscape(a,a.Objective?.Location?.Position,out var point)==EscapeResult.Found)CompleteNearbyEscape(a,point);}
        internal bool Connected(Orbit.Entities.Agent a)=>RescueTeleportToConnectedPoint(a,a.Objective.Location.Position);
        internal bool SquadRescue(Orbit.Entities.Agent a)=>RescueTeleportNearSquadmate(a);
        internal bool Point(Orbit.Entities.Agent a,Vector3 p)=>TryLocalRescuePoint(a,p,out _);
        internal void TryReturn(Orbit.Entities.Agent agent)=>TryReturnToValidatedAnchor(agent,OrbitMovementRecovery.TriggerOffMesh);
    }
}
namespace Orbit.Core
{
    public class BotRoster
    {
        public Dictionary<int,Orbit.Entities.Agent> Agents=new();
        public Orbit.Entities.Agent GetAgent(EFT.BotOwner bot)=>bot==null?null:Agents.GetValueOrDefault(bot.Id);
    }
}
public enum EBtrState { Stop, StopPaid, Running }
namespace EFT.Vehicle
{
    public class BTRVehicle { public EFT.Transform transform = new(); public EBtrState BtrState; }
    public class BtrController
    {
        public static BtrController Instance;
        public BTRVehicle BtrVehicle;
    }
}
public class BotBewareBTR
{
    public EFT.BotOwner _owner = new();
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    public bool ShallRunAway()
    {
        var btr = EFT.Vehicle.BtrController.Instance?.BtrVehicle;
        return btr != null && (btr.transform.position - _owner.Position).sqrMagnitude < 40 * 40;
    }
}
namespace Orbit.Patches
{
    internal static class BypassGate
    {
        internal static bool IsManaged(EFT.BotOwner owner, object brain) => brain != null;
    }
}
namespace Comfort.Common { public static class Singleton<T> { public static T Instance; } }
internal static class HarmonyAdapter
{
    internal static void Install(TestModulePatch patch)
    {
        var type = patch.GetType();
        var prefix = type.GetMethod("Prefix");
        var postfix = type.GetMethod("Postfix");
        new Harmony(type.FullName).Patch(patch.TargetForTests(),
            prefix == null ? null : new HarmonyMethod(prefix),
            postfix == null ? null : new HarmonyMethod(postfix));
    }
}
namespace Orbit.Helpers {public static class PerfMonitor {public static int NavJobsQueuedPeak,SpawnIslandProbes;}}
namespace Orbit.Navigation {public enum WaypointCategory{Synthetic,Exfil,Corpse,LooseLoot,ContainerLoot} public class Waypoint {public WaypointCategory Category;public int Id;public string Name,RecoveryPatrolFloor;public UnityEngine.Vector3 Position;}}
namespace Orbit.Systems {
 public partial class WaypointSystem {
  public int SquadUnreachableCount(Orbit.Entities.Squad s)=>0;
  public void CollectWaypointsNear(Vector3 origin,float maxDistance,List<Orbit.Navigation.Waypoint> list){
   foreach(var cell in Cells)
    foreach(var wp in cell.Waypoints)
     if((wp.Position-origin).sqrMagnitude <= maxDistance*maxDistance) list.Add(wp);
  }
  internal readonly FrameSearchQueue SearchQueue=new();
  internal bool UseReachableForFrameSearches=true;
  internal void ScheduleFrameSearch(IFrameSearch search)=>SearchQueue.Add(search);
  internal void CancelFrameSearch(IFrameSearch search)=>SearchQueue.Remove(search);
  internal void PumpFrameSearches()
  {
   var previous=UnityEngine.AI.NavMesh.PathResult;
   if(UseReachableForFrameSearches)UnityEngine.AI.NavMesh.PathResult=(a,b)=>IsReachableFromPosition(a,b)?UnityEngine.AI.NavMeshPathStatus.PathComplete:UnityEngine.AI.NavMeshPathStatus.PathPartial;
   try { SearchQueue.Pump(Time.frameCount); } finally { UnityEngine.AI.NavMesh.PathResult=previous; }
  }
  public class Cell {public List<Orbit.Navigation.Waypoint> Waypoints=new();}
  public int CacheClears;public void ClearSquadUnreachability(Orbit.Entities.Squad s){CacheClears++;}
  public void QueueMainObjectives(Orbit.Entities.Squad s){s.Generated++;}
  public Cell[,] Cells=new Cell[,]{{new Cell()}};public float CellSize=1000;
  public Func<Vector3,(int x,int y)> CellAt = _ => (0,0);
  public (int x,int y) WorldToCell(Vector3 p)=>CellAt(p);
  public Func<Vector3,Vector3,bool> Reachable=(a,b)=>true;public int ReachChecks;
  public bool IsReachableFromPosition(Vector3 a,Vector3 b){ReachChecks++;_reachabilityScratchPath.corners = Route(a,b);return Reachable(a,b);}
 }
}

namespace Orbit.Sain {public static class MainObjectiveBuilder {public static void Generate(Orbit.Entities.Squad s,Orbit.Systems.WaypointSystem wp){s.Generated++;}}}

namespace Orbit.Systems {
 internal static class BotGroundPlacement {internal static string LastLedgeDetail="fixture";internal static Vector3 LastProbe;internal static float LastLookahead;internal static bool IsLedgeAhead(EFT.Player player,Vector3 dir,float distance,out Vector3 point,out string why,Vector3? pathCorner=null){LastProbe=dir;LastLookahead=distance;point=player.Position+dir*distance;why="fixture";return !Supported(point);}internal static Func<Vector3,bool> Supported=v=>true;internal static bool Finite(Vector3 p)=>float.IsFinite(p.x)&&float.IsFinite(p.y)&&float.IsFinite(p.z);internal static bool HasFloorBelow(EFT.Player p,float range)=>p!=null&&Supported(p.Position);internal static bool IsBelowFloor(EFT.Player p,Vector3 floor)=>p.Position.y<floor.y;internal static bool HasSupport(EFT.Player p)=>p!=null;internal static bool TryResolve(EFT.Player p,Vector3 v,out Vector3 landing,out string reason){landing=v+Vector3.up*.05f;reason="supported";return p!=null&&Supported(v);}}
 internal static class BotLandingGuard {internal static bool ClearOfOtherBodies(EFT.BotOwner bot,Vector3 p)=>true;
 internal static void Reject(EFT.BotOwner bot,Vector3 p){ }
 internal static bool TryPlace(EFT.BotOwner bot,Vector3 p,string source,Action callback,bool validateGround,out Vector3 landing){landing=p;return TryPlace(bot,p,source,callback,validateGround);}
 internal static bool TryRaise(EFT.BotOwner bot,Vector3 p,float limit,string source,out Vector3 landing){landing=p;return Vector3.Distance(bot.Position,p)<=limit && TryPlace(bot,p,source,null,true);}
 internal static bool TryRecover(EFT.BotOwner bot,Vector3 p,string source,Action callback,out Vector3 landing){landing=p+Vector3.up*.05f;return TryPlace(bot,p,source,callback,true);}
 internal static bool TryHandoffLanding(EFT.BotOwner b,out Vector3 p){p=default;return false;}internal static bool Accepts(EFT.BotOwner b,Vector3 p)=>true;internal static bool IsRejected(EFT.BotOwner b,Vector3 p)=>false;internal static bool TryPlace(EFT.BotOwner b,Vector3 p,string source,Action callback=null,bool validateGround=false){if(validateGround&&!BotGroundPlacement.Supported(p))return false;b.GetPlayer.Teleport(p+Vector3.up*.05f);return true;}internal static bool TryRecover(EFT.BotOwner b,Vector3 p,string source,Action callback=null)=>TryPlace(b,p,source,callback);}
}

namespace Orbit.Navigation {public static class DangerZones {public static Func<Vector3,bool> Contains=v=>false;public static bool IsInside(Vector3 v)=>Contains(v);}}

namespace Orbit.Systems { internal static class DirectionalMineSafety { internal static Func<Vector3[],bool> Block = path=>false; internal static bool Blocks(Vector3 origin,Vector3[] path,out string reason){reason="";return Block(path);} } }
