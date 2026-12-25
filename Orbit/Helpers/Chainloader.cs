#if SPT5
using System.Collections.Generic;
using BepInEx;
using BepInEx.Unity.IL2CPP;

namespace Orbit;

// SPT 5.0 port: BepInEx 6 has no static Chainloader.PluginInfos; the IL2CPP chainloader holds the loaded plugins.
// Types in namespace Orbit.* resolve Chainloader to this class before any using directive.
internal static class Chainloader
{
    internal static Dictionary<string, PluginInfo> PluginInfos => IL2CPPChainloader.Instance.Plugins;
}
#endif
