using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using System.Reflection.Emit;
using EFT;
using EFT.Interactive;
using HarmonyLib;
using Orbit.Systems;
#if SPT5
using Orbit.Helpers;
#endif

namespace Orbit.Patches;

// Some native layers start these operations inside GetDecision, before the action guard runs.
internal static class NativeGhostBodyPatches
{
    private const string PatchId = "orbit.native-ghost.body";
    private static readonly Dictionary<MethodBase, Func<object, BotOwner>> Owners = new();
    internal static bool Ready { get; private set; }

    internal static void Enable()
    {
        if (Ready) return;
        var harmony = new Harmony(PatchId);
        try
        {
            Bind(harmony, typeof(BotReload), "TryReload", "Reload", "ReloadMagazine", "ReloadAmmo");
            Bind(harmony, typeof(BotWeaponSelector), "TryChangeToSlot");
            Bind(harmony, typeof(BotGrenadeController), "DoThrow");
            Bind(harmony, typeof(BotUnderbarrelLauncherController), "TryEnableReloadDisable", "TryEnable", "TryDisable", "TryReload");
            Bind(harmony, typeof(BotDoorOpener), "TryPassCurrentDoor", "RunEnteringDoorSequence",
                "WaitForDoorOpen", "ManualUpdate", "InteractionWithDoor");
            harmony.Patch(AccessTools.Method(typeof(BotDoorOpener), "Interact", new[] { typeof(Door), typeof(EInteractionType) }),
                prefix: new HarmonyMethod(typeof(NativeGhostBodyPatches), nameof(DoorInteractPrefix)));
            harmony.Patch(AccessTools.Method(typeof(BotDoorOpener), "UpdateDoorInteractionStatus", Type.EmptyTypes),
                prefix: new HarmonyMethod(typeof(NativeGhostBodyPatches), nameof(DoorStatusPrefix)));
            Bind(harmony, typeof(BotLay), "TryLay");
            Bind(harmony, typeof(BotFirstAid), "TryApplyToCurrentPart", "ApplyToSelf");
            Bind(harmony, typeof(BotSurgicalKit), "ApplyToCurrentPart");
            Bind(harmony, typeof(BotStimulators), "StartApplyToTarget", "TryApply");
            Bind(harmony, typeof(PatrollingData), "ComeToPoint");
#if SPT5
            // SPT 5.0: 1.3.5 has no UpdateLootState (native looting became the async StartLooting). NativeGhostLoot is
            // not Ready on this build, so a bot that loots natively stays awake and never reaches StartLooting asleep.
            Bind(harmony, typeof(PatrolLootPointsData), "ComeToLootPoint");
            // SPT 5.0 [2026-12-09]: the loot token outlives the loot, so the StartLooting run itself is the signal. Read
            // from its async state machine's MoveNext (called through IAsyncStateMachine, so never inlined): StartLooting
            // is inlined into ComeToLootPoint, and a patch on it never ran on the game's path.
            var lootStep = AccessTools.Method(typeof(PatrolLootPointsData._StartLooting_d__47), "MoveNext", Type.EmptyTypes);
            if (lootStep != null && NativeShare.SharedWith(lootStep) == 0)
            {
                harmony.Patch(lootStep, postfix: new HarmonyMethod(typeof(NativeGhostBodyPatches), nameof(LootStepPostfix)));
                NativeGhostLoot.TracksStart = true;
            }
            else Log.Warning("NATIVE GHOST: PatrolLootPointsData StartLooting runs not tracked; loot state read from the decision");
#else
            Bind(harmony, typeof(PatrolLootPointsData), "ComeToLootPoint", "UpdateLootState");
            harmony.Patch(AccessTools.Method(typeof(PatrolLootPointsData), "UpdateLootState", Type.EmptyTypes),
                postfix: new HarmonyMethod(typeof(NativeGhostBodyPatches), nameof(LootUpdatePostfix)));
#endif
            Bind(harmony, typeof(BotDeadBodyWork), "ManualUpdate");
            harmony.Patch(AccessTools.Method(typeof(BotDeadBodyWork), "ManualUpdate", Type.EmptyTypes),
                postfix: new HarmonyMethod(typeof(NativeGhostBodyPatches), nameof(CorpseUpdatePostfix)));
            Bind(harmony, typeof(PatrollingAlternative), "UpdateNodeByBrain");
            // SPT 5.0: a transpiler on a game method only sees the interop stub. Scope the patrol update with a
            // prefix/finalizer and guard the reserve-way update it makes (every override) with a prefix instead.
            harmony.Patch(AccessTools.Method(typeof(PatrollingAlternative), "UpdateNodeByBrain"),
#if SPT5
                prefix: new HarmonyMethod(typeof(NativeGhostBodyPatches), nameof(PatrolScopePrefix)) { priority = Priority.Last },
                finalizer: new HarmonyMethod(typeof(NativeGhostBodyPatches), nameof(PatrolScopeFinalizer)));
            var reserveUpdates = typeof(AReserveWayAction).Assembly.GetTypes().Where(typeof(AReserveWayAction).IsAssignableFrom)
                .Select(t => t.GetMethod("ManualUpdate", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly,
                    null, new[] { typeof(BotOwner) }, null))
                .Where(m => m != null && !m.IsAbstract && m.ReturnType == typeof(EReserveWayResult)).ToArray();
            if (reserveUpdates.Length == 0) throw new MissingMethodException(nameof(AReserveWayAction), "ManualUpdate");
            foreach (var method in reserveUpdates)
            {
                // SPT 5.0: the base body is folded with ~140 others on 1.3.5; a detour there runs for all of them.
                var shared = NativeShare.SharedWith(method);
                if (shared < 0) throw new InvalidOperationException("shared-code check unavailable");
                if (shared > 0)
                {
                    Log.Warning($"NATIVE GHOST: {method.DeclaringType?.Name}.ManualUpdate left unguarded: shares native code with {shared} other methods");
                    continue;
                }
                harmony.Patch(method, prefix: new HarmonyMethod(typeof(NativeGhostBodyPatches), nameof(ReserveUpdatePrefix)));
            }
#else
                transpiler: new HarmonyMethod(typeof(NativeGhostBodyPatches), nameof(GuardPatrolUpdate)));
#endif
            Bind(harmony, typeof(PatrolTakeItemsNode), "UpdateNodeByBrain");
            Bind(harmony, typeof(PatrolDropItemsNode), "UpdateNodeByBrain");
            NativeGhostCorpse.Prepare();
            Ready = true;
            Log.Info($"NATIVE GHOST: body guards ready ({Owners.Count + 2} entry points)");
        }
        catch (Exception e)
        {
            harmony.UnpatchSelf();
            Owners.Clear();
            Log.Warning($"NATIVE GHOST: body guards unavailable, native sleep disabled: {e.Message}");
        }
    }

    private static void Bind(Harmony harmony, Type type, params string[] names)
    {
#if SPT5
        // SPT 5.0: _owner is an interop property.
        var owner = GameField.Find(type, "_owner");
        if (GameField.TypeOf(owner) != typeof(BotOwner)) throw new MissingFieldException(type.FullName, "_owner");
#else
        var owner = AccessTools.Field(type, "_owner");
        if (owner?.FieldType != typeof(BotOwner)) throw new MissingFieldException(type.FullName, "_owner");
#endif
        var instance = Expression.Parameter(typeof(object), "instance");
        var getter = Expression.Lambda<Func<object, BotOwner>>(
#if SPT5
            GameField.Access(Expression.Convert(instance, owner.DeclaringType), owner), instance).Compile();
#else
            Expression.Field(Expression.Convert(instance, owner.DeclaringType), owner), instance).Compile();
#endif
        foreach (var name in names)
        {
            // Include engine overrides, so a specialized weapon selector cannot bypass the guard.
            var methods = type.Assembly.GetTypes().Where(type.IsAssignableFrom)
                .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly))
                .Where(m => m.Name == name && !m.IsAbstract).ToArray();
            if (methods.Length == 0) throw new MissingMethodException(type.FullName, name);
            foreach (var method in methods)
            {
                if (method.ReturnType != typeof(void) && method.ReturnType != typeof(bool))
                    throw new InvalidOperationException($"Unexpected body operation signature: {method}");
#if SPT5
                // SPT 5.0: a target folded with other native methods would detour them all, so leave it unguarded.
                // Folded bodies are tiny (often an empty override), and the outer entry points stay guarded.
                // (Throwing here turned all native sleep off over one empty BotReload override on 1.3.5.)
                var shared = NativeShare.SharedWith(method);
                if (shared < 0) throw new InvalidOperationException("shared-code check unavailable");
                if (shared > 0)
                {
                    Log.Warning($"NATIVE GHOST: {method.DeclaringType?.Name}.{name} left unguarded: shares native code with {shared} other methods");
                    continue;
                }
#endif
                Owners[method] = getter;
                harmony.Patch(method, prefix: new HarmonyMethod(typeof(NativeGhostBodyPatches),
                    method.ReturnType == typeof(bool) ? nameof(BoolPrefix) : nameof(VoidPrefix)));
            }
        }
    }

    private static bool VoidPrefix(object __instance, MethodBase __originalMethod)
    {
        if (!NativeGhostSystem.HasSleepers) return true;
        if (__instance is BotDoorOpener opener)
            return !NativeGhostSystem.HandleDoorOperation(opener,
                __originalMethod.Name == "ManualUpdate" ? null : opener._currentDoorLink?.Door,
                __originalMethod.Name != "ManualUpdate" && opener._currentDoorLink == null, out _);
        var bot = Owners[__originalMethod](__instance);
        if (__instance is BotFirstAid && NativeGhostSystem.RetainSimulatedFirstAid(bot)) return false;
        if (__instance is BotLay) return !NativeGhostSystem.DeferProne(bot);
        if (__instance is PatrolLootPointsData)
            return __originalMethod.Name == "ComeToLootPoint"
                ? !NativeGhostLoot.DeferArrival(bot) : !NativeGhostLoot.DeferUpdate(bot);
        if (__instance is BotDeadBodyWork) return !NativeGhostCorpse.DeferUpdate(bot);
        if (__instance is PatrollingData) return !NativeGhostPatrol.DeferArrival(bot);
        if (__instance is PatrollingAlternative) return !NativeGhostPatrol.DeferUpdate(bot);
        return !NativeGhostSystem.DeferBodyOperation(bot,
            __originalMethod.DeclaringType.Name + "." + __originalMethod.Name);
    }

#if SPT5
    [ThreadStatic] private static BotOwner _patrolUpdate;

    // Runs after VoidPrefix: only an update that is going ahead is scoped.
    private static void PatrolScopePrefix(PatrollingAlternative __instance, bool __runOriginal, out BotOwner __state)
    {
        __state = _patrolUpdate;
        if (__runOriginal && NativeGhostSystem.HasSleepers) _patrolUpdate = __instance._owner;
    }

    private static Exception PatrolScopeFinalizer(Exception __exception, BotOwner __state)
    {
        _patrolUpdate = __state;
        return __exception;
    }

    // The one reserve-way update the patrol node makes (4.1 replaced that call). Consumed once, so an override
    // calling its base is guarded only once.
    // SPT 5.0: by position (__0): overrides name the parameter owner or bot.
    private static bool ReserveUpdatePrefix(AReserveWayAction __instance, BotOwner __0, ref EReserveWayResult __result)
    {
        var bot = _patrolUpdate;
        if (bot == null || !Orbit.Helpers.Same.Ref(bot, __0)) return true;
        _patrolUpdate = null;
        var guarded = NativeGhostPatrol.Guard(__instance, bot);
        if (guarded == null) return true;
        __result = guarded.Value;
        return false;
#else
    private static IEnumerable<CodeInstruction> GuardPatrolUpdate(IEnumerable<CodeInstruction> instructions)
    {
        var update = AccessTools.Method(typeof(AReserveWayAction), "ManualUpdate", new[] { typeof(BotOwner) });
        var guarded = AccessTools.Method(typeof(NativeGhostPatrol), nameof(NativeGhostPatrol.ManualUpdate));
        var result = instructions.ToList();
        var replaced = 0;
        foreach (var instruction in result)
        {
            if (!instruction.Calls(update)) continue;
            instruction.opcode = OpCodes.Call;
            instruction.operand = guarded;
            replaced++;
        }
        if (replaced != 1) throw new InvalidOperationException("Native patrol update shape changed");
        return result;
#endif
    }

    private static bool DoorInteractPrefix(BotDoorOpener __instance, Door __0, EInteractionType __1)
        => !NativeGhostSystem.HasSleepers
            || !NativeGhostSystem.HandleDoorOperation(__instance, __0, __1 != EInteractionType.Open, out _);
#if SPT5

    private static void LootStepPostfix(PatrolLootPointsData._StartLooting_d__47 __instance)
        => NativeGhostLoot.Stepped(__instance.__4__this, __instance.__1__state);
#endif

    private static void LootUpdatePostfix(PatrolLootPointsData __instance, MethodBase __originalMethod)
    {
        if (NativeGhostSystem.HasSleepers) NativeGhostLoot.AfterUpdate(Owners[__originalMethod](__instance));
    }

    private static void CorpseUpdatePostfix(MethodBase __originalMethod, object __instance, bool __runOriginal)
    {
        if (__runOriginal && NativeGhostSystem.HasSleepers)
            NativeGhostCorpse.AfterUpdate(Owners[__originalMethod](__instance));
    }

    private static bool DoorStatusPrefix(BotDoorOpener __instance, ref DoorInteractionStatus __result)
    {
        if (!NativeGhostSystem.HasSleepers || !NativeGhostSystem.HandleDoorOperation(__instance, null, false, out var waiting)) return true;
        __result = waiting ? DoorInteractionStatus.OpeningDoor : DoorInteractionStatus.CanRun;
        return false;
    }

    private static bool BoolPrefix(object __instance, MethodBase __originalMethod, ref bool __result)
    {
        if (VoidPrefix(__instance, __originalMethod)) return true;
        __result = false;
        return false;
    }
}
