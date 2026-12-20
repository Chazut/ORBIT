using Orbit.Entities;
namespace Orbit.Looting { internal struct CorpseLootFacing { internal void Hold(Agent a,object target) {} internal void Release(Agent a) {} } }
namespace Orbit.Navigation
{
    internal static class WallLootApproach { internal const float ContainerReach=4f; internal static void ResumeAfterBlockedSession(Agent a) {} }
    internal static class LootVisibility
    {
        internal static bool Blocked;
        internal static UnityEngine.Vector3 ItemPosition(EFT.Interactive.InteractableObject o)=>o.transform.position;
        internal static UnityEngine.Vector3 BodyPosition(EFT.Interactive.InteractableObject o)=>o.TrackableTransform.position;
        internal static bool Check(UnityEngine.Vector3 head,EFT.Interactive.InteractableObject target,out object hit)
        { hit=null; return !Blocked; }
    }
}
namespace Orbit.Systems
{
    public class MovementSystem
    {
        internal int Moves;
        internal UnityEngine.Vector3 Destination;
        internal static void StopAtCorpse(Agent a)
        {
            a.Movement.Status = MovementStatus.Stopped;
            a.Movement.HasPath = false;
            a.Movement.PathRevision++;
        }
        internal void MoveToByPath(Agent agent, UnityEngine.Vector3 stand, float pose, bool sprint)
        {
            Moves++;
            Destination = stand;
            agent.Movement.Pose = pose;
            agent.Movement.Status = MovementStatus.Moving;
            agent.Movement.HasPath = true;
            agent.Movement.PathRevision++;
        }
    }
    public partial class WaypointSystem
    {
        internal bool WrongFloor;
        public bool HasReachedObjectiveFloor(Agent a, Orbit.Navigation.Waypoint w, UnityEngine.Vector3 feet) => !WrongFloor;
    }
    internal sealed class UnlockedRoomSearch
    {
        internal EFT.Interactive.Door Door;
        internal Orbit.Navigation.Waypoint Current;
        internal bool ProtectLootDeparture => true;
    }
    internal static class VoronEntranceRoute { internal static bool InLootRoom(UnityEngine.Vector3 feet)=>false; }
}
