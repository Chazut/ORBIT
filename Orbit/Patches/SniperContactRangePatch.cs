using System;
using System.Reflection;
using HarmonyLib;
using Orbit.Systems;
#if SPT5
using EFT;
using SPTushonka.Reflection.Patching;
#else
using SPT.Reflection.Patching;
#endif

namespace Orbit.Patches;

internal sealed class SniperContactRangePatch : ModulePatch
{
    private static bool _failed;
    // SPT 5.0: GetAdditionalSensorDistance is inlined into EnemyInfo.CheckLookEnemy on 1.3.5 (PatchCheck). Its result
    // is passed to EnemyPartVision.CalculatePartVisibility (CallerCount 2) as addSensorDistance, so widen it there.
    // Hot path (every bot, enemy and body part): returns at once while no sniper contact is active.
    protected override MethodBase GetTargetMethod()
#if SPT5
        => AccessTools.Method(typeof(EnemyPartVision), nameof(EnemyPartVision.CalculatePartVisibility));

    [PatchPrefix, HarmonyPriority(Priority.Last)]
    internal static void Prefix(BotOwner owner, EnemyPart enemyPart, ref float addSensorDistance)
    {
        if (_failed || !SniperContactRange.AnyActive) return;
        try { SniperContactRange.Extend(owner, enemyPart?.EnemyPlayer, ref addSensorDistance); }
#else
        => AccessTools.Method(typeof(EnemyInfo), nameof(EnemyInfo.GetAdditionalSensorDistance));

    [PatchPostfix, HarmonyPriority(Priority.Last)]
    internal static void Postfix(EnemyInfo __instance, ref float __result)
    {
        if (_failed) return;
        try { SniperContactRange.Extend(__instance, ref __result); }
#endif
        catch (Exception error)
        {
            _failed = true;
            Log.Warning($"SNIPER TRACK: range integration disabled, ordinary vision retained: {error.Message}");
        }
    }
}
