using EFT;
using Orbit.Entities;
using Orbit.Helpers;
using UnityEngine;

namespace UnityEngine { public static class Time { public static float time; } }
namespace EFT
{
    public class Health { public bool IsAlive = true; }
    public class Player { public bool IsAI, IsYourPlayer; public Health HealthController = new(); }
    public class GameWorld { public Player MainPlayer; public List<Player> AllAlivePlayersList = new(); }
    public class BotOwner { public bool Sleeping = true; public string ProfileId { get; set; } }
}
namespace Comfort.Common { public class Singleton<T> { public static T Instance { get; set; } } }
namespace BepInEx.Bootstrap
{
    public class PluginInfo { public object Instance; }
    public static class Chainloader { public static Dictionary<string, PluginInfo> PluginInfos = new(); }
}
namespace Fika.Core.Main.Players { public class FikaPlayer : Player { public int NetId; } }
namespace Fika.Core.Main.Components
{
    public class CoopHandler
    {
        public List<Fika.Core.Main.Players.FikaPlayer> HumanPlayers { get; set; } = new();
        public List<int> ExtractedPlayers { get; set; } = new();
    }
}
namespace Fika.Core.Main.Utils { public static class FikaBackendUtils { public static bool IsHeadless { get; set; } } }
namespace Fika.Core.Networking
{
    public interface IFikaNetworkManager { Fika.Core.Main.Components.CoopHandler CoopHandler { get; } }
    public class Network : IFikaNetworkManager { public Fika.Core.Main.Components.CoopHandler CoopHandler { get; set; } = new(); }
}
namespace Orbit.Helpers
{
    public static class Log
    {
        public static List<string> Lines = new();
        public static void Info(string s) => Lines.Add(s);
        public static void Warning(string s) => Lines.Add(s);
        public static void Error(string s) => Lines.Add(s);
    }
}
namespace Orbit.Entities
{
    public class Agent { public bool IsDormant = true; public bool ThrowOnce; }
    public class Squad { public float GhostFightUntil; }
}
namespace Orbit.Systems
{
    public class GhostUnit { public string Key = Guid.NewGuid().ToString(); public List<BotOwner> VanillaBots = new(); public Squad Squad; }
    public class ActiveGhostFight { public string AudioId; public GhostUnit Winner = new(), Loser = new(); }
    public class NativeGhosts
    {
        public int Moves, Pins; public bool ThrowPinOnce;
        public void Move(BotOwner b) => Moves++;
        public void Pin(BotOwner b, float until) { if (ThrowPinOnce) { ThrowPinOnce=false; throw new Exception("disposed pin"); } Pins++; }
    }
    public class Pacing { public bool Allowed() => true; }
    public partial class DormancySystem
    {
        internal ServerConfig.GhostModeSection _cfg = new();
        internal GameWorld _gameWorld;
        internal bool _enabled = true;
        internal readonly List<Agent> _dormantAgents = new();
        internal readonly HashSet<BotOwner> _vanillaDormant = new();
        internal readonly List<BotOwner> _nativeMoveScratch = new();
        internal readonly List<ActiveGhostFight> _activeFights = new();
        internal readonly Dictionary<string,float> _unitFightingUntil = new();
        internal readonly List<int> _pendingShots = new(), _noises = new();
        internal readonly NativeGhosts _nativeGhosts = new();
        private readonly Pacing _pollPacing = new();
        private int _pollErrors;
        internal int ShotsPumped, FightsPumped, Polls;
        private void ClearSniperContacts() { }
        private void PumpSniperContacts(List<Squad> squads) { }
        private void StopFightSounds(string id) { }
        internal int WakePumps,QueueClears; private void PumpStagedWakes()=>WakePumps++; private void ClearStagedWakes()=>QueueClears++;
        internal bool Suspended => _spectatorSuspended;
        internal void Tick(float t) { Time.time=t; Update(new(), new()); }
        private void PumpGhostFightShots() => ShotsPumped++;
        private void PumpGhostFights() => FightsPumped++;
        private void PollOnce(List<Agent> a, List<Squad> s) => Polls++;
        private enum GhostWakeCause { Spectator }
        private record GhostWakeReason(GhostWakeCause Cause, string Message);
        private void WakeAgentWithReason(Agent a, GhostWakeReason reason) => WakeAgent(a);
        private bool WakeVanillaBotWithReason(BotOwner b, GhostWakeReason reason) => WakeVanillaBot(b);
        private void WakeAgent(Agent a)
        {
            if (a.ThrowOnce) { a.ThrowOnce=false; throw new Exception("retry wake"); }
            a.IsDormant=false; _dormantAgents.Remove(a);
        }
        private bool WakeVanillaBot(BotOwner b) { b.Sleeping=false; return _vanillaDormant.Remove(b); }
    }
}

namespace Orbit.Helpers
{
    internal enum TransitionPhase { GhostWeaponVisuals, GhostSpectator, GhostNativeMove }
    internal static class PerformanceJournal
    {
        internal static bool Enabled => false;
        internal static void NativeMovement(string profileId, long start, int gcStart) { }
    }
    internal static class TransitionPerformance { internal static IDisposable Measure(TransitionPhase phase) => null; }
    internal static class GhostWeaponVisuals { internal static void Tick() { } }
    internal static class GhostHandsRecovery { internal static void Tick(Agent agent) { } }
    internal static class LootHandsRecovery { internal static void Tick(Agent agent) { } }
}
namespace Fika.Core.Main.Utils
{
    public static class FikaGlobals
    {
        public static Fika.Core.Networking.IFikaNetworkManager NetworkManager =>
            Comfort.Common.Singleton<Fika.Core.Networking.IFikaNetworkManager>.Instance;
    }
}
