using UnityEngine;
using EFT.Interactive;
using Orbit.Navigation;

namespace UnityEngine
{
    internal struct Vector3(float x, float y, float z)
    {
        public float x = x, y = y, z = z;
        public static Vector3 up => new(0,1,0);
        public static Vector3 down => new(0,-1,0);
        public static Vector3 right => new(1,0,0);
        public float sqrMagnitude => x*x + y*y + z*z;
        public float magnitude => MathF.Sqrt(sqrMagnitude);
        public Vector3 normalized => this * (1f / magnitude);
        public static Vector3 operator +(Vector3 a, Vector3 b) => new(a.x+b.x,a.y+b.y,a.z+b.z);
        public static Vector3 operator -(Vector3 a, Vector3 b) => new(a.x-b.x,a.y-b.y,a.z-b.z);
        public static Vector3 operator *(Vector3 a, float b) => new(a.x*b,a.y*b,a.z*b);
    }

    internal record struct Bounds(Vector3 center, Vector3 size)
    {
        public Vector3 extents => size * .5f;
        public bool Contains(Vector3 p) => MathF.Abs(p.x-center.x)<=extents.x
            && MathF.Abs(p.y-center.y)<=extents.y && MathF.Abs(p.z-center.z)<=extents.z;
    }
    internal class Collider(Bounds b)
    {
        public Bounds bounds = b;
        public bool Hollow;
        public Vector3 ClosestPoint(Vector3 p) => Hollow ? p + Vector3.right : p;
    }
    internal static class Mathf
    {
        public static int Max(int a, int b) => Math.Max(a,b);
        public static int CeilToInt(float x) => (int)Math.Ceiling(x);
        public static float Abs(float x) => Math.Abs(x);
    }
    internal static class Time { public static float time; }
    internal static class LayersMaskController { public const int HighPolyWithTerrainMask=1, DoorLayer=2; }
    internal record struct RaycastHit(Vector3 point, Vector3 normal);
    internal enum QueryTriggerInteraction { Ignore }
    internal static class Physics
    {
        public static Func<Vector3,bool> Blocked = _ => false;
        public static Func<Vector3,float?> Floor = _ => 21.33f;
        public static bool Raycast(Vector3 p, Vector3 d, out RaycastHit result, float range, int mask, QueryTriggerInteraction mode)
        {
            var y = Floor(p);
            result = new(new(p.x,y ?? 0f,p.z),Vector3.up);
            return y.HasValue && p.y >= y && p.y - y <= range;
        }
        public static bool CapsuleCast(Vector3 a, Vector3 b, float radius, Vector3 d, out RaycastHit result,
            float distance, int mask, QueryTriggerInteraction mode)
        {
            result = default;
            return Blocked(a) || Blocked(a+d*distance);
        }
        public static bool CheckCapsule(Vector3 a, Vector3 b, float radius, int mask, QueryTriggerInteraction mode) => Blocked(a);
    }
}

namespace EFT.Interactive
{
    internal enum EExfiltrationType { SharedTimer }
    internal enum EExfiltrationStatus { NotPresent, Hidden, AwaitsManualActivation, RegularMode }
    internal enum EDoorState { Open, Shut }
    internal class WorldInteractiveObject { public string Id; public Transform transform = new(); }
    internal class Transform { public Vector3 position; }
    internal class Door : WorldInteractiveObject { public EDoorState DoorState; }
    internal class Config { public string Name; public EExfiltrationType ExfiltrationType; }
    internal class ExfiltrationPoint(Collider volume)
    {
        public Config Settings = new();
        public EExfiltrationStatus Status = EExfiltrationStatus.RegularMode;
        public bool Conditional;
        public T GetComponent<T>() where T:class => volume as T;
    }
}
namespace Orbit.Systems
{
    internal static class MultiStepAccess { internal static bool IsConditional(ExfiltrationPoint exit) => exit.Conditional; }
}
namespace Orbit.Navigation
{
    internal static class DangerZones { internal static bool IsInside(Vector3 point) => false; }
    internal class Waypoint
    {
        public int Id;
        public string Name;
        public object Target;
        public Door ExfilGate;
        public bool FactoryKeyedExit;
        public Vector3 Position;
        public Vector3? ExfilInteriorPosition;
    }
}
namespace Orbit.Entities
{
    internal enum ObjectiveStatus { None, Moving, Extracting }
    internal enum MovementStatus { Stopped, Moving }
    internal class Movement { public MovementStatus Status; public Vector3 Target; }
    internal class Objective
    {
        public float ExfilOutsideTriggerSince, DispatchTime;
        public Vector3 ExfilOutsideTriggerLastPosition;
        public Waypoint Location, SplinterParent;
        public Vector3[] ArrivalPath;
        public ObjectiveStatus Status;
    }
    internal class Squad
    {
        public HashSet<int> CompletedPoiIds = new();
        public Waypoint NearestExfilCached;
        public float NearestExfilCachedAt;
        public Objective Objective = new();
    }
    internal class Agent
    {
        public bool IsActive = true;
        public Movement Movement = new();
        public Squad Squad = new();
        public Objective Objective = new();
        public Waypoint SoloExtractTarget;
        public Vector3 Position;
    }
}
