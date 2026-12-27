#if SPT5
using Orbit.Core;
using Orbit.Entities;
using UnityEngine;

namespace Orbit.Systems;

// SPT 5.0 diagnostic: testers saw awake bots rubber-band at doors (pulled back a step or two and walking it again).
// The extraConnect link teleport is already held back (NavMeshLinkScopePatch), so this finds whatever else moves a
// bot further in one tick than it can walk, and logs where it happened and what was near. Costs one subtraction per
// awake bot per tick; the door scan and the log line run only on a jump, at most once a second per bot and 200 a raid.
internal sealed class JumpWatchState
{
    internal Vector3 Last;
    internal float LastTime = -1f;
    internal float NextLog;
    internal float HeightAt, HeightBase, LastChange, LastChangeAt, NextHeightLog;
}

public partial class MovementSystem
{
    private const float JumpMinMetres = .6f;
    private const float JumpWalkSpeed = 8f;
    private const int JumpLogCap = 200;
    private int _jumpLogs;

    private void WatchJump(Agent agent)
    {
        var state = agent.Movement.JumpWatch;
        var now = Time.time;
        var position = agent.Position;
        var previous = state.Last;
        var previousTime = state.LastTime;
        state.Last = position;
        state.LastTime = now;
        if (previousTime < 0f || _jumpLogs >= JumpLogCap) return;
        var dt = now - previousTime;
        // A gap longer than a few ticks (handoff, pause, wake) is not a single-tick jump.
        if (dt <= 0f || dt > .25f) return;
        var dx = position.x - previous.x;
        var dz = position.z - previous.z;
        var flat = dx * dx + dz * dz;
        if (Log.DebugEnabled && now >= state.HeightAt + .12f && now >= state.NextHeightLog)
            CheckHeightReversal(agent, state, now, position);
        var limit = Mathf.Max(JumpMinMetres, JumpWalkSpeed * dt);
        if (flat <= limit * limit || now < state.NextLog) return;
        state.NextLog = now + 1f;
        _jumpLogs++;

        var door = NearestDoor(previous, position, out var doorDistance);
        var path = agent.Movement.Path;
        Log.Info($"BOT JUMP: {agent} {Mathf.Sqrt(flat):F2}m in {dt:F3}s from={previous} to={position} dy={position.y - previous.y:F2}"
            + $" door={(door != null ? door.Id + " " + door.DoorState + " at " + doorDistance.ToString("F1") + "m" : "none")}"
            + $" status={agent.Movement.Status} corners={(path != null ? path.Length : 0)}"
            + $" soft={agent.Stuck.Soft.Status} hard={agent.Stuck.Hard.Status} escape={agent.Stuck.LocalEscape.Active}"
            + $" doorRecovery={agent.Movement.DoorRecovery.Held}");
    }

    // Separate a quick return to the same height from continuous stairs.
    // Log body and floor heights without moving or correcting the player.
    private static void CheckHeightReversal(Agent agent, JumpWatchState state, float now, Vector3 position)
    {
        var dy = position.y - state.HeightBase;
        var gap = now - state.HeightAt;
        state.HeightAt = now;
        state.HeightBase = position.y;
        if (gap > .3f || !agent.Movement.HasPath)
        {
            state.LastChange = 0;
            return;
        }
        if (Mathf.Abs(dy) < .14f) return;
        if (state.LastChange * dy < 0f && now - state.LastChangeAt <= .45f)
        {
            state.NextHeightLog = now + 10f;
            var player = agent.Player;
            var context = player.MovementContext;
            var floor = context != null && Physics.Raycast(position + Vector3.up * .5f,
                Vector3.down, out var hit, 2f, context.GroundMask, QueryTriggerInteraction.Ignore)
                ? $"{hit.collider?.name}@{hit.point.y:F2}" : "none";
            Log.Debug($"HEIGHT REVERSAL: {agent} position={position} feet={player.Position} "
                + $"previousDy={state.LastChange:F2} dy={dy:F2} state={player.CurrentManagedState?.Name} "
                + $"grounded={context?.IsGrounded} floor={floor} steering={agent.Movement.AwakeMotion.Steering}");
        }
        state.LastChange = dy;
        state.LastChangeAt = now;
    }

    private EFT.Interactive.Door NearestDoor(Vector3 a, Vector3 b, out float distance)
    {
        distance = float.MaxValue;
        var doors = _doorSystem?.Doors;
        if (doors == null) return null;
        EFT.Interactive.Door best = null;
        var bestSqr = 3f * 3f;
        for (var i = 0; i < doors.Length; i++)
        {
            var door = doors[i];
            if (door == null) continue;
            var p = door.transform.position;
            var sqr = Mathf.Min((p - a).sqrMagnitude, (p - b).sqrMagnitude);
            if (sqr >= bestSqr) continue;
            bestSqr = sqr;
            best = door;
        }
        if (best != null) distance = Mathf.Sqrt(bestSqr);
        return best;
    }
}
#endif
