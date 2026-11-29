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
    private const float LevelBand = 2.5f;
    // The route starts at (or just behind) the abandoned edge after a rescue. The first metre is the bot's
    // own start and never counts as the route crossing the point.
    private const float SkipArc = 1f;
    private const float Step = 0.4f;
    private const float ScanArc = 80f;
    private const int Capacity = 8;

    private readonly Vector3[] _points = new Vector3[Capacity];
    private readonly float[] _until = new float[Capacity];
    private int _next;

    internal bool Active
    {
        get
        {
            for (var i = 0; i < Capacity; i++)
                if (Time.time < _until[i]) return true;
            return false;
        }
    }

    /// <summary>Adds the point, or renews an active one within <see cref="Radius"/> on the same level.</summary>
    internal void Add(Vector3 point)
    {
        for (var i = 0; i < Capacity; i++)
        {
            if (Time.time >= _until[i] || !Near(_points[i], point)) continue;
            _until[i] = Time.time + Lifetime;
            return;
        }
        _points[_next] = point;
        _until[_next] = Time.time + Lifetime;
        _next = (_next + 1) % Capacity;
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
                if (Hit(sample, out point)) return true;
            }
            arc += length;
        }
        return false;
    }

    private bool Hit(Vector3 sample, out Vector3 point)
    {
        for (var i = 0; i < Capacity; i++)
        {
            if (Time.time >= _until[i] || !Near(_points[i], sample)) continue;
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
