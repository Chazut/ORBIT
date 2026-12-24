namespace UnityEngine
{
    public class Object
    {
        public static object SceneController;
        public static T FindObjectOfType<T>() where T : class => SceneController as T;
        public static T[] FindObjectsOfType<T>() => Array.Empty<T>();
    }
}
namespace UnityEngine.AI
{
    public sealed class NavMeshObstacle { public bool carving = true; public float size = 8; }
}
namespace EFT.Interactive
{
    public class TriggerWithId { }
    public enum EDoorState { Locked, Open }
    public sealed class Door
    {
        public string Id;
        public int InstanceId;
        public EDoorState DoorState;
        public int GetInstanceID() => InstanceId;
    }
}
public sealed class NavMeshDoorLink
{
    private static int nextId;
    private readonly int id = ++nextId;
    public int GetInstanceID() => id;
    public EFT.Interactive.Door Door;
    public string DoorId;
    public UnityEngine.AI.NavMeshObstacle Carver_Closed = new();
    public UnityEngine.AI.NavMeshObstacle Carver_Opened = new();
    public UnityEngine.AI.NavMeshObstacle Carver_Breached = new();
}
namespace EFT
{
    public sealed class GameWorld { public void Dispose() { } public void OnGameStarted() { } }
    public sealed class BotDoorsController { public List<NavMeshDoorLink> _navMeshDoorLinks = new(); }
}
namespace Comfort.Common
{
    public static class Singleton<T>
    {
        public static T Instance;
        public static void Release(T value) => Instance = default;
    }
}
namespace SPT.Reflection.Patching
{
    public abstract class ModulePatch { protected abstract System.Reflection.MethodBase GetTargetMethod(); }
    public sealed class PatchPostfixAttribute : Attribute { }
}
namespace Orbit
{
    public static class Log { public static void Info(string text) { } public static void Debug(string text) { } }
    public static class Plugin { public static readonly TestLog LogSource = new(); }
    public sealed class TestLog
    {
        public List<string> Warnings = new();
        public void LogInfo(string text) { }
        public void LogWarning(string text) => Warnings.Add(text);
    }
}
namespace Orbit.Helpers
{
    public static class DebugExport
    {
        public static bool ThrowOnEnd;
        public static int Ends;
        public static void WorldStarted() { }
        public static void WorldEnded() { Ends++; if (ThrowOnEnd) throw new Exception("snapshot failure"); }
    }
    public static class PerformanceJournal { public static void RaidStarted() { } }
}
namespace Orbit.Core
{
    public sealed class OrbitManager
    {
        public TriggerIndex WaypointSystem = new();
        public class TriggerIndex { public void WorldStartedQuestTriggers() { }
        public void TrackQuestTrigger(EFT.Interactive.TriggerWithId trigger) { } }
        public bool ThrowOnDispose;
        public void Dispose()
        {
            if (ThrowOnDispose) throw new Exception("earlier subsystem cleanup failure");
            Orbit.Helpers.DoorNavMesh.Clear();
        }
    }
    public sealed class BotRoster { }
}
namespace Orbit.Systems
{
    public static class DoorwayCentring { public static void Clear() { } }
    public static class DormancySystem { public static void ClearStatics() { } }
}

// Other scene caches cleared by the same teardown entry point.
namespace Orbit.Sain { internal static class SainPersonality { internal static void ClearRaid() { } } }
namespace Orbit.Systems { internal static class MultiStepAccess { internal static void Reset() { } } }
namespace Orbit.Navigation { internal static class OperationSwitchReach { internal static void Reset() { } } }
namespace Orbit.Helpers {
    internal static class PatchHitLogger { public static void LogMissing(string where) { } }
    internal static class CorpseApproach { internal static void ClearRaid() { } }
    internal static class DoorRoutingDiag { internal static void Clear() { } }
    internal static class RotationDiagnostics { internal static void Clear() { } }
}

namespace Orbit.Patches
{
    internal static class OrbitTickPatch { internal static object Controller; }
    internal static class DoorCollisionCleanup { internal static void Clear() { } }
    internal static class AirdropReleasedPatch { internal static void Clear() { } }
}
