#if !SPT5
global using QuestStatusData = QuestDataClass;
#endif
using EFT.Interactive;
using Orbit.Navigation;
using UnityEngine;

namespace UnityEngine
{
    public record struct Vector2(float x, float y);
    public record struct Quaternion(float x, float y, float z, float w);
    public record struct Color(float r, float g, float b, float a);
    public static class Time { public static float time; }
    public record struct Vector3(float x, float y = 0, float z = 0) { public static Vector3 zero => default; }
    public enum FindObjectsSortMode { None }
    public static class Object
    {
        public static TriggerWithId[] Scene = [];
        public static int TriggerScans;
        public static T[] FindObjectsByType<T>(FindObjectsSortMode mode)
        {
            TriggerScans++;
            return Scene.Where(t => t.activeInHierarchy).OfType<T>().ToArray();
        }
        public static T[] FindObjectsOfType<T>(bool includeInactive = false) => Scene.OfType<T>().ToArray();
    }
}
namespace EFT.Interactive
{
    public record TriggerWithId(string Id, string name)
    {
        private static int next;
        private readonly int instanceId = ++next;
        public int GetInstanceID() => instanceId;
        public TriggerWithId gameObject => this;
        public bool activeInHierarchy = true;
    }
    public record Item(string TemplateId, bool QuestItem);
    public record LootItem(Item Item);
    public record LootableContainer
    {
        public LootableContainer gameObject => this;
        public bool activeInHierarchy = true;
    }
}
#if SPT5
namespace Orbit.Patches { internal static class LateContainerInitPatch { internal static bool Ready => true; } }
#endif
namespace EFT.Quests { public enum EQuestStatus { Started, AvailableForFinish, Success } }
#if SPT5
public class QuestStatusData
#else
public class QuestDataClass
#endif
{
    public string Id;
    public EFT.Quests.EQuestStatus Status;
    public HashSet<string> CompletedConditions = [];
}
namespace EFT
{
    public enum EPlayerSide { Usec, Savage }
    public class Profile { public EPlayerSide Side; public List<QuestStatusData> QuestsData = []; }
    public class Player { public bool IsAI; public Profile Profile = new(); }
    public class GameWorld { public List<Player> AllAlivePlayersList = []; public List<object> LootList = []; }
}
namespace Comfort.Common { public static class Singleton<T> { public static T Instance; } }
public record ModTrigger(string TriggerId) : TriggerWithId(TriggerId, "Custom trigger");
#if SPT5
namespace SPTushonka.Common.Http
#else
namespace SPT.Common.Http
#endif
{
    public static class RequestHandler
    {
        public static string Json;
        public static string GetJson(string url) => url == "/orbit/quest-destinations" ? Json : throw new Exception(url);
    }
}
namespace Orbit
{
    internal static class Log { internal static void Info(string message) {} internal static void Warning(string warning) => Console.WriteLine(warning); }
}
namespace Orbit.Entities { public class Squad { public Vector3 SpawnPosition = new(1); } }
namespace Orbit.Helpers
{
    internal enum TransitionPhase { QuestLateDiscovery, QuestLateRegistration, QuestLateLootSnapshot }
    internal static class TransitionPerformance { internal static IDisposable Measure(TransitionPhase phase) => null; }
    internal static class ServerConfig { internal static Orbit.Quests.QuestSelectionSettings MainObjectives = new(); }
}
namespace Orbit.Navigation { public record Waypoint(int Id, string Name, object Target, Vector3 Position, string Category = "Quest"); }
namespace Orbit.Systems
{
    internal class TestGatherer
    {
        internal readonly List<TriggerWithId> LateTriggerCandidates = new();
        private readonly HashSet<TriggerWithId> _known = [];
        public bool NewQuestTrigger(TriggerWithId t) => !_known.Contains(t);
        public Waypoint CollectQuestTrigger(TriggerWithId t, Action<TriggerWithId> register)
        {
            _known.Add(t);
            register?.Invoke(t);
            return new(_known.Count, t.name, t, new(1));
        }
        public int OffMeshCount => 0;
        public void RetryOffMesh(int count, List<Waypoint> found) {}
        public Waypoint CollectLateContainer(LootableContainer container) => new(201, "container", container, new(3));
        public Waypoint CollectLateLooseItem(LootItem item) => new(202, "loose", item, new(4));
        public Waypoint CollectQuestItem(LootItem item) => new(200, "source", item, new(2));
    }
    internal class QuestScavAttraction { public void Register(TriggerWithId t) {} }
    public partial class WaypointSystem(string map = "bigmap")
    {
        private readonly string _mapId = map, RecordedMap = map;
        private readonly TestGatherer _waypointGatherer = new();
        private readonly QuestScavAttraction _questScavs = new();
        internal List<Waypoint> Points = [];
        internal void Load() => LoadQuestDestinations();
        internal void Tick() => UpdateLateQuestTriggers();
        private bool AddRuntimeWaypoint(Waypoint p) { Points.Add(p); return true; }
        private bool IsReachableFromPosition(Vector3 a, Vector3 b) => b.x >= 0;
    }
}
