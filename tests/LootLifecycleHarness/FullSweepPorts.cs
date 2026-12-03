using Orbit.Entities;
namespace Orbit.Looting { internal struct CorpseLootFacing { internal void Hold(Agent a,object target) {} internal void Release(Agent a) {} } }
namespace Orbit.Navigation
{
    internal static class WallLootApproach { internal const float ContainerReach=4f; internal static void ResumeAfterBlockedSession(Agent a) {} }
    internal static class LootVisibility { internal static UnityEngine.Vector3 ItemPosition(EFT.Interactive.InteractableObject o)=>o.transform.position; }
    internal static class CorpseApproach
    {
        internal static bool PreferProne(bool pmc,bool scav,bool prone,bool clearance) => (pmc || scav) && (prone || clearance);
    }
}
namespace Orbit.Systems { internal static class MovementSystem { internal static void StopAtCorpse(Agent a) {} } }
namespace Orbit.Systems
{
    internal sealed class UnlockedRoomSearch
    {
        internal EFT.Interactive.Door Door;
        internal Orbit.Navigation.Waypoint Current;
        internal bool ProtectLootDeparture => true;
    }
    internal static class VoronEntranceRoute { internal static bool InLootRoom(UnityEngine.Vector3 feet)=>false; }
}
