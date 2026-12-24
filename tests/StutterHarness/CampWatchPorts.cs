namespace Orbit.Settings { public enum CampSiteKind { Hotspot, Extract, Airdrop } }
namespace UnityEngine { public enum QueryTriggerInteraction { Ignore, UseGlobal, Collide } }
namespace EFT { public static class LayersMaskController { public const int HighPolyWithTerrainMask = 1, Foliage = 2; } }
namespace UnityEngine.AI
{
    public struct NavMeshHit { public Vector3 position; }
    public static class NavMesh
    {
        public const int AllAreas = -1;
        public static bool SamplePosition(Vector3 p,out NavMeshHit hit,float radius,int areas)
        { hit=new(){position=p}; return true; }
    }
}
