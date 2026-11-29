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
    private static readonly float[] DetourAngles = { 90f, -90f, 45f, -45f, 135f, -135f, 180f };
    private static readonly NavMeshPath DetourFirst = new();
    private static readonly NavMeshPath DetourSecond = new();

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
        if (OrbitMovementRecovery.OnMeshAt(point)) recovery.Avoid.Add(point);
        if (recovery.ShouldReportLedge())
            Log.Warning($"{agent} LEDGE GATE: no step reason={reason} probe={point} position={agent.Position} "
                + $"corner={movement.Path[movement.CurrentCorner]} retry={movement.Retry}");
        StopAwakeInput(agent, "ledge");
        var target = movement.Target;
        if (recovery.LedgeRepeated(point))
        {
            // The same route led to the same ledge twice; ask the objective for a new destination instead.
            movement.Target = target;
            ResetPath(agent, MovementStatus.Failed);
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
