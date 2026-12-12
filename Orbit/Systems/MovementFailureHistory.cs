using UnityEngine;

namespace Orbit.Systems;

// Observe real path failures across successive objectives. Never invalidate a route from a local probe.
internal sealed class MovementFailureHistory
{
    private Vector3 _origin;
    private float _lastFailure = -1f;
    private int _failures;

    private Vector3 _end, _goal;
    private float _endAt = -1f;

    internal void Reset() { _failures = 0; _lastFailure = _endAt = -1f; }

    internal bool SameTruncatedEnd(Vector3 end, Vector3 goal)
    {
        bool repeated = _endAt >= 0f && Time.time >= _endAt && Time.time - _endAt < 3f &&
            (end - _end).sqrMagnitude <= .25f && (goal - _goal).sqrMagnitude <= .25f;
        _end = end;
        _goal = goal;
        _endAt = Time.time;
        return repeated;
    }

    internal void FailedRoute(Vector3 position)
    {
        if (_lastFailure < 0f || Time.time - _lastFailure > 10f
            || (position - _origin).sqrMagnitude > 9f)
        { _failures = 0; _origin = position; }
        _lastFailure = Time.time;
        _failures++;
    }

    internal bool RepeatedFailures(Vector3 position)
        => _failures >= 3 && Time.time - _lastFailure <= 10f
           && (position - _origin).sqrMagnitude <= 9f;
}
