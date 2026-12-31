using System.Collections.Generic;

namespace Orbit.Systems;

// Misses at steady range keep the normal retry interval. Two moving groups can
// cross the whole sight line before that expires, so retry as they close in.
internal sealed class GhostContactHistory
{
    internal const float GuaranteedRange = 20f;
    private const float ShadowCooldown = 30f;
    private const float MinApproachInterval = 2f;
    private const float ApproachRatio = 0.75f;
    private readonly Dictionary<string, (float At, bool Fought, float Distance)> _pairs = new();

    internal bool CanAttempt(string pair, float now, float fightCooldown, float distance, bool extractContact)
    {
        if (!_pairs.TryGetValue(pair, out var last)) return true;
        var elapsed = now - last.At;
        if (last.Fought) return elapsed >= fightCooldown;
        return extractContact || distance <= GuaranteedRange || elapsed >= ShadowCooldown
            || (elapsed >= MinApproachInterval && distance <= last.Distance * ApproachRatio);
    }

    internal void Record(string pair, float now, float distance, bool fought) => _pairs[pair] = (now, fought, distance);

    internal static float Chance(bool guaranteed, float distanceChance, float acquisition)
        => guaranteed ? 1f : distanceChance * acquisition;
}
