using EFT;
using UnityEngine;

namespace Orbit.Systems;

// Capture before enabling the body: native activation can replace the Ghost transform
// before the landing guard gets to read it. Keep diagnostics at the actual offending stage.
internal readonly struct GhostWakePose
{
    private readonly Player _player;
    private readonly Vector3 _position;
    private readonly Quaternion _rotation;

    internal GhostWakePose(Player player)
    {
        _player = player;
        _position = player.Position;
        _rotation = player.Transform.rotation;
    }

#if SPT5
    // The steering's own facing is stale after a ghost spell: the first turn after waking went the long way round
    // (a 353 deg spin in 0.6 s to a heading 7 deg off, 2026-12-16 Reserve). Point it at the facing the body
    // shows now, at once, so the next turn starts from there at its normal speed.
    internal void SyncSteering(BotOwner bot)
    {
        var forward = _player.Transform.rotation * Vector3.forward;
        forward.y = 0f;
        if (bot?.Steering == null || forward.sqrMagnitude < .01f) return;
        bot.Steering.LookToDirection(forward.normalized, 100000f);
    }

#endif
    internal void RestoreIfMoved(string stage)
    {
        var current = _player.Position;
        if (!BotGroundPlacement.Finite(_position)) return;
        var distance = Vector3.Distance(current, _position);
        if (BotGroundPlacement.Finite(current) && distance <= .25f) return;
        if (!BotGroundPlacement.TryResolve(_player, _position, out var landing, out var reason))
        {
            Log.Warning($"GHOST WAKE POSITION: {_player.Profile.Nickname} stage={stage} unsafe restore rejected at={_position} reason={reason}");
            return;
        }
        _player.Teleport(landing);
        _player.Transform.rotation = _rotation;
        Log.Info($"GHOST WAKE POSITION: {_player.Profile.Nickname} stage={stage} before={_position} after={current} restored={_player.Position} displacement={distance:F2}m");
    }
}
