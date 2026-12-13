using UnityEngine;

namespace Orbit.Systems;

// Shared by the occupants of one raid, never by successive vehicles.
// The vanilla trigger is distance-only, even for a vehicle waiting at a stop.
internal sealed class BtrStopWatch
{
    private Vector3 _anchor;
    private float _since, _last;
    private bool _initialized, _stopped;

    internal bool Parked(Vector3 position, float now, bool stopped, float distanceSquared)
    {
        if (!_initialized || now < _last || now - _last > 2f || stopped != _stopped ||
            (position - _anchor).sqrMagnitude > .35f * .35f)
        {
            _initialized = true;
            _anchor = position;
            _since = now;
            _stopped = stopped;
        }
        _last = now;
        // A departure changes state before the wheels move. A stuck Running
        // vehicle must also stay motionless for longer before yielding.
        float delay = distanceSquared < 8f * 8f ? 10f : stopped ? 4f : 8f;
        return now - _since >= delay;
    }
}
