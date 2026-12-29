#if SPT5
using System;
using System.Reflection;
using EFT.Interactive;
using UnityEngine;

namespace Orbit.Helpers;

// SPT 5.0 port addition: 1.3 shootable padlocks (keyless doors and crates opened by shooting the lock).
// Pathing Fixes owns them (PathingFixes.PadlockApi): padlocked doorways stay in the navmesh, and any bot reaching one
// from the padlock side unlocks it; the far side never opens. ORBIT only has to
//  - never force-unlock a padlocked door itself (that would open it from either side), and
//  - open a padlocked crate when a bot arrives at it (it used to skip every locked container).
// Found by name, so ORBIT runs the same without it.
internal static class PadlockBridge
{
    private static readonly Func<WorldInteractiveObject, bool> IsPadlockedFn = Bind<Func<WorldInteractiveObject, bool>>("IsPadlocked");
    private static readonly Func<WorldInteractiveObject, Vector3, bool> CanOpenFromFn = Bind<Func<WorldInteractiveObject, Vector3, bool>>("CanOpenFrom");
    private delegate int ThroughLinkFn(WorldInteractiveObject target, out Vector3 padlockEnd, out Vector3 farEnd);
    private static readonly ThroughLinkFn ThroughLinkCall = Bind<ThroughLinkFn>("ThroughLink");

    internal static bool Available => IsPadlockedFn != null;

    internal static bool IsPadlocked(WorldInteractiveObject target)
    {
        if (IsPadlockedFn == null || target == null) return false;
        try { return IsPadlockedFn(target); }
        catch { return false; }
    }

    internal static bool CanOpenFrom(WorldInteractiveObject target, Vector3 position)
    {
        if (CanOpenFromFn == null || target == null) return true;
        try { return CanOpenFromFn(target, position); }
        catch { return true; }
    }

    /// <summary>
    /// SPT 5.0 [2026-12-08]: Pathing Fixes keeps a link through a padlocked doorway, one-way while padlocked and
    /// two-way once the padlock is shot. True while that link exists: the doorway is Pathing Fixes' to cross.
    /// </summary>
    internal static bool HasThroughLink(WorldInteractiveObject target) => ThroughMode(target) > 0;

    // Pathing Fixes reports 1 while the padlock still permits entry from one side only,
    // and 2 after the lock is gone. A closed leaf still needs a normal Open interaction.
    internal static bool HasTwoWayLink(WorldInteractiveObject target) => ThroughMode(target) == 2;

    private static int ThroughMode(WorldInteractiveObject target)
    {
        if (ThroughLinkCall == null || target == null) return 0;
        try { return ThroughLinkCall(target, out _, out _); }
        catch { return 0; }
    }

    private static T Bind<T>(string name) where T : Delegate
    {
        try
        {
            var method = Type.GetType("PathingFixes.PadlockApi, PathingFixes")?.GetMethod(name, BindingFlags.Public | BindingFlags.Static);
            return method == null ? null : (T)Delegate.CreateDelegate(typeof(T), method);
        }
        catch
        {
            return null;
        }
    }
}
#endif
