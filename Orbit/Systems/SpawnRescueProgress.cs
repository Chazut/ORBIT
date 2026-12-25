using System.Collections.Generic;
using Orbit.Entities;
using UnityEngine;
using UnityEngine.AI;

namespace Orbit.Systems;

// Track newly reached ground, rather than distance from spawn or distance walked in circles.
internal sealed class SpawnRescueProgress
{
    private readonly Vector3[] _visited = new Vector3[64];
    private int _count;
    private float _nextSample;
    internal float LastProgressAt { get; private set; }
    private int _patrolCursor, _patrolMisses;
    private float _nextPatrol;
    private Vector3 _patrolOrigin;
    private List<Agent> _references;
    private Vector3 _probeOrigin;
    private float _lastProbeAt;
    private int _lastFrame = -1;
    internal bool HadReference { get; private set; }

    internal bool PatrolDue(Vector3 origin, float now)
    {
        if ((origin - _patrolOrigin).sqrMagnitude >= 4f)
        {
            _patrolMisses = 0;
            _nextPatrol = 0f;
        }
        return now >= _nextPatrol;
    }

    internal int NextPatrolIndex(int count) => _patrolCursor++ % count;

#if SPT5
    internal int PatrolMisses => _patrolMisses;
#endif

    internal void PatrolFailed(Vector3 origin, float now)
    {
        _patrolOrigin = origin;
        _nextPatrol = now + RetryDelay(++_patrolMisses);
    }

    // Keep the first retries short for transient blockers, then let both searches
    // sleep between checks of the same isolated ground.
    internal static float RetryDelay(int failures)
        => failures < 3 ? 5f : failures < 5 ? 15f : failures < 8 ? 30f : 90f;

    internal void CancelProbe() => _references?.Clear();

    // The live list can change between frames. Snapshot the external agents only
    // when a probe starts and check their live positions and health at query time.
    internal bool ProbeComplete(Agent self, List<Agent> agents, float minRangeSqr,
        NavMeshPath path, out bool connected)
    {
        connected = false;
        if (_lastFrame == Time.frameCount) return false;
        _lastFrame = Time.frameCount;
        // Only expire an interrupted scan. A busy map can take many frames
        // to reach the last candidate, which might be the only connected one.
        if (_references == null || _references.Count == 0 || Time.time - _lastProbeAt > 4f
            || (self.Position - _probeOrigin).sqrMagnitude > 1f)
        {
            _references ??= new List<Agent>();
            _references.Clear();
            foreach (var other in agents)
                if (other != null && other != self && (self.Squad == null || other.Squad?.Id != self.Squad.Id))
                    _references.Add(other);
            _probeOrigin = self.Position;
            HadReference = false;
        }
        _lastProbeAt = Time.time;
        while (_references.Count > 0)
        {
            var other = _references[^1];
            _references.RemoveAt(_references.Count - 1);
            if (other.Player?.HealthController is not { IsAlive: true }
                || (other.Position - self.Position).sqrMagnitude < minRangeSqr) continue;
            HadReference = true;
            connected = NavMesh.CalculatePath(self.Position, other.Position, NavMesh.AllAreas, path)
                && path.status == NavMeshPathStatus.PathComplete;
            if (connected) CancelProbe();
            return _references.Count == 0;
        }
        return true;
    }

    internal bool Observe(Vector3 position, float now)
    {
        if (_count > 0 && now < _nextSample) return false;
        _nextSample = now + 0.25f;
        for (var i = 0; i < _count; i++)
        {
            var delta = position - _visited[i];
            if (delta.x * delta.x + delta.z * delta.z < 4f && Mathf.Abs(delta.y) < 0.75f) return false;
        }
        if (_count == _visited.Length) return false;
        _visited[_count++] = position;
        LastProgressAt = now;
        return true;
    }

    internal bool Stalled(float now) => _count > 0 && now - LastProgressAt >= 10f;
}
