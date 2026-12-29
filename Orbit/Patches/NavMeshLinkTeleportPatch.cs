#if SPT5
using System;
using System.Reflection;
using Orbit.Core;
using Orbit.Entities;
using Orbit.Navigation;
using Orbit.Systems;
using SPTushonka.Reflection.Patching;
using UnityEngine;

namespace Orbit.Patches;

// SPT 5.0 [game, proven 2026-12-06 with the RaidTest snap probe]: on game 1.3.5, BotMover.SetPlayerToNavMesh also
// teleports the bot (BotMover.Teleport -> Player.Teleport) when its link result is extraConnect; on 4.1 only superFail
// teleported. ORBIT steers its own bots (ManualFixedUpdateSkipPatch), so a bot that steps slightly off the navmesh
// (stairs, ramps) was pulled back about 2 m and walked the same stretch again (50 jumps in one 8 min Factory raid).
// For bots ORBIT is steering, the teleport inside SetPlayerToNavMesh is held back and done only on superFail, as on 4.1.
// Bots in a handoff (OrbitMoverHandoff*) and every other teleport are unchanged.
public class NavMeshLinkScopePatch : ModulePatch
{
    internal static IntPtr Scope;
    internal static Vector3? Pending;

    protected override MethodBase GetTargetMethod()
        => typeof(BotMover).GetMethod(nameof(BotMover.SetPlayerToNavMesh));

    [PatchPrefix]
    public static bool Prefix(BotMover __instance, ref EBotLinkResult __result)
    {
        Pending = null;
        Scope = IntPtr.Zero;
        try
        {
            var roster = OrbitSingleton<BotRoster>.Instance;
            var owner = __instance._owner;
            if (roster != null && roster.IsOrbitActive(owner) && OrbitMoverHandoffFallbackPatch.Pending(__instance) == null)
            {
                var agent = roster.GetAgent(owner);
                // A verified physical approach intentionally leaves the mesh.
                // Blocking Teleport alone still lets SetPosition rewind the walk.
                if (agent != null && Helpers.Same.Ref(agent.Bot, owner)
                    && OwnsWalk(agent))
                {
                    __instance.PositionOnWayInner = agent.Position;
                    __result = EBotLinkResult.complete;
                    return false;
                }
                Scope = __instance.Pointer;
            }
        }
        catch
        {
            // Never block the game's own correction because of a lookup error.
        }
        return true;
    }

    internal static bool OwnsWalk(Agent agent)
    {
        if (agent.Squad?.Operation?.OwnsRoomWalk(agent) == true
            || agent.Squad?.Rush?.OwnsRoomWalk(agent) == true || Zb013Walk.OwnsWalk(agent)) return true;
        var target = agent.Objective.Location;
        if (target?.InterchangeWalk != true || target.Name != InterchangeExitWalk.Car) return false;
        return (agent.Position - target.Position).sqrMagnitude <= 45f * 45f
            && (agent.Objective.Status == ObjectiveStatus.Extracting
                || agent.Objective.Status == ObjectiveStatus.Moving && agent.Movement.Target.x < target.Position.x - 4f);
    }

    [PatchPostfix]
    public static void Postfix(BotMover __instance, EBotLinkResult __result)
    {
        if (Scope == IntPtr.Zero || Scope != __instance.Pointer)
        {
            return;
        }
        Scope = IntPtr.Zero;
        var target = Pending;
        Pending = null;
        if (__result == EBotLinkResult.superFail && target.HasValue)
        {
            __instance.Teleport(target.Value, true);
        }
    }
}

// SetPosition also writes the transform directly via CastFromPos, without a Teleport call.
// Leave floor adjustments, forward progress, combat and full recovery moves to the game.
internal sealed class RailGatePositionPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod() => typeof(BotMover).GetMethod(nameof(BotMover.SetPosition));

    [PatchPrefix]
    public static bool Prefix(BotMover __instance, Vector3 __0)
    {
        if (!OldGasRailGate.NearThreshold(__0) && !DoorwayCentring.NearPumpSill(__0)) return true;
        var gate = OrbitSingleton<OrbitManager>.Instance?.MovementSystem?.RailGate;
        if (gate == null) return true;
        var owner = __instance._owner;
        var agent = OrbitSingleton<BotRoster>.Instance?.GetAgent(owner);
        if (agent == null || !agent.IsActive || agent.IsDormant || !Helpers.Same.Ref(agent.Bot, owner)) return true;
        var movement = agent.Movement;
        int corner = movement.CurrentCorner;
        if (movement.Status != MovementStatus.Moving || !movement.IsHeldCorner(corner)
            || movement.Path == null || corner >= movement.Path.Length
            || !(gate.IsBackwardSnap(agent.Position, movement.Path[corner], __0)
                || DoorwayCentring.IsPumpBackwardSnap(agent.Position, movement.Path[corner], __0))
            || owner.Memory == null || owner.Memory.GoalEnemy != null || owner.Memory.IsUnderFire) return true;
        __instance.PositionOnWayInner = agent.Position;
        __instance.LocalAvoidance?.DropOffset();
        return false;
    }
}

public class NavMeshLinkTeleportPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
        => typeof(BotMover).GetMethod(nameof(BotMover.Teleport));

    [PatchPrefix]
    public static bool Prefix(BotMover __instance, Vector3 rPosition, ref bool __result)
    {
        if (NavMeshLinkScopePatch.Scope == IntPtr.Zero || NavMeshLinkScopePatch.Scope != __instance.Pointer)
        {
            return true;
        }
        NavMeshLinkScopePatch.Pending = rPosition;
        __instance.PositionOnWayInner = __instance._owner.Position;
        __result = true;
        return false;
    }
}
#endif
