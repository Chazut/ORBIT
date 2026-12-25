using System;
using EFT;
using HarmonyLib;
using UnityEngine;
using UnityEngine.AI;
#if !SPT5
using System.Collections.Generic;
using System.Linq;
using System.Reflection.Emit;
#endif

namespace Orbit.Patches;

// Unpause restores patrol bookkeeping but also submits a native route. That route can
// invoke BSG's failed-path teleport while ORBIT still owns this bot's movement.
internal static class LootPatrolResumePatch
{
    [ThreadStatic] private static BotOwner _resuming;
    internal static bool Ready { get; private set; }

    internal static void Enable()
    {
        if (Ready) return;
        var harmony = new Harmony("orbit.loot.patrol-resume");
        try
        {
#if SPT5
            // SPT 5.0: 4.1 swapped the GoToPoint call inside PatrollingData.Unpause with a transpiler, which only
            // sees the interop stub now. A prefix on GoToPoint refuses the route while Resume is on the stack.
            var goToPoint = AccessTools.Method(typeof(BotOwner), nameof(BotOwner.GoToPoint),
                new[] { typeof(Vector3), typeof(bool), typeof(float), typeof(bool), typeof(bool), typeof(bool), typeof(bool), typeof(bool) })
                ?? throw new MissingMethodException(nameof(BotOwner), nameof(BotOwner.GoToPoint));
            harmony.Patch(goToPoint, prefix: new HarmonyMethod(typeof(LootPatrolResumePatch), nameof(GuardRoute)));
#else
            harmony.Patch(AccessTools.Method(typeof(PatrollingData), nameof(PatrollingData.Unpause)),
                transpiler: new HarmonyMethod(typeof(LootPatrolResumePatch), nameof(GuardRoute)));
#endif
            Ready = true;
            Log.Info("LOOT PATROL: scoped resume guard ready");
        }
        catch (Exception e)
        {
            harmony.UnpatchSelf();
            Log.Warning($"LOOT PATROL: resume guard unavailable; loot cleanup will keep native patrol paused: {e.Message}");
        }
    }

    internal static void Resume(BotOwner bot)
    {
        if (!Ready || bot == null) return;
#if SPT5
        // SPT 5.0: restore the patrol bookkeeping in C# instead of calling the native Unpause. Its body is
        // `if (Status == pause) { Status = _prevStatus; if (Status == go) _owner.GoToPoint(PointControl.PatrolPoint...); }`,
        // and the route is refused here anyway (GuardRoute). On 1.3.5 the native call threw a NullReferenceException
        // (no PointControl/PatrolPoint) for about 30 loot sessions a raid. Status's setter is native (private, public
        // in the interop), so its side effects still run.
        var data = bot.PatrollingData;
        if (data == null || data.Status != PatrolStatus.pause) return;
#endif
        var previous = _resuming;
        _resuming = bot;
#if SPT5
        try { data.Status = data._prevStatus; }
#else
        try { bot.PatrollingData?.Unpause(); }
#endif
        finally { _resuming = previous; }
    }

#if SPT5
    private static bool GuardRoute(BotOwner __instance, ref NavMeshPathStatus __result)
    {
        if (!Orbit.Helpers.Same.Ref(_resuming, __instance)) return true;
        Log.Debug($"LOOT PATROL: {__instance.ProfileId} resumed patrol state without submitting a native route");
        __result = NavMeshPathStatus.PathInvalid;
        return false;
    }
}
#else
    private static IEnumerable<CodeInstruction> GuardRoute(IEnumerable<CodeInstruction> instructions)
    {
        var target = AccessTools.Method(typeof(BotOwner), nameof(BotOwner.GoToPoint),
            new[] { typeof(Vector3), typeof(bool), typeof(float), typeof(bool), typeof(bool), typeof(bool), typeof(bool), typeof(bool) });
        var code = instructions.ToList();
        if (target == null || code.Count(instruction => instruction.Calls(target)) != 1)
            throw new InvalidOperationException("PatrollingData.Unpause route call shape changed");
        foreach (var instruction in code)
        {
            if (instruction.Calls(target))
            {
                instruction.opcode = OpCodes.Call;
                instruction.operand = AccessTools.Method(typeof(LootPatrolResumePatch), nameof(ResumeRoute));
            }
            yield return instruction;
        }
    }

    private static NavMeshPathStatus ResumeRoute(BotOwner bot, Vector3 position, bool slowAtTheEnd,
        float reachDist, bool getUpWithCheck, bool mustHaveWay, bool mustGetUp, bool onlyShortTrie, bool force)
    {
        if (ReferenceEquals(_resuming, bot))
        {
            Log.Debug($"LOOT PATROL: {bot.ProfileId} resumed patrol state without submitting a native route");
            return NavMeshPathStatus.PathInvalid;
        }
        return bot.GoToPoint(position, slowAtTheEnd, reachDist, getUpWithCheck, mustHaveWay, mustGetUp, onlyShortTrie, force);
    }
}
#endif
