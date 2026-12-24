using Orbit.Entities;
using Orbit.Navigation;
using UnityEngine;

namespace UnityEngine
{
    // Keep Unity math local to the fixture. The SPT 5 interop DLL needs a live IL2CPP runtime.
    public readonly record struct Vector3(float x, float y, float z)
    {
        public float sqrMagnitude => x * x + y * y + z * z;
        public float magnitude => MathF.Sqrt(sqrMagnitude);
        public Vector3 normalized => magnitude > 1e-5f ? this * (1f / magnitude) : zero;
        public static Vector3 zero => default;
        public static Vector3 up => new(0, 1, 0);
        public static Vector3 forward => new(0, 0, 1);
        public static Vector3 back => new(0, 0, -1);
        public static Vector3 left => new(-1, 0, 0);
        public static Vector3 right => new(1, 0, 0);
        public static Vector3 operator +(Vector3 a, Vector3 b) => new(a.x+b.x, a.y+b.y, a.z+b.z);
        public static Vector3 operator -(Vector3 a, Vector3 b) => new(a.x-b.x, a.y-b.y, a.z-b.z);
        public static Vector3 operator *(Vector3 a, float m) => new(a.x*m, a.y*m, a.z*m);
    }
    public static class Mathf
    {
        public static float Abs(float x) => MathF.Abs(x);
        public static float Max(float x, float y) => MathF.Max(x, y);
        public static float Min(float x, float y) => MathF.Min(x, y);
    }

    public static class Physics
    {
        public static Func<Vector3, Vector3, bool> Wall = (_, _) => true;
        public static bool Raycast(Vector3 from, Vector3 direction, out Hit hit, float distance, int mask, QueryTriggerInteraction triggers)
        {
            if (triggers != QueryTriggerInteraction.Ignore || (mask & LayersMaskController.Foliage) != 0)
                throw new Exception("surgery accepted soft cover or triggers");
            hit = new Hit { normal = Vector3.left };
            return distance > 0 && Wall(from, direction);
        }
        public static bool Raycast(Vector3 from, Vector3 direction, float distance, int mask, QueryTriggerInteraction triggers)
            => Raycast(from, direction, out _, distance, mask, triggers);
    }
    public enum QueryTriggerInteraction { Ignore }
    public struct Hit { public Vector3 normal; }
}
public static class LayersMaskController { public const int HighPolyWithTerrainMask = 7, Foliage = 2; }
namespace UnityEngine.AI
{
    public enum NavMeshPathStatus { PathComplete, PathPartial }
    public class NavMeshPath { public NavMeshPathStatus status; }
    public struct NavHit { public Vector3 position; }
    public static class NavMesh
    {
        public const int AllAreas = -1;
        public static bool Blocked, ConnectedAroundCorner;
        public static bool CalculatePath(Vector3 from, Vector3 to, int mask, NavMeshPath path)
        {
            path.status = ConnectedAroundCorner ? NavMeshPathStatus.PathComplete : NavMeshPathStatus.PathPartial;
            return true;
        }
        public static bool SamplePosition(Vector3 point, out NavHit hit, float radius, int mask)
        { hit = new NavHit { position = point }; return true; }
        public static bool Raycast(Vector3 from, Vector3 to, out NavHit hit, int mask) { hit = default; return Blocked; }
    }
}
namespace Comfort.Common { public static class Singleton<T> where T : new() { public static readonly T Instance = new(); } }
namespace Orbit.Core { public class OrbitManager { public Waypoints WaypointSystem = new(); } }
namespace Orbit.Navigation
{
    public enum CoverCategory { Hard, Soft }
    public record struct CoverPoint(Vector3 Position, CoverCategory Category);
    public class Waypoints
    {
        public readonly List<CoverPoint> Points = new();
        public void CollectTravelCover(Vector3 _, List<CoverPoint> result) => result.AddRange(Points);
    }
    internal static class AmbushCoverProbe
    {
        internal static bool Geometry(Vector3 origin, int heading, out CoverPoint point, float radius)
        { point = default; return false; }
    }
}
namespace Orbit.Systems
{
    public class MovementSystem
    {
        public int Routes;
        public Vector3 Target;
        public void MoveToByPath(Agent agent, Vector3 target)
        { Routes++; Target = target; agent.Movement.PathRevision++; agent.Movement.Status = MovementStatus.Moving; }
        public static void StopForPatrolSurgery(Agent agent)
        { agent.Movement.PathRevision++; agent.Movement.Status = MovementStatus.Stopped; }
    }
}
