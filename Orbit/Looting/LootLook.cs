#if SPT5
using EFT;
using UnityEngine;

namespace Orbit.Looting;

/// <summary>
/// Turns a looting bot toward its target without spinning. EFT's LookToPoint keeps tracking the point from the
/// weapon root, which sits ahead of the body: loot lying at the bot's feet ends up beside or behind that pivot,
/// the aim flips every frame, and the bot spins on the spot (Reserve HQ basement, sport bags on the floor,
/// 736 degrees in 3 s). Close loot gets one fixed direction instead, aimed from head height so the bot still
/// looks down at it.
/// </summary>
internal static class LootLook
{
    internal const float MinTrackDistance = 1.2f;
    private const float HeadHeight = 1.4f;
    internal const float TurnSpeed = 145f;

    /// <summary>True: LookToPoint(point) is safe. False: use LookToDirection(direction) once.</summary>
    internal static bool ShouldTrack(Vector3 from, Vector3 forward, Vector3 point, out Vector3 direction)
    {
        var flat = point - from;
        flat.y = 0f;
        if (flat.sqrMagnitude >= MinTrackDistance * MinTrackDistance)
        {
            direction = flat.normalized;
            return true;
        }
        if (flat.sqrMagnitude > .2f * .2f)
        {
            var head = from + Vector3.up * HeadHeight;
            direction = (point - head).normalized;
            return false;
        }
        forward.y = 0f;
        direction = forward.sqrMagnitude > .01f ? forward.normalized : new Vector3(0f, 0f, 1f);
        return false;
    }

    internal static void Face(BotOwner bot, Vector3 point)
    {
        if (bot?.Steering == null) return;
        if (ShouldTrack(bot.Position, bot.LookDirection, point, out var direction)) bot.Steering.LookToPoint(point);
        else bot.Steering.LookToDirection(direction, TurnSpeed);
    }
}
#endif
