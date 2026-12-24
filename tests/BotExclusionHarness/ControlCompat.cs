namespace Orbit
{
    internal static class Plugin
    {
        internal static bool SainLoaded { get; set; } = true;
        internal static bool CometLoaded { get; set; }
        internal static readonly Handoff TacticalHandoff = new();
    }
    internal class Handoff
    {
        internal bool Standalone => false;
        internal Interop.HandoffCapabilities For(string id) =>
            Plugin.CometLoaded ? Interop.HandoffCapabilities.Recovery : 0;
    }
}
namespace Orbit.Interop
{
    internal enum HandoffCapabilities { Recovery = 1 }
}
namespace Orbit.Sain
{
    internal static class GrenadeThreatReader
    {
        internal static void OnHandoff(Orbit.Entities.Agent agent, string layerName) { }
    }
}
