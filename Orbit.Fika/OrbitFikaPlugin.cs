using System.Collections.Generic;
using System;
using Random = UnityEngine.Random;
using BepInEx.Logging;
using Comfort.Common;
using EFT;
using EFT.InventoryLogic;
using Fika.Core.Modding;
using Fika.Core.Modding.Events;
using Fika.Core.Networking;
using Fika.Core.Networking.LiteNetLib;
using Orbit.Api;
using UnityEngine;

namespace Orbit.Fika;

/// <summary>
/// Optional ORBIT companion for Fika co-op: replicates Ghost Mode's simulated ghost-fight
/// gunfire to every player. The machine that owns the bots (host or headless) resolves the fights
/// and broadcasts one packet per fight; each client replays the burst through its own BetterAudio
/// with its own listener distance, so the whole party hears the off-screen action correctly
/// positioned and attenuated. DoorSyncBridge also reconciles ORBIT door states independently of
/// bot animations. Embedded in ORBIT.dll and loaded only when Fika is installed.
/// </summary>
public class OrbitFikaPlugin : IDisposable
{
    public const string PluginGuid = "com.chazut.orbit.fika";
    public const string PluginName = "ORBIT Fika Bridge";
#if SPT5
    public const string PluginVersion = "1.0.0"; // follows ORBIT (built into ORBIT.dll since ORBIT for SPT 5.0 1.0.0)
    public const string ReleaseVersion = "1.0.0";
#else
    public const string PluginVersion = "1.3.0";
    public const string ReleaseVersion = "1.3.0";
#endif
    private DoorSyncBridge _doors;
    private ScopeSyncBridge _scopes;
    private WorldSyncBridge _world;

    // Mirrors the limiter's own earshot gate, judged here against the LOCAL listener.
    private const float EarshotMeters = 1500f;

    private struct PendingShot
    {
        public string FightId, ProfileId;
        public float At;
        public Vector3 Pos;
        public WeaponSoundPlayer Sound;
        public int Rounds;
        public bool IsTail;
        public BetterSource LoopSource;
    }

    private static ManualLogSource _log;
    private static IFikaNetworkManager _network;
    private static IFikaNetworkManager _ghostFightReceiver;
    private static bool _isHost;
    private static readonly List<PendingShot> _pending = new();

    private bool _initialized;

    public void Initialize(ManualLogSource logger)
    {
        if (_initialized) return;
        _initialized = true;
        _log = logger;
        _scopes = new ScopeSyncBridge(logger);
        _world = new WorldSyncBridge(logger);
        _doors = new DoorSyncBridge(logger, _scopes, _world);
        FikaEventDispatcher.OnFikaEvent += OnFikaEvent;
        OrbitEvents.GhostFightSoundsResolved += OnGhostFightResolved;
        OrbitEvents.GhostFightSoundsStopped += OnGhostFightStopped;
        _log.LogInfo($"{PluginName} {ReleaseVersion} loaded");
    }

    // The typed unsubscribe helper in Fika 2.4.2 creates a new delegate during teardown.
    private static void OnFikaEvent(FikaEvent e)
    {
        if (e is FikaNetworkManagerCreatedEvent created) OnNetworkManagerCreated(created);
        else if (e is FikaNetworkManagerDestroyedEvent destroyed) OnNetworkManagerDestroyed(destroyed);
    }

    private static void OnNetworkManagerCreated(FikaNetworkManagerCreatedEvent e)
    {
        ResetNetwork();
        bool host = e.Manager is FikaServer;
        // Only clients replay received fights; the host already plays its own burst via the limiter.
        if (!host)
        {
            e.Manager.RegisterPacket<OrbitGhostFightPacket>(OnGhostFightPacket);
            _ghostFightReceiver = e.Manager;
        }
        _network = e.Manager;
        _isHost = host;
        _log.LogInfo($"{PluginName}: network manager ready (host={_isHost})");
    }

    private static void OnNetworkManagerDestroyed(FikaNetworkManagerDestroyedEvent e)
    {
        if (ReferenceEquals(_network, e.Manager)) ResetNetwork();
    }

    // ORBIT resolves ghost fights on the machine that owns the bots, so this only ever fires
    // where _isHost is true. Raised before the limiter's own earshot gate on purpose.
    private static void OnGhostFightResolved(OrbitEvents.GhostFightSounds fight)
    {
        if (_network == null || !_isHost) return;
        var packet = new OrbitGhostFightPacket
        {
            FightId = fight.FightId,
            PosA = fight.PosA,
            PosB = fight.PosB,
            ProfileA = fight.ProfileA,
            ProfileB = fight.ProfileB,
            Shots = fight.Shots,
            Duration = fight.Duration,
            Shooters = ToWire(fight.Shooters),
        };
        try
        {
            _network.SendData(ref packet, DeliveryMethod.ReliableOrdered, true);
        }
        catch
        {
            // Raid-teardown race: losing one burst is fine.
        }
    }

    private static void OnGhostFightPacket(OrbitGhostFightPacket packet)
    {
        if (packet.Shots < 0)
        {
            CancelShots(packet.FightId, string.IsNullOrEmpty(packet.ProfileA) ? null : packet.ProfileA);
            return;
        }
        var gameWorld = Singleton<GameWorld>.Instance;
        var listener = gameWorld?.MainPlayer;
        if (listener == null) return;

        var listenerPos = listener.Position;
        var distA = Vector3.Distance(listenerPos, packet.PosA);
        var distB = Vector3.Distance(listenerPos, packet.PosB);
        if (Mathf.Min(distA, distB) > EarshotMeters) return;

        // 2.1+ host: every member fires its own gun from its own spot, same shape as the limiter's
        // local playback (real fire mode and rates from the weapon in hands).
        if (packet.Shooters != null && packet.Shooters.Count > 0)
        {
            var queued = 0;
            var engagementDistance = Vector3.Distance(packet.PosA, packet.PosB);
            // Same per-side stagger as the host: sides are told apart by the nearer fight position.
            int shootersA = 0, shootersB = 0;
            for (var i = 0; i < packet.Shooters.Count; i++)
            {
                if (OnSideA(packet, packet.Shooters[i].Position)) shootersA++; else shootersB++;
            }
            int indexA = 0, indexB = 0;
            for (var i = 0; i < packet.Shooters.Count; i++)
            {
                var shooter = packet.Shooters[i];
                var sideA = OnSideA(packet, shooter.Position);
                var (startOffset, pauseScale) = sideA
                    ? Orbit.Api.GhostShotScheduler.SideStagger(indexA++, shootersA)
                    : Orbit.Api.GhostShotScheduler.SideStagger(indexB++, shootersB);
                var sound = WeaponSoundFromProfile(gameWorld, shooter.ProfileId);
                if (sound == null) continue;
                var weapon = Orbit.Api.GhostWeaponProfile.From(WeaponFromProfile(gameWorld, shooter.ProfileId), sound, engagementDistance);
                QueueShooterShots(sound, weapon, shooter.Position, shooter.Shots, packet.Duration, startOffset, pauseScale,
                    packet.FightId, shooter.ProfileId, shooter.ShotTimes);
                queued++;
            }
            if (queued == 0)
            {
                _log.LogInfo($"{PluginName}: ghost fight received but no weapon sound player resolved, burst dropped");
                return;
            }
            _log.LogInfo($"{PluginName}: replaying ghost fight, {packet.Shots} shots from {queued} shooter(s) over {packet.Duration:F1}s at {Mathf.Min(distA, distB):F0}m");
            return;
        }

        // Pre-2.1 host: one weapon per side, generic rates.
        var soundA = WeaponSoundFromProfile(gameWorld, packet.ProfileA);
        var soundB = WeaponSoundFromProfile(gameWorld, packet.ProfileB);
        if (soundA == null && soundB == null)
        {
            _log.LogInfo($"{PluginName}: ghost fight received but no weapon sound player resolved, burst dropped");
            return;
        }

        _log.LogInfo($"{PluginName}: replaying ghost fight, {packet.Shots} shots over {packet.Duration:F1}s at {Mathf.Min(distA, distB):F0}m");
        var budgetA = packet.Shots / 2;
        var budgetB = packet.Shots - budgetA;
        if (soundA == null) { budgetB = packet.Shots; budgetA = 0; }
        if (soundB == null) { budgetA = packet.Shots; budgetB = 0; }
        if (soundA != null) QueueShooterShots(soundA, Orbit.Api.GhostWeaponProfile.Default(soundA.IsAutoWeapon), packet.PosA, budgetA, packet.Duration, profileId: packet.ProfileA);
        if (soundB != null) QueueShooterShots(soundB, Orbit.Api.GhostWeaponProfile.Default(soundB.IsAutoWeapon), packet.PosB, budgetB, packet.Duration, profileId: packet.ProfileB);
    }

    private static List<OrbitGhostShooter> ToWire(List<OrbitEvents.GhostShooter> shooters)
    {
        var wire = new List<OrbitGhostShooter>(shooters?.Count ?? 0);
        if (shooters == null) return wire;
        for (var i = 0; i < shooters.Count; i++)
            wire.Add(new OrbitGhostShooter { ProfileId = shooters[i].ProfileId, Position = shooters[i].Position, Shots = shooters[i].Shots, ShotTimes = shooters[i].ShotTimes });
        return wire;
    }

    private static bool OnSideA(OrbitGhostFightPacket packet, Vector3 position)
        => (position - packet.PosA).sqrMagnitude <= (position - packet.PosB).sqrMagnitude;

    private static void QueueShooterShots(WeaponSoundPlayer sound, Orbit.Api.GhostWeaponProfile weapon, Vector3 pos, int budget, float duration, float startOffset = 0f, float pauseScale = 1f,
        string fightId = null, string profileId = null, List<float> shotTimes = null)
    {
        if (sound == null || budget <= 0) return;
        var times = shotTimes ?? Orbit.Api.GhostShotScheduler.Schedule(weapon, budget, duration, startOffset, pauseScale);
        // One entry per trigger pull: an automatic weapon's Body clip is a 16-round loop (GhostShotPlayback).
        var pulls = Orbit.Api.GhostShotPlayback.GroupTriggerPulls(times, weapon, sound.IsAutoWeapon);
        for (var i = 0; i < pulls.Count; i++)
        {
            _pending.Add(new PendingShot
            {
                FightId = fightId, ProfileId = profileId,
                At = Time.time + pulls[i].At,
                Pos = pos + new Vector3(Random.Range(-1.5f, 1.5f), 0f, Random.Range(-1.5f, 1.5f)),
                Sound = sound,
                Rounds = pulls[i].Rounds,
            });
        }
    }

    private static Weapon WeaponFromProfile(GameWorld gameWorld, string profileId)
    {
        try
        {
            return string.IsNullOrEmpty(profileId)
                ? null
#if SPT5
                : gameWorld.GetAlivePlayerByProfileID(profileId)?.HandsController?.Item?.TryCast<Weapon>();
#else
                : gameWorld.GetAlivePlayerByProfileID(profileId)?.HandsController?.Item as Weapon;
#endif
        }
        catch
        {
            return null;
        }
#if SPT5
    }

    // SPT 5.0 port: 4.1's GameWorld.GetAlivePlayerBridgeByProfileID is gone: find the player, then its bridge by raid id.
    private static IObserverToPlayerBridge AliveBridge(GameWorld world, string profileId)
    {
        var player = world?.GetAlivePlayerByProfileID(profileId);
        return player == null ? null : world.GetAlivePlayerBridgeByRaidID(player.PlayerId);
#endif
    }

    private static WeaponSoundPlayer WeaponSoundFromProfile(GameWorld gameWorld, string profileId)
    {
        try
        {
            return string.IsNullOrEmpty(profileId)
                ? null
#if SPT5
                : AliveBridge(gameWorld, profileId)?.WeaponSoundPlayer;
#else
                : gameWorld.GetAlivePlayerBridgeByProfileID(profileId)?.WeaponSoundPlayer;
#endif
        }
        catch
        {
            return null;
        }
    }

    public void Update()
    {
        _doors?.Tick();
        _scopes?.Tick();
        _world?.Tick();
        if (_pending.Count == 0) return;

        var gameWorld = Singleton<GameWorld>.Instance;
        var audio = Singleton<BetterAudio>.Instance;
        if (gameWorld?.MainPlayer == null || audio == null)
        {
            ClearShots();
            return;
        }

        var listenerPos = gameWorld.MainPlayer.Position;
        for (var i = _pending.Count - 1; i >= 0; i--)
        {
            var shot = _pending[i];
            if (Time.time < shot.At) continue;
            _pending.RemoveAt(i);
            try
            {
                var listenerDist = Vector3.Distance(listenerPos, shot.Pos);
                if (shot.IsTail)
                {
                    Orbit.Api.GhostShotPlayback.PlayTail(audio, shot.Sound, shot.LoopSource, shot.Pos, listenerDist);
                    continue;
                }
                // Observed Fika bodies are normally awake locally, even while the host simulates
                // them. Only death/despawn is decided here; the host sends wake/fight cancellation.
                if (gameWorld.GetAlivePlayerByProfileID(shot.ProfileId)?.HealthController?.IsAlive != true) continue;
                var source = Orbit.Api.GhostShotPlayback.Play(audio, shot.Sound, shot.Pos, listenerDist, Mathf.Max(1, shot.Rounds), out var tailDelay);
                if (source != null && tailDelay > 0f)
                {
                    _pending.Add(new PendingShot
                    {
                        At = Time.time + tailDelay, Pos = shot.Pos, Sound = shot.Sound, IsTail = true, LoopSource = source,
                        FightId = shot.FightId, ProfileId = shot.ProfileId,
                    });
                }
            }
            catch
            {
                // Despawned weapon mid-burst, drop the shot.
            }
        }
    }

    public void Dispose()
    {
        if (!_initialized) return;
        _initialized = false;
        FikaEventDispatcher.OnFikaEvent -= OnFikaEvent;
        OrbitEvents.GhostFightSoundsResolved -= OnGhostFightResolved;
        OrbitEvents.GhostFightSoundsStopped -= OnGhostFightStopped;
        try { _doors?.Dispose(); }
        finally
        {
            _doors = null;
            try { _scopes?.Dispose(); }
            finally
            {
                _scopes = null;
                try { _world?.Dispose(); }
                finally { _world = null; ResetNetwork(); }
            }
        }
    }

    private static void ResetNetwork()
    {
        _network = null;
        _isHost = false;
        ClearShots();
        FikaPatchCleanup.Unregister<OrbitGhostFightPacket>(ref _ghostFightReceiver, _log);
    }

    private static void OnGhostFightStopped(OrbitEvents.GhostFightSoundStop stop)
    {
        if (_network == null || !_isHost) return;
        // Start and stop share one ordered channel, so a delayed start cannot undo a cancellation.
        var packet = new OrbitGhostFightPacket { FightId = stop.FightId, ProfileA = stop.ProfileId, Shots = -1 };
        try { _network.SendData(ref packet, DeliveryMethod.ReliableOrdered, true); }
        catch { /* Raid teardown. */ }
    }

    private static void CancelShots(string fightId, string profileId)
    {
        if (string.IsNullOrEmpty(fightId)) return;
        for (var i = _pending.Count - 1; i >= 0; i--)
        {
            var shot = _pending[i];
            if (shot.FightId != fightId || profileId != null && shot.ProfileId != profileId) continue;
            if (shot.IsTail)
                try { shot.LoopSource?.Stop(0.02f); } catch { }
            _pending.RemoveAt(i);
        }
    }

    private static void ClearShots()
    {
        foreach (var shot in _pending)
            if (shot.IsTail)
                try { shot.LoopSource?.Stop(0.02f); } catch { }
        _pending.Clear();
    }
}
