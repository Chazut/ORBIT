using System.Runtime.CompilerServices;
using EFT;
using Orbit.Entities;
using Orbit.Helpers;
using UnityEngine;

namespace Orbit.Systems;

public partial class MovementSystem
{
    /// <summary>
    /// Per-tick body-support watch for an awake bot. The anchor and off-mesh state refresh on their own 0.25 s
    /// cadence; the support-loss triggers (airborne without floor, free fall, below the anchor) return the
    /// body to the anchor immediately. The 2 s standing-off-mesh rule only covers a body with no physical
    /// floor under it: a body that stands on a floor the NavMesh does not describe is left alone. A grounded
    /// body that sank slightly below (or hangs above) its floor is first raised onto it where it stands.
    /// </summary>
    private void ObserveAwakeRecovery(Agent agent, bool allowReturn = true)
    {
        using var timing = MeasureMovement(TransitionPhase.MovementRecovery, "recovery anchor", agent);
        var recovery = agent.Stuck.Recovery;
        var position = agent.Position;
        var refreshed = recovery.Observe(position, agent.Bot?.Mover);
        // Always tracked, so an airborne episode that begins inside a native jump or vault keeps its clock.
        var trigger = recovery.ObserveSupport(agent.Player, position, allowReturn);
        if (trigger is OrbitMovementRecovery.TriggerUnsupportedFall or OrbitMovementRecovery.TriggerFreefall
            && recovery.ShouldReportSupportLoss())
            Log.Warning($"{agent} SUPPORT LOST: trigger={trigger} left={recovery.AbandonedPoint(trigger)} position={agent.Position} "
                + $"floorBelow={BotGroundPlacement.HasFloorBelow(agent.Player, OrbitMovementRecovery.FloorBelowRange)} "
                + $"freefall={agent.Player.MovementContext.FreefallTime:F2}");
        if (!allowReturn || trigger == null && !refreshed) return;
        // Only a body that sank below the floor near the anchor, or stands on nothing. Airborne bodies (legal
        // drops included) are left to ObserveSupport.
        if (trigger == null)
        {
            if (recovery.BelowAnchor(position) && StandsUnsupported(agent.Player, recovery.Anchor))
                trigger = OrbitMovementRecovery.TriggerBelowAnchor;
            else if (recovery.StandingOffMesh && !BotGroundPlacement.HasSupport(agent.Player))
                trigger = OrbitMovementRecovery.TriggerOffMesh;
        }
        if (trigger == null) return;
        if (trigger is OrbitMovementRecovery.TriggerBelowAnchor or OrbitMovementRecovery.TriggerOffMesh
            && TryRaiseToFloor(agent, trigger)) return;
        TryReturnToValidatedAnchor(agent, trigger);
    }

    private const float RaiseMaxMetres = 1.2f;

    /// <summary>
    /// Puts a grounded body that stands off its floor back on the floor certified at its own horizontal
    /// position, instead of sending it metres away to the anchor. The mesh height there comes from the NavMesh
    /// (it can lie above or below the physical floor), the landing from the ground placement check, and the move
    /// is at most <see cref="RaiseMaxMetres"/>. One raise per five seconds; three within 30 s make the rule
    /// rest for 60 s (the body went down again each time), after which the anchor return takes over.
    /// </summary>
    private static bool TryRaiseToFloor(Agent agent, string trigger)
    {
        var player = agent.Player;
        var recovery = agent.Stuck.Recovery;
        if (player.MovementContext?.IsGrounded != true || GhostBodyTransition.Busy(player) || !recovery.RaiseDue()) return false;
        var from = agent.Position;
        if (!OrbitMovementRecovery.TryMeshHeight(from, RaiseMaxMetres, out var meshY)) return false;
        if (!BotLandingGuard.TryRaise(agent.Bot, new Vector3(from.x, meshY, from.z), RaiseMaxMetres, "floor-raise", out var landing))
            return false;
        recovery.Raised();
        Log.Warning($"{agent} movement recovery: body raised onto its floor trigger={trigger} from={from} to={landing} mesh={meshY:F2}");
        return true;
    }

    private static bool StandsUnsupported(Player player, Vector3 anchor)
    {
        if (player.MovementContext?.IsGrounded != true) return false;
        if (!BotGroundPlacement.HasSupport(player)) return true;
        // A supported body is only "below the floor" of the anchor when it is right under it.
        var delta = player.Position - anchor;
        return delta.x * delta.x + delta.z * delta.z <= 9f && BotGroundPlacement.IsBelowFloor(player, anchor);
    }

    private static bool CanRecoverAirborneFall(Player player)
        => !IsNativeTraversal(player) || (player.CurrentManagedState?.Name == EPlayerState.FallDown
            && player.MovementContext?.PlayerAnimatorGetIsVaulting() != true);

    private static bool IsNativeTraversal(Player player)
        => IsNativeTraversal(player, player.CurrentManagedState?.Name ?? EPlayerState.None);

    private static bool IsNativeTraversal(Player player, EPlayerState state)
        => player.MovementContext?.PlayerAnimatorGetIsVaulting() == true
           || state is EPlayerState.Jump or EPlayerState.FallDown
               or EPlayerState.JumpLanding or EPlayerState.ClimbOver or EPlayerState.ClimbUp
               or EPlayerState.VaultingFallDown or EPlayerState.VaultingLanding;

    private static bool HoldForAirborneMotion(Agent agent)
    {
        var motion = agent.Movement.AwakeMotion;
        var player = agent.Player;
        if (!agent.IsActive || agent.IsDormant || player == null)
        {
            motion.ClearInput();
            motion.Jump.End(agent, "handoff");
            motion.Finish(agent, "handoff", EPlayerState.None);
            return false;
        }

        var state = player.CurrentManagedState?.Name ?? EPlayerState.None;
        var traversal = IsNativeTraversal(player, state);
        var held = traversal || player.MovementContext?.IsGrounded != true;
        motion.Observe(agent, held, traversal, state);
        motion.Jump.Observe(agent, state);
        if (!held) return false;

        // Suspend new unstuck actions, pose changes and sprint requests during native motion.
        // This also covers grounded takeoff/landing frames and vaults initiated this tick.
        // Keep the validated anchor: the existing persistent off-mesh fall rescue still runs.
        agent.Stuck.Soft.Reset();
        agent.Stuck.IdleRescueSince = -1f;
        agent.Stuck.IdleRescueIntent = false;
        agent.Movement.SprintControl.Suspend();

        if (!traversal && (!agent.Movement.HasPath
            || agent.Movement.Status is MovementStatus.Failed or MovementStatus.Stopped))
        {
            StopAwakeInput(agent, "no-route");
            return true;
        }

        // Bridge brief contact flicker only in ordinary locomotion. Never feed a jump/vault,
        // start a sprint in mid-air, or keep steering after the grounded input expires.
        if (!traversal && state is EPlayerState.Run or EPlayerState.Sprint && motion.CanCoast(agent))
        {
            var input = CalcMoveDirection(motion.Steering, player.Rotation);
            if (input.normalized.y >= .6427876f)
            {
                player.CharacterController.SetSteerDirection(motion.Steering);
                player.Move(input);
                motion.Coast();
                return true;
            }
        }
        motion.ClearInput();
        return true;
    }

    private static void StopAwakeInput(Agent agent, [CallerMemberName] string reason = null)
    {
        agent.Movement.AwakeMotion.ClearInput();
        agent.Movement.AwakeMotion.Jump.End(agent, reason ?? "stop");
        agent.Movement.SprintControl.Suspend();
        // ResetPath is also called during handoff. Never overwrite native/SAIN input there.
        if (!agent.IsActive || agent.IsDormant || agent.Player == null)
        {
            agent.Movement.AwakeMotion.Finish(agent, "handoff", EPlayerState.None);
            return;
        }
        // Clearing a route must not cancel an already running native jump or vault.
        if (IsNativeTraversal(agent.Player)) return;
        agent.Player.Move(Vector2.zero);
        agent.Player.CharacterController?.SetSteerDirection(Vector3.zero);
        if (agent.Player.Physical.Sprinting)
        {
            agent.Movement.AwakeMotion.TraceStop(agent, reason);
            agent.Player.EnableSprint(false);
        }
    }
}
