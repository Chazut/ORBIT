using Audio.SpatialSystem;
using EFT.Interactive;
using Orbit.Entities;
using Orbit.Navigation;
using UnityEngine;

namespace UnityEngine
{
    public readonly partial record struct Vector3
    {
        public static Vector3 right => new(1,0,0);
        public static Vector3 up => new(0,1,0);
        public static Vector3 forward => new(0,0,1);
        public static Vector3 one => new(1,1,1);
        public Vector3 normalized => sqrMagnitude == 0 ? default : this * (1f / MathF.Sqrt(sqrMagnitude));
        public static float Dot(Vector3 a, Vector3 b) => a.x*b.x+a.y*b.y+a.z*b.z;
        public static Vector3 operator +(Vector3 a, Vector3 b) => new(a.x+b.x,a.y+b.y,a.z+b.z);
        public static Vector3 operator -(Vector3 a) => a * -1f;
        public static Vector3 operator *(Vector3 a, float n) => new(a.x*n,a.y*n,a.z*n);
    }
    public struct Bounds(Vector3 center, Vector3 size)
    {
        public Vector3 center=center, size=size;
        public Vector3 min => center - size*.5f;
        public Vector3 max => center + size*.5f;
        public void Expand(float amount) => size += Vector3.one * amount;
        public void Encapsulate(Bounds other)
        {
            var lo = new Vector3(Math.Min(min.x,other.min.x), Math.Min(min.y,other.min.y), Math.Min(min.z,other.min.z));
            var hi = new Vector3(Math.Max(max.x,other.max.x), Math.Max(max.y,other.max.y), Math.Max(max.z,other.max.z));
            center = (lo+hi)*.5f; size=hi-lo;
        }
        public bool Contains(Vector3 v) => v.x>=min.x && v.x<=max.x && v.y>=min.y && v.y<=max.y && v.z>=min.z && v.z<=max.z;
    }
    public class Transform
    {
        public Vector3 position, right=Vector3.right, forward=Vector3.forward, scale=Vector3.one;
        public Vector3 TransformVector(Vector3 p) => right*(scale.x*p.x)+Vector3.up*(scale.y*p.y)+forward*(scale.z*p.z);
        public Vector3 TransformPoint(Vector3 p) => position+TransformVector(p);
        public Vector3 InverseTransformPoint(Vector3 p)
        {
            var d=p-position;
            return new(Vector3.Dot(d,right)/scale.x,d.y/scale.y,Vector3.Dot(d,forward)/scale.z);
        }
    }
    public class BoxCollider { public Transform transform=new(); public Vector3 center,size; }
    public static partial class Mathf
    {
        public static float Abs(float n)=>MathF.Abs(n);
        public static int Min(int a,int b)=>Math.Min(a,b);
        public static int Max(int a,int b)=>Math.Max(a,b);
    }
}
public class SpatialAudioRoom
{
    public bool IsOutdoor;
    public float RoomSize;
    public Bounds Bounds;
    public BoxCollider[] Colliders;
    public List<Connection> roomConnections=[];
    public record Connection(SpatialAudioRoom connectedRoom, BaseSpatialAudioPortal[] connectingPortals);
}
namespace Audio.SpatialSystem
{
    public class BaseSpatialAudioPortal
    {
        public enum PortalType { Opening, Static, Window }
        public enum PortalState { Open, Closed }
        public PortalType portalType;
        public PortalState state;
        public BoxCollider portalCollider;
        public bool ToOutdoor;
    }
    public class SpatialAudioPortal : BaseSpatialAudioPortal { public SpatialAudioRoom FrontRoom,BackRoom; public string DoorID; }
}
namespace EFT.Interactive
{
    public partial class Door { public string Id; public bool Operatable=true; public BoxCollider Collider; public Transform transform=new(); }
    public class InteractableObject { public Vector3 Physical; }
    public class LootableContainer : InteractableObject { public EDoorState DoorState; public string Id,KeyId; }
}
namespace Orbit.Helpers { public static class EnablePort { public static bool IsBotEnabled(this bool enabled,int role)=>enabled; } }
namespace Orbit.Navigation
{
    public partial record Waypoint { public bool IsAirdrop; }
    internal static class LootVisibility
    {
        internal static InteractableObject Occluded;
        internal static bool Check(Vector3 origin, InteractableObject item,out object hit)
        { hit=null; return item!=Occluded; }
        internal static Vector3 ItemPosition(InteractableObject item)=>item.Physical;
        internal static Vector3 Target(InteractableObject item)=>item.Physical + Vector3.up * .1f;
    }
    internal static class WallLootApproach { internal const float ContainerReach=4f; }
}
namespace Orbit.Entities
{
    public enum ObjectiveStatus { None, Moving, Looting, Finished, Failed }
    public partial class Agent
    {
        public int Id=1; public Squad Squad; public bool SoloExtractRequested;
        internal Queue<Orbit.Systems.UnlockedRoomSearch> UnlockedRooms;
        public Objective Objective=new();
        public Guard Guard=new();
    }
    public class Objective
    {
        public Waypoint Location, RoomLootTarget,SplinterParent;
        public Func<Vector3,bool> RoomLootStand;
        public ObjectiveStatus Status;
        public object ArrivalPath, WallApproach;
        public float DispatchTime;
    }
    public class Guard { public object CoverPoint; }
    public partial class Bot { public Profile Profile=new(); }
    public class Profile { public Info Info=new(); }
    public class Info { public RoleSettings Settings=new(); }
    public class RoleSettings { public int Role; }
}
namespace Orbit.Systems
{
    internal sealed class UnlockedDoorEntry { }
    internal static class VoronEntranceRoute
    {
        internal static Vector3 RoomStand=>default;
        internal static bool InLootRoom(Vector3 p)=>false;
    }
    public partial class WaypointSystem
    {
        internal Dictionary<string,SpatialAudioPortal> _rushPortals=new();
        internal Dictionary<string,Door> Doors=new();
        private Door _voronLootDoor=null;
        private const float LockedDoorDetectionRadius=12f;
        private Vector2Int _gridSize=>GridSize;
        private Door RushDoor(string id)=>Doors.GetValueOrDefault(id);
        private bool MarkedLootRemains(Waypoint p)=>p.Target!=null;
        public bool TryClaim(int id,int agent)=>_claims.TryAdd(id,agent)||_claims[id]==agent;
        public bool IsClaimedByOther(int id,int agent)=>_claims.TryGetValue(id,out var holder)&&holder!=agent;
        public void ReleaseClaim(int id,int agent){if(_claims.TryGetValue(id,out var holder)&&holder==agent)_claims.Remove(id);}
    }
}
