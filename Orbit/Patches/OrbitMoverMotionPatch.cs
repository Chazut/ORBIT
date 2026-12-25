using System.Reflection;
using Comfort.Common;
using Orbit.Core;
using UnityEngine;
#if SPT5
using SPTushonka.Reflection.Patching;
#else
using SPT.Reflection.Patching;
#endif

namespace Orbit.Patches;

// ManualFixedUpdate is not the only native movement entry point: the animator invokes this
// callback too. Its stale route must not repair/teleport a body currently driven by ORBIT.
public class OrbitMoverMotionPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
        => typeof(BotMoverImpostor).GetMethod(nameof(BotMoverImpostor.OnMotionApplied));

    [PatchPrefix]
    public static bool Prefix(BotMoverImpostor __instance, CollisionFlags flags)
    {
        var bot = __instance._owner;
#if SPT5
        var agent = OrbitSingleton<BotRoster>.Instance?.GetAgent(bot);
        if (agent == null || !Orbit.Helpers.Same.Ref(agent.Bot, bot) || !agent.IsActive) return true;
#else
        var agent = Singleton<BotRoster>.Instance?.GetAgent(bot);
        if (agent == null || !ReferenceEquals(agent.Bot, bot) || !agent.IsActive) return true;
#endif
        // Preserve the callback's collision bookkeeping and its normal no-native-path state.
#if SPT5
        __instance._isWorks = false; // SPT 5.0 port: renamed from _isImpostorWorks
#else
        __instance._isImpostorWorks = false;
#endif
        __instance._lastFlags = flags;
        return false;
    }
}
