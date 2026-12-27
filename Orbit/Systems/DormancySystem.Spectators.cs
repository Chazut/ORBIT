using System;
using Orbit.Helpers;
using UnityEngine;

namespace Orbit.Systems;

public partial class DormancySystem
{
    private GhostSpectatorPlayers _spectatorPlayers;
    private float _nextSpectatorPoll;
    private float _spectatorEmptySince = -1f;
    private bool _spectatorObservedHuman, _spectatorSuspended;
    private int _spectatorWakeErrors;

    // A spectator can wake dozens of bodies at once. Stop simulated fights
    // immediately but spread the native reactivations over consecutive ticks.
    private const int SpectatorWakeBatch = 2;
    private bool _spectatorBacklog;

    private bool UpdateSpectatorMode()
    {
        if (!_cfg.WakeForSpectators) return false;
        if (Time.time < _nextSpectatorPoll)
        {
            if (_spectatorSuspended && _spectatorBacklog) WakeSpectatorBatch();
            return _spectatorSuspended;
        }
        _nextSpectatorPoll = Time.time + 0.5f;
        _spectatorPlayers ??= new GhostSpectatorPlayers();
        if (!_spectatorPlayers.TryRead(_gameWorld, out var observed, out var active))
        {
            _spectatorEmptySince = -1f;
            return _spectatorSuspended;
        }
        _spectatorObservedHuman |= observed;
        if (active)
        {
            _spectatorEmptySince = -1f;
            if (_spectatorSuspended)
                Log.Info("GHOST SPECTATOR: human player active again, Ghost Mode resumed");
            _spectatorSuspended = _spectatorBacklog = false;
            return false;
        }
        // Never wake the map while the host is still waiting for its first player to load.
        if (!_spectatorObservedHuman) return false;
        if (_spectatorEmptySince < 0f) _spectatorEmptySince = Time.time;
        if (Time.time - _spectatorEmptySince < 1f) return _spectatorSuspended;
        if (!_spectatorSuspended)
        {
            _spectatorSuspended = true;
            for (var i = 0; i < _activeFights.Count; i++)
            {
                var fight = _activeFights[i];
                try { ReleaseFightPins(fight); }
                catch (Exception e)
                {
                    // A vanished native body must not leave the other squad waiting on this fight.
                    if (fight.Winner.Squad != null) fight.Winner.Squad.GhostFightUntil = -999f;
                    if (fight.Loser.Squad != null) fight.Loser.Squad.GhostFightUntil = -999f;
                    ReportSpectatorWakeError(e);
                }
            }
            _activeFights.Clear();
            _unitFightingUntil.Clear();
            _pendingShots.Clear();
            _noises.Clear();
            Log.Info($"GHOST SPECTATOR: no active human players, Ghost Mode suspended; waking {_dormantAgents.Count} ORBIT and {_vanillaDormant.Count} native bots");
        }
        WakeSpectatorBatch();
        return true;
    }

    private void WakeSpectatorBatch()
    {
        int remaining = SpectatorWakeBatch;
        _spectatorBacklog = false;
        for (var i = _dormantAgents.Count - 1; i >= 0; i--)
        {
            if (remaining == 0) { _spectatorBacklog = true; return; }
            var agent = _dormantAgents[i];
            try { WakeAgentWithReason(agent, new(GhostWakeCause.Spectator, "no active human players")); }
            catch (Exception e) { ReportSpectatorWakeError(e); }
            // Landing guards may defer a wake. They must not block other sleepers.
            if (!agent.IsDormant) remaining--;
        }
        _nativeMoveScratch.Clear();
        _nativeMoveScratch.AddRange(_vanillaDormant);
        for (var i = 0; i < _nativeMoveScratch.Count; i++)
        {
            if (remaining == 0) { _spectatorBacklog = true; return; }
            try { if (WakeVanillaBotWithReason(_nativeMoveScratch[i], new(GhostWakeCause.Spectator, "no active human players"))) remaining--; }
            catch (Exception e) { ReportSpectatorWakeError(e); }
        }
    }

    private void ReportSpectatorWakeError(Exception e)
    {
        _spectatorWakeErrors++;
        if (_spectatorWakeErrors <= 5 || _spectatorWakeErrors % 100 == 0)
            Log.Warning($"GHOST SPECTATOR: wake failed (#{_spectatorWakeErrors}): {e.Message}");
    }
}
