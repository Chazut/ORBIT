#if SPT5
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using HarmonyLib;

namespace Orbit.Helpers;

/// <summary>
/// SPT 5.0 port check (dev only): logs the first time the game really calls each method ORBIT patches.
/// On IL2CPP an inlined target, or one with no native caller, never fires. Off unless
/// <c>BepInEx/config/ORBIT.patchhits.txt</c> exists. Install may run more than once (at load and at raid start),
/// so patches ORBIT enables late are watched too. After a raid, a target with no "patch hit" line never ran.
/// </summary>
internal static class PatchHitLogger
{
    private static readonly Dictionary<MethodBase, string> Names = new();
    private static readonly HashSet<MethodBase> Hits = new();
    private static Harmony _harmony;
    private static bool _warnedNull;

    internal static bool Enabled { get; } =
        File.Exists(Path.Combine(BepInEx.Paths.ConfigPath, "ORBIT.patchhits.txt"));

    internal static void Install(string when)
    {
        if (!Enabled) return;
        _harmony ??= new Harmony("com.chazut.orbit.patchhits");
        var owner = typeof(PatchHitLogger).Assembly;
        var postfix = new HarmonyMethod(typeof(PatchHitLogger).GetMethod(nameof(Hit), BindingFlags.Static | BindingFlags.NonPublic));
        var added = 0;
        foreach (var method in Harmony.GetAllPatchedMethods().ToList())
        {
            if (Names.ContainsKey(method)) continue;
            var info = Harmony.GetPatchInfo(method);
            var ours = info?.Prefixes.Concat(info.Postfixes).Concat(info.Finalizers).Concat(info.Transpilers)
                .FirstOrDefault(p => p.PatchMethod.DeclaringType?.Assembly == owner && p.owner != _harmony.Id);
            if (ours == null) continue;
            var name = $"{ours.PatchMethod.DeclaringType?.Name} -> {method.DeclaringType?.FullName}.{method.Name}";
            try
            {
                _harmony.Patch(method, postfix: postfix);
                Names[method] = name;
                added++;
            }
            catch (Exception e)
            {
                Log.Warning($"PATCH HITS: could not watch {name}: {e.Message}");
                Names[method] = null; // don't retry
            }
        }
        Log.Warning($"PATCH HITS: watching {Names.Count(kv => kv.Value != null)} patched methods (+{added} at {when})");
    }

    private static void Hit(MethodBase __originalMethod)
    {
        if (__originalMethod == null)
        {
            if (!_warnedNull) Log.Warning("PATCH HITS: __originalMethod is null, hits cannot be told apart");
            _warnedNull = true;
            return;
        }
        if (!Hits.Add(__originalMethod)) return;
        Names.TryGetValue(__originalMethod, out var name);
        // Warning level so it shows with Quiet logging on.
        Log.Warning($"PATCH HITS: hit ({Hits.Count}/{Names.Count}): {name ?? __originalMethod.Name}");
    }

    internal static void LogMissing(string when)
    {
        if (!Enabled) return;
        var missing = Names.Where(kv => kv.Value != null && !Hits.Contains(kv.Key)).Select(kv => kv.Value).OrderBy(n => n).ToList();
        Log.Warning($"PATCH HITS ({when}): {Hits.Count}/{Names.Count} hit; never hit: {string.Join("; ", missing)}");
    }
}
#endif
