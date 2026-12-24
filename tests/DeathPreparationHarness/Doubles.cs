using System.Runtime.CompilerServices;

public static class Effects { public static int Bodies, Constructors; }
namespace EFT
{
    public class Player
    {
        public Action OnPlayerDead, OnPlayerDeadOrUnspawn, OnIPlayerDeadOrUnspawn;
        public static Action OnPlayerDeadStatic;
        [MethodImpl(MethodImplOptions.NoInlining)] public virtual void OnDead() { Effects.Bodies++; }
        private void CreateCorpse() { Effects.Bodies++; }
        public virtual void ApplyDamageInfo() { Effects.Bodies++; }
    }
    public class LocalPlayer : Player { public override void OnDead() { Effects.Bodies++; } }
    public class BotOwner { public void OnDied() { Effects.Bodies++; } }
}
namespace Orbit.Brain { public class OrbitBrainLayer { private void OnDead() { Effects.Bodies++; } } }
namespace Orbit
{
    public static class Log
    {
        public static readonly List<string> Lines = new(), Warnings = new();
        public static void Info(string message) => Lines.Add(message);
        public static void Warning(string message) => Warnings.Add(message);
    }
}
namespace Orbit.Helpers
{
    public enum TransitionPhase { OptionalTypeLookup }
    public static class PerformanceJournal
    {
        public static readonly List<string> Events = new();
        public static void Event(string name, string detail = null) => Events.Add(name);
        public static IDisposable Measure(TransitionPhase phase, string name, string subject, bool always) => new Scope();
        private sealed class Scope : IDisposable { public void Dispose() { } }
    }
}
namespace SAIN.Components.PlayerComponentSpace
{
    public class PlayerSpawnTracker
    {
        private void RemovePerson() { Effects.Bodies++; TryRemove(); }
        private void TryRemove() { Effects.Bodies++; new PlayerComponent().Dispose(); }
    }
    public class PlayerComponent { public void Dispose() { Effects.Bodies++; } }
}

namespace SAIN
{
    internal static class SAINEnableClass { private static void ClearBot(EFT.Player player) => Effects.Bodies++; }
    internal class RaidBotEligibility { private void Forget(EFT.Player player) => Effects.Bodies++; }
}
