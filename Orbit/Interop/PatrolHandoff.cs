using System;
using System.Reflection;

namespace Orbit.Interop;

[Flags]
internal enum HandoffCapabilities { None = 0, Encounters = 1, Treatment = 2, Recovery = 4 }

internal sealed class PatrolHandoff(bool standalone, Func<string, int> read)
{
    internal bool Installed => standalone || read != null;
    internal bool Standalone => standalone;

    internal HandoffCapabilities For(string profileId) => standalone
        ? HandoffCapabilities.Encounters | HandoffCapabilities.Treatment | HandoffCapabilities.Recovery
        : (HandoffCapabilities)(read?.Invoke(profileId) ?? 0);

    internal static PatrolHandoff Bind(bool standalone, Type api)
    {
        var method = api?.GetMethod("GetPatrolHandoffCapabilities", BindingFlags.Public | BindingFlags.Static,
            null, new[] { typeof(string) }, null);
        var read = method?.ReturnType == typeof(int) ? (Func<string, int>)method.CreateDelegate(typeof(Func<string, int>)) : null;
        return new PatrolHandoff(standalone, read);
    }
}
