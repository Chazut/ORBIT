#if SPT5
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using Il2CppInterop.Common;
using Il2CppInterop.Runtime;
using SPTushonka.Reflection.Patching;

namespace Orbit.Helpers;

/// <summary>
/// SPT 5.0 (from the SAIN 5.0 port's PatchDiagnostics): finds patch targets whose native code is shared with other
/// methods. The IL2CPP build's linker folds methods with identical machine code (empty methods, one-line getters)
/// into one function, so a Harmony detour on one of them runs for every method folded with it; SAIN saw this crash
/// the game at startup. Walks every method of every IL2CPP class once (no class initialisation) and counts the
/// methods at each native address.
/// </summary>
internal static class NativeShare
{
    private static Dictionary<long, int> _counts;
    private static bool _failed;

    /// <summary>Other native methods at the same address as the patch's target; 0 if unshared, -1 if unknown.</summary>
    internal static int SharedWith(ModulePatch patch)
    {
        MethodBase method;
        try
        {
            method = (MethodBase)typeof(ModulePatch).GetMethod("GetTargetMethod", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(patch, null);
        }
        catch
        {
            return 0; // Enable() will report the missing target itself.
        }
        return SharedWith(method);
    }

    internal static int SharedWith(MethodBase method)
    {
        if (method == null) return 0;
        var field = Il2CppInteropUtils.GetIl2CppMethodInfoPointerFieldForGeneratedMethod(method);
        if (field == null) return 0; // not a game method (a managed mod's): nothing native to share
        var info = (IntPtr)field.GetValue(null);
        if (info == IntPtr.Zero) return -1;
        long pointer = Marshal.ReadIntPtr(info).ToInt64(); // Il2CppMethodInfo starts with the native method pointer
        if (pointer == 0) return -1;
        var counts = Counts();
        if (counts == null) return -1;
        return counts.TryGetValue(pointer, out var n) ? n - 1 : 0;
    }

    /// <summary>
    /// Safety net for raw harmony.Patch sites: removes every ORBIT patch whose game target shares its native body
    /// (a detour there runs for all the folded methods, e.g. the game's one empty function, ~9900 methods).
    /// Run after patching (load, raid start). Returns how many targets were unpatched.
    /// </summary>
    internal static int Audit(string when)
    {
        var owner = typeof(NativeShare).Assembly;
        var removed = 0;
        foreach (var method in new List<MethodBase>(HarmonyLib.Harmony.GetAllPatchedMethods()))
        {
            var info = HarmonyLib.Harmony.GetPatchInfo(method);
            if (info == null) continue;
            var ours = new List<HarmonyLib.Patch>();
            foreach (var list in new[] { info.Prefixes, info.Postfixes, info.Finalizers, info.Transpilers })
                foreach (var p in list)
                    if (p.PatchMethod.DeclaringType?.Assembly == owner) ours.Add(p);
            if (ours.Count == 0) continue;
            var shared = SharedWith(method);
            if (shared <= 0) continue;
            foreach (var p in ours) new HarmonyLib.Harmony(p.owner).Unpatch(method, p.PatchMethod);
            removed++;
            Log.Warning($"NativeShare ({when}): unpatched {method.DeclaringType?.Name}.{method.Name}: shares native code with {shared} other methods");
        }
        return removed;
    }

    private static unsafe Dictionary<long, int> Counts()
    {
        if (_counts != null || _failed) return _counts;
        try
        {
            var clock = Stopwatch.StartNew();
            var counts = new Dictionary<long, int>(300_000);
            uint count = 0;
            IntPtr* assemblies = IL2CPP.il2cpp_domain_get_assemblies(IL2CPP.il2cpp_domain_get(), ref count);
            for (uint a = 0; a < count; a++)
            {
                IntPtr image = IL2CPP.il2cpp_assembly_get_image(assemblies[a]);
                uint classCount = IL2CPP.il2cpp_image_get_class_count(image);
                for (uint c = 0; c < classCount; c++)
                {
                    IntPtr klass = IL2CPP.il2cpp_image_get_class(image, c);
                    if (klass == IntPtr.Zero) continue;
                    IntPtr iter = IntPtr.Zero;
                    IntPtr method;
                    while ((method = IL2CPP.il2cpp_class_get_methods(klass, ref iter)) != IntPtr.Zero)
                    {
                        long pointer = Marshal.ReadIntPtr(method).ToInt64();
                        if (pointer == 0) continue;
                        counts.TryGetValue(pointer, out var n);
                        counts[pointer] = n + 1;
                    }
                }
            }
            _counts = counts;
            Log.Info($"NativeShare: indexed {counts.Count} native addresses in {clock.ElapsedMilliseconds} ms");
        }
        catch (Exception e)
        {
            _failed = true;
            Log.Error($"NativeShare: shared-code check failed: {e.Message}");
        }
        return _counts;
    }
}
#endif
