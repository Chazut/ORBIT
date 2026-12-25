global using Log = Orbit.Systems.Log;
using Orbit.Entities;
using Orbit.Navigation;
using UnityEngine;
using UnityEngine.AI;

internal static class LayersMaskController
{
    internal const int LowPolyColliderLayerMask = 2, HighPolyWithTerrainMask = 4, DoorLayer = 3;
    internal const int RescueMask = LowPolyColliderLayerMask | HighPolyWithTerrainMask | (1 << DoorLayer);
}

namespace Orbit.Entities
{
    public partial class Agent
    {
        public readonly RejectionSet AccessRejectedPoiIds = new();
        public sealed class RejectionSet : HashSet<int>
        {
            public int ClearAfterRescue() { var count = Count; Clear(); return count; }
        }
    }
}

namespace Orbit.Helpers
{
    internal static class NavMeshCompat
    {
        public static bool Raycast(Vector3 from, Vector3 to, out NavMeshHit hit, int mask)
            => NavMesh.Raycast(from, to, out hit, mask);
    }
}

namespace Orbit.Systems
{
    internal static class DoorwayCentring
    {
        public static Vector3[] Apply(Vector3[] path, string who, out ulong heldMask)
        {
            heldMask = 0;
            return path;
        }
    }

    public partial class MovementSystem
    {
        private readonly List<Vector3> _farReachRefs = new(2);
        private readonly List<Waypoint> _nearWaypointScratch = new();
        private bool LogStuckProbe(Agent agent, string reason = null) => true;
        private bool TryAvoidClimb(Agent agent) => false;
        private bool TryOpenBlockingDoor(Agent agent) => false;
        private bool TryRealignAtRailGate(Agent agent) => false;
        private bool TryLeafDetour(Agent agent) => false;
        private bool TryAvoidBlocker(Agent agent) => false;
    }
}
