using EFT;
using Orbit.Navigation;
using UnityEngine;
using UnityEngine.AI;

namespace Orbit.Systems;

/// <summary>
/// The verified last resort for a body the soft-stuck ladder (vault, jump) cannot free: it stands still
/// (<see cref="StillMetres"/> for <see cref="StillSeconds"/>) after its jump attempt. It is put on ground at most
/// <see cref="MaxMetres"/> away that the body can stand on and reach: a NavMesh point within <see cref="SampleMetres"/>
/// of a ring candidate on the body's own level, a floor and capsule clearance certified by
/// <see cref="BotGroundPlacement.TryResolve"/>, no other body there and nothing of the body's collision layers on the
/// lines from the body to it. Rings (1.4, 1.1, 0.8 m, farthest first) start toward where the bot wanted to go and
/// alternate to either side. At most one try per bot per <see cref="CooldownSeconds"/>. Main thread only; a few
/// synchronous queries per candidate, run once per cooldown.
/// </summary>
internal static class StuckEscape
{
    internal const float StillSeconds = 1.5f;
    internal const float StillMetres = 0.05f;
    internal const float CooldownSeconds = 30f;
    internal const float MaxMetres = 1.5f;
    internal const int MaxTries = 3;
    internal const float VerifySeconds = 0.5f;
    internal const float VerifyStaleSeconds = 3f;
    internal const float UndoneMetres = 0.3f;
    private const float MinMetres = 0.3f;
    private const float SampleMetres = 0.25f;
    private const float LevelMetres = 0.4f;
    private const int Angles = 12;
    private static readonly float[] Radii = { 1.4f, 1.1f, 0.8f };
    private static readonly float[] ClearanceHeights = { 0.35f, 1f, 1.5f };

    /// <summary>
    /// The first acceptable landing, farthest ring first. <paramref name="surface"/> is the NavMesh point and
    /// <paramref name="landing"/> the certified standing position there.
    /// </summary>
    /// <param name="toward">Where the bot wanted to go; the first candidate of each ring lies in that direction.</param>
    internal static bool TryChoose(BotOwner bot, Vector3 toward, out Vector3 surface, out Vector3 landing)
    {
        surface = landing = default;
        var player = bot?.GetPlayer;
        var context = player?.MovementContext;
        if (context == null || context.GroundMask == 0 || !BotGroundPlacement.Finite(player.Position)) return false;
        var body = player.Position;
        var heading = 0f;
        var flat = toward - body;
        if (BotGroundPlacement.Finite(toward) && flat.x * flat.x + flat.z * flat.z > 0.0001f) heading = Mathf.Atan2(flat.z, flat.x);
        foreach (var radius in Radii)
        {
            for (var i = 0; i < Angles; i++)
            {
                var angle = heading + ((i & 1) == 0 ? 1 : -1) * ((i + 1) / 2) * (2f * Mathf.PI / Angles);
                var candidate = body + new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius);
                if (!Accepts(bot, player, body, candidate, out var mesh, out var floor)) continue;
                surface = mesh;
                landing = floor;
                return true;
            }
        }
        return false;
    }

    private static bool Accepts(BotOwner bot, Player player, Vector3 body, Vector3 candidate, out Vector3 mesh, out Vector3 landing)
    {
        mesh = landing = default;
        if (!NavMesh.SamplePosition(candidate, out var hit, SampleMetres, NavMesh.AllAreas)) return false;
        var point = hit.position;
        if (!BotGroundPlacement.Finite(point) || Mathf.Abs(point.y - body.y) > LevelMetres
            || BotLandingGuard.IsRejected(bot, point) || DangerZones.IsInside(point)) return false;
        if (!BotGroundPlacement.TryResolve(player, point, out var floor, out _)
            || Mathf.Abs(floor.y - body.y) > LevelMetres) return false;
        var distance = Vector3.Distance(body, floor);
        if (distance > MaxMetres || distance < MinMetres || !BotLandingGuard.ClearOfOtherBodies(bot, floor)) return false;
        var mask = player.MovementContext.GroundMask;
        foreach (var height in ClearanceHeights)
        {
            var lift = Vector3.up * height;
            if (Physics.Linecast(body + lift, floor + lift, mask, QueryTriggerInteraction.Ignore)) return false;
        }
        mesh = point;
        landing = floor;
        return true;
    }
}
