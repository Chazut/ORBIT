using Orbit.Entities;
using Orbit.Navigation;
using UnityEngine;
using UnityEngine.AI;
using EFT.Interactive;
namespace EFT.Interactive
{
    public class Corpse { public Vector3 Pelvis; }
}
namespace Orbit.Navigation
{
    internal static class DangerZones { internal static bool IsInside(Vector3 point) => throw new NotSupportedException(); }
    internal static class Log { public static void Info(string message) => Orbit.Systems.Log.Info(message); }
    internal static class LootVisibility
    {
        internal static Vector3 BodyPosition(Corpse body) => body.Pelvis;
    }
}
namespace UnityEngine
{
    public partial record struct Vector3
    {
        public static float Distance(Vector3 a, Vector3 b) => (a - b).magnitude;
        public static Vector3 Lerp(Vector3 a, Vector3 b, float t) => a + (b - a) * t;
        public override string ToString()=>$"({x}, {y}, {z})";
        public static Vector3 up => new(0,1,0);
        public float magnitude => MathF.Sqrt(sqrMagnitude);
        public Vector3 normalized => magnitude>0 ? this*(1/magnitude) : default;
        public static Vector3 operator +(Vector3 a,Vector3 b)=>new(a.x+b.x,a.y+b.y,a.z+b.z);
        public static Vector3 operator *(Vector3 a,float b)=>new(a.x*b,a.y*b,a.z*b);
    }
    public class Transform
    {
        public Vector3 position;
        public bool Rotate;
        public Vector3 InverseTransformPoint(Vector3 point){var d=point-position;return Rotate?new(d.z,d.y,-d.x):d;}
    }
    public class Collider{public Transform transform=new();public Bounds bounds;}
    public class BoxCollider:Collider{public Vector3 center,size;}
    public record struct Ray(Vector3 origin,Vector3 direction);
    public record struct Bounds(Vector3 center,Vector3 size)
    {
        public bool Contains(Vector3 p)=>MathF.Abs(p.x-center.x)<=size.x/2 && MathF.Abs(p.y-center.y)<=size.y/2 && MathF.Abs(p.z-center.z)<=size.z/2;
        public bool IntersectRay(Ray ray,out float distance)
        {
            var near=0f;var far=float.MaxValue;
            var p=ray.origin-center;var d=ray.direction;
            foreach(var (o,v,half) in new[]{(p.x,d.x,size.x/2),(p.y,d.y,size.y/2),(p.z,d.z,size.z/2)})
            {
                if(MathF.Abs(v)<1e-6f){if(MathF.Abs(o)>half){distance=0;return false;}continue;}
                var a=(-half-o)/v;var b=(half-o)/v;
                near=MathF.Max(near,MathF.Min(a,b));far=MathF.Min(far,MathF.Max(a,b));
                if(near>far){distance=0;return false;}
            }
            distance=near;return true;
        }
    }
    public static class Object{public static Door[] Doors=Array.Empty<Door>();public static T[] FindObjectsOfType<T>()=>Doors.Cast<T>().ToArray();}
}
namespace UnityEngine.AI
{
    public static class NavMesh
    {
        public const int AllAreas = -1;
        public static Func<Vector3, Vector3, NavMeshPath, bool> Query;
        public static bool CalculatePath(Vector3 from, Vector3 to, int areas, NavMeshPath path)
            => Query?.Invoke(from, to, path) ?? false;
    }
    public enum NavMeshPathStatus{PathComplete,PathPartial,PathInvalid}
    public class NavMeshPath{public NavMeshPathStatus status;public Vector3[] corners=Array.Empty<Vector3>();}
}
namespace Orbit.Systems
{
    public enum TransitionPhase{WaypointPath}
    public partial class WaypointSystem
    {
        public string _mapId;
        // No Voron marked room, Woods bunker, loot edge, or quest attraction in these fixtures.
        private Door _voronLootDoor => null;
        private class QuestAttractionStub
        {
            public bool AppliesTo(Squad squad) => false;
            public bool InRange(Vector3 p) => false;
            public float PatrolWeight(Waypoint w) => 1;
        }
        private QuestAttractionStub _questScavs => null;
        private bool DeferCrossingLoot(Agent agent, Waypoint w, Vector3 origin, Vector3[] corners) => false;
        private readonly FrameSearchQueue _queue=new(2,4,()=>0);
        private readonly Dictionary<int,Vector2Int> _waypointCells = new();
        public void AddGridPoint(Waypoint w)
        {
            _waypointCells.Add(w.Id, new(0,0));
            _cells[0,0].Waypoints.Add(w);
        }
        public Waypoint CachedPick(Squad s)
        {
            _cachedDispatchPick = true;
            try { return Select(s); }
            finally { _cachedDispatchPick = false; }
        }
        private readonly Dictionary<int,HashSet<int>> _squadUnreachable=new();
        private readonly NavMeshPath _reachabilityScratchPath=new();
        private List<Door> _rawLockedDoors;
        private const float LockedDoorDetectionRadius=12;
        public int Queries;
        public Func<Vector3,Vector3,NavMeshPath,bool> Path=(a,b,p)=>{p.status=NavMeshPathStatus.PathComplete;p.corners=new[]{a,b};return true;};
        private bool CalculateTimedPath(Vector3 from,Vector3 to,NavMeshPath path,TransitionPhase phase,string detail,int squad){Queries++;return Path(from,to,path);}
        private readonly NavMeshPath _reachabilityLegPath=new();
        private PartialPathChain StartReachabilityPath(Vector3 from,Vector3 to,string detail,int squad)
        {
            Queries++;
            var saved = NavMesh.Query;
            NavMesh.Query = Path;
            try { var chain = default(PartialPathChain); chain.Start(from,to,_reachabilityScratchPath); return chain; }
            finally { NavMesh.Query = saved; }
        }
        public int ExtraLegs;
        private void ContinueReachabilityPath(ref PartialPathChain chain,string detail,int squad)
        {
            ExtraLegs++;
            var saved = NavMesh.Query;
            NavMesh.Query = Path;
            try { chain.Continue(_reachabilityLegPath); }
            finally { NavMesh.Query = saved; }
        }
        internal void ScheduleFrameSearch(IFrameSearch s)=>_queue.Add(s);
        internal void CancelFrameSearch(IFrameSearch s)=>_queue.Remove(s);
        internal void PumpFrameSearches()=>_queue.Pump(Time.frameCount);
        private static int MainSignature(Squad s)=>0;
        public bool Gone;
        private bool IsUnavailableLooseLoot(Waypoint w)=>Gone;
        public void SeedPositive(Squad s,Waypoint w)=>MarkSquadReachable(s.Id,w.Id);
        public bool SharedReachable(Waypoint w,Squad s)=>IsWaypointReachable(w,s);
        public bool PerSquadUnreachable(Squad s,Waypoint w)=>_squadUnreachable.TryGetValue(s.Id,out var set)&&set.Contains(w.Id);
        public int Pending=>_memberAccess.Count;
        public void Prune()=>PruneMemberAccess();
        public void ExhaustBudget(){for(int i=0;i<4;i++)ScheduleFrameSearch(new Noop());PumpFrameSearches();}
        private class Noop:IFrameSearch{public bool Step()=>false;}
    }
}

namespace Orbit.Systems
{
    internal static class KeyedExfilAccess
    {
        internal static bool Applies(Waypoint w) => false;
        internal static bool Accepted(Squad s, object exfil) => false;
        internal static bool Available(Waypoint w) => false;
    }
    internal static class VoronLootApproach
    {
        internal static Door RoomDoor(Waypoint w, Door marked) => null;
        internal static void IncludeLock(ref List<Door> locks, Door door) { }
    }
}
