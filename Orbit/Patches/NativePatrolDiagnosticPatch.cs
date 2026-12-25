using System;
using System.Reflection;
using EFT;
using HarmonyLib;
using Orbit.Systems;
using UnityEngine;
#if SPT5
using SPTushonka.Reflection.Patching;
#else
using SPT.Reflection.Patching;
#endif

namespace Orbit.Patches;

// Observe the original results. Never call the chooser again or change its decision.
public class NativePatrolArrivalDiagnosticPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
        => AccessTools.Method(typeof(PatrolMoveSimple), nameof(PatrolMoveSimple.IsCome), Type.EmptyTypes);

    [PatchPostfix]
#if SPT5
    public static void Postfix(PatrolMoveSimple __instance, bool __result)
        => NativePatrolDiagnostics.ArrivalChecked(__instance._owner, __result); // SPT 5.0: fields are interop properties
#else
    public static void Postfix(BotOwner ____owner, bool __result)
        => NativePatrolDiagnostics.ArrivalChecked(____owner, __result);
#endif
}

public class NativeGlukharChoiceDiagnosticPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
        => AccessTools.Method(typeof(PatrolPointChooserBossGluhar), nameof(PatrolPointChooserBossGluhar.FindNextPoint));

    [PatchPostfix]
#if SPT5
    public static void Postfix(PatrolPointChooserBossGluhar __instance, PatrolPointContainer __result)
        => NativePatrolDiagnostics.PointChosen(__instance._owner, __result); // SPT 5.0: fields are interop properties
#else
    public static void Postfix(BotOwner ____owner, PatrolPointContainer __result)
        => NativePatrolDiagnostics.PointChosen(____owner, __result);
#endif
}

public class NativeFollowerArrivalDiagnosticPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
        => AccessTools.Method(typeof(PatrolMoveSimple), nameof(PatrolMoveSimple.IsCome), new[]
#if SPT5
            { typeof(BotOwner), typeof(Il2CppSystem.Nullable<Vector3>), typeof(bool), typeof(float).MakeByRefType() });
#else
            { typeof(BotOwner), typeof(Vector3?), typeof(bool), typeof(float).MakeByRefType() });
#endif

    [PatchPostfix]
#if SPT5
    public static void Postfix(BotOwner __0, Il2CppSystem.Nullable<Vector3> __1, bool __2, float __3, bool __result)
        => NativePatrolDiagnostics.FollowerArrivalChecked(__0, __1 != null && __1.HasValue ? __1.Value : null, __2, __3, __result);
#else
    public static void Postfix(BotOwner __0, Vector3? __1, bool __2, float __3, bool __result)
        => NativePatrolDiagnostics.FollowerArrivalChecked(__0, __1, __2, __3, __result);
#endif
}
