using EFT.HealthSystem;
using Orbit.Entities;

namespace Orbit.Tasks.Strategies;

internal enum RecoveryStatus { Unsafe, Healed, Stable }

internal static class EmergencyRecovery
{
    internal const float DangerFloor = .50f;
    internal const float FallEpsilon = .01f;
    private const float HealFraction = .10f;
    private const float StableSeconds = 12f;

    // Sample only agents already extracting for health reasons. Repeated first aid can
    // mask a bleed for much longer than the entire stability window.
    internal static RecoveryStatus Observe(Agent agent, float now, float fraction)
    {
        var health = agent.Player?.HealthController;
        if (fraction < agent.EmergencyHpLow - FallEpsilon)
        {
            agent.EmergencyHpLow = fraction;
            agent.EmergencyHpLowTime = now;
            return RecoveryStatus.Unsafe;
        }
        if (health == null || !health.IsAlive || health.FindActiveEffect<IHeavyBleeding>() != null
            || health.FindActiveEffect<ILightBleeding>() != null)
        {
            agent.EmergencyHpLowTime = now;
            return RecoveryStatus.Unsafe;
        }
        if (fraction >= agent.EmergencyHpLow + HealFraction) return RecoveryStatus.Healed;
        return fraction > DangerFloor && now - agent.EmergencyHpLowTime >= StableSeconds
            ? RecoveryStatus.Stable : RecoveryStatus.Unsafe;
    }
}
