namespace Comfort.Common
{
    public static class Singleton<T>
    {
        public static T Instance { get; set; }
    }
}

namespace EFT
{
    public sealed class BotOwner
    {
        public Profile Profile { get; set; }
    }

    public sealed class Profile
    {
        public string Id { get; set; }
    }

    public sealed class GameWorld
    {
        public object Component { get; set; }
        public bool ThrowOnGet { get; set; }
        public object GetComponent(Type type)
        {
            if (ThrowOnGet) throw new InvalidOperationException("Component temporarily unavailable");
            return Component;
        }
    }
}

namespace SAIN.Components
{
    public sealed class BotManagerComponent
    {
        public static BotManagerComponent Instance { get; set; }
        public object Bots { get; set; }
    }
}

namespace SAIN.Models.Preset.Personalities
{
    public enum EPersonality { Normal, Rat, Chad, GigaChad }
}

namespace Orbit
{
    public static class Log
    {
        public static readonly List<string> Messages = new();
        public static void Info(string text) => Messages.Add(text);
        public static void Debug(string text) => Messages.Add(text);
        public static void Warning(string text) => Messages.Add(text);
    }
}

namespace Orbit.Helpers
{
    public static class ServerConfig
    {
        public static PersonalitySettings Personalities { get; } = new();
    }

    public sealed class PersonalitySettings
    {
        public string BrainsTimmy = "Timmy";
        public string BrainsCautious = "Rat, Coward, SnappingTurtle";
        public string BrainsAggressive = "Chad, Wreckless";
        public string BrainsVeryAggressive = "GigaChad";
        public string BrainsAverage = "Normal";
    }
}
