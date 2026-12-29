global using Object = UnityEngine.Object;
using System;
using Orbit.Entities;
using UnityEngine;
public enum CoverLevel { Stay, Sit }
#if SPT5
namespace Orbit.Systems
{
    // The test scene contains ordinary doors. The duplicate meshes are covered in DoorRecoveryHarness.
    internal sealed class ShootableDoorLeaf
    {
        internal static ShootableDoorLeaf Find(EFT.Interactive.Door door) => null;
        internal void Sync(bool open) { }
    }
}
#endif
namespace UnityEngine
{
    public class Object
    {
        public static Object[] World=[];
        public static T[] FindObjectsOfType<T>() where T:Object => World.OfType<T>().ToArray();
    }
    public class Collider:Object { }
    public class Transform { public Vector3 position; public Vector3 forward=new(1,0,0); }
    public struct Vector3(float x,float y,float z)
    {
        public float x=x,y=y,z=z;
        public float sqrMagnitude=>x*x+y*y+z*z;
        public Vector3 normalized {get{var copy=this;copy.Normalize();return copy;}}
        public static Vector3 up=>new(0,1,0);
        public static Vector3 operator +(Vector3 a,Vector3 b)=>new(a.x+b.x,a.y+b.y,a.z+b.z);
        public static Vector3 operator -(Vector3 a,Vector3 b)=>new(a.x-b.x,a.y-b.y,a.z-b.z);
        public static Vector3 operator -(Vector3 a)=>new(-a.x,-a.y,-a.z);
        public static Vector3 operator *(Vector3 a,float b)=>new(a.x*b,a.y*b,a.z*b);
        public static Vector3 operator *(float b,Vector3 a)=>a*b;
        public static float Distance(Vector3 a,Vector3 b)=>MathF.Sqrt((a-b).sqrMagnitude);
        public void Normalize() { var n=MathF.Sqrt(sqrMagnitude); if(n>0){x/=n;y/=n;z/=n;} }
    }
    public struct Quaternion { public static Quaternion AngleAxis(float angle,Vector3 axis)=>new(); public static Vector3 operator *(Quaternion q,Vector3 v)=>v; }
    public static class Mathf { public static float Abs(float n)=>MathF.Abs(n); public static float InverseLerp(float a,float b,float v)=>Math.Clamp((v-a)/(b-a),0,1); public static int FloorToInt(float v)=>(int)MathF.Floor(v); }
    public static class Random { public static float value=1; public static int Range(int a,int b)=>a; public static float Range(float a,float b)=>a; }
    public static class Time { public static int frameCount; public static float time,unscaledTime,unscaledDeltaTime=.016f; }
    public static class Physics
    {
        public static int Rays;
        public static bool FailRay;
        public static bool Raycast(Vector3 origin, Vector3 direction, out RaycastHit hit, float distance, int mask, QueryTriggerInteraction triggers)
        {
            if (FailRay) throw new InvalidOperationException("raycast failed");
            Rays++;
            hit = default;
            return false;
        }
        public static bool Linecast(Vector3 origin,Vector3 target,int mask,QueryTriggerInteraction triggers)=>false;
        public static readonly HashSet<(Collider,Collider)> Pairs=[];
        public static int Writes;
        public static bool GetIgnoreCollision(Collider a,Collider b)=>Pairs.Contains((a,b));
        public static void IgnoreCollision(Collider a,Collider b,bool ignore) { Writes++; if(ignore){Pairs.Add((a,b));Pairs.Add((b,a));}else{Pairs.Remove((a,b));Pairs.Remove((b,a));} }
        public static void Reset(){Pairs.Clear();Writes=0;}
    }
    public struct QueryParameters { public int layerMask; }
    public struct RaycastHit { public Collider collider; public float distance; }
    public struct RaycastCommand(Vector3 origin,Vector3 direction,QueryParameters parameters,float distance)
    {
        public Vector3 direction=direction, origin=origin; public QueryParameters parameters=parameters; public float distance=distance;
        public static bool FailSchedule;
        public static Unity.Jobs.JobHandle ScheduleBatch(Unity.Collections.NativeArray<RaycastCommand> commands,Unity.Collections.NativeArray<RaycastHit> hits,int batch)
        {
            if(FailSchedule) throw new InvalidOperationException("schedule failed");
            return Unity.Jobs.JobHandle.Create(commands.StorageId,hits.StorageId);
        }
    }
}
public static class PhysicsExtensions
{
    public static readonly HashSet<(Collider,Collider)> Pairs=[];
    public static int Writes;
    public static bool GetIgnoreCollision(Collider a,Collider b)=>Pairs.Contains((a,b));
    public static void IgnoreCollision(Collider a,Collider b,bool ignore)
    { Writes++; Physics.IgnoreCollision(a,b,ignore); if(ignore){Pairs.Add((a,b));Pairs.Add((b,a));}else{Pairs.Remove((a,b));Pairs.Remove((b,a));} }
}
namespace Unity.Jobs
{
    public class State { public bool Done; public int Completes; public int A,B; }
    public struct JobHandle
    {
        public State State;
        public static readonly List<State> Jobs=[];
        public static bool AllowBlocking;
        public static int Flushes;
        public static void ScheduleBatchedJobs()=>Flushes++;
        public static JobHandle Create(int a,int b) { var s=new State{A=a,B=b};Jobs.Add(s);return new(){State=s}; }
        public bool IsCompleted=>State?.Done??true;
        public void Complete()
        { if(!IsCompleted && !AllowBlocking) throw new Exception("BLOCKED MAIN THREAD"); if(State!=null){State.Done=true;State.Completes++;} }
    }
}
namespace Unity.Collections
{
    public enum Allocator { Persistent, TempJob }
    public static class Allocations
    {
        public static int Live,Total,NextId;
        public static bool FailNext;
    }
    public struct NativeArray<T>
    {
        private sealed class Storage(int count){public T[] Values=new T[count];public bool Disposed;public int Id=++Allocations.NextId;}
        private Storage _s; private int _offset,_length;
        public int StorageId=>_s.Id;
        public bool IsCreated=>_s!=null&&!_s.Disposed;
        public int Length=>_length;
        public NativeArray(int count,Allocator allocator)
        {
            if(Allocations.FailNext){Allocations.FailNext=false;throw new Exception("allocation failed");}
            if(allocator!=Allocator.Persistent)throw new Exception("unsafe allocator");
            _s=new(count);_offset=0;_length=count;Allocations.Live++;Allocations.Total++;
        }
        public T this[int i] { get{Check(i);return _s.Values[_offset+i];}set{Check(i);_s.Values[_offset+i]=value;} }
        private void Check(int i){if(!IsCreated||i<0||i>=_length)throw new Exception("invalid array access");}
        public NativeArray<T> GetSubArray(int start,int length)=>new(){_s=_s,_offset=_offset+start,_length=length};
        public void Dispose()
        {
            if(!IsCreated)throw new Exception("double disposal");
            var id=_s.Id;
            if(Unity.Jobs.JobHandle.Jobs.Any(j=>!j.Done&&(j.A==id||j.B==id)))throw new Exception("disposed running job");
            _s.Disposed=true;Allocations.Live--;
        }
    }
}
namespace EFT.Interactive
{
    public enum EDoorState { Shut,Locked,Open,Interacting,Breaching }
    public class WorldInteractiveObject:UnityEngine.Object { public Collider Collider=new(); }
    public class Door:WorldInteractiveObject
    {
        public Transform transform=new(); public EDoorState DoorState;public string Id="test";
        public int GetInstanceID()=>GetHashCode();
        public event Action<WorldInteractiveObject,EDoorState,EDoorState> OnDoorStateChanged;
        public void Change(EDoorState next){var prev=DoorState;DoorState=next;OnDoorStateChanged?.Invoke(this,prev,next);}
    }
}
namespace EFT.Ballistics { public static class BallisticsCalculatorConstants {public const int HitMask=1;} }
namespace Orbit
{
    public class Setting<T>{public T Value;}
    public static class Plugin {public static Setting<bool> PerfLogging=new();}
    public static class Log {public static List<string> Lines=[];public static void Debug(string s){} public static void Info(string s){} public static void Always(string s)=>Lines.Add(s);}
}
namespace Orbit.Helpers
{
    public static class DoorNavMesh {public static bool IsCarverOpened(int id)=>false;}
    public static class SprintGate {public static bool IsAllowedByFaction(Agent a)=>false;}
}
namespace Orbit.Navigation
{
    public enum CoverCategory { Hard,Soft,None }
    public struct CoverPoint {public Vector3 Position,Direction;public CoverCategory Category;public CoverLevel Level;}
    public enum WaypointCategory { Exfil,ContainerLoot,LooseLoot,Corpse,Zone }
    public class Waypoint {public bool Landed;public Orbit.Settings.CampSiteKind Kind;public int Id;public Vector3 Position;public float RadiusSqr=100;public WaypointCategory Category;public List<EFT.Interactive.Door> Doors=[];public List<CoverPoint> CoverPoints=[];}
}
namespace Orbit.Entities
{
    public enum MovementStatus { Stopped,Moving }
    public enum MovementUrgency { Low }
    public enum ObjectiveStatus { None,Finished,Looting,Failed }
    public class Objective {public Orbit.Navigation.Waypoint Location=new();public object SplinterParent;public ObjectiveStatus Status=ObjectiveStatus.Finished;public Vector3[] ArrivalPath;}
    public class Camp {public void ReconsiderAirdropPost(Agent a){} public Agent Looter; public bool Enabled;public bool Owns(Agent a)=>Enabled;public Orbit.Navigation.Waypoint Site=new();}
    public class Squad {public RushPort Rush;public Objective Objective=new();public HashSet<int> CompletedPoiIds=[];public Camp Camp=new();}
    public class RushPort {public SniperPort Sniper;}
    public class SniperPort {public bool Watch(Agent agent)=>false;}
    public class Player {public Bones PlayerBones=new();public Transform Transform=new();}
    public class Bones {public Transform Head=new();}
    public class Movement {public MovementStatus Status;public float Pose;}
    public enum LookType { None, Direction }
    public class Look {public LookType Type; public object Target;}
    public class Agent
    {public Objective Objective=new();public Guard Guard=new(){CoverPoint=new Orbit.Navigation.CoverPoint{Level=CoverLevel.Stay}};public Movement Movement=new();public bool IsDormant, IsActive=true;public Vector3 Position;public float[] TaskScores=new float[1];public Squad Squad=new();public float GuardOnLootPoiSinceTime=-1;public Player Player=new();public Look Look=new();}
    public class Entities {public List<Agent> Values=[];}
    public class AgentData {public Entities Entities=new();}
}
namespace Orbit.Systems
{
    public class MovementSystem
    {public void MoveToByPath(Agent a,Vector3 v,bool sprint,MovementUrgency urgency){}public static void ResetGait(Agent a,float pose){}public void RegisterPoiBlacklistAndMaybeCloseDoors(Agent a){} }
    public static class LookSystem {public static void LookToPoint(Agent a,Vector3 p,float speed) {a.Look.Target=p;} public static Vector3 RandomDirectionInEllipse(Vector3 v,float a,float b)=>v;public static void LookToDirection(Agent a,Vector3 v,float a1){} }
}
namespace Orbit.Tasks
{
    public abstract class Task<T>(float hysteresis)
    {public float Hysteresis=hysteresis;public List<T> ActiveEntities=[];public abstract void Update();public abstract void UpdateScore(int ordinal);protected virtual void Deactivate(T entity){}public void Stop(T entity){Deactivate(entity);ActiveEntities.Remove(entity);}}
}
