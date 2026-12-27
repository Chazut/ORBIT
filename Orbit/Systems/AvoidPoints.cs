using UnityEngine;

namespace Orbit.Systems;

/// <summary>
/// Short-lived list of places a bot must not walk to again: the edge it lost ground support at, or a corner
/// the ledge gate refused to step over. Per Agent (owned by <see cref="OrbitMovementRecovery"/>), so no
/// other bot and no later raid inherits it. A new route that comes within <see cref="Radius"/> of an active
/// point is re-planned around it, or refused.
/// </summary>
internal sealed class AvoidPoints
{
    internal const float Radius = 1f;
    private const float Lifetime = 180f;
    private const float HintLifetime = 10f;
    private const float LevelBand = 2.5f;
    // The route starts at (or just behind) the abandoned edge after a rescue. The first metre is the bot's
    // own start and never counts as the route crossing the point.
    private const float SkipArc = 1f;
    private const float Step = 0.4f;
    private const float ScanArc = 80f;
    private const int Capacity = 8;

    private readonly Vector3[] _points = new Vector3[Capacity];
    private readonly float[] _until = new float[Capacity];
    private readonly bool[] _hint = new bool[Capacity];
    private readonly bool[] _climb = new bool[Capacity];
    private int _next;

    internal bool Active
    {
        get
        {
            var now = Time.time;
            for (var i = 0; i < Capacity; i++)
                if (now < _until[i]) return true;
            return false;
        }
    }

    // A real fall or failed placement stays excluded. A refused step is a
    // short detour hint, not proof of a fall. Repeated route jobs must not
    // keep the same narrow passage closed indefinitely.
    internal void Add(Vector3 point) => Record(point, false);
    internal void AddHint(Vector3 point) => Record(point, true);

    // A vertical link is unusable, but its foot is still valid floor. A fall or a
    // wall at the same spot always takes precedence over this narrower restriction.
    internal void AddClimb(Vector3 point) => Record(point, false, true);

    private void Record(Vector3 point, bool hint, bool climb = false)
    {
        int free = -1, replace = -1;
        float now = Time.time;
        for (var n = 0; n < Capacity; n++)
        {
            int i = (_next + n) % Capacity;
            if (now >= _until[i])
            {
                if (free < 0) free = i;
                continue;
            }
            if ((_hint[i] || !hint && _climb[i]) && replace < 0) replace = i;
            if (!Near(_points[i], point)) continue;
            if (hint || climb && !_hint[i] && !_climb[i]) return;
            if (_hint[i] || _climb[i]) _points[i] = point;
            _climb[i] = climb;
            _hint[i] = false;
            _until[i] = now + Lifetime;
            return;
        }
        int slot = free >= 0 ? free : replace;
        if (slot < 0)
        {
            if (hint || climb) return;
            slot = _next;
        }
        _points[slot] = point;
        _until[slot] = now + (hint ? HintLifetime : Lifetime);
        _hint[slot] = hint;
        _climb[slot] = climb;
        _next = (slot + 1) % Capacity;
    }

    /// <summary>
    /// True when the route, after its first <see cref="SkipArc"/> metres, passes within
    /// <see cref="Radius"/> (horizontally, on the same level) of an active point. Samples the route every
    /// <see cref="Step"/> metres for its first <see cref="ScanArc"/> metres. Nothing re-checks the route
    /// beyond that; further out only the ledge gate protects the walk.
    /// </summary>
    internal bool Touches(Vector3[] path, out Vector3 point)
    {
        point = default;
        if (path == null || path.Length == 0) return false;
        var now = Time.time;
        int active = 0;
        for (var i = 0; i < Capacity; i++)
            if (now < _until[i]) active |= 1 << i;
        if (active == 0) return false;

        var arc = 0f;
        for (var i = 1; i < path.Length && arc < ScanArc; i++)
        {
            var from = path[i - 1];
            var to = path[i];
            var length = Vector3.Distance(from, to);
            if (length < 0.001f) continue;
            var scanLength = Mathf.Min(length, ScanArc - arc);
            for (var s = Mathf.Max(0f, SkipArc - arc); s <= scanLength; s += Step)
            {
                var sample = Vector3.Lerp(from, to, s / length);
                if (Hit(sample, path, i, arc + s, active, out point)) return true;
            }
            arc += length;
        }
        return false;
    }

    private static bool Leaving(Vector3[] path, int segment, Vector3 point)
    {
        if (!Near(path[0], point)) return false;
        for (int i = 1; i <= segment; ++i)
        {
            var offset = path[i - 1] - point;
            var direction = path[i] - path[i - 1];
            if (offset.x * direction.x + offset.z * direction.z < 0f) return false;
        }
        return true;
    }

    private bool Hit(Vector3 sample, Vector3[] path, int segment, float arc, int active, out Vector3 point)
    {
        for (var i = 0; i < Capacity; i++)
        {
            if ((active & (1 << i)) == 0 || !Near(_points[i], sample)) continue;
            if (_climb[i])
            {
                var leg = path[segment] - path[segment - 1];
                if (leg.y < 1.5f || leg.x * leg.x + leg.z * leg.z > 1f) continue;
            }
            if (_hint[i] && arc <= 2f && Leaving(path, segment, _points[i])) continue;
            point = _points[i];
            return true;
        }
        point = default;
        return false;
    }

    private static bool Near(Vector3 a, Vector3 b)
    {
        var dx = a.x - b.x;
        var dz = a.z - b.z;
        return dx * dx + dz * dz <= Radius * Radius && Mathf.Abs(a.y - b.y) <= LevelBand;
    }
}
