using Orbit.Navigation;
using Orbit.Entities;
using Orbit.Sain;
using Orbit.Settings;
namespace UnityEngine
{
    public struct Vector2(float x,float y) { public static Vector2 zero => default; public float x=x,y=y; }
    public struct Vector3(float x, float y, float z)
    {
        public float x=x,y=y,z=z;
        public float sqrMagnitude => x*x+y*y+z*z;
        public float magnitude => MathF.Sqrt(sqrMagnitude);
        public Vector3 normalized => magnitude > 0 ? this * (1f/magnitude) : default;
        public static Vector3 up=>new(0,1,0);
        public static Vector3 forward=>new(0,0,1);public static Vector3 back=>new(0,0,-1);
        public static Vector3 left=>new(-1,0,0);public static Vector3 right=>new(1,0,0);
        public static Vector3 operator +(Vector3 a,Vector3 b)=>new(a.x+b.x,a.y+b.y,a.z+b.z);
        public static Vector3 operator -(Vector3 a,Vector3 b)=>new(a.x-b.x,a.y-b.y,a.z-b.z);
        public static Vector3 operator *(Vector3 a,float b)=>new(a.x*b,a.y*b,a.z*b);
        public static bool operator ==(Vector3 a,Vector3 b)=>(a-b).sqrMagnitude<.00001f;
        public static bool operator !=(Vector3 a,Vector3 b)=>!(a==b);
        public override bool Equals(object o)=>o is Vector3 v && this==v;
        public override int GetHashCode()=>HashCode.Combine(x,y,z);
        public static float Distance(Vector3 a,Vector3 b)=>(a-b).magnitude;
        public static Vector3 Lerp(Vector3 a,Vector3 b,float t)=>a+(b-a)*t;
    }
    public static class Mathf
    {
        public static float Abs(float a)=>MathF.Abs(a);
        public static int Min(int a,int b)=>Math.Min(a,b);
        public static int CeilToInt(float a)=>(int)Math.Ceiling(a);
        public static float Sin(float a)=>MathF.Sin(a);
        public static int FloorToInt(float v)=>(int)MathF.Floor(v);
        public static int Clamp(int value, int min, int max) => Math.Clamp(value, min, max);
        public static float Clamp01(float v)=>Math.Clamp(v,0,1);
        public static float Lerp(float a,float b,float t)=>a+(b-a)*t;
    }
    public record struct Color(float r, float g, float b, float a);
    public record struct Quaternion(float x, float y, float z, float w) { public static Quaternion Euler(float x,float y,float z)=>new(); public static Vector3 operator *(Quaternion q,Vector3 v)=>v; }
    public static class Time { public static float time; public static int frameCount; }
    public static class Random { public static float value=.01f; public static float Range(float a,float b)=>a; }
    public struct RaycastHit { public float distance; }
    public enum QueryTriggerInteraction { Ignore }
    public static class Physics
    {
        public static bool Covered=true;public static int Calls;
        public static bool Raycast(Vector3 p,Vector3 d,out RaycastHit hit,float range,int mask,QueryTriggerInteraction q)
        { Calls++;hit=new(){distance=1};return Covered; }
    }
}
namespace UnityEngine.AI
{
    public enum NavMeshPathStatus { PathComplete,PathPartial,PathInvalid }
    public class NavMeshPath { public Vector3[] corners; public NavMeshPathStatus status; }
    public struct NavMeshHit { public Vector3 position; public float distance; public bool hit; }
    public static class NavMesh
    {
        public const int AllAreas=-1;
        public static bool Blocked;public static float Offset;
        public static bool Raycast(Vector3 a,Vector3 b,out NavMeshHit hit,int areas){hit=default;return Blocked;}
        public static bool SamplePosition(Vector3 p,out NavMeshHit hit,float radius,int areas){hit=new(){position=p+new Vector3(0,Offset,0)};return !Blocked;}
        public static bool CalculatePath(Vector3 a,Vector3 b,int areas,NavMeshPath p)
        { p.corners=[a,b];p.status=NavMeshPathStatus.PathComplete;return true; }
    }
}
namespace Orbit.Helpers
{
    public enum TransitionPhase { TravelPlanning,TravelGait,TravelExposure,TravelCoverScan,TravelPath }
    public static class PerfMonitor { public static int NavJobsQueuedPeak; }
    public static class PerformanceJournal
    {
        public static bool Enabled;
        public readonly struct Scope:IDisposable { public void Dispose(){} }
        public static Scope Measure(TransitionPhase p,string kind,object subject=null,int squad=-1)=>default;
        public static void Event(string k,string profile=null,string detail=null,int squadId=-1){}
    }
    public static partial class ServerConfig
    {
        public static PersonalitiesSection Personalities=new();
    }
}
namespace Orbit { public static class Log { public static bool InfoEnabled; public static void Info(string s){} public static void Warning(string s){} } }
namespace Orbit.Navigation { public enum WaypointCategory { Synthetic,Exfil } public class Waypoint { public WaypointCategory Category; } }
namespace Orbit.Entities
{
    public enum MovementStatus { Moving,Stopped }
    public enum HardStuckStatus { None }
    public enum LookType { Position }
    public class Movement
    {
        internal Orbit.Systems.TravelMotion Travel;
        public UnityEngine.Vector3 Target=new(200,0,0);
        public bool HasPath=true;
        public int PathRevision;
        public float DoorInteractHoldUntil;
        public MovementStatus Status;
    }
    public class Look { public UnityEngine.Vector3? Target;public LookType Type; }
    public class Resettable { public void Reset(){} public void Suspend(){} }
    public class StuckHalf:Resettable { public float LastUpdate,Timer; public HardStuckStatus Status; public Resettable PositionHistory=new(),AverageSpeed=new(); }
    public class Stuck { public StuckHalf Soft=new(),Hard=new(); public Resettable Recovery=new();public float IdleRescueSince;public bool IdleRescueIntent; }
    public class Profile { public string Id="profile"; }
    public class Mover { public float Speed; public void SetTargetMoveSpeed(float s)=>Speed=s; }
    public class Bot { public Profile Profile=new();public Mover Mover=new(); }
    public class Player { public bool Sprint;public void EnableSprint(bool b)=>Sprint=b;public void Move(UnityEngine.Vector2 p){} }
    public class Objective { public Waypoint Location=new(); }
    public class Personality { public PersonalityArchetype Archetype; }
    public class MainObjective { public bool Completed; }
    public class RushPlan { public MainObjective Main=new(); }
    public class Squad
    {
        public int Size=1;
        public int Id;public Agent Leader;public bool ExtractRequested;public float GhostFightUntil;
        public Personality Personality=new();public RushPlan Rush;
        internal Orbit.Systems.TravelHold TravelHold=new();
    }
    public class Agent
    {
        public int Id; public bool IsLeader,IsDormant,SoloExtractIsEmergency,SoloExtractRequested,IsActive=true;
        public string BotCategory="PMC";public Squad Squad;public UnityEngine.Vector3 Position;
        public Movement Movement=new();public Look Look=new();public Stuck Stuck=new();public Player Player=new();public Bot Bot=new();public Objective Objective=new();
    }
}
namespace Orbit.Systems
{
    public partial class WaypointSystem { internal Controller _botsController=new(); }
    internal class Controller { internal CoverData CoversData=new(); }
    internal class CoverData
    {
        internal List<Voxel> Voxels=new();
        internal (int x,int y,int z) GetIndexes(UnityEngine.Vector3 p)=>(0,0,0);
        internal List<Voxel> GetVoxelesExtended(int x,int y,int z,int radius,bool flag)=>Voxels;
    }
    internal class Voxel { internal List<Point> Points=new(); }
    internal class Point { internal UnityEngine.Vector3 Position,WallDirection;internal CoverType CoverType;internal CoverLevel CoverLevel; }
    public partial class MovementSystem
    {
        // Boundary helper is exercised from production in MovementRecoveryHarness.
        private static void StopAwakeInput(Agent a,string reason){if(a.IsActive&&!a.IsDormant){a.Player.EnableSprint(false);a.Player.Move(UnityEngine.Vector2.zero);}}
        internal MovementSystem(){ _travelWorld=new(new WaypointSystem()); }
        internal TravelRequest Request(Agent a,UnityEngine.Vector3 d)=>CreateTravel(a,d,a.Movement.PathRevision);
        internal bool Pause(Agent a)=>HoldForTravelObservation(a);
        internal static bool Sprint(Agent a,bool ordinary)=>WantsTravelSprint(a,ordinary);
        internal void Exposure(float v){ UnityEngine.Physics.Covered=v<.4f;_travelWorld=new(new WaypointSystem()); }
    }
}
public enum CoverType { Wall,Foliage,Other }
public enum CoverLevel { Stay,Sit }
public static class LayersMaskController { public const int HighPolyWithTerrainMask=1; }
