using Orbit.Entities;
using Orbit.Navigation;
using UnityEngine;

namespace UnityEngine
{
    public readonly record struct Vector2Int(int x, int y)
    {
        public static Vector2Int operator +(Vector2Int a, Vector2Int b) => new(a.x+b.x,a.y+b.y);
        public static Vector2Int operator -(Vector2Int a, Vector2Int b) => new(a.x-b.x, a.y-b.y);
    }
    public readonly partial record struct Vector3(float x, float y, float z)
    {
        public static Vector3 operator -(Vector3 a, Vector3 b) => new(a.x-b.x,a.y-b.y,a.z-b.z);
        public float sqrMagnitude => x*x+y*y+z*z;
    }
    public static partial class Mathf
    {
        public static int Abs(int value) => Math.Abs(value);
        public static int CeilToInt(float value) => (int)MathF.Ceiling(value);
    }
    public static class Time { public static float time; }
}
namespace EFT.Interactive
{
    public enum EDoorState { Open, Shut, Locked }
    public partial class Door { public EDoorState DoorState; public bool Unlockable; }
}
namespace Orbit.Navigation
{
    public enum WaypointCategory { LooseLoot, ContainerLoot, Corpse, Synthetic }
    public partial record Waypoint(int Id, WaypointCategory Category, Vector3 Position)
    {
        public object Target = new();
        public List<EFT.Interactive.Door> LockedDoorsOnPath;
    }
}
namespace Orbit.Api { public static class OrbitTelemetry { public static int MainObjectivesRevision; } }
namespace Orbit.Entities
{
    public class Squad
    {
        public sealed class Assignment { public bool RepickRequested; public Orbit.Navigation.Waypoint Location; }
        public Assignment Objective = new();
        public Waypoint CombatCallerWaypoint;
        public int Id = 1, CombatCallerMemberIdx = -1;
        public bool ExtractRequested;
        public List<Agent> Members = [new(), new()];
        public int Size => Members.Count;
        public Agent Leader => Members[0];
        public List<MainObjective> MainObjectives = [];
        public HashSet<int> CompletedPoiIds = [];
    }
    public partial class Agent
    {
        public Vector3 Position;
        public Bot Bot = new();
        public List<int> OwnKillCorpseIds = [];
        public HashSet<int> ValueSkippedPoiIds = [];
        public Rejections AccessRejectedPoiIds = new();
    }
    public class Rejections : HashSet<int> { public bool DeferLoot(Vector3 origin, Vector3 target, float now) => false; public bool BlockedApproach(int id, Vector3 pos, float time) => Contains(id); public bool Contains(int id, Vector3 pos, float time) => Contains(id); }
    public partial class Bot { public bool IsDead; }
}
namespace Orbit.Tasks.Actions
{
    public static class GotoObjectiveAction
    {
        public static bool IsLootableForAgent(Agent member, Waypoint point) => !member.Bot.IsDead;
    }
}
namespace Orbit.Systems
{
    public class OperationPlan { }
    public class RushPlan { }
    public class AmbushSite { }
    public class ExtractCampApproach { }
    public static class MultiStepAccess
    {
        public static bool CanForceUnlock(EFT.Interactive.Door door) => door.Unlockable;
    }
    public class Cell
    {
        public List<Waypoint> Waypoints = [];
        public bool HasWaypoints => Waypoints.Count > 0;
    }
    public partial class WaypointSystem
    {
        private readonly float _cellSize;
        public WaypointSystem(float cellSize = 75f) => _cellSize = cellSize;
        private const int OwnKillCorpseMaxCellDistance = 3;
        // SPT 5.0 value check before walking: no value refusals in these fixtures.
        internal static bool SkipCheapLoose(Agent member, Waypoint pick) => false;
        public Vector2Int GridSize => new(3,1);
        private readonly Cell[,] _cells = { {new()}, {new()}, {new()} };
        public Cell[,] Cells => _cells;
        public readonly Dictionary<int,int> _claims = [];
        private readonly Dictionary<int,Vector2Int> _waypointCells = [];
        public HashSet<int> Unreachable = [];
        public bool Pending;
        public int CoverageRolls;
        public Vector2Int WorldToCell(Vector3 pos) => new((int)(pos.x/_cellSize),0);
        public bool IsValidCell(Vector2Int c) => c.x >= 0 && c.x < 3 && c.y == 0;
        public void Add(Waypoint point)
        {
            var cell = WorldToCell(point.Position);
            _waypointCells.Add(point.Id,cell);
            _cells[cell.x,cell.y].Waypoints.Add(point);
        }
        public bool DispatchPending(object entity) => Pending;
        public bool IsSquadKnownUnreachable(Squad squad,int id) => Unreachable.Contains(id);
        public bool IsUnavailableLooseLoot(Waypoint point) => point.Target == null;
        internal readonly HashSet<int> SquadKills = [];
        private bool WasCorpseKilledBySquad(int id,int squad) => SquadKills.Contains(id);
        private bool IsWaypointReachable(Waypoint point,Squad squad) => !Unreachable.Contains(point.Id);
        private bool HasFailedDoorOnPath(Squad squad,Waypoint point) => false;
        private bool IsSquadPmc(Squad squad) => true;
        private bool CanSelectMemberDoorTarget(Squad squad,Waypoint point) =>
            squad.Members.Any(m => !m.AccessRejectedPoiIds.Contains(point.Id));
        public static bool AllAliveMembersValueSkipped(Squad squad,int id) =>
            squad.Members.Where(m => !m.Bot.IsDead).All(m => m.ValueSkippedPoiIds.Contains(id));
        public void ApplyLootCoverageRollForCell(Squad squad,Vector2Int cell) => CoverageRolls++;
    }
}
public static class Log { public static void Debug(string message) { } public static void Info(string message) { } }
public static class ServerConfig
{
    public static class Loot { public static bool LootingEnabled = true, CorpseRequiresSightOrSquadKill = true; public const float DetectDistance = 80; }
    public static class MainObjectives { public const float LootValueTimeoutSeconds = 60f, SameFloorLootYTolerance = 1.75f; }
}
public static class LootMainEntry
{
    public static void Begin(Squad s,MainObjective m,Orbit.Systems.WaypointSystem w) => RefreshLocalReachability(s,m,w);
    public static void RefreshLocalReachability(Squad s,MainObjective m,Orbit.Systems.WaypointSystem w) =>
        m.LootValueLocalValidation |= w.WorldToCell(s.Leader.Position) == m.CellCoords;
}
public static class LootContainerAction
{
    public static int Rechecks;
    public static void ReevaluateLootDeparture(Squad s) => Rechecks++;
}
