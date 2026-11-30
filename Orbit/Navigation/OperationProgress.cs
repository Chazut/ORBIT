using UnityEngine;

namespace Orbit.Navigation;

// Keep the best progress across approach legs, including detours and failed searches.
internal sealed class OperationProgress
{
    private float _bestGap = float.MaxValue, _progressAt;
    private int _stalledLegs;
    private float _bestHeight = float.MaxValue, _legRemaining, _legProgressAt;
    private Vector3[] _leg;
    internal void Reset()
    { _bestGap = _bestHeight = float.MaxValue; _progressAt = 0; _stalledLegs = 0; _leg = null; }
    internal void BeginLeg(Vector3[] corners, float activeElapsed)
    {
        _leg = corners;
        _legRemaining = float.MaxValue;
        _legProgressAt = activeElapsed - 7f;
    }
    internal void ObserveLeg(Vector3 position, float activeElapsed)
    {
        if (_leg == null || _leg.Length < 2) return;
        var remaining = 0f;
        var nearest = float.MaxValue;
        var bestRemaining = float.MaxValue;
        for (var i = _leg.Length - 1; i > 0; i--)
        {
            var segment = _leg[i] - _leg[i - 1];
            var length = segment.magnitude;
            var offset = position - _leg[i - 1];
            var t = length < .001f ? 0 : Mathf.Clamp((offset.x * segment.x + offset.y * segment.y + offset.z * segment.z)
                / (length * length), 0f, 1f);
            var gap = (position - (_leg[i - 1] + segment * t)).sqrMagnitude;
            if (gap < nearest) { nearest = gap; bestRemaining = remaining + (1f - t) * length; }
            remaining += length;
        }
        if (nearest > 64f) return;
        if (_legRemaining == float.MaxValue) { _legRemaining = bestRemaining; return; }
        if (bestRemaining <= _legRemaining - 2f)
        { _legRemaining = bestRemaining; _legProgressAt = activeElapsed; }
    }
    // Look a few metres ahead along the actual leg at the stall, including bends.
    // If the bot is on another floor or far from the planned line, we have no edge evidence.
    internal bool TryBlockedStep(Vector3 feet, out Vector3 point, Vector3[] actual = null)
    {
        point = default;
        var path = actual ?? _leg;
        if (path == null) return false;
        int next = -1;
        float nearest = 2.5f * 2.5f;
        for (int i = 1; i < path.Length; i++)
        {
            var edge = path[i] - path[i - 1];
            if (edge.sqrMagnitude < .01f) continue;
            var offset = feet - path[i - 1];
            var t = Mathf.Clamp((offset.x * edge.x + offset.y * edge.y + offset.z * edge.z) / edge.sqrMagnitude, 0f, 1f);
            var projected = path[i - 1] + edge * t;
            var gap = (feet - projected).sqrMagnitude;
            if (gap >= nearest) continue;
            nearest = gap; point = projected; next = i;
        }
        if (next < 0) return false;
        float ahead = 3f;
        for (; next < path.Length; next++)
        {
            var edge = path[next] - point;
            var length = edge.magnitude;
            if (length >= ahead)
            { point += edge * (ahead / length); return true; }
            ahead -= length;
            point = path[next];
        }
        return false;
    }

    internal bool AdvancingAlongLeg(float activeElapsed) => _leg != null && activeElapsed - _legProgressAt < 10f;
    internal bool Observe(Vector3 position, Vector3 target, float activeElapsed, bool horizontalOnly = false)
    {
        var delta = position - target;
        if (horizontalOnly) delta.y = 0;
        var gap = delta.magnitude;
        var height = Mathf.Abs(position.y - target.y);
        var climbed = !horizontalOnly && height < _bestHeight - 1f;
        if (gap > _bestGap - 3f && !climbed) return false;
        _bestGap = Mathf.Min(_bestGap, gap); _bestHeight = Mathf.Min(_bestHeight, height);
        _progressAt = activeElapsed; _stalledLegs = 0;
        return true;
    }
    internal void ReachedLeg() { _stalledLegs++; _leg = null; }
    internal bool Stalled(float activeElapsed, bool interactionApproach = false) => _stalledLegs >= 6
        || _stalledLegs >= 2 && activeElapsed - _progressAt >= 90f
        || interactionApproach && activeElapsed - _progressAt >= 30f;
    internal bool SniperStalled(float activeElapsed) => activeElapsed - _progressAt >= 45f
        || _stalledLegs >= 3 && activeElapsed - _progressAt >= 30f;
    internal string Diagnostics => $"bestGap={_bestGap:F2}m stalledLegs={_stalledLegs}";
}
