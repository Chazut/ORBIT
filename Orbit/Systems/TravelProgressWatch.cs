using UnityEngine;

namespace Orbit.Systems;

// Counts actual attempted travel, across path changes and short jump/door pauses.
// Vertical bouncing alone is not progress. Intentional waits never add time.
internal sealed class TravelProgressWatch
{
    private Vector3 _anchor, _target;
    private bool _hasTarget;
    private float _last = -1f, _cooldown;
    private int _stage, _assists;
    internal float Seconds { get; private set; }
    internal int Assists => _assists;
    internal Vector3 DoorStepFrom, DoorStepTarget;
    internal float DoorStepUntil, NextDoorStep;
    internal int DoorStepRevision;

    internal void Reset()
    {
        _last = -1f;
        _hasTarget = false;
        Seconds = _cooldown = DoorStepUntil = NextDoorStep = 0f;
        _stage = _assists = 0;
    }
    internal int Observe(Vector3 position, float now, Vector3? target = null)
    {
        var offset = position - _anchor;
        var movedSqr = offset.x * offset.x + offset.z * offset.z;
        // A short backstep to retry a blocked corner is not progress. Still allow
        // real detours, even if they initially lead away from the destination.
        if (_last < 0f || now < _last || now - _last > 3f
            || target.HasValue != _hasTarget || _hasTarget && (target.Value - _target).sqrMagnitude > 1f
            || Mathf.Abs(offset.y) > 2f || movedSqr > 16f
            || movedSqr > 4f && (!_hasTarget || (_target - _anchor).magnitude - (_target - position).magnitude >= 1f))
        {
            Reset();
            _anchor = position;
            _hasTarget = target.HasValue;
            _target = target.GetValueOrDefault();
            _last = now;
            return 0;
        }
        var dt = now - _last; _last = now;
        // Paused physics frames and gaps are not extra attempted movement.
        if (dt <= .5f) Seconds += dt;
        if (now < _cooldown) return 0;
        if (_stage == 0 && Seconds >= 6f) { _stage = 1; return 1; }
        if (_stage == 1 && Seconds >= 12f)
        { _stage = 0; Seconds = 0f; _cooldown = now + 10f; return 2; }
        return 0;
    }
    internal bool TryAssist() { if (_assists >= 4) return false; _assists++; return true; }
}
