using System.Collections.Generic;
using Comfort.Common;
using EFT;
using Orbit.Core;
using Orbit.Entities;
using Orbit.Navigation;
using Orbit.Systems;
using UnityEngine;
using UnityEngine.AI;

namespace Orbit.Brain;

// The patrol task owns the short trip to cover. EFT owns the operation and its result.
internal sealed class PatrolSurgery
{
    private static readonly List<CoverPoint> Covers = new(32);
    private static readonly Vector3[] Directions = {
        Vector3.forward, Vector3.back, Vector3.right, Vector3.left,
        new Vector3(1,0,1).normalized, new Vector3(-1,0,1).normalized,
        new Vector3(1,0,-1).normalized, new Vector3(-1,0,-1).normalized
    };
    private static NavMeshPath _path;
    private Vector3 _target;
    private Vector3? _rejected;
    private float _deadline, _nextSearch, _avoidUntil, _nextArrivalProbe;
    private int? _routeRevision;
    private bool _operating;
    internal bool Requested { get; private set; }
    internal bool Holding { get; private set; }

    // A combat wake can precede enemy acquisition by several brain ticks. Invalidate
    // the old shelter check and let the normal threat checks run before a new one.
    internal void OnCombatWake(float now)
    {
        if (!_operating) Cancel();
        _nextSearch = Mathf.Max(_nextSearch, now + 5f);
    }

    internal bool Prepare(Agent agent, float now)
    {
        if (agent.SoloExtractIsEmergency || agent.Bot.LookSensor == null) return false;
        if (Holding)
            return agent.Player.Velocity.sqrMagnitude < .04f
                && Sheltered(agent, agent.Position, agent.Bot.LookSensor.HeadPoint.y - agent.Position.y, now);
        if (Requested || now < _nextSearch) return false;
        _nextSearch = now + 5f;
        if (now >= _avoidUntil) _rejected = null;
        if ((!_rejected.HasValue || (agent.Position - _rejected.Value).sqrMagnitude >= 2.25f)
            && Sheltered(agent, agent.Position, 1.05f, now)) _target = agent.Position;
        else if (!FindCover(agent, now, out _target)) return false;
        Requested = true;
        _nextArrivalProbe = now;
        _deadline = now + 18f;
        return false;
    }

    private static bool Sheltered(Agent agent, Vector3 feet, float eyeHeight, float now)
    {
        var enemy = agent.Bot.Memory.GoalEnemy;
        if (enemy != null && enemy.HaveSeen && now - enemy.TimeLastSeenReal < 60f)
        {
            var toward = enemy.EnemyLastPositionReal + Vector3.up * 1.5f - (feet + Vector3.up * eyeHeight);
            return Screen(feet, eyeHeight, toward.normalized, Mathf.Min(2.5f, toward.magnitude));
        }
        foreach (var direction in Directions)
            if (Screen(feet, eyeHeight, direction, 2.5f)) return true;
        return false;
    }

    private static bool Screen(Vector3 feet, float eyeHeight, Vector3 direction, float distance)
    {
        int mask = LayersMaskController.HighPolyWithTerrainMask & ~(int)LayersMaskController.Foliage;
        return Physics.Raycast(feet + Vector3.up * eyeHeight, direction, out var hit, distance, mask, QueryTriggerInteraction.Ignore)
            && Mathf.Abs(hit.normal.y) < .65f
            && Physics.Raycast(feet + Vector3.up * (eyeHeight * .7f), direction, distance, mask, QueryTriggerInteraction.Ignore);
    }

    private bool FindCover(Agent agent, float now, out Vector3 target)
    {
        var origin = agent.Position;
        target = default;
        float best = float.PositiveInfinity;
#if SPT5
        var waypoints = OrbitSingleton<OrbitManager>.Instance?.WaypointSystem;
#else
        var waypoints = Singleton<OrbitManager>.Instance?.WaypointSystem;
#endif
        Covers.Clear();
        waypoints?.CollectTravelCover(origin, Covers);
        for (int i = 0; i < Covers.Count; i++)
            Consider(Covers[i], agent, origin, now, ref best, ref target);
        if (float.IsPositiveInfinity(best))
            for (int heading = 0; heading < 4; heading++)
                if (AmbushCoverProbe.Geometry(origin, heading, out var cover, .75f))
                    Consider(cover, agent, origin, now, ref best, ref target);
        return !float.IsPositiveInfinity(best);
    }

    private void Consider(CoverPoint cover, Agent agent, Vector3 origin, float now, ref float best, ref Vector3 target)
    {
        var point = cover.Position;
        var distance = (point - origin).sqrMagnitude;
        if (cover.Category != CoverCategory.Hard || distance >= best || distance > 25f * 25f
            || _rejected.HasValue && (point - _rejected.Value).sqrMagnitude < 2.25f
            || !NavMesh.SamplePosition(point, out var stand, .75f, NavMesh.AllAreas)
            || !Sheltered(agent, stand.position, 1.05f, now)) return;
#if SPT5
        // SPT 5.0: NavMesh.Raycast ends in an icall this build may not resolve; the port uses NavMeshCompat everywhere.
        if (Orbit.Helpers.NavMeshCompat.Raycast(origin, stand.position, out _, NavMesh.AllAreas))
#else
        if (NavMesh.Raycast(origin, stand.position, out _, NavMesh.AllAreas))
#endif
        {
            _path ??= new NavMeshPath();
            if (!NavMesh.CalculatePath(origin, stand.position, NavMesh.AllAreas, _path)
                || _path.status != NavMeshPathStatus.PathComplete) return;
        }
        best = distance;
        target = stand.position;
    }

    internal void Started() => _operating = true;

    internal void Cancel()
    {
        Requested = Holding = _operating = false;
    }

    internal void ReleaseRoute(Agent agent)
    {
        if (_routeRevision == agent.Movement.PathRevision && agent.IsActive && !agent.IsDormant)
            MovementSystem.StopForPatrolSurgery(agent);
        _routeRevision = null;
    }

    internal void Update(Agent agent, MovementSystem movement, float now)
    {
        if (!Requested) { ReleaseRoute(agent); return; }
        if (_operating)
        {
            if (!agent.PatrolCare.OwnsTreatment) Cancel();
            return;
        }
        if (agent.IsDormant || agent.SoloExtractIsEmergency || agent.Objective.Status == ObjectiveStatus.Extracting
            || agent.Bot.Memory.IsUnderFire || agent.Bot.Memory.GoalEnemy?.IsVisible == true
            || agent.GrenadeInterruptions?.Armed(now) == true)
        { Cancel(); ReleaseRoute(agent); return; }
        if (now >= _deadline || _routeRevision.HasValue && agent.Movement.Status == MovementStatus.Failed)
        {
            _rejected = Holding ? agent.Position : _target;
            _avoidUntil = now + 25f;
            _nextSearch = now + 5f;
            Cancel();
            ReleaseRoute(agent);
            return;
        }
        if (Holding) return;
        if (_routeRevision.HasValue && agent.Movement.PathRevision != _routeRevision && agent.Movement.Status == MovementStatus.Moving)
        {
            Cancel();
            return;
        }
        if (now >= _nextArrivalProbe && (agent.Position - _target).sqrMagnitude <= 2.25f)
        {
            _nextArrivalProbe = now + .25f;
            if (Sheltered(agent, agent.Position, 1.05f, now))
            {
                MovementSystem.StopForPatrolSurgery(agent);
                _routeRevision = null;
                agent.Bot.SetPose(.25f);
                Holding = true;
                return;
            }
        }
        if (!_routeRevision.HasValue)
        {
            movement.MoveToByPath(agent, _target);
            _routeRevision = agent.Movement.PathRevision;
        }
    }
}
