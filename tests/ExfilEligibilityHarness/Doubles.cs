using System;
using EFT;
using EFT.Interactive;
using Orbit.Entities;
using Orbit.Navigation;

namespace EFT
{
    public enum EPlayerSide { Usec, Savage }
    public enum WildSpawnType { Pmc, Scav, Boss }
    public static class RoleExtensions
    {
        public static bool IsPMC(this WildSpawnType role) => role == WildSpawnType.Pmc;
        public static bool IsScav(this WildSpawnType role) => role == WildSpawnType.Scav;
    }
    public sealed class Bot { public Profile Profile = new(); }
    public sealed class Profile
    {
        public Info Info = new();
        public EPlayerSide Side => Info.Side;
        public bool PlayerScav;
        public bool WillBeAPlayerScav() => PlayerScav;
    }
    public sealed class Info
    {
        public Settings Settings = new();
        public EPlayerSide Side;
        public string EntryPoint = "Common";
    }
    public sealed class Settings { public WildSpawnType Role; }
}
namespace EFT.Interactive
{
    public enum EExfiltrationStatus { NotPresent, Hidden, AwaitsManualActivation, UncompleteRequirements, RegularMode, Countdown }
    public enum EExfiltrationType { Individual, SharedTimer }
    public enum ERequirementState
    {
        None, ScavCooperation, TransferItem, WorldEvent, SecretTransferItem, HasItem, WearsItem,
        Reference, Train, SkillLevel, Empty, EmptyOrSize, NotEmpty
    }
    public sealed class ExfiltrationRequirement
    {
        public ERequirementState Requirement;
        public bool Backpack;
    }
    public sealed class ExfilSettings
    {
        public string Name;
        public EExfiltrationType ExfiltrationType;
    }
    public class ExfiltrationPoint
    {
        public string name;
        public ExfilSettings Settings = new();
        public EExfiltrationStatus Status = EExfiltrationStatus.RegularMode;
        public ExfiltrationRequirement[] Requirements;
        public string[] EligibleEntryPoints = new[] { "common" };
        public bool MultiStep, Active;
    }
    public class ScavExfiltrationPoint : ExfiltrationPoint { }
    public class SharedExfiltrationPoint : ScavExfiltrationPoint { }
}
namespace Orbit
{
    [Flags] public enum ExtractFaction { None=0, Pmc=1, PlayerScav=2 }
    public static class FactionExtensions
    {
        public static bool IsBotEnabled(this ExtractFaction factions, WildSpawnType role)
            => role == WildSpawnType.Pmc && (factions & ExtractFaction.Pmc) != 0;
    }
    public static class ServerConfig { public static LootConfig Loot = new(); }
    public sealed class LootConfig { public ExtractFaction ExtractAllowedFor = ExtractFaction.Pmc | ExtractFaction.PlayerScav; }
}
namespace Orbit.Entities
{
    public sealed class Agent { public Bot Bot = new(); public Squad Squad; public bool SoloExtractRequested; public int Id; public bool? SoloKeyedExfilChoice; }
    public sealed class Squad
    {
        public Agent Leader = new();
        public string DerivedEntryPoint;
        public bool CanDropBag = true;
        public bool? KeyedExfilChoice;
        public Personality Personality;
    }
}
namespace Orbit.Navigation
{
    public enum WaypointCategory { Exfil, Loot, Quest }
    public sealed class Waypoint { public WaypointCategory Category; public object Target; public bool FactoryKeyedExit; public Door ExfilGate; }
    public static class NoBackpackExfil
    {
        public static bool RequiresDrop(ExfiltrationPoint exfil)
            => exfil.Requirements != null && Array.Exists(exfil.Requirements, IsBackpackRequirement);
        public static bool IsBackpackRequirement(ExfiltrationRequirement requirement)
            => requirement?.Backpack == true && requirement.Requirement is ERequirementState.Empty or ERequirementState.EmptyOrSize;
        public static bool CanPlan(Squad squad, Agent solo) => squad.CanDropBag;
    }
}
namespace Orbit.Systems
{
    public static class MultiStepAccess
    {
        public static bool IsConditional(ExfiltrationPoint exfil) => exfil.MultiStep;
        public static bool ExitActive(ExfiltrationPoint exfil) => exfil.Active;
    }
    public partial class WaypointSystem
    {
        private readonly string _mapId;
        public WaypointSystem(string map) { _mapId = map; }
        private static bool IsLootCategory(WaypointCategory category) => category == WaypointCategory.Loot;
        private static string ResolveDerivedEntryPoint(Squad squad) => squad.DerivedEntryPoint;
        public bool Eligible(Squad squad, bool? pmc, ExfiltrationPoint exit, bool runtime, Agent solo = null)
        {
            var point = new Waypoint { Category = WaypointCategory.Exfil, Target = exit };
            if (!runtime) return SquadCanUseWaypoint(squad, pmc, point, solo);
            var agent = solo ?? squad.Leader; agent.Squad = squad; agent.SoloExtractRequested = solo != null;
            return CanUseExfil(agent, point);
        }
    }
}

namespace EFT.Interactive { public sealed class Door { public string KeyId, DoorState; } }
namespace Orbit.Entities { public sealed class Personality { public float LockedDoorUnlockProba; } }
namespace Orbit { internal static class Log { public static void Info(string text) { } } }
namespace Orbit.Sain { internal static class PersonalityFallback { internal const float LockedDoorUnlockProba = .5f; } }
namespace UnityEngine { public static class Random { public static float value; } }
