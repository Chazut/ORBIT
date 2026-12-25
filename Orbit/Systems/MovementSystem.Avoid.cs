using Orbit.Entities;
using Orbit.Navigation;
using UnityEngine;
using UnityEngine.AI;

namespace Orbit.Systems;

public partial class MovementSystem
{
    private const float LedgeLookahead = 0.45f;
    private const float LedgeLookaheadSprint = 0.75f;
    private const float DetourRadius = 6f;
    private const float DetourBackoffSeconds = 10f;
#if SPT5
    // A bot this close (horizontally) to the avoided place its refused route runs into is boxed in by it.
    private const float PinnedAtAvoidRadius = 2f;
#endif
    private static readonly float[] DetourAngles = { 90f, -90f, 45f, -45f, 135f, -135f, 180f };
    private static readonly NavMeshPath DetourFirst = new();
    private static readonly NavMeshPath DetourSecond = new();

    // At an open doorway the path can graze a jamb or furniture. Try a short
    // walking input on a clear side before asking the body to vault or jump.
    private bool TryWalkAroundDoor(Agent agent)
    {
        var watch = agent.Stuck.TravelProgress;
        var soft = agent.Stuck.Soft;
        var now = Time.time;
        var movement = agent.Movement;
        var active = watch.DoorStepUntil > 0f;
        if (!active && (now < watch.NextDoorStep || soft.Timer < .8f
            || now - soft.LastUpdate > StuckTimerStaleSeconds)) return false;
        var player = agent.Player;
        if (movement.Prone || movement.Speed <= .01f || player.MovementContext?.IsGrounded != true
            || agent.Bot.Memory.IsUnderFire || agent.Bot.Memory.GoalEnemy != null
            || agent.GrenadeInterruptions?.Armed(now) == true
            || agent.Objective?.Status != ObjectiveStatus.Moving
            || agent.Squad?.Rush?.Sniper?.IsPostShift(agent) == true
            || active && watch.DoorStepRevision != movement.PathRevision || !NearOpenDoor(agent))
        {
            watch.DoorStepUntil = 0f;
            return false;
        }

        var origin = agent.Position;
        if (!active)
        {
            watch.NextDoorStep = now + 5f;
            var forward = movement.Path[movement.CurrentCorner] - origin;
            forward.y = 0f;
            if (forward.sqrMagnitude < .04f) return false;
            forward.Normalize();
            var side = new Vector3(-forward.z, 0f, forward.x);
            for (var i = 0; i < 2; i++)
            {
                var candidate = origin + side * (i == 0 ? .9f : -.9f) - forward * .2f;
                if (!SquadTravel.TryLane(origin, candidate, out var stand)
                    || (stand - origin).sqrMagnitude > 1.5f || Mathf.Abs(stand.y - origin.y) > .4f
                    || Mathf.Abs(Vector3.Dot(stand - origin, side)) < .5f || DangerZones.IsInside(stand)
                    || !BotLandingGuard.ClearOfOtherBodies(agent.Bot, stand)
                    || !BotGroundPlacement.TryResolve(player, stand, out _, out _)
                    || !SquadTravel.TryLane(stand, stand + forward * .7f, out var ahead)
                    || Vector3.Dot(ahead - stand, forward) < .4f
                    || BotGroundPlacement.IsLedgeAhead(player, stand - origin, LedgeLookahead, out _, out _)) continue;
                watch.DoorStepFrom = origin;
                watch.DoorStepTarget = stand;
                watch.DoorStepRevision = movement.PathRevision;
                watch.DoorStepUntil = now + .8f;
                soft.Reset();
                break;
            }
            if (watch.DoorStepUntil <= 0f) return false;
        }
        var step = watch.DoorStepTarget - origin;
        step.y = 0f;
        if (step.sqrMagnitude < .04f || now >= watch.DoorStepUntil)
        {
            watch.DoorStepUntil = 0f;
            var travel = origin - watch.DoorStepFrom;
            travel.y = 0f;
            if (travel.sqrMagnitude < .09f) return false;
            MoveRetry(agent, movement.Target);
            return true;
        }
        step.Normalize();
        if (active && BotGroundPlacement.IsLedgeAhead(player, step, LedgeLookahead, out _, out _))
        {
            watch.DoorStepUntil = 0f;
            return false;
        }
        if (player.Physical.Sprinting) player.EnableSprint(false);
        agent.Bot.Mover.SetTargetMoveSpeed(.65f);
        player.CharacterController.SetSteerDirection(step);
        player.Move(CalcMoveDirection(step, player.Rotation));
        movement.AwakeMotion.Remember(agent, step);
        return true;
    }

    /// <summary>
    /// The ledge gate refused the next step: nothing walkable under the probe. Drop the route and ask for a
    /// new one; the retry counter bounds how often one walk can do this before the movement fails. The probed
    /// point becomes an avoided place only when the NavMesh claims floor there (physics finds none): that
    /// is a mesh that over-promises, the case a detour can route around. A probe point off the mesh is a
    /// steering artefact (corner cutting, a pushed body) and says nothing about the route.
    /// </summary>
    private void RefuseLedge(Agent agent, Vector3 point, string reason)
    {
        var movement = agent.Movement;
        var recovery = agent.Stuck.Recovery;
        // Test the probe point itself, not a nearby mesh point: only a mesh that covers a spot physics
        // finds no floor under is an over-promise a detour can route around.
        if (OrbitMovementRecovery.OnMeshAt(point)) recovery.Avoid.AddHint(point);
        if (recovery.ShouldReportLedge())
            Log.Warning($"{agent} LEDGE GATE: no step reason={reason} probe={point} position={agent.Position} "
#if SPT5
                + $"corner={movement.Path[movement.CurrentCorner]} retry={movement.Retry} {BotGroundPlacement.LastLedgeDetail}");
#else
                + $"corner={movement.Path[movement.CurrentCorner]} retry={movement.Retry}");
#endif
        StopAwakeInput(agent, "ledge");
        var target = movement.Target;
        if (recovery.LedgeRepeated(point))
        {
            // The same route led to the same ledge twice; ask the objective for a new destination instead.
            movement.Target = target;
            FailStalledRoute(agent);
            return;
        }
        MoveRetry(agent, target);
    }

    /// <summary>
    /// Applied to every finished path job before the bot starts walking it. A route that comes within
    /// <see cref="AvoidPoints.Radius"/> of an avoided place (an edge a fall brought the bot back from, a
    /// corner the ledge gate refused on a mesh that over-promises) is replaced by a detour through a NavMesh
    /// point to the side of it, or refused when none exists. False: the route was not started. With
    /// <paramref name="defer"/> the detour search is out of budget this frame and the job must be queued
    /// again; otherwise the route was refused and the movement is Failed.
    /// </summary>
    private bool AvoidRescuedEdges(Agent agent, NavJob job, out bool defer)
    {
        defer = false;
        var recovery = agent.Stuck.Recovery;
        var avoid = recovery.Avoid;
        recovery.ClearRefusedDestination();
        if (!avoid.Active || !avoid.Touches(job.Path, out var point)) return true;
        if (!recovery.DetourBlocked(job.Origin, point))
        {
            // One detour search (up to 14 path queries) per frame for all bots.
            if (_detourFrame == Time.frameCount)
            {
                defer = true;
                return false;
            }
            _detourFrame = Time.frameCount;
            if (TryDetour(agent, job, avoid, point))
            {
                if (recovery.ShouldReportReplan())
                    Log.Warning($"{agent} movement recovery: route re-planned around abandoned edge={point} corners={job.Path.Length} target={job.Target}");
                return true;
            }
            recovery.DetourFailed(job.Origin, point, Time.time + DetourBackoffSeconds);
            Log.Warning($"{agent} movement recovery: route crosses abandoned edge={point} and no detour exists, route refused target={job.Target}");
            // Only a refusal that searched counts as a failed route; repeats inside the backoff do not
            // push the failure history towards the idle-island rescue.
            agent.Movement.Failures.FailedRoute(agent.Position);
#if SPT5
            // SPT 5.0 [2026-12-10, Streets sweep raid]: a scav pinned 0.6 m from a sniper tarp it could not walk
            // through (an avoided place) had every route refused for the last ~3 min of the raid. Each refusal
            // failed its objective at once, so the idle-island rescue never saw a walk in progress and never
            // ran. A bot standing at its own avoided place with no detour is boxed in: feed the same paced,
            // supported-landing search a failed route feeds (TravelProgress), which only lands on spots whose
            // routes stay clear of the bot's avoided places.
            var dx = agent.Position.x - point.x;
            var dz = agent.Position.z - point.z;
            if (dx * dx + dz * dz <= PinnedAtAvoidRadius * PinnedAtAvoidRadius)
            {
                var stuck = agent.Stuck;
                if (!stuck.IdleRescueIntent || stuck.IdleRescueSince < 0f)
                {
                    stuck.IdleRescueAnchor = agent.Position;
                    stuck.IdleRescueSince = Time.time - IdleRescueThresholdSeconds;
                }
                stuck.IdleRescueLastObservedAt = Time.time;
                stuck.IdleRescueIntent = true;
                stuck.AvoidPinnedAt = Time.time;
                Log.Info($"{agent} AVOID PINNED: no detour round its own avoided place {point} from {agent.Position}; idle rescue armed");
            }
#endif
        }
        recovery.RefusedDestination(job.Target);
        agent.Movement.Target = job.Target;
        ResetPath(agent, MovementStatus.Failed);
        return false;
    }

    private int _detourFrame = -1;

    /// <summary>
    /// Looks for a NavMesh point <see cref="DetourRadius"/> metres to either side of (or behind) the avoided
    /// place from which both legs, bot to point and point to the original destination, stay clear of every
    /// avoided place and do not grow beyond twice the original length. Runs once per refused route, never per
    /// tick; at most seven candidates, two path queries each.
    /// </summary>
    private static bool TryDetour(Agent agent, NavJob job, AvoidPoints avoid, Vector3 point)
    {
        var path = job.Path;
        var origin = job.Origin;
        var end = path[path.Length - 1];
        var approach = point - origin;
        approach.y = 0f;
        if (approach.sqrMagnitude < 0.01f && path.Length > 1)
        {
            approach = path[1] - path[0];
            approach.y = 0f;
        }
        if (approach.sqrMagnitude < 0.0001f) approach = Vector3.forward;
        approach.Normalize();
        var limit = PathLength(path) * 2f + 30f;
        for (var i = 0; i < DetourAngles.Length; i++)
        {
            var candidate = point + Quaternion.AngleAxis(DetourAngles[i], Vector3.up) * approach * DetourRadius;
            if (!NavMesh.SamplePosition(candidate, out var hit, 2f, NavMesh.AllAreas)) continue;
            var via = hit.position;
            if (Mathf.Abs(via.y - point.y) > 2.5f) continue;
            if (!NavMesh.CalculatePath(origin, via, NavMesh.AllAreas, DetourFirst)
                || DetourFirst.status != NavMeshPathStatus.PathComplete) continue;
            if (!NavMesh.CalculatePath(via, end, NavMesh.AllAreas, DetourSecond)
                || DetourSecond.status != NavMeshPathStatus.PathComplete) continue;
            var first = DetourFirst.corners;
            var second = DetourSecond.corners;
            var combined = new Vector3[first.Length + Mathf.Max(0, second.Length - 1)];
            first.CopyTo(combined, 0);
            for (var c = 1; c < second.Length; c++) combined[first.Length + c - 1] = second[c];
            if (PathLength(combined) > limit || avoid.Touches(combined, out _)) continue;
            if (agent.Squad?.Rush?.Sniper?.AllowPostShiftPath(agent, job.Target, combined, job.Status) == false) continue;
            var danger = agent.GrenadeInterruptions;
            if (!agent.IsDormant && danger != null && danger.Armed(Time.time)
                && !GrenadeDetourPlan.Clears(agent.Position, combined, danger.Danger)) continue;
            if (DirectionalMineSafety.Blocks(origin, combined, out _)) continue;
            job.Path = combined;
            // The styled-travel plan describes the old corners.
            job.Travel = null;
            return true;
        }
        return false;
    }

    private static float PathLength(Vector3[] path)
    {
        var length = 0f;
        for (var i = 1; i < path.Length; i++) length += Vector3.Distance(path[i - 1], path[i]);
        return length;
    }
}
