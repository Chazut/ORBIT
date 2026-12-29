using UnityEngine;
namespace Orbit.Systems { public partial class WaypointSystem { internal List<Orbit.Navigation.Waypoint> TarconeLoot; } }
public class SpatialAudioRoom
{
    public string name="room"; public bool IsOutdoor; public float RoomSize;
    public class RoomConnection { public SpatialAudioRoom connectedRoom; public Audio.SpatialSystem.BaseSpatialAudioPortal[] connectingPortals; }
    public List<RoomConnection> roomConnections=new();
    public Bounds Bounds; public BoxCollider[] Colliders;
}
namespace Audio.SpatialSystem
{
    public class BaseSpatialAudioPortal {
        public enum PortalType { Opening,Static,Window }
        public enum PortalState { Open,Closed }
        public PortalType portalType; public PortalState state; public bool ToOutdoor; public BoxCollider portalCollider;
    }
    public class SpatialAudioPortal:BaseSpatialAudioPortal { public string DoorID; public Transform transform=new(); public SpatialAudioRoom FrontRoom,BackRoom; }
}
namespace Orbit.Tasks.Actions
{
    internal static class LootContainerAction { internal static void ReevaluateLootDeparture(Orbit.Entities.Squad squad) { } }
}
namespace Orbit.Navigation { internal static class LootVisibility { internal static bool Check(Vector3 origin,EFT.Interactive.InteractableObject item,out object hit){hit=null;return true;} internal static Vector3 ItemPosition(EFT.Interactive.InteractableObject item)=>item.transform.position; } }
namespace EFT.InventoryLogic
{
    public class CompoundItem { public Slot[] Slots; public Grid[] Grids; }
    public class Slot { public object ContainedItem; }
    public class Grid { public List<object> Items=new(); }
}

namespace Orbit.Looting { internal static class CottageSafeAccess { internal static bool Matches(EFT.Interactive.Door entry, EFT.Interactive.LootableContainer box) => false; } }
