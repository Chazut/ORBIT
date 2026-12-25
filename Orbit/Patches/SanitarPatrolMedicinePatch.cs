using System;
using System.Collections.Generic;
using System.Reflection;
using EFT;
using HarmonyLib;
#if !SPT5
using System.Linq;
using System.Reflection.Emit;
#endif

namespace Orbit.Patches;

// Sanitar's reserve patrol scripts manufacture an injury to perform an ambient medical animation.
// Keep the patrol, including item drops, but leave treatment to his normal medical decisions.
internal static class SanitarPatrolMedicinePatch
{
    private const string PatchId = "orbit.sanitar.patrol-medicine";
    private static readonly HashSet<string> Reported = new();
    internal static bool Ready { get; private set; }

#if SPT5
    // SPT 5.0: 4.1 replaced the medicine calls inside the two scripts' ManualUpdate with a transpiler, which only
    // sees the interop stub now. A prefix/finalizer scopes each script update to its bot, and prefixes on the
    // medicine methods skip them for Sanitar while that scope is open.
    [ThreadStatic] private static BotOwner _scope;
    [ThreadStatic] private static bool _scopeAllMedicine;

#endif
    internal static void Enable()
    {
        if (Ready) return;
        var harmony = new Harmony(PatchId);
        try
        {
            foreach (var type in new[] { typeof(DropItemAndHealReservWay), typeof(UseSurgeKitReservWay) })
#if SPT5
                harmony.Patch(Require(AccessTools.Method(type, "ManualUpdate", new[] { typeof(BotOwner) }), type, "ManualUpdate"),
                    prefix: new HarmonyMethod(typeof(SanitarPatrolMedicinePatch), nameof(OpenScope)),
                    finalizer: new HarmonyMethod(typeof(SanitarPatrolMedicinePatch), nameof(CloseScope)));
            GuardMedicine(harmony, typeof(BotSurgicalKit), "SetRandomPartToHeal", Type.EmptyTypes, nameof(SurgeryGuard));
            GuardMedicine(harmony, typeof(BotSurgicalKit), "ApplyToCurrentPart", new[] { typeof(Il2CppSystem.Action) }, nameof(SurgeryGuard));
            GuardMedicine(harmony, typeof(BotFirstAid), "SetRandomPartToHeal", Type.EmptyTypes, nameof(MedicineGuard));
            GuardMedicine(harmony, typeof(BotFirstAid), "TryApplyToCurrentPart", new[] { typeof(Il2CppSystem.Nullable<int>), typeof(Il2CppSystem.Action) }, nameof(MedicineGuard));
            GuardMedicine(harmony, typeof(BotStimulators), "TryApply", new[] { typeof(bool), typeof(Il2CppSystem.Nullable<int>), typeof(Il2CppSystem.Action<bool>) }, nameof(MedicineGuard));
#else
                harmony.Patch(AccessTools.Method(type, "ManualUpdate", new[] { typeof(BotOwner) }),
                    transpiler: new HarmonyMethod(typeof(SanitarPatrolMedicinePatch), nameof(GuardMedicine)));
#endif
            Ready = true;
            Log.Info("SANITAR PATROL: scripted medicine guard ready");
        }
        catch (Exception e)
        {
            harmony.UnpatchSelf();
            Log.Warning($"SANITAR PATROL: scripted medicine guard unavailable: {e.Message}");
        }
    }

#if SPT5
    private static MethodInfo Require(MethodInfo method, Type type, string name)
        => method ?? throw new MissingMethodException(type.FullName, name);

    private static void GuardMedicine(Harmony harmony, Type type, string name, Type[] args, string guard)
    {
        var method = Require(AccessTools.Method(type, name, args), type, name);
        // SPT 5.0: a target folded with other native methods would detour them all.
        if (Orbit.Helpers.NativeShare.SharedWith(method) != 0)
            throw new InvalidOperationException($"{type.Name}.{name} shares native code with other methods");
        harmony.Patch(method, prefix: new HarmonyMethod(typeof(SanitarPatrolMedicinePatch), guard));
    }

#endif
    internal static void Clear() => Reported.Clear();

#if SPT5
    private static void OpenScope(AReserveWayAction __instance, BotOwner bot, out (BotOwner, bool) __state)
    {
        __state = (_scope, _scopeAllMedicine);
        _scope = bot?.Profile?.Info?.Settings?.Role == WildSpawnType.bossSanitar ? bot : null;
        // DropItemAndHeal only manufactures surgery; UseSurgeKit also first aid and stimulators (as in 4.1).
        _scopeAllMedicine = __instance is UseSurgeKitReservWay;
    }

    private static Exception CloseScope(Exception __exception, (BotOwner, bool) __state)
    {
        (_scope, _scopeAllMedicine) = __state;
        return __exception;
    }

    private static bool SurgeryGuard() => _scope == null || !Skip(_scope);

    private static bool MedicineGuard() => _scope == null || !_scopeAllMedicine || !Skip(_scope);
#else
    private static IEnumerable<CodeInstruction> GuardMedicine(IEnumerable<CodeInstruction> instructions, MethodBase original)
    {
        var replacements = new Dictionary<MethodInfo, MethodInfo>();
        void Replace(Type type, string name, Type[] args, string wrapper)
        {
            var source = AccessTools.Method(type, name, args);
            if (source == null) throw new MissingMethodException(type.FullName, name);
            replacements.Add(source, AccessTools.Method(typeof(SanitarPatrolMedicinePatch), wrapper));
        }
        Replace(typeof(BotSurgicalKit), "SetRandomPartToHeal", Type.EmptyTypes, nameof(PrepareSurgery));
        Replace(typeof(BotSurgicalKit), "ApplyToCurrentPart", new[] { typeof(Action) }, nameof(ApplySurgery));
        if (original.DeclaringType == typeof(UseSurgeKitReservWay))
        {
            Replace(typeof(BotFirstAid), "SetRandomPartToHeal", Type.EmptyTypes, nameof(PrepareFirstAid));
            Replace(typeof(BotFirstAid), "TryApplyToCurrentPart", new[] { typeof(int?), typeof(Action) }, nameof(ApplyFirstAid));
            Replace(typeof(BotStimulators), "TryApply", new[] { typeof(bool), typeof(int?), typeof(Action<bool>) }, nameof(ApplyStimulator));
        }

        var code = instructions.ToList();
        foreach (var method in replacements.Keys)
            if (code.Count(instruction => instruction.Calls(method)) != 1)
                throw new InvalidOperationException($"Sanitar patrol medicine shape changed: {original.DeclaringType.Name}.{method.Name}");

        var result = new List<CodeInstruction>(code.Count + replacements.Count);
        foreach (var instruction in code)
        {
            if ((instruction.opcode == OpCodes.Call || instruction.opcode == OpCodes.Callvirt)
                && instruction.operand is MethodInfo method && replacements.TryGetValue(method, out var wrapper))
            {
                // Pass the patrol's bot after the original call arguments, including optional callbacks.
                // Retain branch labels on the inserted argument load.
                instruction.opcode = OpCodes.Ldarg_1;
                instruction.operand = null;
                result.Add(instruction);
                result.Add(new CodeInstruction(OpCodes.Call, wrapper));
                continue;
            }
            result.Add(instruction);
        }
        return result;
    }
#endif

    private static bool Skip(BotOwner bot)
    {
        if (bot?.Profile?.Info?.Settings?.Role != WildSpawnType.bossSanitar) return false;
        if (Reported.Add(bot.ProfileId))
            Log.Info($"SANITAR PATROL: {bot.Profile.Nickname} ({bot.ProfileId}) skipped scripted medicine; normal medical treatment preserved");
        return true;
    }
#if SPT5
}
#else

    private static void PrepareSurgery(BotSurgicalKit kit, BotOwner bot)
    {
        if (!Skip(bot)) kit.SetRandomPartToHeal();
    }

    private static void ApplySurgery(BotSurgicalKit kit, Action callback, BotOwner bot)
    {
        if (!Skip(bot)) kit.ApplyToCurrentPart(callback);
    }

    private static void PrepareFirstAid(BotFirstAid kit, BotOwner bot)
    {
        if (!Skip(bot)) kit.SetRandomPartToHeal();
    }

    private static void ApplyFirstAid(BotFirstAid kit, int? animation, Action callback, BotOwner bot)
    {
        if (!Skip(bot)) kit.TryApplyToCurrentPart(animation, callback);
    }

    private static void ApplyStimulator(BotStimulators kit, bool noCheckDelay, int? animation, Action<bool> callback, BotOwner bot)
    {
        if (!Skip(bot)) kit.TryApply(noCheckDelay, animation, callback);
    }
}
#endif
