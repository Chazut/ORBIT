#if SPT5
using System.Collections.Generic;
using EFT.Interactive;
using Orbit.Entities;
using Orbit.Helpers;
using Orbit.Navigation;
using UnityEngine;
using UnityEngine.AI;

namespace Orbit.Systems;

// SPT 5.0 [2026-12-09, Labs raids 28-31, RaidTest PathProbe]: an open door cuts the NavMesh around its leaf
// (NavMeshDoorLink.Carver_Opened carves once the door is Open). A sleeping bot that opened a door and is still
// standing in that area ends up on a cut-off sliver: every route from it is partial, so it rejects every loot
// route, gets no objective and is later hopped 2-6 m by the idle-island rescue, again and again. About a second
// after a ghost-opened door settles (the carve lands a little after the state change), check whether the opener
// is cut off. If it is, step it forward along its own path, or failing that a short way around, to the nearest
// spot that is connected again. Nobody sees a ghost by construction, and the step also needs no human in range
// and a hidden landing, like every other rescue.
public partial class MovementSystem
{
    private struct GhostDoorCarveCheck
    {
        public Agent Agent;
        public Door Door;
        public float Due;
    }

    private const float GhostCarveCheckDelay = 1f;
    private const float GhostCarveDoorRange = 4f;
    private const float GhostCarveMaxStep = 4f;
    private const int GhostCarvePathBudget = 40;

    private readonly List<GhostDoorCarveCheck> _ghostDoorCarveChecks = new();
    private readonly List<Vector3> _ghostCarveRefs = new(3);
    private readonly List<Vector3> _ghostCarveCandidates = new(32);
    private readonly List<Waypoint> _nearWaypointScratch = new(256);

    private void QueueGhostDoorCarveCheck(Agent agent, Door door)
    {
        if (agent == null || door == null) return;
        _ghostDoorCarveChecks.Add(new GhostDoorCarveCheck { Agent = agent, Door = door, Due = Time.time + GhostCarveCheckDelay });
    }

    private void TickGhostDoorCarveChecks()
    {
        if (_ghostDoorCarveChecks.Count == 0) return;
        var now = Time.time;
        for (var i = _ghostDoorCarveChecks.Count - 1; i >= 0; i--)
        {
            var check = _ghostDoorCarveChecks[i];
            if (now < check.Due) continue;
            _ghostDoorCarveChecks.RemoveAt(i);
            CheckGhostDoorCarve(check.Agent, check.Door);
        }
    }

    private void CheckGhostDoorCarve(Agent agent, Door door)
    {
        if (door == null || agent?.Player?.HealthController is not { IsAlive: true }) return;
        if (!agent.IsDormant) { Log.Info($"{agent} GHOST DOOR CHECK: door={door.Id} skipped, bot awake"); return; }
        var pos = agent.Position;
        var doorPos = door.transform.position;
        float dx = doorPos.x - pos.x, dz = doorPos.z - pos.z;
        if (dx * dx + dz * dz > GhostCarveDoorRange * GhostCarveDoorRange || Mathf.Abs(doorPos.y - pos.y) > 3f)
        { Log.Info($"{agent} GHOST DOOR CHECK: door={door.Id} skipped, bot already {Mathf.Sqrt(dx * dx + dz * dz):F1}m away"); return; }

        // Places the bot should still reach: its current walk target, else its objective, plus the two nearest
        // waypoints (15-60 m, same floor). Connected to any one of them = not cut off.
        _ghostCarveRefs.Clear();
        var movement = agent.Movement;
        if (movement.HasPath) AddCarveReference(movement.Target);
        else if (agent.Objective?.Location != null) AddCarveReference(agent.Objective.Location.Position);
        NearestWaypointPositions(pos, _ghostCarveRefs, 3);
        if (_ghostCarveRefs.Count == 0) { Log.Info($"{agent} GHOST DOOR CHECK: door={door.Id} skipped, no reference point"); return; }
        var paths = 0;
        if (ConnectedToAny(pos, ref paths)) { Log.Info($"{agent} GHOST DOOR CHECK: door={door.Id} ok, still connected (refs={_ghostCarveRefs.Count})"); return; }

        if (!TeleportSafe(agent, _humanPlayers))
        {
            Log.Info($"{agent} GHOST DOOR CUT-OFF: door={door.Id} at={pos}, a player is near, no step");
            return;
        }

        // Candidates: ahead along its own path first (looks like the walk carried on), then a short ring.
        _ghostCarveCandidates.Clear();
        if (movement.HasPath)
        {
            var from = pos;
            var walked = 0f;
            for (var c = Mathf.Max(0, movement.CurrentCorner); c < movement.Path.Length && walked < GhostCarveMaxStep; c++)
            {
                var corner = movement.Path[c];
                var seg = (corner - from).magnitude;
                for (var t = .75f; t <= seg && walked + t <= GhostCarveMaxStep; t += .75f)
                    _ghostCarveCandidates.Add(Vector3.Lerp(from, corner, t / seg));
                walked += seg;
                if (walked <= GhostCarveMaxStep) _ghostCarveCandidates.Add(corner);
                from = corner;
            }
        }
        var ahead = _ghostCarveCandidates.Count;
        for (var r = 1f; r <= 3f; r += 1f)
            for (var k = 0; k < 8; k++)
            {
                var a = k * Mathf.PI / 4f;
                _ghostCarveCandidates.Add(pos + new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r));
            }

        for (var c = 0; c < _ghostCarveCandidates.Count && paths < GhostCarvePathBudget; c++)
        {
            if (!NavMesh.SamplePosition(_ghostCarveCandidates[c], out var hit, .5f, NavMesh.AllAreas)) continue;
            var p = hit.position;
            var d = p - pos;
            if (d.x * d.x + d.z * d.z > (GhostCarveMaxStep + .5f) * (GhostCarveMaxStep + .5f) || d.x * d.x + d.z * d.z < .25f
                || Mathf.Abs(d.y) > 1.2f || HopCrossesWall(pos, p) || !IsRescueDestinationHidden(p)
                || BotLandingGuard.IsRejected(agent.Bot, p)) continue;
            if (!ConnectedToAny(p, ref paths)) continue;
            agent.Player.Transform.position = p;
            Log.Info($"{agent} GHOST DOOR STEP-OUT: door={door.Id} cut it off, stepped {Vector3.Distance(pos, p):F1}m {(c < ahead ? "ahead on its path" : "beside it")} from={pos} to={p}");
            ResetAfterRescue(agent);
            return;
        }
        Log.Info($"{agent} GHOST DOOR CUT-OFF: door={door.Id} at={pos}, no connected spot within {GhostCarveMaxStep:F0}m (paths={paths})");
    }

    private readonly List<Vector3> _farReachRefs = new(2);

    /// <summary>True when the agent's own spot has a complete path to one of the two nearest waypoints 40-150 m away
    /// (same floor). Logged once per agent per verdict change.</summary>
    private bool OriginReachesFarWaypoint(Agent agent)
    {
        _farReachRefs.Clear();
        var pos = agent.Position;
        if (!NavMesh.SamplePosition(pos, out var here, 1f, NavMesh.AllAreas)) return false;
        NearestWaypointPositions(pos, _farReachRefs, 2, 40f, 150f);
        for (var i = 0; i < _farReachRefs.Count; i++)
        {
            // SPT 5.0 [2026-12-10, Streets sweep raid]: a route through one of the bot's own avoided places (a tarp
            // it could not walk through) is not a way out, the same rule the rescue landings use.
            if (!IsPathCompleteForAgent(agent, here.position, _farReachRefs[i])) continue;
            if (!agent.Stuck.IdleRescueNotStranded)
                Log.Info($"{agent} IDLE RESCUE: skipped, its spot {pos} reaches a waypoint {Vector3.Distance(pos, _farReachRefs[i]):F0}m away (not stranded, squad dispatchFailures={agent.Squad?.ConsecutiveDispatchFailures ?? 0})");
            agent.Stuck.IdleRescueNotStranded = true;
            return true;
        }
        agent.Stuck.IdleRescueNotStranded = false;
        return false;
    }

    private void AddCarveReference(Vector3 position)
    {
        if (NavMesh.SamplePosition(position, out var hit, 2f, NavMesh.AllAreas)) _ghostCarveRefs.Add(hit.position);
    }

    private bool ConnectedToAny(Vector3 from, ref int paths)
    {
        for (var i = 0; i < _ghostCarveRefs.Count; i++)
        {
            paths++;
            if (IsPathComplete(from, _ghostCarveRefs[i])) return true;
        }
        return false;
    }

    /// <summary>Positions of the nearest waypoints <paramref name="minDistance"/>-<paramref name="maxDistance"/> m from
    /// <paramref name="origin"/> within 4 m of its height, nearest first, appended to <paramref name="into"/> until it holds
    /// <paramref name="max"/> entries.</summary>
    private void NearestWaypointPositions(Vector3 origin, List<Vector3> into, int max, float minDistance = 15f, float maxDistance = 60f)
    {
        if (_waypointSystem == null || into.Count >= max) return;
        var waypoints = _nearWaypointScratch;
        waypoints.Clear();
        _waypointSystem.CollectWaypointsNear(origin, maxDistance, waypoints);
        Waypoint first = null, second = null;
        float firstD = float.MaxValue, secondD = float.MaxValue;
        for (var i = 0; i < waypoints.Count; i++)
        {
            var w = waypoints[i];
            if (w == null) continue;
            var delta = w.Position - origin;
            if (Mathf.Abs(delta.y) > 4f) continue;
            var d = delta.sqrMagnitude;
            if (d < minDistance * minDistance || d > maxDistance * maxDistance) continue;
            if (d < firstD) { second = first; secondD = firstD; first = w; firstD = d; }
            else if (d < secondD) { second = w; secondD = d; }
        }
        if (first != null && into.Count < max && NavMesh.SamplePosition(first.Position, out var h1, 2f, NavMesh.AllAreas)) into.Add(h1.position);
        if (second != null && into.Count < max && NavMesh.SamplePosition(second.Position, out var h2, 2f, NavMesh.AllAreas)) into.Add(h2.position);
    }
}
#endif
