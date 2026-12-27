using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Comfort.Common;
using EFT;
using EFT.CameraControl;
using EFT.InventoryLogic;
using Orbit.Api;
using Orbit.Brain;
using Orbit.Core;
using Orbit.Entities;
using Orbit.Helpers;
using Orbit.Looting;
using Orbit.Navigation;
using Orbit.Sain;
using UnityEngine;

namespace Orbit.Systems;

/// <summary>
/// Ghost Mode, the built-in AI limiter. Sleeps the BODY of far-away squads, not their brain: all ORBIT logic
/// (dispatch, strategies, timers) lives outside the bot's GameObject, so <c>SetActive(false)</c> kills the
/// per-bot BSG/SAIN cost while the squad keeps thinking and (via MovementSystem's ghost follower) keeps
/// moving along its planned routes. Neither AILimit nor Questing Bots can do this: their own logic runs on
/// the bot's GameObject and freezes with it.
///
/// Sleep/wake recipe proven by Questing Bots: sleep = DecisionQueue.Clear + GoalEnemy=null +
/// PatrollingData.Pause + SetActive(false); wake = SetActive(true) + Unpause + PostActivate (mandatory:
/// deactivation leaves BotState=NonActive and PostActivate re-enters the activation pipeline). Awake bots
/// are kept from raycasting sleepers by <see cref="Orbit.Patches.DormantVisionPatch"/>.
///
/// ORBIT squads sleep atomically, polled at 2 Hz, with TWO kinds of hysteresis learned from the test
/// raids:
///  - spatial: sleep beyond SleepDistance from every human, wake within WakeDistance;
///  - temporal: wake reasons set a short transition delay or a full recovery window for damage,
///    targeting, real fights and native fallbacks; independent health/combat checks still apply,
///    and a freshly-slept squad ignores the awake-bot trigger for SleepGraceSeconds (kills the 2 Hz
///    ping-pong pairs without muting encounter wakes: an active bot crossing a dormant squad MUST wake
///    it, that is where scav kills come from).
///
/// Disallowing Ghost for any member keeps its entire group awake, independent of AI ownership.
/// Among the permitted types, every type except PMC and PlayerScav
/// has a "default dormant" toggle (scavs, Goons, bosses+followers, cultists, raiders/rogues, bloodhounds,
/// others — all ON by default). A toggled type sleeps from a tight ring and never takes a population-floor
/// slot; ORBIT-driven members ghost-walk their routes while supported native members follow their own paths (per
/// BSG BotsGroup, so a boss never sleeps apart from its followers). Toggle OFF = ORBIT bots of that type
/// fall back to the standard PMC-like rules, vanilla bots of that type are left untouched. The floor only
/// counts standard-policy bots and self-caps to half of them, so small-population maps still sleep. Bots
/// whose HP dropped recently never sleep (bleeds tick on inactive bodies and a sleeper cannot heal).
/// Corpses can never go dormant, and OnAgentRemoved re-activates a dormant body just in case.
/// </summary>
public partial class DormancySystem
{
    private const float PollIntervalSeconds = 0.5f;
    // Extract-bound squads keep ghosting toward the exfil and only wake this close to it: the
    // walk stays free, only the trigger interaction runs on the real AI.
    private const float ExtractWakeDistance = 50f;
    private const float ExtractWakeDistanceSqr = ExtractWakeDistance * ExtractWakeDistance;
    private const float SleepGraceSeconds = 15f;
    private const float HpStableSeconds = 15f;
    // A far, out-of-combat bot whose HP keeps dropping gets a simulated patch-up at most this often.
    private const float GhostPatchUpCooldownSeconds = 30f;
    // Dormant bots' brain tick (BigBrain layer sweep + active action) runs on one frame out of this many.
    public const int DormantBrainTickDivisor = 6;

    // Ghost skirmishes: a hostile DORMANT unit detects another when it comes inside its REACH: a base
    // engagement range scaled by the best optic magnification among its members (a sniper ghost spots
    // and duels at range, a shotgun scav only brawls), with a line-of-sight check between the closest
    // members so hills and buildings block detection. Contact chance falls with distance (point-blank
    // encounters almost always fight, edge-of-reach spotting usually stays a near miss), and the fight
    // resolution weighs each side's reach against the actual distance: the scoped side dominates far
    // duels and gets swarmed up close. Casualties go through the real death pipeline (lootable corpses).
    private const float SkirmishBaseDetectRange = 60f;
    private const float SkirmishReachCap = 400f;
    private const float SkirmishPairCooldownSeconds = 180f;
    private const float SkirmishChanceClose = 0.85f;
    private const float SkirmishChanceFar = 0.25f;
    // Under this distance two hostile units ALWAYS make contact (raid 8: two ghosts crossed at arm's
    // length on a 54% roll and walked on). A failed roll beyond it only burns a short cooldown,
    // not the full pair cooldown, so units travelling together re-roll within seconds, not minutes.
    private const float SkirmishGuaranteedContactRange = GhostContactHistory.GuaranteedRange;
    private const float GhostHealDelaySeconds = 30f;  // wounded sleepers wait this long before self-patching
    private const float GhostHealPerSecond = 1.2f;    // ~70 HP/min once patching starts

    // Scoped wake (Adaptive Bot Culling's optic-FOV insight): while the player aims through an optic,
    // the wake ring stretches forward with the optic's magnification (derived from its camera FOV, so
    // any modded scope works), inside a cone WIDER than the scope view so bots wake while the player
    // sweeps toward them, never at the reticle (dormant bodies are not rendered, so a reticle-timed
    // wake would be visible pop-in). Terrain/buildings between camera and bot keep it asleep.
    private const float ScopedWakeConeMarginDeg = 15f;

    // Profile ids of currently-dormant bots (ORBIT and vanilla), static so the vision patch can do a
    // set hit per CheckLookEnemy call. Cleared at raid start (ctor) and raid end (OrbitDisposePatch).
    private static readonly HashSet<string> DormantProfileIds = new();

    public static bool IsDormantProfile(string profileId)
        => profileId != null && DormantProfileIds.Count > 0 && DormantProfileIds.Contains(profileId);

    /// <summary>Read by MovementSystem's dormant branch: OFF = sleepers hold position instead of ghost-walking.</summary>
    public static bool GhostMovementEnabled { get; private set; }

    /// <summary>Incremented by DormantVisionPatch each time an awake bot's CheckLookEnemy was blocked on
    /// a sleeper. Read + reset by the 30s summary line — proves the vision shield actually fires.</summary>
    public static long VisionBlocks;

    /// <summary>Brain agents (AICoreAgent) of dormant bots, consulted by DormantBrainThrottlePatch on
    /// every brain tick. Static because the patch is static; there is one dormancy system per raid.</summary>
    private static readonly HashSet<object> _throttledBrainAgents = new();

    /// <summary>Brain ticks skipped on dormant bots since the last summary line.</summary>
    public static long BrainTicksSkipped;

    /// <summary>True when this brain tick belongs to a dormant bot and lands on a skipped frame. Ticks are
    /// staggered per agent so the ones that do run spread across frames instead of bunching up.</summary>
    public static bool ShouldSkipBrainTick(object agent)
    {
        if (agent == null || _throttledBrainAgents.Count == 0 || !_throttledBrainAgents.Contains(agent)) return false;
        var phase = (RuntimeHelpers.GetHashCode(agent) & 0x7fffffff) % DormantBrainTickDivisor;
        if ((Time.frameCount + phase) % DormantBrainTickDivisor == 0) return false;
        BrainTicksSkipped++;
        return true;
    }

    private static void ThrottleBrain(BotOwner bot)
    {
        var agent = bot?.Brain?.Agent;
        if (agent != null) _throttledBrainAgents.Add(agent);
    }

    private static void UnthrottleBrain(BotOwner bot)
    {
        var agent = bot?.Brain?.Agent;
        if (agent != null) _throttledBrainAgents.Remove(agent);
    }

    public static void ClearStatics()
    {
        AwakeVisionDiagnostics.Clear();
        GhostWeaponVisuals.Clear();
        NativeGhostSystem.Clear();
        BotLandingGuard.Clear();
        SpawnDeathDiagnostics.Clear();
        Api.OrbitTelemetry.ClearGhostFights();
        DormantProfileIds.Clear();
        _throttledBrainAgents.Clear();
        GhostMovementEnabled = false;
        VisionBlocks = 0;
        BrainTicksSkipped = 0;
    }

    private readonly MovementSystem _movementSystem;
    private readonly DoorSystem _doorSystem;
    private readonly BotRoster _botRoster;
    private readonly NativeGhostSystem _nativeGhosts;
    private readonly GameWorld _gameWorld;
    private readonly TimePacing _pollPacing = new(PollIntervalSeconds);

    private enum GhostFightsMode { Simulated, Real, Off }

    private readonly bool _enabled;
    private readonly GhostFightsMode _fightsMode;
    private readonly float _skirmishCooldown;
    private readonly float _contactChanceMul;
    private readonly float _lethality;
    private readonly bool _scopedWakeEnabled;
    private readonly float _scopedWakeMax;
    private readonly ServerConfig.GhostModeSection _cfg;
    private readonly int _minAwakeBots;
    private readonly float _sleepDistanceSqr;
    private readonly float _scavSleepDistanceSqr;
    private readonly float _wakeDistanceSqr;
    private readonly float _hostileWakeDistanceSqr;

    private readonly List<Agent> _dormantAgents = new();
    // Poll scratch buffers, reused to stay allocation-free at 2 Hz.
    private readonly List<Vector3> _humanPositions = new();
    private readonly Dictionary<string, Player> _targetedBy = new();
    private readonly List<Squad> _sleepCandidates = new();
    private readonly List<Squad> _wakeQueue = new();
    private readonly List<GhostWakeReason> _wakeReasons = new();

    // Vanilla (non-ORBIT) sleeper state, keyed per bot. Groups are evaluated per BSG BotsGroup so a boss
    // and its followers sleep and wake together.
    private readonly HashSet<BotOwner> _vanillaDormant = new();
    private readonly List<BotOwner> _nativeMoveScratch = new();
    private readonly Dictionary<BotOwner, float> _vanillaHpBaseline = new();
    private readonly Dictionary<BotOwner, float> _vanillaLastHp = new();
    private readonly Dictionary<BotOwner, float> _vanillaHpDropAt = new();
    private readonly Dictionary<object, float> _vanillaSleepAllowedAt = new();
    private readonly Dictionary<object, float> _vanillaGroupSleptAt = new();
    private readonly Dictionary<object, List<BotOwner>> _vanillaGroups = new();

    // Per-poll scoped-wake state (see the scoped-wake notes above). One source per aiming human:
    // the local camera when an optic renders, plus every remote human whose replicated state says
    // ADS with a magnified optic mounted (covers Fika clients and headless, where there is no camera).
    private struct ScopeSource
    {
        public Vector3 Pos;
        public Vector3 Fwd;
        public float DistSqr;
        public float ConeCos;
    }

    private readonly List<ScopeSource> _scopeSources = new();
    private float _unscopedFovDeg = 65f;

    // Equipment perception refreshes while asleep too, including optics looted by Ghosts.
    private readonly Dictionary<BotOwner, (float mag, float at)> _opticCache = new();

    // Weapon effective-kill-range cache per player (skirmish casualties). Same 60s TTL rationale.
    private readonly Dictionary<Player, (float range, float at)> _killRangeCache = new();
    // Night equipment is checked every five seconds, independently of weather sampling.
    private readonly Dictionary<BotOwner, (bool has, float at)> _nightVisionCache = new();
    // Darkness of the current skirmish poll, 0 (day / lit interior) to 1 (full night).
    private float _darkness;

    // Simulated-fight gunfire: shots queued at resolution time and played over the following seconds
    // through BetterAudio's own sources (the fighters' bodies stay inactive — we only read their
    // weapons' sound banks), so the player hears WHERE the off-screen activity is and can go look.
    private struct PendingShot
    {
        public string FightId, ProfileId;
        public float At;
        public Vector3 Pos;
        public WeaponSoundPlayer Sound;
        public int Rounds;            // rounds of this trigger pull (automatic weapons loop their Body clip)
        public bool IsTail;           // end of an automatic pull: cut the loop, play the Tail bank
        public BetterSource LoopSource;
    }

    private readonly List<PendingShot> _pendingShots = new();

    // Ghost-skirmish bookkeeping. Pair keys are ordered profile-id pairs (squad ids are recycled).
    private readonly GhostContactHistory _ghostContacts = new();

    // A resolved skirmish plays out over a WINDOW instead of an instant: both squads hold position,
    // the gunfire spans the whole window, casualties drop mid-window and the survivors' wear lands at
    // the end. Duration scales with how contested the fight is and with distance.
    private sealed class ActiveGhostFight
    {
        public string AudioId;
        public readonly HashSet<string> AudioShooters = new();
        public GhostUnit Winner;
        public GhostUnit Loser;
        public float EndsAt;
        public float WinnerWoundChance;
        public float LoserWoundChance;
        public float WinnerWound;
        public float LoserWound;
        public readonly List<float> WinnerKillAts = new();
        public readonly List<float> LoserKillAts = new();
    }

    private readonly List<ActiveGhostFight> _activeFights = new();
    private readonly Dictionary<string, float> _unitFightingUntil = new(); // vanilla units have no Squad field
    private readonly List<GhostUnit> _ghostUnits = new();

    private sealed class GhostUnit
    {
        public string Key;
        public string Label;
        public bool IsSavage;
        public float Reach;
        public float SniperReach; // horizontal detection only; ordinary combat reach stays unchanged
        public float KillRange; // best member weapon's effective kill distance (bEffDist, buckshot capped)
        public bool NightCapable; // at least one member sees in the dark (NVG, thermal goggles, thermal / NV scope)
        public Squad Squad;          // ORBIT units
        public object VanillaKey;    // vanilla units
        public readonly List<Agent> Agents = new();        // ORBIT members (empty for vanilla units)
        public readonly List<BotOwner> VanillaBots = new(); // vanilla members (empty for ORBIT units)
        // Capture installed campers before combat releases their camp orders. Only these members
        // can bypass sight while this fight runs; dormancy and distance are checked live.
        public HashSet<BotOwner> ExtractCampers;
        public int Count => Agents.Count + VanillaBots.Count;
    }

    // 30s summary window counters — the single-raid verification surface. "farBlocked" counts are
    // poll-squad units: a far-from-everyone squad that stays blocked racks one count per poll, so a
    // persistently-blocked squad shows up as a big number in exactly one bucket.
    private float _summaryWindowStart;
    private int _windowSleeps, _windowWakes;
    private int _wakeByHuman, _wakeByAwakeBot, _wakeByExtract, _wakeByTargeted, _wakeByDamage, _wakeByScope;
    private int _farBlockedCombat, _farBlockedCombatLayer, _farBlockedLoot, _farBlockedDoor, _farBlockedExtract, _farBlockedState;
    private int _farBlockedBleeding, _farBlockedCooldown, _farBlockedHealing, _farBlockedHands;
    private int _windowPatchUps;
    private int _windowShotsDropped;
    private readonly Dictionary<BotOwner, float> _vanillaPatchUpAt = new();
    private int _blockedProximity, _blockedFloor;
    private int _windowFights;
    private int _windowShotsPlayed;
    private int _lastAwakeStandard;

    public int DormantCount => _dormantAgents.Count;

    public DormancySystem(MovementSystem movementSystem, DoorSystem doorSystem, BotRoster botRoster)
    {
        _movementSystem = movementSystem;
        _doorSystem = doorSystem;
        _botRoster = botRoster;
        _gameWorld = Singleton<GameWorld>.Instance;

        // Config is read once per raid: ServerConfig is re-fetched in OrbitInitPatch right before this
        // system is constructed, so a web-UI Save applies on the next raid, and values never move mid-raid.
        var cfg = ServerConfig.GhostMode;
        _nativeGhosts = new NativeGhostSystem(doorSystem, MinSqrDistanceToHumans, cfg.WakeDistance);
        _cfg = cfg;
        _enabled = cfg.Enabled;
        _fightsMode = (cfg.GhostFightsMode ?? "simulated").ToLowerInvariant() switch
        {
            "real" => GhostFightsMode.Real,
            "off" => GhostFightsMode.Off,
            _ => GhostFightsMode.Simulated,
        };
        // Fight tuning: frequency scales the contact odds and the per-pair cooldown, lethality the
        // casualty rolls. Scoped wake can be turned off or range-capped independently of the wake ring.
        var freq = (cfg.GhostFightFrequency ?? "normal").ToLowerInvariant();
        _skirmishCooldown = SkirmishPairCooldownSeconds * (freq == "rare" ? 2f : freq == "frequent" ? 0.5f : 1f);
        _contactChanceMul = freq == "rare" ? 0.6f : freq == "frequent" ? 1.5f : 1f;
        _lethality = Mathf.Clamp(cfg.GhostFightLethality, 0.5f, 2f);
        _scopedWakeEnabled = cfg.ScopedWake;
        _hearingEnabled = cfg.Enabled && cfg.GhostHearing;
        _hearingVeryAggressive = Mathf.Clamp(cfg.GhostHearingVeryAggressivePct, 0, 100) / 100f;
        _hearingAggressive = Mathf.Clamp(cfg.GhostHearingAggressivePct, 0, 100) / 100f;
        _hearingAverage = Mathf.Clamp(cfg.GhostHearingAveragePct, 0, 100) / 100f;
        _hearingCautious = Mathf.Clamp(cfg.GhostHearingCautiousPct, 0, 100) / 100f;
        _hearingTimmy = Mathf.Clamp(cfg.GhostHearingTimmyPct, 0, 100) / 100f;
        _hearingPlayerScav = Mathf.Clamp(cfg.GhostHearingPlayerScavPct, 0, 100) / 100f;
        if (_hearingEnabled)
        {
            Log.Always($"Ghost hearing chances: veryAggressive={_hearingVeryAggressive:P0} aggressive={_hearingAggressive:P0} average={_hearingAverage:P0} cautious={_hearingCautious:P0} timmy={_hearingTimmy:P0} playerScav={_hearingPlayerScav:P0}");
            var players = HearingRanges(GhostHearingCategory.Pmc);
            var vanilla = HearingRanges(GhostHearingCategory.Scav);
            var factions = HearingRanges(GhostHearingCategory.Isb);
            Log.Always($"Ghost hearing ranges: players={players.Loud:F0}/{players.Suppressed:F0}m vanilla={vanilla.Loud:F0}/{vanilla.Suppressed:F0}m factions={factions.Loud:F0}/{factions.Suppressed:F0}m (unsuppressed/suppressed)");
            Log.Always($"Ghost hearing rules: minShots={NoiseMinRealShots} cooldown={NoiseReactionCooldownSeconds:F0}s memory={NoiseLingerSeconds:F0}s cluster={NoiseClusterRadius:F0}m");
        }
        _scopedWakeMax = Mathf.Clamp(cfg.ScopedWakeMaxDistance, 100f, 1500f);
        // FullSleep (default): no population floor — far from every human, the whole map may sleep.
        _minAwakeBots = cfg.FullSleep ? 0 : Mathf.Max(0, cfg.MinAwakeBots);
        var sleepDist = Mathf.Max(cfg.SleepDistance, cfg.WakeDistance); // sleep must be the outer ring
        _sleepDistanceSqr = sleepDist * sleepDist;
        // Bot scavs and vanilla bots are default-dormant citizens: they sleep from a much tighter ring
        // (just enough margin above the wake ring to keep the spatial hysteresis).
        var scavSleepDist = Mathf.Max(cfg.WakeDistance * 1.1f, cfg.WakeDistance + 15f);
        _scavSleepDistanceSqr = scavSleepDist * scavSleepDist;
        _wakeDistanceSqr = cfg.WakeDistance * cfg.WakeDistance;
        _hostileWakeDistanceSqr = cfg.HostileWakeDistance * cfg.HostileWakeDistance;

        ClearStatics();
        GhostMovementEnabled = cfg.GhostMovement;
        _summaryWindowStart = Time.time;

        if (_enabled && !AllTypesAllowed)
        {
            var awakeTypes = new List<string>();
            foreach (var pair in cfg.AllowGhostByType)
                if (!pair.Value) awakeTypes.Add(pair.Key);
            Log.Always($"Ghost Mode always awake types=[{string.Join(",", awakeTypes)}]");
        }

        if (_enabled)
            Log.Always($"Ghost encounters: mode={(string.Equals(cfg.GhostAwakeBehavior, "wake_ghost", System.StringComparison.OrdinalIgnoreCase) ? "wake_ghost" : "sleep_awake")} doorCache=2s");

        if (_enabled)
            Log.Always($"Ghost Mode ON — sleep>{sleepDist:F0}m (default-dormant>{scavSleepDist:F0}m) wake<{cfg.WakeDistance:F0}m hostileWake<{cfg.HostileWakeDistance:F0}m minAwake={_minAwakeBots} maxAwake={Mathf.Max(0, cfg.MaxAwakeBots)} ghost={(cfg.GhostMovement ? "on" : "off")} ghostLoot={B(cfg.GhostLooting)} fights={_fightsMode.ToString().ToLowerInvariant()}/{freq} lethality={_lethality:F1}x scopedWake={(_scopedWakeEnabled ? $"{_scopedWakeMax:F0}m" : "off")} dormantTypes=[scav={B(cfg.DormantScavs)} goon={B(cfg.DormantGoons)} boss={B(cfg.DormantBosses)} cultist={B(cfg.DormantCultists)} raider={B(cfg.DormantRaiders)} bloodhound={B(cfg.DormantBloodhounds)} other={B(cfg.DormantOthers)}]");
    }

    private static string B(bool v) => v ? "on" : "off";

    /// <summary>
    /// The per-type sleep policy. True = this bot is a default-dormant citizen (tight ring, no floor
    /// slot), whether ORBIT drives it or not. PMCs and PlayerScavs are always standard-policy.
    /// </summary>
    private bool IsDefaultDormant(BotOwner bot)
    {
        var role = bot?.Profile?.Info?.Settings?.Role;
        if (!role.HasValue) return false;
        var r = role.Value;
        if (r.IsPMC()) return false;
        if (r == WildSpawnType.marksman) return _cfg.DormantScavs;
        if (r.IsScav())
            return bot.Profile != null && !bot.Profile.WillBeAPlayerScav() && _cfg.DormantScavs;
        if (r.IsGoon()) return _cfg.DormantGoons;
        if (r.IsCultist()) return _cfg.DormantCultists;
        if (r.IsRaider()) return _cfg.DormantRaiders;
        if (r.IsBloodhound()) return _cfg.DormantBloodhounds;
#if SPT5
        if (r.IsBlackDivision()) return _cfg.DormantBlackDivision;
        if (r.IsRuaf()) return _cfg.DormantRuaf;
#endif
        if (BotTypeUtils.IsBoss(r) || r.ToString().StartsWith("follower")) return _cfg.DormantBosses;
        return _cfg.DormantOthers; // modded factions and anything unrecognised
    }

    public void Update(List<Agent> liveAgents, List<Squad> squads)
    {
        AwakeVisionDiagnostics.PollAirdropGuards(liveAgents);
        // Redraws can finish after a wake, including when spectators suspend Ghost Mode.
        for (var i = 0; i < liveAgents.Count; i++)
        {
            LootHandsRecovery.Tick(liveAgents[i]);
            GhostHandsRecovery.Tick(liveAgents[i]);
        }
        if (!_enabled) return;
        using (TransitionPerformance.Measure(TransitionPhase.GhostWeaponVisuals)) GhostWeaponVisuals.Tick();
        // Check before scheduled shots/kills: spectators must see live combat after waking.
        using (TransitionPerformance.Measure(TransitionPhase.GhostSpectator))
            if (UpdateSpectatorMode()) { ClearStagedWakes(); ClearSniperContacts(); return; }
        PumpStagedWakes();
        PumpSniperContacts(squads);
        if (_activeFights.Count > 0) PumpGhostFights();
        if (_pendingShots.Count > 0) PumpGhostFightShots();
        using (TransitionPerformance.Measure(TransitionPhase.GhostNativeMove))
        {
            _nativeMoveScratch.Clear();
            _nativeMoveScratch.AddRange(_vanillaDormant);
            bool trace = PerformanceJournal.Enabled;
            var gcStart = trace ? System.GC.CollectionCount(0) : 0;
            for (var i = 0; i < _nativeMoveScratch.Count; i++)
            {
                var bot = _nativeMoveScratch[i];
                var start = trace ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
                _nativeGhosts.Move(bot);
                if (trace) PerformanceJournal.NativeMovement(bot?.ProfileId, start, gcStart);
            }
        }
        if (!_pollPacing.Allowed()) return;

        // The whole poll is crash-proofed: raid-3 test showed a single throwing access (a despawning
        // player's disposed components) killed the poll SILENTLY for the rest of the raid — BSG swallows
        // exceptions escaping the AI tick, so nothing ever hit the log and no sleeper ever woke again.
        try
        {
            PollOnce(liveAgents, squads);
        }
        catch (System.Exception e)
        {
            _pollErrors++;
            if (_pollErrors <= 5 || _pollErrors % 200 == 0)
                Log.Error($"Ghost Mode poll failed (#{_pollErrors}) — skipping this tick, limiter stays alive: {e}");
        }
    }

    private int _pollErrors;

    private void PollOnce(List<Agent> liveAgents, List<Squad> squads)
    {
        ScanWorld();
        using (TransitionPerformance.Measure(TransitionPhase.GhostScope)) UpdateScopeState();

        using (TransitionPerformance.Measure(TransitionPhase.GhostAdmission))
        {
            if (!string.Equals(_cfg.GhostAwakeBehavior, "wake_ghost", System.StringComparison.OrdinalIgnoreCase))
                UpdateSleepPreferred(liveAgents, squads);
            else
                UpdateWakePreferred(liveAgents, squads);
        }

        if (_fightsMode != GhostFightsMode.Off)
            ResolveGhostSkirmishes(squads);

        using (TransitionPerformance.Measure(TransitionPhase.GhostHearing)) PollGhostHearing(squads);
        using (TransitionPerformance.Measure(TransitionPhase.GhostHealing)) HealDormantWounded();

        EmitSummaryIfDue(liveAgents.Count);
    }

    private void UpdateWakePreferred(List<Agent> liveAgents, List<Squad> squads)
    {
        CollectVanillaGroups();
        PlanAwakeLimit(squads);
        // ── Pass 1: decide wakes, collect sleep candidates ──────────────
        _sleepCandidates.Clear();
        _wakeQueue.Clear();

        for (var i = 0; i < squads.Count; i++)
        {
            var squad = squads[i];
            if (squad == null || squad.Members.Count == 0) continue;

            var dormant = SquadDormantCount(squad);
            if (dormant > 0)
            {
                var reason = WakeReason(squad);
                if (reason != null)
                {
                    _wakeQueue.Add(squad);
                    _wakeReasons.Add(reason.Value);
                    continue;
                }
            }
            if (dormant < squad.Members.Count)
            {
                if (CanSleep(squad, joining: dormant > 0)) _sleepCandidates.Add(squad);
            }
        }

        for (var i = 0; i < _wakeQueue.Count; i++)
            WakeSquad(_wakeQueue[i], _wakeReasons[i]);
        _wakeReasons.Clear();

        // ── Pass 2: proximity guard + population floor over the candidates ──
        // The floor protects STANDARD-policy bots only (PMCs, PlayerScavs, toggled-off types), and
        // self-caps to half of them so small maps still sleep. Default-dormant types never take a slot.
        // Only bots that will REMAIN awake block a candidate's proximity guard.
        var totalStandard = 0;
        var awakeStandard = 0;
        for (var i = 0; i < liveAgents.Count; i++)
        {
            var agent = liveAgents[i];
            if (agent == null || IsDefaultDormant(agent.Bot)) continue;
            totalStandard++;
            if (!agent.IsDormant) awakeStandard++;
        }
        CountNativeStandard(ref totalStandard, ref awakeStandard);
        var floor = PopulationFloor(totalStandard);

        for (var i = 0; i < _sleepCandidates.Count; i++)
        {
            var squad = _sleepCandidates[i];
            var standard = SquadAwakeStandardCount(squad);
            if (WouldBreakFloor(awakeStandard, standard, floor)) { _blockedFloor++; continue; }
            if (AnyRemainingAwakeBotNear(squad)) { _blockedProximity++; continue; }

            SleepSquad(squad);
            awakeStandard -= standard - SquadAwakeStandardCount(squad);
        }
        WakeIncompleteSquads(squads);
        UpdateVanilla(ref awakeStandard, floor);
        _lastAwakeStandard = 0;
        foreach (var agent in liveAgents)
            if (agent != null && !agent.IsDormant && !IsDefaultDormant(agent.Bot)) _lastAwakeStandard++;
        var nativeTotal = 0;
        CountNativeStandard(ref nativeTotal, ref _lastAwakeStandard);

    }

    /// <summary>Re-activates a dormant body when its agent leaves the roster (death or removal), so a
    /// corpse or despawned bot is never left as an invisible inactive GameObject.</summary>
    public void OnAgentRemoved(Agent agent)
    {
        CancelGhostShooter(agent.Player?.ProfileId);
        GhostWeaponVisuals.Wake(agent.Player);
        ForgetStagedBot(agent.Bot);
        NativeAwakeGrenadeDiagnostics.Forget(agent.Bot);
        AwakeVisionDiagnostics.Forget(agent.Bot);
        if (!agent.IsDormant) return;
        agent.IsDormant = false;
        _dormantAgents.Remove(agent);
        DormantProfileIds.Remove(agent.Player?.ProfileId);
        UnthrottleBrain(agent.Bot);
        try
        {
            var go = agent.Bot?.gameObject;
            if (go != null && !go.activeSelf) go.SetActive(true);
        }
        catch
        {
            // The body was already destroyed (despawn), nothing left to re-activate.
        }
        Log.Info($"{agent} removed while dormant — body re-activated");
    }

    /// <summary>
    /// One "LIMITER:" Info line every 30s while the limiter is ON — enough to verify a whole raid from the
    /// log alone: how much slept, why squads woke, what kept far squads awake, and that the vision shield
    /// fired. Enable Debug level for the per-transition detail on top.
    /// </summary>
    private void EmitSummaryIfDue(int liveAgentCount)
    {
        if (Time.time - _summaryWindowStart < 30f) return;
        Log.Info(
            $"LIMITER: dormant={_dormantAgents.Count}/{liveAgentCount} agents +{_vanillaDormant.Count} vanilla (standardAwake={_lastAwakeStandard}) | 30s: sleeps={_windowSleeps} wakes={_windowWakes} " +
            $"[human={_wakeByHuman} awakeBot={_wakeByAwakeBot} extract={_wakeByExtract} targeted={_wakeByTargeted} damage={_wakeByDamage} scope={_wakeByScope}] " +
            $"farBlocked=[combat={_farBlockedCombat} combatLayer={_farBlockedCombatLayer} loot={_farBlockedLoot} door={_farBlockedDoor} extract={_farBlockedExtract} state={_farBlockedState} bleeding={_farBlockedBleeding} healing={_farBlockedHealing} hands={_farBlockedHands} cooldown={_farBlockedCooldown} proximity={_blockedProximity} floor={_blockedFloor}] " +
            $"ghostFights={_windowFights} fightShotsPlayed={_windowShotsPlayed} fightShotsDropped={_windowShotsDropped} visionBlocks={VisionBlocks} brainTicksSkipped={BrainTicksSkipped} patchUps={_windowPatchUps}");
        _summaryWindowStart = Time.time;
        _windowSleeps = _windowWakes = 0;
        _wakeByHuman = _wakeByAwakeBot = _wakeByExtract = _wakeByTargeted = _wakeByDamage = _wakeByScope = 0;
        _farBlockedCombat = _farBlockedCombatLayer = _farBlockedLoot = _farBlockedDoor = _farBlockedExtract = _farBlockedState = 0;
        _farBlockedBleeding = _farBlockedCooldown = _farBlockedHealing = _farBlockedHands = 0;
        _blockedProximity = _blockedFloor = 0;
        _windowFights = 0;
        _windowShotsPlayed = 0;
        _windowShotsDropped = 0;
        _windowPatchUps = 0;
        VisionBlocks = 0;
        BrainTicksSkipped = 0;
    }

    // ── Poll world scan ─────────────────────────────────────────────────

    private void ScanWorld()
    {
        using var phaseTiming = TransitionPerformance.Measure(TransitionPhase.GhostScan);
        BeginWakeHumanScan();
        _humanPositions.Clear();
        _targetedBy.Clear();

        var players = _gameWorld.AllAlivePlayersList;
        for (var i = 0; i < players.Count; i++)
        {
            var player = players[i];
            if (player == null) continue;
            try
            {
                if (player.HealthController is not { IsAlive: true }) continue;

                if (!player.AIData.IsAI)
                {
                    _humanPositions.Add(player.Position);
                    TrackWakeHuman(player);
                    continue;
                }

                // Native ghosts can retain enemy memory during a simulated fight. Only a live,
                // active body can supply a targeting threat, regardless of who drives its brain.
                var bot = player.AIData.BotOwner;
                if (DormantProfileIds.Contains(player.ProfileId) || bot is not { BotState: EBotState.Active }
                    || !bot.gameObject.activeInHierarchy) continue;
                var enemy = bot.Memory?.GoalEnemy;
                if (GhostTargetingThreat.IsImmediate(enemy) && !(_cfg.NativeGhostMovement && GhostMovementEnabled
                    && NativeGhostSystem.CanRetainEnemy(bot)))
                    _targetedBy.TryAdd(enemy.Person.ProfileId, player);
            }
            catch
            {
                // Despawning/extracting player with disposed components — skip it, never kill the scan.
            }
#if SPT5
        }
        AddFreecamViewer();
        // Dev hook for self-test raids (RaidTest sets it by reflection; nothing in ORBIT does): extra viewer points,
        // so a headless raid with no human still has awake bots round a chosen spot, as a player would.
        var test = TestViewers;
        if (test != null)
            for (var i = 0; i < test.Count; i++)
                _humanPositions.Add(test[i]);
    }

    /// <summary>Self-test only: viewer points added to every scan (null = none). Not a setting.</summary>
    public static List<Vector3> TestViewers;

    // A living player watching through a detached camera (Fika freecam, any free camera) sees bots near the camera,
    // not near their body. Without this those bots stay ghosts in front of them: no vision, simulated fights, doors
    // opened without the animation. Only where this machine renders the raid (not a headless host).
    private bool _freecamViewer;

    private void AddFreecamViewer()
    {
        var counted = false;
        try
        {
            var main = _gameWorld.MainPlayer;
            if (!FikaHeadlessHost && main != null && !main.IsAI && main.HealthController is { IsAlive: true })
            {
                var cam = Camera.main;
                if (cam != null)
                {
                    var at = cam.transform.position;
                    var body = main.Position;
                    float dx = at.x - body.x, dy = at.y - body.y, dz = at.z - body.z;
                    var sqr = dx * dx + dy * dy + dz * dz;
                    if (sqr > FreecamViewerMinDistance * FreecamViewerMinDistance)
                    {
                        _humanPositions.Add(at);
                        counted = true;
                        if (!_freecamViewer)
                            Log.Info($"GHOST VIEWER: camera is {Mathf.Sqrt(sqr):F0}m from the player's body; bots near the camera count as seen (freecam)");
                    }
                }
            }
        }
        catch
        {
            // Camera or player torn down mid-scan; the body position above still counts.
        }
        if (_freecamViewer && !counted) Log.Info("GHOST VIEWER: camera back with the player's body");
        _freecamViewer = counted;
    }

    private const float FreecamViewerMinDistance = 30f;
    private static bool? _fikaHeadlessHost;

    private static bool FikaHeadlessHost
    {
        get
        {
            if (_fikaHeadlessHost.HasValue) return _fikaHeadlessHost.Value;
            var headless = false;
            try
            {
                if (Chainloader.PluginInfos.TryGetValue("com.fika.core", out var plugin))
                {
                    var type = plugin.Instance?.GetType().Assembly.GetType("Fika.Core.Main.Utils.FikaBackendUtils");
                    headless = type?.GetProperty("IsHeadless", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public)
                        ?.GetValue(null) is true;
                }
            }
            catch { headless = false; }
            _fikaHeadlessHost = headless;
            return headless;
#endif
        }
    }

    // ── Squad-level criteria ────────────────────────────────────────────

    private static bool IsSquadDormant(Squad squad)
    {
        foreach (var member in squad.Members)
            if (Orbit.Api.OrbitBotControl.IsBotSleepBlocked(member.Bot)) return false;
        // Registration is staggered: a late member can temporarily join an already sleeping squad.
        return squad.Members.Count > 0 && SquadDormantCount(squad) == squad.Members.Count;
    }

    private static int SquadDormantCount(Squad squad)
    {
        var count = 0;
        foreach (var agent in squad.Members) if (agent.IsDormant) count++;
        return count;
    }

    private int SquadAwakeStandardCount(Squad squad)
    {
        var count = 0;
        foreach (var agent in squad.Members)
            if (!agent.IsDormant && !IsDefaultDormant(agent.Bot)) count++;
        return count;
    }

    private bool IsDefaultDormantSquad(Squad squad)
    {
        for (var i = 0; i < squad.Members.Count; i++)
            if (!IsDefaultDormant(squad.Members[i].Bot)) return false;
        return squad.Members.Count > 0;
    }

    /// <summary>Rolls each awake member's HP into its drop tracker. A recent drop (bleed, mine, anything)
    /// blocks sleep until HP has been stable for <see cref="HpStableSeconds"/> — a sleeper cannot heal,
    /// and re-sleeping a bleeder created a lethal wake/sleep loop in testing.</summary>
    private static void UpdateHpTracking(Squad squad)
    {
        for (var i = 0; i < squad.Members.Count; i++)
        {
            var agent = squad.Members[i];
            var hp = TotalHp(agent);
            if (hp < agent.LastPollHp - 0.5f) agent.LastHpDropTime = Time.time;
            agent.LastPollHp = hp;
        }
    }

    private bool CanSleep(Squad squad, bool joining = false, bool ignoreDistance = false)
    {
        if (IsWaking(squad)) return false;
        foreach (var member in squad.Members)
            if (!AllowsGhost(member.Bot) || Orbit.Api.OrbitBotControl.IsBotSleepBlocked(member.Bot)) return false;
        if (!joining && !ignoreDistance && _cfg.MaxAwakeBots > 0 && _sleepChecks.TryGetValue(squad, out var ready))
            return ready;
        UpdateHpTracking(squad);
        // Distance gate first: a squad near a human is simply "in play", not diagnostic. Everything
        // counted below answers the verification question "why does a FAR squad stay awake?".
        // Default-dormant types (per-type toggles) use the tighter ring.
        if (!ignoreDistance && !DeferDistanceWake(squad))
        {
            var gate = IsDefaultDormantSquad(squad) ? _scavSleepDistanceSqr : _sleepDistanceSqr;
            for (var i = 0; i < squad.Members.Count; i++)
                if (MinSqrDistanceToHumans(squad.Members[i].Position) <= gate)
                    return false;
        }

        // The wake cause selects the delay; all physical safety gates remain below.
        if (Time.time < squad.DormancySleepAllowedAt)
        {
            _farBlockedCooldown++;
            return false;
        }

        // Extract-bound squads may keep ghosting toward the exfil: they only must stay awake
        // once close enough for the actual trigger interaction.
        if (squad.ExtractRequested && ExtractProximityWake(squad) != null) { _farBlockedExtract++; return false; }

        for (var i = 0; i < squad.Members.Count; i++)
        {
            var agent = squad.Members[i];
            // Existing sleepers were checked by WakeReason before admission. Their inactive bodies
            // must not block a newcomer or have their inventory/HP baseline initialized again.
            if (joining && agent.IsDormant) continue;
            var bot = agent.Bot;
            if (bot == null || bot.IsDead || bot.BotState != EBotState.Active) { _farBlockedState++; return false; }
            if (!bot.gameObject.activeSelf) { _farBlockedState++; return false; } // someone else owns the GameObject — never fight over it
            if (agent.SoloExtractRequested && (agent.SoloExtractIsEmergency || NearOwnExfil(agent))) { _farBlockedExtract++; return false; }
            var loot = agent.LootHandler;
            if (agent.GhostHandsResync || agent.LootHandsPending) { _farBlockedHands++; return false; }
            if (loot != null && loot.LootTaskRunning && !_cfg.GhostLooting)
            { _farBlockedLoot++; return false; }
            if (OrbitBrainLayer.InCombatLayer(bot))
            {
                _farBlockedCombatLayer++;
                return ReportInitialSleepCombatBlock(bot, "combat-layer");
            }
            if (bot.Memory != null && (bot.Memory.GoalEnemy != null || bot.Memory.IsUnderFire))
            {
                _farBlockedCombat++;
                return ReportInitialSleepCombatBlock(bot, bot.Memory.IsUnderFire ? "under-fire" : "goal-enemy");
            }
            if (_targetedBy.TryGetValue(agent.Player.ProfileId, out var targeting))
            {
                _farBlockedCombat++;
                return ReportInitialSleepCombatBlock(bot, "targeted", targeting);
            }
            // Observe busy hands too, so the settling timer starts only after their operation ends.
            if (!GhostSleepReadiness.Ready(bot)) { _farBlockedHands++; return false; }
            // A sleeping search requested a physical action. Keep its retry awake through the
            // reveal delays too, even when no individual transfer currently owns the body.
            if (loot?.HoldAwakeForInventory == true) { _farBlockedLoot++; return false; }
            var bodyReady = loot != null ? loot.CanEnterGhost : !GhostBodyTransition.Busy(agent.Player);
            if (!bodyReady)
            {
                if (loot?.LootTaskRunning == true) _farBlockedLoot++;
                else if (Time.time < agent.Movement.DoorInteractHoldUntil) _farBlockedDoor++;
                else _farBlockedHands++;
                return false;
            }
            // A body mid-heal stays awake: deactivating it freezes the meds animation, Medecine.Using
            // never clears and the bot cannot walk once it wakes.
            if (bot.Medecine is { Using: true } || agent.PatrolCare.AwaitingCare(Time.time)) { _farBlockedHealing++; return false; }
            if (InventoryOperationInFlight(agent)) { _farBlockedHands++; return false; }
            if (Time.time - agent.LastHpDropTime < HpStableSeconds)
            {
                _farBlockedBleeding++;
                TryGhostPatchUp(agent);
                return false;
            }
        }
        return true;
    }

    /// <summary>Non-null when an extract-bound member is close enough to its exfil objective that
    /// the real AI must take over for the trigger interaction. Members not yet dispatched onto an
    /// Exfil waypoint report null: they keep ghosting toward it.</summary>
    private static string ExtractProximityWake(Squad squad)
    {
        for (var i = 0; i < squad.Members.Count; i++)
        {
            var agent = squad.Members[i];
            if (NearOwnExfil(agent))
                return $"{agent} near exfil (<{ExtractWakeDistance:F0}m)";
        }
        return null;
    }

    private static bool NearOwnExfil(Agent agent)
    {
        return agent.Objective.Location is { Category: WaypointCategory.Exfil } exfil
               && (agent.Position - exfil.Position).sqrMagnitude <= ExtractWakeDistanceSqr;
    }

    /// <summary>Simulated self-care for a FAR, out-of-combat bot whose HP keeps dropping. The bleed gate
    /// kept such bots awake for minutes at a time in the release-raid logs (bleeding=59/60 polls), so
    /// strip the negative effects the way a stim would: the drop stops and the 15s gate can clear.
    /// Rate-limited per bot; a drop that survives the patch-up (custom effects, environmental damage)
    /// keeps blocking sleep exactly as before, so the old wake/sleep bleed loop stays impossible.</summary>
    private void TryGhostPatchUp(Agent agent)
    {
        if (Orbit.Api.OrbitBotControl.IsBotSleepBlocked(agent.Bot)) return;
        if (Time.time - agent.LastGhostPatchUpAt < GhostPatchUpCooldownSeconds) return;
        agent.LastGhostPatchUpAt = Time.time;
        if (!GhostPatchUp(agent.Player)) return;
        _windowPatchUps++;
        Log.Info($"{agent} ghost patch-up: negative effects removed (HP still dropping out of combat, far from everyone)");
    }

    private void TryGhostPatchUpVanilla(BotOwner bot)
    {
        if (Orbit.Api.OrbitBotControl.IsBotSleepBlocked(bot)) return;
        if (_vanillaPatchUpAt.TryGetValue(bot, out var at) && Time.time - at < GhostPatchUpCooldownSeconds) return;
        _vanillaPatchUpAt[bot] = Time.time;
        if (!GhostPatchUp(bot.GetPlayer)) return;
        _windowPatchUps++;
        Log.Info($"vanilla {bot.GetPlayer?.Profile?.Nickname} ghost patch-up: negative effects removed");
    }

    private static bool GhostPatchUp(Player player)
    {
        try
        {
            var hc = player?.ActiveHealthController;
            if (hc is not { IsAlive: true }) return false;
            hc.RemoveNegativeEffects(EBodyPart.Common);
            return true;
        }
        catch
        {
            // Half-despawned body: nothing to patch.
            return false;
        }
    }

    /// <summary>Why a dormant squad must wake, or null to keep sleeping. The string goes straight to the
    /// wake log line so a single raid read tells premature wakes from legit ones.</summary>
    private GhostWakeReason? WakeReason(Squad squad, bool proximity = true)
    {
        // Managed squads transition together; do not leave sleeping peers behind a kept-awake member.
        foreach (var member in squad.Members)
        {
            if (!AllowsGhost(member.Bot))
                return new(GhostWakeCause.GroupChanged, "bot type must stay awake");
            if (Orbit.Api.OrbitBotControl.IsBotSleepBlocked(member.Bot))
                return new(GhostWakeCause.GroupChanged, "external sleep restriction in squad");
        }
        GhostWakeReason? reason = null;
        // Extract-bound squads ghost their way to the exfil and only wake shortly before its
        // radius, so the real AI handles just the trigger interaction (not the whole walk).
        if (squad.ExtractRequested)
        {
            var extractWake = ExtractProximityWake(squad);
            if (extractWake != null) reason = new(GhostWakeCause.Extraction, extractWake);
        }

        // The awake-bot trigger gets a short grace after sleep entry — that alone killed the 2 Hz
        // ping-pong pairs. Human proximity, damage, targeting and extracts always wake instantly.
        var awakeBotTriggerArmed = Time.time - squad.DormancySleptAt >= SleepGraceSeconds;

        for (var i = 0; i < squad.Members.Count; i++)
        {
            var agent = squad.Members[i];
            if (agent.IsDormant && agent.LootHandler?.NeedsAwakeInventory == true)
                return new(GhostWakeCause.GroupChanged, $"{agent} inventory operation needs an awake body");
            if (agent.SoloExtractRequested && (agent.SoloExtractIsEmergency || NearOwnExfil(agent)))
            {
                reason ??= new GhostWakeReason(GhostWakeCause.Extraction,
                    agent.SoloExtractIsEmergency ? $"{agent} emergency solo extract" : $"{agent} solo extract near exfil");
            }
            if (_targetedBy.TryGetValue(agent.Player.ProfileId, out var targetingPlayer))
                return new(GhostWakeCause.Targeted, $"{agent} targeted by {targetingPlayer.Profile?.Nickname} [{targetingPlayer.ProfileId}]", targetingPlayer, agent.Player.ProfileId, Vector3.Distance(agent.Position, targetingPlayer.Position));
            // Position-based damage (border minefields at least) lands on inactive bodies, and a sleeper
            // can neither react nor heal — hand it back to SAIN immediately.
            var hp = TotalHp(agent);
            if (agent.IsDormant && hp < agent.DormantHpBaseline - 1f)
            {
                return new(GhostWakeCause.Damage, $"{agent} took {agent.DormantHpBaseline - hp:F0} damage while dormant at {agent.Position}" +
                       (DangerZones.IsInside(agent.Position) ? " (inside a border/minefield zone)" : ""));
            }
            var humanSqr = MinSqrDistanceToHumans(agent.Position);
            if (humanSqr <= _wakeDistanceSqr && !DeferDistanceWake(squad)) reason ??= new GhostWakeReason(GhostWakeCause.HumanProximity, $"human at {Mathf.Sqrt(humanSqr):F0}m");
            if (!reason.HasValue && InScopedView(agent.Position, out var scopeDist)) reason = new(GhostWakeCause.ScopedView, $"in scoped view at {scopeDist:F0}m");
            if (!reason.HasValue && proximity && awakeBotTriggerArmed && FindAwakeBotNear(agent.Position, squad) is { } neighbour) reason = NeighbourWake(agent.Player, neighbour);
        }
        return reason ?? (_atAwakeLimit ? null : PreWakeReason(squad));
    }

    private float MinSqrDistanceToHumans(Vector3 position)
    {
        // No humans left (all dead/extracted, or a headless lobby between connects) = everyone is far.
        var min = float.MaxValue;
        for (var i = 0; i < _humanPositions.Count; i++)
        {
            var d = (_humanPositions[i] - position).sqrMagnitude;
            if (d < min) min = d;
        }
        return min;
    }

    /// <summary>Any awake AI within the hostile-wake ring of any member, counting only bots that will
    /// REMAIN awake (not dormant, not a fellow sleep candidate this poll).</summary>
    private bool AnyRemainingAwakeBotNear(Squad squad)
    {
        for (var i = 0; i < squad.Members.Count; i++)
            if (AnyAwakeBotNear(squad.Members[i].Position, squad, excludeCandidates: true))
                return true;
        return false;
    }

    /// <summary>
    /// Deliberately faction-agnostic (any awake non-squadmate counts): allegiance rules between modded
    /// factions are a swamp, and waking slightly too often is the safe failure mode. Every awake bot
    /// counts — including ones the floor held awake: they are fully live bots roaming the map, and an
    /// encounter with a sleeper must turn into a normal encounter (muting them cost a whole raid its
    /// scav kills). The 2 Hz ping-pong this could cause is handled by the temporal hysteresis instead.
    /// </summary>
    private bool AnyAwakeBotNear(Vector3 position, Squad ownSquad, bool excludeCandidates = false)
    {
        return FindAwakeBotNear(position, ownSquad, excludeCandidates) != null;
    }

    private Player FindAwakeBotNear(Vector3 position, Squad ownSquad, bool excludeCandidates = false, List<BotOwner> ownNative = null)
    {
        var players = _gameWorld.AllAlivePlayersList;
        for (var i = 0; i < players.Count; i++)
        {
            var player = players[i];
            if (player == null || !player.AIData.IsAI || player.HealthController is not { IsAlive: true }) continue;
            if (DormantProfileIds.Contains(player.ProfileId)) continue;
            if ((player.Position - position).sqrMagnitude > EncounterRangeSqr) continue;
            // The BTR gunner roams the whole map with its vehicle and never dismounts — counting it here
            // wakes every squad along the BTR route (a human riding the BTR is covered by the human wake).
            if (player.Profile?.Info?.Settings?.Role == WildSpawnType.shooterBTR) continue;

            var owner = player.AIData.BotOwner;
            if (!IsActivatedNeighbour(player)) continue;
            if (owner != null && ownSquad != null && IsMemberBot(ownSquad, owner)) continue;
            if (ownNative != null && ownNative.Contains(owner)) continue;
            if (excludeCandidates && owner != null && IsCandidateBot(owner)) continue;
            return player;
        }
        return null;
    }

    private static bool IsMemberBot(Squad squad, BotOwner owner)
    {
        for (var i = 0; i < squad.Members.Count; i++)
#if SPT5
            if (Orbit.Helpers.Same.Ref(squad.Members[i].Bot, owner)) return true;
#else
            if (ReferenceEquals(squad.Members[i].Bot, owner)) return true;
#endif
        return false;
    }

    private bool IsCandidateBot(BotOwner owner)
    {
        for (var i = 0; i < _sleepCandidates.Count; i++)
            if (IsMemberBot(_sleepCandidates[i], owner)) return true;
        return false;
    }

    private static float TotalHp(Agent agent)
    {
        var hc = agent.Player?.HealthController;
        if (hc == null || !hc.IsAlive) return 0f;
        return hc.GetBodyPartHealth(EBodyPart.Common, true).Current;
    }

    // ── ORBIT squad sleep / wake mechanics ──────────────────────────────

    // Report prolonged operations at this interval; only their completion releases the body.
    private const float InventoryBusyMaxHoldSeconds = 15f;

    /// <summary>
    /// True while the body has an inventory operation in flight (a reload, a magazine check, an item going in
    /// or out of the hands). BSG keeps such an operation registered as active until its hands animation ends,
    /// and refuses every later operation that touches the same item or the same cells ("Can not execute").
    /// Deactivating the body freezes the animation, so the operation would stay active for the whole sleep:
    /// Interchange raid, mikufilck fell asleep 9 frames after its fight and 15 of its ghost loot operations
    /// were refused. Keep the body awake until the native operation actually finishes. A timeout in our
    /// waiter cannot cancel an operation owned by EFT/Fika.
    /// </summary>
    private static bool InventoryOperationInFlight(Agent agent)
    {
        try
        {
            var controller = agent.Player?.InventoryController;
            if (controller == null) return true;
            var count = InventoryEvents.Count(controller, out var first);
            if (count == 0)
            {
                agent.InventoryBusySince = -1f;
                return false;
            }
            if (agent.InventoryBusySince < 0f)
            {
                agent.InventoryBusySince = Time.time;
                Log.Debug($"{agent} stays awake: {count} inventory operation(s) in flight ({first.GetType().Name} on {first.Item?.LocalizedName() ?? "?"}, {first.Status})");
                return true;
            }
            if (Time.time - agent.InventoryBusySince < InventoryBusyMaxHoldSeconds) return true;
            Log.Info($"GHOST INVENTORY HOLD: {agent} still has {count} pending operation(s) ({first.GetType().Name}, {first.Status}); keeping body awake");
            agent.InventoryBusySince = Time.time;
            return true;
        }
        catch
        {
            return true;
        }
    }

    private void SleepSquad(Squad squad)
    {
        if (IsWaking(squad)) return;
        foreach (var member in squad.Members)
            if (!AllowsGhost(member.Bot) || Orbit.Api.OrbitBotControl.IsBotSleepBlocked(member.Bot)) return;
        using var timing = TransitionPerformance.Measure(TransitionPhase.SleepGroup);
        var joining = SquadDormantCount(squad) > 0;
        // Admission and mutation are separate passes. Recheck every awake body before
        // changing any member, including deferred hands requests from another hook.
        for (var i = 0; i < squad.Members.Count; i++)
            if (!squad.Members[i].IsDormant && !GhostSleepReadiness.Ready(squad.Members[i].Bot)) return;
        var added = 0;
        var minHumanSqr = float.MaxValue;
        for (var i = 0; i < squad.Members.Count; i++)
        {
            if (!squad.Members[i].IsDormant)
            {
                SleepAgent(squad.Members[i]);
                added++;
            }
            var d = MinSqrDistanceToHumans(squad.Members[i].Position);
            if (d < minHumanSqr) minHumanSqr = d;
        }
        if (added == 0) return;
        if (!joining) squad.DormancySleptAt = Time.time;
        _windowSleeps++;
        var humanDist = minHumanSqr < float.MaxValue ? $"{Mathf.Sqrt(minHumanSqr):F0}m" : "none";
        if (joining)
            Log.Info($"{squad} Ghost membership reconciled: {added} new members asleep ({squad.Members.Count} total, nearest human {humanDist})");
        else
            Log.Info($"{squad} dormant (nearest human {humanDist}, {squad.Members.Count} bots asleep, {_dormantAgents.Count} total dormant)");
    }

    private void SleepAgent(Agent agent)
    {
        var bot = agent.Bot;
        if (!AllowsGhost(bot) || Orbit.Api.OrbitBotControl.IsBotSleepBlocked(bot)) return;

        try
        {
            // Questing Bots' proven recipe, in this order.
            agent.LootHandler?.EnterGhost(agent);
            _movementSystem.PrepareGhostDoorHandoff(agent);
            bot.DecisionQueue.Clear();
            bot.Memory.GoalEnemy = null;
            bot.PatrollingData.Pause();
            GhostWeaponVisuals.Sleep(agent.Player);
            using (TransitionPerformance.Measure(TransitionPhase.SleepBody))
                bot.gameObject.SetActive(false);
            ThrottleBrain(bot);
        }
        catch (System.Exception e)
        {
            // A half-slept bot is recoverable (GameObject state wins); a thrown poll tick is not.
            Log.Error($"{agent} sleep recipe failed: {e}");
        }

        agent.Look.Target = null;
        agent.DormantHpBaseline = TotalHp(agent);
        agent.IsDormant = true;
        _dormantAgents.Add(agent);
        DormantProfileIds.Add(agent.Player.ProfileId);
        PerformanceJournal.Event("sleep", agent.Player.ProfileId, squadId: agent.Squad?.Id ?? -1);
        FinishSpawnProtection(bot);
    }

    private void RecordWake(GhostWakeCause cause)
    {
        switch (cause)
        {
            case GhostWakeCause.PreWake:
            case GhostWakeCause.HumanProximity: _wakeByHuman++; break;
            case GhostWakeCause.ScopedView: _wakeByScope++; break;
            case GhostWakeCause.BotProximity: _wakeByAwakeBot++; break;
            case GhostWakeCause.Extraction: _wakeByExtract++; break;
            case GhostWakeCause.Targeted: _wakeByTargeted++; break;
            case GhostWakeCause.Damage: _wakeByDamage++; break;
        }
    }

    private void WakeSquad(Squad squad, GhostWakeReason reason)
    {
        if (TryStageWake(squad, reason)) return;
        CancelStagedWake(squad);
        _wakeFrameBudget.Urgent(Time.frameCount);
        try
        {
            using var timing = TransitionPerformance.Measure(TransitionPhase.WakeGroup);
            var before = SquadDormantCount(squad);
            for (var i = 0; i < squad.Members.Count; i++)
                // Awake or initializing newcomers already own their body. Never PostActivate them here.
                if (squad.Members[i].IsDormant) WakeAgentWithReason(squad.Members[i], reason);
            RetainGroundWake(squad, squad, null, reason);
            if (SquadDormantCount(squad) == before) return;
            ProtectWake(squad, squad, reason);
            _windowWakes++;
            RecordWake(reason.Cause);
            Log.Info($"{squad} awake: {reason.Message} ({_dormantAgents.Count} still dormant) wakeCause={reason.Cause} retryAfter={reason.CooldownSeconds:F0}s");
        }
        finally { _wakeFrameBudget.Complete(System.Diagnostics.Stopwatch.GetTimestamp(), _cfg.WakeIntervalMs); }
    }

    private void WakeAgent(Agent agent)
        => WakeAgentWithReason(agent, new(GhostWakeCause.GroupChanged, "ownership changed"));

    private void WakeAgentWithReason(Agent agent, GhostWakeReason reason)
    {
        if (agent.IsDormant && !BotLandingGuard.PrepareWake(agent.Bot)) return;
        if (agent.IsDormant && reason.Cause == GhostWakeCause.RealFight)
            agent.PatrolCare.Surgery.OnCombatWake(Time.time);
        if (agent.IsDormant) RecordWakeEvent(agent.Player, reason);
        var bot = agent.Bot;
        var player = agent.Player;
        CancelGhostShooter(player?.ProfileId);
        GhostWeaponVisuals.Wake(player);

        GhostWakeActivationDiagnostics.Track(bot);
        var wakePose = new GhostWakePose(player);
        agent.IsDormant = false;
        // Fresh tracking state so the bleed gate starts from the wake-time HP.
        agent.LastPollHp = TotalHp(agent);
        _dormantAgents.Remove(agent);
        DormantProfileIds.Remove(player.ProfileId);

        if (bot == null || bot.IsDead) return;

        try
        {
            // Questing Bots' proven recipe: PostActivate is mandatory, deactivation leaves BotState=NonActive.
            UnthrottleBrain(bot);
            using (TransitionPerformance.Measure(TransitionPhase.WakeBody))
                bot.gameObject.SetActive(true);
            if (agent.LootHandler != null) agent.LootHandler.NeedsAwakeInventory = false;
            wakePose.RestoreIfMoved("body activation");
#if SPT5
            UnpausePatrol(bot);
#else
            bot.PatrollingData.Unpause();
#endif
            wakePose.RestoreIfMoved("patrol resume");
            bot.PostActivate();
            wakePose.RestoreIfMoved("post activation");
#if SPT5
            wakePose.SyncSteering(bot);
#endif
            // Ground and fall bookkeeping were frozen while dormant (DormantGroundCollisionPatch): restart
            // them from the current height so a ghost that walked downhill does not "land" from its
            // sleep altitude on the first live tick.
            player.MovementContext?.ResetFlying();
            // A heal that was in flight when the body went inactive never finished its animation and
            // leaves Medecine.Using stuck; putting the main weapon back in hands clears the state.
            if (bot.Medecine is { Using: true })
            {
                Log.Info($"{agent} woke with a stale meds state, taking the main weapon back in hands");
                try { bot.WeaponManager?.Selector?.TakeMainWeapon(); } catch { }
            }

            // Gear equipped while asleep never reached the hands (no animation on an inactive body): refresh
            // the weapon list and redraw the main weapon now that the body is live again.
            GhostHandsRecovery.Tick(agent);

            using var navigationTiming = TransitionPerformance.Measure(TransitionPhase.WakeNavigation);
            wakePose.RestoreIfMoved("before navigation");

            // Ghost movement can leave the body marginally off-mesh (or squarely off it when the wake
            // lands mid-segment on a slope); snap back before the mover resumes. Path corners are
            // guaranteed on-mesh, so they are the fallback when the local sample fails.
#if SPT5
            if (Orbit.Patches.NavMeshLinkScopePatch.OwnsWalk(agent))
                BotLandingGuard.Wake(bot, agent.Position, () => _movementSystem.ResumeGroundPlacement(agent));
            else
#endif
            if (UnityEngine.AI.NavMesh.SamplePosition(agent.Position, out var hit, 2f, UnityEngine.AI.NavMesh.AllAreas))
            {
                var snapDist = (hit.position - agent.Position).magnitude;
                if (snapDist > 0.05f) Log.Debug($"{agent} wake navmesh snap: {snapDist:F2}m");
                BotLandingGuard.Wake(bot, hit.position, () => _movementSystem.ResumeGroundPlacement(agent));
            }
            else if (TryNearestPathCorner(agent, out var cornerPos))
            {
                Log.Warning($"{agent} woke OFF-MESH at {agent.Position}, checking path corner {cornerPos} for a nearby physical landing");
                BotLandingGuard.Wake(bot, cornerPos, () => _movementSystem.ResumeGroundPlacement(agent));
            }
            else
            {
                BotLandingGuard.Wake(bot, agent.Position, () => _movementSystem.ResumeGroundPlacement(agent));
                Log.Warning($"{agent} woke OFF-MESH at {agent.Position} with no path corner to snap to");
            }

            // Unity forgets Physics.IgnoreCollision pairs while colliders are disabled — re-apply the per-door
            // collision verdicts or the bot walks through closed doors (or gets shoved by open ones).
            _doorSystem.ResyncBot(player.CharacterController.GetCollider(), player.POM.Collider);

            if (Orbit.Api.OrbitBotControl.IsBotExcluded(bot))
            {
                // The external controller takes over at this position, never resume the old ORBIT path.
                bot.Mover.Pause = false;
                return;
            }

            // Back to the ORBIT-driven mover state (StartMovement skipped these while dormant).
            bot.Mover.Stop();
            bot.Mover.Pause = true;

            // Re-path from the real wake position if a move was in flight: the ghost walk followed the old
            // corners, but doors it phased through are still closed and the mesh may differ locally.
            Tasks.Actions.GuardAction.RestoreCampOnWake(agent);
            var movement = agent.Movement;
            if (movement.Status == MovementStatus.Moving && movement.Target != Movement.Infinity)
                _movementSystem.MoveToByPath(agent, movement.Target,
                    movement.Pose, movement.Speed, movement.Prone, movement.Sprint, movement.Urgency,
                    styledTravel: movement.Travel != null);

            Log.Debug($"{agent} wake: state={bot.BotState} pathInFlight={movement.Status == MovementStatus.Moving}");
        }
        catch (System.Exception e)
        {
            // Must not abort the squad loop: a bot left inactive here would be a permanent ghost.
            Log.Error($"{agent} wake recipe failed (bot may be stuck inactive): {e}");
        }
    }

    private static bool TryNearestPathCorner(Agent agent, out Vector3 pos)
    {
        pos = default;
        var movement = agent.Movement;
        if (!movement.HasPath) return false;
        var current = Mathf.Clamp(movement.CurrentCorner, 0, movement.Path.Length - 1);
        var prev = Mathf.Max(0, current - 1);
        var p = agent.Position;
        pos = (movement.Path[prev] - p).sqrMagnitude < (movement.Path[current] - p).sqrMagnitude
            ? movement.Path[prev]
            : movement.Path[current];
        return true;
    }

    // ── Scoped wake ─────────────────────────────────────────────────────

    /// <summary>
    /// Once per poll: if the local player is aiming through a rendering optic, derive a forward wake
    /// distance from the optic camera's FOV (magnification = tan(baseFov/2) / tan(opticFov/2), so any
    /// modded scope scales correctly) and a test cone wider than the scope view. PiP Disabler supplies
    /// its own zoom only while active. Remote humans use replicated PiP data or the existing fallback.
    /// </summary>
    private void UpdateScopeState()
    {
        _scopeSources.Clear();
        if (!_scopedWakeEnabled) return;
        var wakeBase = Mathf.Sqrt(_wakeDistanceSqr);
        var localCameraActive = false;

        // Local player: read the real optic camera (exact FOV, any modded scope).
        try
        {
            if (CameraManager.Exist)
            {
                var cameraManager = CameraManager.Instance;
                var mainCamera = cameraManager?.Camera;
                if (mainCamera != null)
                {
                    var opticManager = cameraManager.OpticCameraManager;
#if SPT5
                    var scoped = opticManager != null && opticManager.CurrentOpticSight != null /* 4.1 IsAnyOpticCameraRendering */;
#else
                    var scoped = opticManager != null && opticManager.IsAnyOpticCameraRendering;
#endif
                    if (OrbitScopeViews.TryReadLocal(_gameWorld.MainPlayer, out var pipView))
                    {
                        // Do not cache PiP's zoomed main-camera FOV as an unscoped reference.
                        // A handled 1x sight also skips the mounted-optics maximum-zoom fallback.
                        localCameraActive = true;
                        if (pipView.Zoom >= 1.5f)
                        {
                            var dist = Mathf.Clamp(wakeBase * pipView.Zoom, wakeBase, _scopedWakeMax);
                            _scopeSources.Add(new ScopeSource
                            {
                                Pos = mainCamera.transform.position, Fwd = mainCamera.transform.forward,
                                DistSqr = dist * dist,
                                ConeCos = Mathf.Cos((pipView.FieldOfView * 0.5f + ScopedWakeConeMarginDeg) * Mathf.Deg2Rad),
                            });
                        }
                    }
                    else if (!scoped)
                    {
                        // Cache the base FOV while unscoped: some sights zoom the MAIN camera too, so
                        // reading it mid-ADS would understate the magnification (ABC does the same).
                        if (mainCamera.fieldOfView > 0f) _unscopedFovDeg = mainCamera.fieldOfView;
                    }
                    else
                    {
                        var opticCamera = opticManager.Camera;
                        if (opticCamera != null && opticCamera.enabled && opticCamera.fieldOfView > 0f)
                        {
                            var magnification = Mathf.Tan(_unscopedFovDeg * 0.5f * Mathf.Deg2Rad)
                                                / Mathf.Max(0.001f, Mathf.Tan(opticCamera.fieldOfView * 0.5f * Mathf.Deg2Rad));
                            var dist = Mathf.Clamp(wakeBase * magnification, wakeBase, _scopedWakeMax);
                            var halfAngleDeg = opticCamera.fieldOfView * 0.5f + ScopedWakeConeMarginDeg;
                            _scopeSources.Add(new ScopeSource
                            {
                                Pos = mainCamera.transform.position,
                                Fwd = mainCamera.transform.forward,
                                DistSqr = dist * dist,
                                ConeCos = Mathf.Cos(halfAngleDeg * Mathf.Deg2Rad),
                            });
                            localCameraActive = true;
                        }
                    }
                }
            }
        }
        catch
        {
            // Camera plumbing mid-teardown (raid end) — no local source this poll.
        }

        // Remote humans (Fika clients, and every human on headless): approximate from replicated state.
        // ADS flag and look direction replicate for animation purposes; magnification comes from the
        // mounted optic's SightComponent (current zoom, max as fallback). Iron sights / low zooms are
        // skipped — the normal wake ring already covers them.
        var players = _gameWorld.AllAlivePlayersList;
        for (var i2 = 0; i2 < players.Count; i2++)
        {
            var player = players[i2];
            if (player == null) continue;
            try
            {
                if (player.AIData.IsAI) continue;
                if (player.IsYourPlayer && localCameraActive) continue; // exact camera source already added
                if (player.HealthController is not { IsAlive: true }) continue;

                var firearm = player.HandsController as Player.FirearmController;
                if (firearm == null || !firearm.IsAiming) continue;

                if (OrbitScopeViews.TryReadRemote(player, out var pipView))
                {
                    if (pipView.Zoom < 1.5f) continue;
                    var direction = player.LookDirection;
                    if (direction.sqrMagnitude < 0.01f) continue;
                    var distance = Mathf.Clamp(wakeBase * pipView.Zoom, wakeBase, _scopedWakeMax);
                    _scopeSources.Add(new ScopeSource
                    {
                        Pos = player.Position + new Vector3(0f, 1.5f, 0f), Fwd = direction.normalized,
                        DistSqr = distance * distance,
                        ConeCos = Mathf.Cos((pipView.FieldOfView * 0.5f + ScopedWakeConeMarginDeg) * Mathf.Deg2Rad),
                    });
                    continue;
                }

                var magnification = 1f;
                var weapon = firearm.Item;
                if (weapon != null)
                {
                    foreach (var sight in weapon.GetItemComponentsInChildren<SightComponent>(false))
                    {
                        var zoom = sight.GetCurrentOpticZoom();
                        if (zoom <= 1f) zoom = sight.GetMaxOpticZoom();
                        if (zoom > magnification) magnification = zoom;
                    }
                }
                if (magnification < 1.5f) continue;

                var fwd = player.LookDirection;
                if (fwd.sqrMagnitude < 0.01f) continue;
                fwd.Normalize();

                var dist = Mathf.Clamp(wakeBase * magnification, wakeBase, _scopedWakeMax);
                // Cone: the optic FOV a scope of this magnification would have, plus the sweep margin.
                var opticHalfDeg = Mathf.Atan(Mathf.Tan(_unscopedFovDeg * 0.5f * Mathf.Deg2Rad) / magnification) * Mathf.Rad2Deg;
                var halfAngleDeg = opticHalfDeg + ScopedWakeConeMarginDeg;
                _scopeSources.Add(new ScopeSource
                {
                    Pos = player.Position + new Vector3(0f, 1.5f, 0f),
                    Fwd = fwd,
                    DistSqr = dist * dist,
                    ConeCos = Mathf.Cos(halfAngleDeg * Mathf.Deg2Rad),
                });
            }
            catch
            {
                // Observed-player replication quirks must never break the poll.
            }
        }
    }

    /// <summary>Cone + range + occlusion test against every active scope source. The raycast uses the
    /// same terrain mask as ORBIT's arrival LoS check, so bots behind hills/buildings sleep on.</summary>
    private bool InScopedView(Vector3 botPosition, out float distance)
    {
        distance = 0f;
        for (var i = 0; i < _scopeSources.Count; i++)
        {
            var source = _scopeSources[i];
            var to = botPosition - source.Pos;
            var distSqr = to.sqrMagnitude;
            if (distSqr > source.DistSqr || distSqr < 1f) continue;

            var d = Mathf.Sqrt(distSqr);
            if (Vector3.Dot(to / d, source.Fwd) < source.ConeCos) continue;

            var chest = botPosition + new Vector3(0f, 1.4f, 0f);
            var dir = chest - source.Pos;
            var chestDist = dir.magnitude;
            if (Physics.Raycast(source.Pos, dir / chestDist, chestDist, LayersMaskController.HighPolyWithTerrainMask)) continue;

            distance = d;
            return true;
        }
        return false;
    }

    // ── Ghost skirmishes ────────────────────────────────────────────────

    /// <summary>
    /// Simulated off-screen fights: when two hostile dormant units (ORBIT squads or vanilla groups)
    /// cross paths, roll a gear-weighted skirmish and apply the casualties through the REAL death
    /// pipeline (victim briefly re-activated, then killed), so corpses ragdoll, register as loot
    /// waypoints and can be scavenged by other ghosts. Survivors stay dormant and walk on: the world
    /// writes its own history without a single frame of real combat.
    /// </summary>
    private void ResolveGhostSkirmishes(List<Squad> squads)
    {
        using var phaseTiming = TransitionPerformance.Measure(TransitionPhase.GhostContacts);
        BuildGhostUnits(squads);
        if (_ghostUnits.Count < 2) return;
        var spare = _fightsMode == GhostFightsMode.Real ? SpareAwakeSlots(squads) : int.MaxValue;

        for (var i = 0; i < _ghostUnits.Count; i++)
        {
            for (var j = i + 1; j < _ghostUnits.Count; j++)
            {
                var a = _ghostUnits[i];
                var b = _ghostUnits[j];
                if (a.Count + b.Count > spare) continue;
                // Who fights whom is the game's own verdict, asked to both groups (see UnitsHostile).
                if (!UnitsHostile(a, b)) continue;

                // A unit mid-fight can't be pulled into a second one until its window closes.
                if (UnitInFight(a) || UnitInFight(b)) continue;

                if (!TryFindGhostContact(a, b, out var posA, out var posB, out var distSqr, out var reach, out var sniperDetection, out var acquisition, out var extractContact)) continue;
                var dist = Mathf.Sqrt(distSqr);

                // Terrain/structure LoS between the closest members, THREE rays that must ALL be
                // clear (head height, chest height, laterally offset): a single torso-height ray can
                // slip between tree trunks on forest maps and start fights between units that could
                // never actually see each other. Installed extract campers instead hear nearby
                // arrivals. No cooldown is burned on a block.
                if (!extractContact && !ClearFightLos(posA, posB)) continue;

                var pairKey = string.CompareOrdinal(a.Key, b.Key) < 0 ? a.Key + "|" + b.Key : b.Key + "|" + a.Key;
                var guaranteed = extractContact || dist <= SkirmishGuaranteedContactRange;
                if (!_ghostContacts.CanAttempt(pairKey, Time.time, _skirmishCooldown, guaranteed))
                    continue;

                // Close contact stays guaranteed after geometry checks. Beyond that the chance
                // falls with distance and weather acquisition, shaded
                // by how eager both sides are to engage (a Cautious/Rat squad shadows, a GigaChad pushes).
                float contactChance;
                if (guaranteed)
                    contactChance = 1f;
                else
                {
                    var t = (dist - SkirmishGuaranteedContactRange) / Mathf.Max(1f, reach - SkirmishGuaranteedContactRange);
                    contactChance = Mathf.Min(0.95f, _contactChanceMul * ContactAggressionMul(a, b) * Mathf.Lerp(SkirmishChanceClose, SkirmishChanceFar, t));
                }
                contactChance = GhostContactHistory.Chance(guaranteed, contactChance, acquisition);
                if (Random.value > contactChance)
                {
                    // A failed roll burns only a SHORT cooldown: the pair re-rolls within seconds while
                    // still in range, instead of ghosting through each other for 3 minutes.
                    _ghostContacts.Record(pairKey, Time.time, fought: false);
                    Log.Debug($"GHOST SKIRMISH: {a.Label} and {b.Label} shadowed each other at {dist:F0}m, no contact (chance {contactChance:P0})");
                    continue;
                }
                _ghostContacts.Record(pairKey, Time.time, fought: true);

                var fightDistance = sniperDetection ? Vector3.Distance(posA, posB) : dist;
                if (extractContact)
                    Log.Info($"GHOST EXTRACT CONTACT: {a.Label} vs {b.Label} distance={dist:F1}m radius={ExtractCampContactRadius:F0}m");
                if (sniperDetection)
                    Log.Info($"GHOST SNIPER CONTACT: {a.Label} vs {b.Label} horizontal={dist:F0}m actual={fightDistance:F0}m reach={reach:F0}m");
                if (_fightsMode == GhostFightsMode.Real)
                {
                    spare -= a.Count + b.Count;
                    WakeBothForRealFight(a, b, fightDistance);
                }
                else
                    ResolveFight(a, b, fightDistance, posA, posB);
            }
        }
    }

    // Pair verdicts from the hostility settings, cached for the raid: BSG's test rolls the "chanced enemy"
    // odds on every call, so asking again at 2 Hz would turn every chanced pair hostile within seconds.
    private readonly Dictionary<string, bool> _hostilityCache = new();
    private readonly HashSet<string> _hostilityRolesLogged = new();

    /// <summary>
    /// Whether two ghost units would fight, by the game's own rules rather than a side shortcut. The old test
    /// (two Savage-side units never fight, anything involving a PMC does) was wrong for every modded faction,
    /// which all spawn on the Savage side: RUAF and Black Division are enemies of the scavs and of each other,
    /// scavs attack UNTAR, cultists are hostile to most of them, while UNTAR and RUAF only WARN each other;
    /// and PMC squads of the same faction are not always hostile either. BotsGroup.IsPlayerEnemy is what an
    /// awake bot runs when it sees someone: the bot-type enemy / friend / warn lists of the location's
    /// hostility settings (where MoreBotsAPI factions, SPT's PMC config, ABPS and RvR write theirs), then the
    /// per-side behaviour. One hostile direction is enough, the other side defends itself. Grudges picked up
    /// while awake (BotsGroup.Enemies) are read live on top of the cached verdict.
    /// </summary>
    private bool UnitsHostile(GhostUnit a, GhostUnit b)
    {
        var botA = LeadBot(a);
        var botB = LeadBot(b);
        if (botA == null || botB == null) return !(a.IsSavage && b.IsSavage);
        try
        {
            var groupA = botA.BotsGroup;
            var groupB = botB.BotsGroup;
            if (groupA == null || groupB == null) return !(a.IsSavage && b.IsSavage);
#if SPT5
            if (Orbit.Helpers.Same.Ref(groupA, groupB)) return false;
#else
            if (ReferenceEquals(groupA, groupB)) return false;
#endif
            // IPlayer handles come from the game world's bridge: upcasting Player to IPlayer here would drag
            // the voice-chat assembly (Player implements IDissonancePlayer) into ORBIT's compile references.
#if SPT5
            var playerA = Il2Cpp.AliveBridge(_gameWorld, botA.ProfileId)?.iPlayer;
            var playerB = Il2Cpp.AliveBridge(_gameWorld, botB.ProfileId)?.iPlayer;
#else
            var playerA = _gameWorld.GetAlivePlayerBridgeByProfileID(botA.ProfileId)?.iPlayer;
            var playerB = _gameWorld.GetAlivePlayerBridgeByProfileID(botB.ProfileId)?.iPlayer;
#endif
            if (playerA == null || playerB == null) return !(a.IsSavage && b.IsSavage);
            if (groupA.IsEnemy(playerB) || groupB.IsEnemy(playerA))
            {
                // BSG registers known hostiles on a group's enemy list as soon as they meet or spawn, so most
                // hostile pairs end here: log them too, or the matrix in the log only shows the friendly ones.
                LogHostilityOnce(botA, botB, true, "already on each other's enemy list");
                return true;
            }

            var key = string.CompareOrdinal(a.Key, b.Key) < 0 ? a.Key + "|" + b.Key : b.Key + "|" + a.Key;
            if (_hostilityCache.TryGetValue(key, out var cached)) return cached;
#if SPT5
            // SPT 5.0: the group's hostility system judges every player and keeps the verdict; read it. A
            // pair it has not judged yet keeps the old side rule and is asked again next time (not cached).
            var aJudged = Il2Cpp.GroupHostile(groupA, playerB);
            var bJudged = Il2Cpp.GroupHostile(groupB, playerA);
            if (aJudged == null && bJudged == null) return !(a.IsSavage && b.IsSavage);
            var aHatesB = aJudged == true;
            var bHatesA = bJudged == true;
#else
            var aHatesB = groupA.IsPlayerEnemy(playerB);
            var bHatesA = groupB.IsPlayerEnemy(playerA);
#endif
            var hostile = aHatesB || bHatesA;
            _hostilityCache[key] = hostile;

            LogHostilityOnce(botA, botB, hostile, $"settings: first attacks second {aHatesB}, second attacks first {bHatesA}");
            return hostile;
        }
        catch
        {
            return !(a.IsSavage && b.IsSavage); // torn-down group: the old side rule
        }
    }

    /// <summary>The weapon a bot brings to a simulated fight: what it holds, or for a sleeper the better
    /// weapon it equipped while asleep and has not drawn yet (hands are resynchronised at wake). Sounds keep
    /// following the weapon in hands, the only one with a live sound player.</summary>
    private Item FightWeaponOf(BotOwner bot)
    {
        if (bot == null) return null;
        var agent = _botRoster.GetAgent(bot);
        if (agent != null && agent.IsDormant && agent.GhostBestWeapon != null) return agent.GhostBestWeapon;
        return bot.GetPlayer?.HandsController?.Item;
    }

    /// <summary>One Info line per pair of bot types and verdict per raid: the hostility matrix as the game
    /// sees it.</summary>
    private void LogHostilityOnce(BotOwner botA, BotOwner botB, bool hostile, string why)
    {
        var roleA = botA.Profile?.Info?.Settings?.Role.ToString() ?? "?";
        var roleB = botB.Profile?.Info?.Settings?.Role.ToString() ?? "?";
        var roleKey = string.CompareOrdinal(roleA, roleB) < 0 ? roleA + "|" + roleB : roleB + "|" + roleA;
        if (!_hostilityRolesLogged.Add(roleKey + (hostile ? "+" : "-"))) return;
        Log.Info($"GHOST HOSTILITY: {roleA} vs {roleB}: {(hostile ? "hostile" : "not hostile")} ({why})");
    }

    private static BotOwner LeadBot(GhostUnit unit)
        => unit.Agents.Count > 0 ? unit.Agents[0].Bot
            : unit.VanillaBots.Count > 0 ? unit.VanillaBots[0]
            : null;

    private void BuildGhostUnits(List<Squad> squads)
    {
        _ghostUnits.Clear();
        _darkness = CurrentDarkness();

        for (var i = 0; i < squads.Count; i++)
        {
            var squad = squads[i];
            if (squad == null || squad.Members.Count == 0 || !IsSquadDormant(squad) || IsWaking(squad)) continue;
            var lead = squad.Members[0];
            var unit = new GhostUnit
            {
                Key = lead.Player.ProfileId,
                Label = squad.ToString(),
#if SPT5
                IsSavage = BotTypeUtils.IsScavSide(lead.Player.Profile), // SPT 5.0: PMCs report Side Savage
#else
                IsSavage = lead.Player.Side == EPlayerSide.Savage,
#endif
                Squad = squad,
            };
            for (var m = 0; m < squad.Members.Count; m++)
            {
                unit.Agents.Add(squad.Members[m]);
                if (squad.Camp.IsExtractCamper(squad.Members[m]))
                    (unit.ExtractCampers ??= new()).Add(squad.Members[m].Bot);
                var memberReach = MemberVisibility(squad.Members[m].Bot, null, sniper: false).Reach;
                unit.Reach = Mathf.Max(unit.Reach, memberReach);
                if (SniperDetectionReach(squad.Members[m].Bot, 0) > 0)
                    unit.SniperReach = Mathf.Max(unit.SniperReach, MemberVisibility(squad.Members[m].Bot, null).Reach);
                unit.KillRange = Mathf.Max(unit.KillRange, WeaponKillRange(squad.Members[m].Player));
                unit.NightCapable |= HasNightVision(squad.Members[m].Bot);
            }
            _ghostUnits.Add(unit);
        }

        foreach (var kv in _vanillaGroups)
        {
            if (IsWaking(kv.Key)) continue;
            var group = kv.Value;
            if (group.Count == 0 || !_vanillaDormant.Contains(group[0])) continue;
            var lead = group[0].GetPlayer;
            if (lead == null) continue;
            var unit = new GhostUnit
            {
                Key = lead.ProfileId,
                Label = $"vanilla group ({lead.Profile?.Nickname} +{group.Count - 1})",
#if SPT5
                IsSavage = BotTypeUtils.IsScavSide(lead.Profile),
#else
                IsSavage = lead.Side == EPlayerSide.Savage,
#endif
                VanillaKey = kv.Key,
            };
            for (var m = 0; m < group.Count; m++)
            {
                // Spawns still initializing can coexist with sleepers until their next poll.
                // Only actual Ghosts participate in simulated fights.
                if (!_vanillaDormant.Contains(group[m])) continue;
                unit.VanillaBots.Add(group[m]);
                var memberReach = MemberVisibility(group[m], null, sniper: false).Reach;
                unit.Reach = Mathf.Max(unit.Reach, memberReach);
                if (SniperDetectionReach(group[m], 0) > 0)
                    unit.SniperReach = Mathf.Max(unit.SniperReach, MemberVisibility(group[m], null).Reach);
                unit.KillRange = Mathf.Max(unit.KillRange, WeaponKillRange(group[m].GetPlayer));
                unit.NightCapable |= HasNightVision(group[m]);
            }
            _ghostUnits.Add(unit);
        }
    }

    /// <summary>Engagement reach of one member: base range scaled by the best optic on the weapon in
    /// hand (current zoom, max as fallback). Cached: weapons rarely change.</summary>
    private float UnitMemberReach(BotOwner bot)
    {
        if (bot == null) return SkirmishBaseDetectRange;
        if (_opticCache.TryGetValue(bot, out var cached) && Time.time - cached.at < 5f)
            return Mathf.Min(SkirmishReachCap, SkirmishBaseDetectRange * cached.mag);

        var mag = 1f;
        try
        {
            var weapon = FightWeaponOf(bot);
            if (weapon != null)
            {
                foreach (var sight in weapon.GetItemComponentsInChildren<SightComponent>(false))
                {
                    var zoom = sight.GetCurrentOpticZoom();
                    if (zoom <= 1f) zoom = sight.GetMaxOpticZoom();
                    if (zoom > mag) mag = zoom;
                }
            }
        }
        catch
        {
            // Disposed/edge-case inventory — base reach.
        }
        _opticCache[bot] = (mag, Time.time);
        return Mathf.Min(SkirmishReachCap, SkirmishBaseDetectRange * mag);
    }

    // Night model. A unit with no night vision (NVG or thermal goggles on the head, thermal / NV scope on
    // the gun in hand) loses most of its detection reach in the dark, optics included: magnification does
    // not help an eye that sees nothing. It also fights at a handicap against a unit that can see (first
    // shots, target acquisition); two blind sides or two equipped sides stay even, they simply meet
    // closer. Darkness follows the raid clock: full from 22:30 to 04:30 with a one-hour ramp on each side.
    // Factory night is always dark; Factory day, Labs and the Labyrinth are lit interiors, never night.
    private const float NightBlindStrengthMul = 0.7f;
    private const string SpecialScopeParentId = "55818aeb4bdc2ddc698b456a"; // thermal and NV scopes

    private static float CurrentDarkness()
    {
        try
        {
            var world = Singleton<GameWorld>.Instance;
            if (world == null) return 0f;
            var map = (world.LocationId ?? "").ToLowerInvariant();
            if (map == "factory4_night") return 1f;
            if (map == "factory4_day" || map == "laboratory" || map == "labyrinth") return 0f;
            var gameTime = world.GameDateTime;
            if (gameTime == null) return 0f;
            var hour = (float)gameTime.Calculate().TimeOfDay.TotalHours;
            if (hour >= 22.5f || hour < 4.5f) return 1f;
            if (hour >= 21.5f) return Mathf.InverseLerp(21.5f, 22.5f, hour);
            if (hour < 5.5f) return 1f - Mathf.InverseLerp(4.5f, 5.5f, hour);
            return 0f;
        }
        catch
        {
            return 0f; // no clock on this map: treat as day, nothing changes
        }
    }

    private bool HasNightVision(BotOwner bot)
    {
        if (bot == null) return false;
        if (_nightVisionCache.TryGetValue(bot, out var cached) && Time.time - cached.at < 5f)
            return cached.has;
        var has = false;
        try
        {
            // NVG on the helmet: BSG's own flag, set when the headwear carries a NightVisionComponent.
            has = bot.NightVision is { HaveNightVision: true };
            var player = bot.GetPlayer;
            if (!has && player != null)
            {
                // Thermal goggles are a separate component that BSG's flag ignores.
#if SPT5
                if (player.Inventory?.Equipment?.GetSlot(EquipmentSlot.Headwear)?.ContainedItem?.TryCast<CompoundItem>() is { } headwear)
#else
                if (player.Inventory?.Equipment?.GetSlot(EquipmentSlot.Headwear)?.ContainedItem is CompoundItem headwear)
#endif
                {
                    foreach (var _ in headwear.GetItemComponentsInChildren<ThermalVisionComponent>())
                    {
                        has = true;
                        break;
                    }
                }
                // Thermal / NV scope on the weapon in hand (BSG's "special scopes").
#if SPT5
                if (!has && FightWeaponOf(bot)?.TryCast<Weapon>() is { } weapon)
#else
                if (!has && FightWeaponOf(bot) is Weapon weapon)
#endif
                {
                    foreach (var sight in weapon.GetItemComponentsInChildren<SightComponent>(false))
                    {
#if SPT5
                        if (sight.Item?.Template?.ParentId is not { HasValue: true } parent || parent.Value.ToString() != SpecialScopeParentId) continue;
#else
                        if (sight.Item?.Template?.ParentId?.ToString() != SpecialScopeParentId) continue;
#endif
                        has = true;
                        break;
                    }
                }
            }
        }
        catch
        {
            // Disposed/edge-case inventory: no night vision.
        }
        _nightVisionCache[bot] = (has, Time.time);
        return has;
    }

    private float NightFightMul(GhostUnit self, GhostUnit other)
        => _darkness > 0f && !self.NightCapable && other.NightCapable ? Mathf.Lerp(1f, NightBlindStrengthMul, _darkness) : 1f;

    /// <summary>
    /// Effective kill distance of the weapon in a member's hands: the game's own per-weapon
    /// bEffDist (what LookSensor uses for real shooting decisions), hard-capped when the LOADED
    /// round is multi-projectile — buckshot must never credit a 300m kill no matter the shotgun.
    /// Generous fallback when the weapon or ammo can't be read, so nothing new gets blocked.
    /// </summary>
    private float WeaponKillRange(Player p)
    {
        if (p == null) return DefaultKillRange;
        if (_killRangeCache.TryGetValue(p, out var cached) && Time.time - cached.at < 60f)
            return cached.range;

        var range = DefaultKillRange;
        try
        {
#if SPT5
            if (FightWeaponOf(p.AIData?.BotOwner)?.TryCast<Weapon>() is { } weapon)
#else
            if (FightWeaponOf(p.AIData?.BotOwner) is Weapon weapon)
#endif
            {
                range = Mathf.Max(25f, weapon.Template.bEffDist);
                var ammo = weapon.CurrentAmmoTemplate;
                if (ammo != null && ammo.ProjectileCount > 1)
                    range = Mathf.Min(range, BuckshotKillRangeCap);
            }
        }
        catch
        {
            // Disposed/edge-case inventory — keep the permissive default.
        }
        _killRangeCache[p] = (range, Time.time);
        return range;
    }

    private const float DefaultKillRange = 400f;
    private const float BuckshotKillRangeCap = 50f;

    /// <summary>Strength: per member, a difficulty-scaled base point (an impossible bot fights like 1.3
    /// easy ones) plus up to 1.5 for inventory worth; the total shaded by the squad's SAIN archetype.</summary>
    private static float UnitStrength(GhostUnit unit)
    {
        var total = 0f;
        for (var i = 0; i < unit.Agents.Count; i++)
            total += (DifficultyMul(unit.Agents[i].Bot) + Mathf.Min(1.5f, ItemPriceLookup.SumInventoryWorth(unit.Agents[i].Bot) / 400_000f)) * HealthMul(unit.Agents[i].Player);
        for (var i = 0; i < unit.VanillaBots.Count; i++)
            total += (DifficultyMul(unit.VanillaBots[i]) + Mathf.Min(1.5f, ItemPriceLookup.SumInventoryWorth(unit.VanillaBots[i]) / 400_000f)) * HealthMul(unit.VanillaBots[i].GetPlayer);
        return total * ArchetypeStrengthMul(unit);
    }

    /// <summary>A wounded fighter is a worse fighter: strength scales with overall HP down to 0.35x.
    /// Feeds back with post-fight attrition so chained wins get progressively riskier.</summary>
    private static float HealthMul(Player player)
    {
        try
        {
            var hp = player.HealthController.GetBodyPartHealth(EBodyPart.Common);
            if (hp.Maximum > 0f) return Mathf.Lerp(0.35f, 1f, hp.Current / hp.Maximum);
        }
        catch
        {
            // Torn-down health controller — neutral.
        }
        return 1f;
    }

    private static float DifficultyMul(BotOwner bot)
    {
        try
        {
            switch (bot?.Profile?.Info?.Settings?.BotDifficulty)
            {
                case BotDifficulty.easy: return 0.85f;
                case BotDifficulty.hard: return 1.15f;
                case BotDifficulty.impossible: return 1.3f;
            }
        }
        catch
        {
            // Torn-down profile — neutral.
        }
        return 1f;
    }

    /// <summary>Archetype shades apply only to PMC squads with a resolved SAIN personality
    /// (Personality stays null for scavs and vanilla units — they fight at face value).</summary>
    private static float ArchetypeStrengthMul(GhostUnit unit)
    {
        if (unit.Squad?.Personality == null) return 1f;
        switch (unit.Squad.Archetype)
        {
            case PersonalityArchetype.Timmy: return 0.8f;
            case PersonalityArchetype.Cautious: return 0.9f;
            case PersonalityArchetype.Aggressive: return 1.15f;
            case PersonalityArchetype.VeryAggressive: return 1.3f;
            default: return 1f;
        }
    }

    private static float ContactAggressionMul(GhostUnit a, GhostUnit b)
        => (ArchetypeContactMul(a) + ArchetypeContactMul(b)) * 0.5f;

    private static float ArchetypeContactMul(GhostUnit unit)
    {
        if (unit.Squad?.Personality == null) return 1f;
        switch (unit.Squad.Archetype)
        {
            case PersonalityArchetype.Timmy: return 0.85f;
            case PersonalityArchetype.Cautious: return 0.7f;
            case PersonalityArchetype.Aggressive: return 1.2f;
            case PersonalityArchetype.VeryAggressive: return 1.35f;
            default: return 1f;
        }
    }

    /// <summary>Real-fights mode: wake both units on contact and let the AI fight it out for real.
    /// Costs actual off-screen combat CPU, in exchange for fully authentic outcomes. The pair cooldown
    /// plus the 30s wake cooldown keep the encounter from re-triggering while they disengage.</summary>
    private void WakeBothForRealFight(GhostUnit a, GhostUnit b, float distance)
    {
        _windowFights++;
        Log.Info($"GHOST CONTACT at {distance:F0}m: {a.Label} vs {b.Label} — waking both for a real fight");
        WakeGhostUnit(a, $"ghost contact with {b.Label} at {distance:F0}m");
        WakeGhostUnit(b, $"ghost contact with {a.Label} at {distance:F0}m");
    }

    private void WakeGhostUnit(GhostUnit unit, string reason)
    {
        if (unit.Squad != null)
        {
            WakeSquad(unit.Squad, new(GhostWakeCause.RealFight, reason));
            return;
        }
        if (unit.VanillaKey != null && _vanillaGroups.TryGetValue(unit.VanillaKey, out var group))
            WakeVanillaGroup(unit.VanillaKey, group, new(GhostWakeCause.RealFight, reason));
    }

    private void ResolveFight(GhostUnit a, GhostUnit b, float distance, Vector3 posA, Vector3 posB)
    {
        // Range fitness: how comfortable each side is at this distance. The scoped side dominates a far
        // duel (its reach covers the distance, the other side's does not) and loses its edge up close.
        var rangeA = Mathf.Clamp(a.Reach / Mathf.Max(distance, 25f), 0.25f, 1.5f);
        var rangeB = Mathf.Clamp(b.Reach / Mathf.Max(distance, 25f), 0.25f, 1.5f);
        // Weapon fitness: the loaded gun's effective kill distance (bEffDist, buckshot hard-capped)
        // vs the duel distance — a buckshot squad at 300m fights at a fraction of its strength.
        var gunA = Mathf.Lerp(0.3f, 1f, Mathf.Clamp01(a.KillRange * 1.3f / Mathf.Max(distance, 10f)));
        var gunB = Mathf.Lerp(0.3f, 1f, Mathf.Clamp01(b.KillRange * 1.3f / Mathf.Max(distance, 10f)));
        var rollA = UnitStrength(a) * rangeA * gunA * NightFightMul(a, b) * Random.Range(0.7f, 1.3f);
        var rollB = UnitStrength(b) * rangeB * gunB * NightFightMul(b, a) * Random.Range(0.7f, 1.3f);
        var winner = rollA >= rollB ? a : b;
        var loser = rollA >= rollB ? b : a;
        var ratio = Mathf.Max(rollA, rollB) / Mathf.Max(0.1f, Mathf.Min(rollA, rollB));

        // Long-range realism: past ~250m real AI trades shots without landing kills, so far contacts
        // are mostly bloodless exchanges (the sounds still play). Close fights stay deadly.
        var rangeLethality = Mathf.Lerp(0.2f, 1f, Mathf.Clamp01(1f - (distance - 50f) / 300f));

        var loserDeaths = Mathf.Min(loser.Count, ProbRound((1 + (ratio > 1.6f ? 1 : 0) + (ratio > 2.5f ? 1 : 0)) * _lethality * rangeLethality));
        var winnerDeaths = ratio < 1.2f && winner.Count > 1 && Random.value < 0.4f * _lethality * rangeLethality ? 1 : 0;

        // How contested the exchange was: 1 = coin flip, 0 = total stomp. Drives the fight's duration,
        // the wound odds and the wound sizes.
        var closeness = Mathf.Clamp01(1f - (ratio - 1f) / 2f);

        // Fight window: stomps end fast, even fights drag on, and RANGE stretches everything — a
        // 350m duel takes ranging and aiming time, nobody lands instant kills out there (the distance
        // floor alone guarantees ~30s at 350m). A quarter of contacts go PROTRACTED: neither side
        // commits and they trade sporadic pot-shots for minutes.
        var dist01 = Mathf.Clamp01(distance / 350f);
        var duration = Random.Range(8f, 20f)
                       * Mathf.Lerp(0.6f, 1.6f, closeness)
                       * Mathf.Lerp(0.85f, 1.4f, dist01);
        var shotsPerSecond = Random.Range(1.2f, 2.2f);
        if (Random.value < 0.25f)
        {
            duration *= Random.Range(2.5f, 4f);
            shotsPerSecond = Random.Range(0.35f, 0.8f);
        }
        duration = Mathf.Max(duration, distance / 12f);

        var fight = new ActiveGhostFight
        {
            Winner = winner,
            Loser = loser,
            EndsAt = Time.time + duration,
            // Not every exchange draws blood: a stomp usually ends clean for the winner (a graze at
            // most), a coin-flip fight marks almost everyone, and losers always risk more.
            WinnerWoundChance = Mathf.Lerp(0.1f, 0.85f, closeness),
            LoserWoundChance = Mathf.Lerp(0.5f, 0.95f, closeness),
            WinnerWound = Random.Range(10f, 45f) * Mathf.Lerp(0.5f, 1.5f, closeness),
            LoserWound = Random.Range(25f, 60f),
        };
        // First blood comes later at range: close ambushes kill early in the window, long duels only
        // after a good stretch of aiming and repositioning.
        var killEarliest = Mathf.Lerp(0.2f, 0.45f, dist01);
        for (var i = 0; i < loserDeaths; i++) fight.LoserKillAts.Add(Time.time + duration * Random.Range(killEarliest, 0.95f));
        for (var i = 0; i < winnerDeaths; i++) fight.WinnerKillAts.Add(Time.time + duration * Random.Range(killEarliest, 0.95f));
        _activeFights.Add(fight);

        // Telemetry (raid-review renders the fight window in the replay).
        Api.OrbitTelemetry.PushGhostFight(new Api.OrbitGhostFight
        {
            AX = posA.x, AY = posA.y, AZ = posA.z,
            BX = posB.x, BY = posB.y, BZ = posB.z,
            Duration = duration,
            Casualties = loserDeaths + winnerDeaths,
        });

        // Pin both squads for the window: no ghost walking and no second fight mid-firefight.
        _unitFightingUntil[winner.Key] = fight.EndsAt;
        _unitFightingUntil[loser.Key] = fight.EndsAt;
        foreach (var bot in winner.VanillaBots) _nativeGhosts.Pin(bot, fight.EndsAt);
        foreach (var bot in loser.VanillaBots) _nativeGhosts.Pin(bot, fight.EndsAt);
        if (winner.Squad != null) winner.Squad.GhostFightUntil = fight.EndsAt;
        if (loser.Squad != null) loser.Squad.GhostFightUntil = fight.EndsAt;

        _windowFights++;
        Log.Info($"GHOST SKIRMISH at {distance:F0}m: {a.Label} (str {rollA:F1}, reach {a.Reach:F0}m, gun {a.KillRange:F0}m) vs {b.Label} (str {rollB:F1}, reach {b.Reach:F0}m, gun {b.KillRange:F0}m), {winner.Label} wins over {duration:F0}s, {loserDeaths + winnerDeaths} killed");

        if (_darkness > 0f)
            Log.Info($"GHOST SKIRMISH night: darkness {_darkness:F2}, {a.Label} nightVision={a.NightCapable} (x{NightFightMul(a, b):F2}), {b.Label} nightVision={b.NightCapable} (x{NightFightMul(b, a):F2})");
        QueueFightSounds(fight, a, posA, b, posB, loserDeaths + winnerDeaths, duration, shotsPerSecond);
        RegisterFightNoise(a, b, duration);
    }

    private bool UnitInFight(GhostUnit unit)
    {
        if (unit.Squad != null && Time.time < unit.Squad.GhostFightUntil) return true;
        foreach (var bot in unit.VanillaBots)
            if (_nativeGhosts.InFight(bot)) return true;
        return _unitFightingUntil.TryGetValue(unit.Key, out var until) && Time.time < until;
    }

    /// <summary>Advances the in-flight fight windows every frame: due casualties drop, a window whose
    /// participant woke escalates into a REAL fight, and when a window closes normally the survivors'
    /// wear lands (dormancy-silent) and the units are released.</summary>
    private void PumpGhostFights()
    {
        using var phaseTiming = TransitionPerformance.Measure(TransitionPhase.GhostFights);
        for (var i = _activeFights.Count - 1; i >= 0; i--)
        {
            var fight = _activeFights[i];
            try
            {
                if (HasSleepBlockedMember(fight.Winner) || HasSleepBlockedMember(fight.Loser))
                {
                    ReleaseFightPins(fight);
                    _activeFights.RemoveAt(i);
                    continue;
                }
                // Escalation: if either side woke mid-window (player proximity, scope, damage), the
                // other side wakes only if current weather, personal sight and physical LOS still
                // permit contact. Always drop the remaining scripted casualties and wear.
                if (UnitWokeMidFight(fight.Winner) || UnitWokeMidFight(fight.Loser))
                {
                    if (TryFindGhostContact(fight.Winner, fight.Loser, out var a, out var b, out _, out _, out _, out _, out _, allowExtractContact: false)
                        && ClearFightLos(a, b))
                    {
                        Log.Info($"GHOST SKIRMISH: {fight.Winner.Label} vs {fight.Loser.Label} escalated to a REAL fight (a side woke mid-window)");
                        WakeGhostUnit(fight.Winner, "ghost fight escalation");
                        WakeGhostUnit(fight.Loser, "ghost fight escalation");
                    }
                    else
                    {
                        Log.Info($"GHOST WEATHER: escalation cancelled between {fight.Winner.Label} and {fight.Loser.Label}; no current visual contact");
                        PerformanceJournal.Event("ghost-weather-no-escalation", detail: fight.Winner.Key + "|" + fight.Loser.Key);
                    }
                    ReleaseFightPins(fight);
                    _activeFights.RemoveAt(i);
                    continue;
                }

                ExecuteDueKills(fight.LoserKillAts, fight.Loser, fight.Winner);
                ExecuteDueKills(fight.WinnerKillAts, fight.Winner, fight.Loser);
                if (!HasLivingFightMember(fight.Winner) || !HasLivingFightMember(fight.Loser))
                {
                    ReleaseFightPins(fight);
                    _activeFights.RemoveAt(i);
                    continue;
                }
                if (Time.time < fight.EndsAt) continue;
                ApplyFightAttrition(fight.Winner, fight.Loser, fight.WinnerWoundChance, fight.WinnerWound);
                ApplyFightAttrition(fight.Loser, fight.Winner, fight.LoserWoundChance, fight.LoserWound);
                StopFightSounds(fight.AudioId);
                _activeFights.RemoveAt(i);
            }
            catch (System.Exception e)
            {
                // Drop the broken fight rather than retrying it every frame (BSG swallows tick exceptions).
                Log.Error($"GHOST SKIRMISH: fight pump failed, dropping the fight: {e.Message}");
                StopFightSounds(fight.AudioId);
                _activeFights.RemoveAt(i);
            }
        }
    }

    private bool UnitWokeMidFight(GhostUnit unit)
    {
        for (var i = 0; i < unit.Agents.Count; i++)
        {
            var agent = unit.Agents[i];
            if (agent?.Player != null && agent.Player.HealthController is { IsAlive: true } && !agent.IsDormant)
                return true;
        }
        for (var i = 0; i < unit.VanillaBots.Count; i++)
        {
            var bot = unit.VanillaBots[i];
            if (bot != null && !bot.IsDead && !_vanillaDormant.Contains(bot))
                return true;
        }
        return false;
    }

    private static bool HasSleepBlockedMember(GhostUnit unit)
    {
        foreach (var agent in unit.Agents)
            if (Orbit.Api.OrbitBotControl.IsBotSleepBlocked(agent.Bot)) return true;
        foreach (var bot in unit.VanillaBots)
            if (Orbit.Api.OrbitBotControl.IsBotSleepBlocked(bot)) return true;
        return false;
    }

    private void ReleaseFightPins(ActiveGhostFight fight)
    {
        StopFightSounds(fight.AudioId);
        _unitFightingUntil.Remove(fight.Winner.Key);
        _unitFightingUntil.Remove(fight.Loser.Key);
        foreach (var bot in fight.Winner.VanillaBots) _nativeGhosts.Pin(bot, 0f);
        foreach (var bot in fight.Loser.VanillaBots) _nativeGhosts.Pin(bot, 0f);
        if (fight.Winner.Squad != null) fight.Winner.Squad.GhostFightUntil = -999f;
        if (fight.Loser.Squad != null) fight.Loser.Squad.GhostFightUntil = -999f;
    }

    private void ExecuteDueKills(List<float> killAts, GhostUnit victims, GhostUnit killers)
    {
        for (var i = killAts.Count - 1; i >= 0; i--)
        {
            if (Time.time < killAts[i]) continue;
            killAts.RemoveAt(i);
            KillRandomMember(victims, killers);
        }
    }

    private static readonly EBodyPart[] AttritionParts = { EBodyPart.LeftArm, EBodyPart.RightArm, EBodyPart.LeftLeg, EBodyPart.RightLeg };

    private void ApplyFightAttrition(GhostUnit unit, GhostUnit opposing, float woundChance, float perMemberDamage)
    {
        for (var i = 0; i < unit.Agents.Count; i++)
        {
            if (Random.value > woundChance) continue;
            var agent = unit.Agents[i];
            if (!agent.IsDormant || !HasEligibleAttacker(opposing, unit, agent.Bot)) continue;
            if (!WoundSurvivor(agent.Player, perMemberDamage)) continue;
            // Rebase the damage-wake baselines so fight wear never wakes the squad (the whole point of
            // the limiter). Real enemy damage still compares against the NEW baseline and wakes as usual.
            // The drop timestamp delays both the simulated self-care and any re-sleep after a real wake.
            agent.DormantHpBaseline = TotalHp(agent);
            agent.LastPollHp = agent.DormantHpBaseline;
            agent.LastHpDropTime = Time.time;
        }
        for (var i = 0; i < unit.VanillaBots.Count; i++)
        {
            if (Random.value > woundChance) continue;
            var bot = unit.VanillaBots[i];
            if (!_vanillaDormant.Contains(bot) || !HasEligibleAttacker(opposing, unit, bot)) continue;
            var beforeHp = VanillaHp(bot);
            if (!WoundSurvivor(bot.GetPlayer, perMemberDamage)) continue;
            _vanillaHpBaseline[bot] = VanillaHp(bot);
            _nativeGhosts.RecordSimulatedWound(bot, beforeHp, _vanillaHpBaseline[bot]);
            _vanillaLastHp[bot] = _vanillaHpBaseline[bot];
            _vanillaHpDropAt[bot] = Time.time;
        }
    }

    private static bool WoundSurvivor(Player player, float damage)
    {
        try
        {
            var hc = player?.ActiveHealthController;
            if (hc is not { IsAlive: true }) return false;
            // Plain HP loss, no hit processing: ApplyDamage rolled real bleeds and fractures on the
            // sleeper, and a bleed ticking on the inactive body tripped the damage wake seconds after
            // the window closed. Both sides then met awake and fought for real (release-raid logs:
            // damage wake, awakeBot wake, then minutes of combat/proximity blocks).
            hc.ChangeHealth(AttritionParts[Random.Range(0, AttritionParts.Length)], -damage, default);
            return true;
        }
        catch
        {
            // Half-despawned survivor — skip the wound.
            return false;
        }
    }

    /// <summary>Simulated self-care: wounded sleepers slowly patch themselves up off-screen, the way an
    /// awake bot would between fights. Regen starts once the last HP drop is old enough, never repairs a
    /// destroyed part (that takes a real surgery kit at a real wake), and rebases the damage-wake
    /// baselines as it goes so the healing itself never wakes anyone and later REAL damage still
    /// compares against fresh HP.</summary>
    private void HealDormantWounded()
    {
        var heal = GhostHealPerSecond * PollIntervalSeconds;
        for (var i = 0; i < _dormantAgents.Count; i++)
        {
            var agent = _dormantAgents[i];
            try
            {
                if (Time.time - agent.LastHpDropTime < GhostHealDelaySeconds) continue;
                if (!HealWeakestPart(agent.Player, heal)) continue;
                agent.DormantHpBaseline = TotalHp(agent);
                agent.LastPollHp = agent.DormantHpBaseline;
            }
            catch
            {
                // Despawning body mid-iteration — never break the poll.
            }
        }
        foreach (var bot in _vanillaDormant)
        {
            try
            {
                if (_vanillaHpDropAt.TryGetValue(bot, out var dropAt) && Time.time - dropAt < GhostHealDelaySeconds) continue;
                var beforeHp = VanillaHp(bot);
                if (!HealWeakestPart(bot.GetPlayer, heal)) continue;
                _vanillaHpBaseline[bot] = VanillaHp(bot);
                _nativeGhosts.RecordSimulatedHealing(bot, beforeHp, _vanillaHpBaseline[bot]);
                _vanillaLastHp[bot] = _vanillaHpBaseline[bot];
            }
            catch
            {
                // Despawning body mid-iteration — never break the poll.
            }
        }
    }

    private static readonly EBodyPart[] HealableParts =
        { EBodyPart.Head, EBodyPart.Chest, EBodyPart.Stomach, EBodyPart.LeftArm, EBodyPart.RightArm, EBodyPart.LeftLeg, EBodyPart.RightLeg };

    private static bool HealWeakestPart(Player player, float amount)
    {
        var hc = player?.ActiveHealthController;
        if (hc is not { IsAlive: true }) return false;
        var weakest = EBodyPart.Common;
        var worstFrac = 1f;
        for (var i = 0; i < HealableParts.Length; i++)
        {
            var hp = hc.GetBodyPartHealth(HealableParts[i]);
            if (hp.Maximum <= 0f || hp.Current <= 0f || hp.AtMaximum) continue;
            var frac = hp.Current / hp.Maximum;
            if (frac < worstFrac)
            {
                worstFrac = frac;
                weakest = HealableParts[i];
            }
        }
        if (weakest == EBodyPart.Common) return false;
        hc.ChangeHealth(weakest, amount, default);
        return true;
    }

    /// <summary>Probabilistic rounding: a 1.4 casualty budget kills 1 bot 60% of the time, 2 otherwise.</summary>
    private static int ProbRound(float value)
    {
        var floor = Mathf.FloorToInt(value);
        return floor + (Random.value < value - floor ? 1 : 0);
    }

    /// <summary>
    /// Audible exchange of fire for a simulated fight: a burst of authentic shot sounds (each side's
    /// own weapon sound banks) spread over a few seconds at the fighters' positions. Skipped entirely
    /// when no human is close enough to hear.
    /// </summary>
    private void QueueFightSounds(ActiveGhostFight fight, GhostUnit a, Vector3 posA, GhostUnit b, Vector3 posB, int casualties, float duration, float shotsPerSecond)
    {
        if (!_cfg.GhostFightSounds) return;

        // Shot count follows the window at the fight's own firing rate (protracted fights trade
        // sporadic pot-shots, not a continuous mag dump), capped to bound the queue.
        var shots = Mathf.Min(90, Mathf.RoundToInt(duration * shotsPerSecond) + casualties * 3);

        // Every member fires its own gun from its own spot (a 3-man squad is heard as three weapons):
        // each side's half of the budget is split between its members with a random skew.
        _shooters.Clear();
        CollectShooters(a, shots / 2, _shooters);
        var sideBStart = _shooters.Count;
        CollectShooters(b, shots - shots / 2, _shooters);
        var profileA = sideBStart > 0 ? _shooters[0].ProfileId : null;
        var profileB = _shooters.Count > sideBStart ? _shooters[sideBStart].ProfileId : null;
        fight.AudioId = System.Guid.NewGuid().ToString("N");
        var engagementDistance = Vector3.Distance(posA, posB);
        for (var i = 0; i < _shooters.Count; i++)
        {
            var shooter = _shooters[i];
            var sound = WeaponSoundFromProfile(shooter.ProfileId);
            var weapon = Api.GhostWeaponProfile.From(WeaponFromProfile(shooter.ProfileId), sound, engagementDistance);
            var (offset, scale) = i < sideBStart
                ? Api.GhostShotScheduler.SideStagger(i, sideBStart)
                : Api.GhostShotScheduler.SideStagger(i - sideBStart, _shooters.Count - sideBStart);
            shooter.ShotTimes = Api.GhostShotScheduler.Schedule(weapon, shooter.Shots, duration, offset, scale);
            var longestPause = 0f;
            for (var j = 1; j < shooter.ShotTimes.Count; j++)
                longestPause = Mathf.Max(longestPause, shooter.ShotTimes[j] - shooter.ShotTimes[j - 1]);
            Log.Debug($"GHOST AUDIO PLAN: shooter={shooter.ProfileId} mode={weapon.Mode} shots={shooter.ShotTimes.Count}/{shooter.Shots} duration={duration:F1}s maxGap={longestPause:F1}s");
            _shooters[i] = shooter;
            fight.AudioShooters.Add(shooter.ProfileId);
        }

        // Fika bridge (Orbit.Fika addon): raised before the local earshot gate, because audibility
        // is a per-listener judgement and each co-op client replays the burst against its own ears.
        Api.OrbitEvents.RaiseGhostFightSounds(new Api.OrbitEvents.GhostFightSounds
        {
            FightId = fight.AudioId,
            PosA = posA,
            PosB = posB,
            ProfileA = profileA,
            ProfileB = profileB,
            Shots = shots,
            Duration = duration,
            Shooters = new List<Api.OrbitEvents.GhostShooter>(_shooters),
        });

        const float earshotSqr = 1500f * 1500f;
        var listenerDist = Mathf.Sqrt(Mathf.Min(MinSqrDistanceToHumans(posA), MinSqrDistanceToHumans(posB)));
        if (listenerDist * listenerDist > earshotSqr)
        {
            Log.Debug($"GHOST FIGHT SOUNDS: skipped, closest human {listenerDist:F0}m is out of earshot");
            return;
        }

        if (_shooters.Count == 0)
        {
            Log.Debug("GHOST FIGHT SOUNDS: skipped, no weapon sound player resolved on either side");
            return;
        }

        Log.Info($"GHOST FIGHT SOUNDS: queueing up to {shots} shots from {_shooters.Count} shooter(s) over {duration:F1}s, closest human {listenerDist:F0}m");
        for (var i = 0; i < _shooters.Count; i++)
        {
            var shooter = _shooters[i];
            var sound = WeaponSoundFromProfile(shooter.ProfileId);
            if (sound == null) continue;
            var weapon = Api.GhostWeaponProfile.From(WeaponFromProfile(shooter.ProfileId), sound, engagementDistance);
            Log.Debug($"GHOST FIGHT SOUNDS: {(i < sideBStart ? "A" : "B")} {DescribeShooter(shooter.ProfileId, sound)}, mode {weapon.Mode} {weapon.CyclicRpm:F0}/{weapon.SemiRpm:F0}rpm bursts {weapon.BurstShare:P0} at {engagementDistance:F0}m, {shooter.Shots} shot(s)");
            QueueShooterShots(sound, weapon, shooter, fight.AudioId);
        }
    }

    private readonly List<Api.OrbitEvents.GhostShooter> _shooters = new();
    private readonly List<(string profile, Vector3 pos, float weight)> _shooterScratch = new();

    /// <summary>Splits one side's shot budget across its members that have a weapon sound player,
    /// with a random skew so the split never sounds mechanical. Members without a resolvable weapon
    /// (nothing in hands, despawning) are skipped and their share goes to the others.</summary>
    private void CollectShooters(GhostUnit unit, int budget, List<Api.OrbitEvents.GhostShooter> into)
    {
        if (budget <= 0) return;
        _shooterScratch.Clear();
        var totalWeight = 0f;
        for (var i = 0; i < unit.Count; i++)
        {
            var player = i < unit.Agents.Count ? unit.Agents[i].Player : unit.VanillaBots[i - unit.Agents.Count].GetPlayer;
            var profileId = player?.ProfileId;
            if (profileId == null || WeaponSoundFromProfile(profileId) == null) continue;
            var weight = Random.Range(0.5f, 1.5f);
            _shooterScratch.Add((profileId, player.Position, weight));
            totalWeight += weight;
        }
        if (_shooterScratch.Count == 0) return;

        var assigned = 0;
        for (var i = 0; i < _shooterScratch.Count; i++)
        {
            var (profile, pos, weight) = _shooterScratch[i];
            var share = i == _shooterScratch.Count - 1
                ? budget - assigned
                : Mathf.Max(1, Mathf.RoundToInt(budget * weight / totalWeight));
            share = Mathf.Min(share, budget - assigned);
            if (share <= 0) continue;
            assigned += share;
            into.Add(new Api.OrbitEvents.GhostShooter { ProfileId = profile, Position = pos, Shots = share });
        }
    }

    private void QueueShooterShots(WeaponSoundPlayer sound, Api.GhostWeaponProfile weapon, Api.OrbitEvents.GhostShooter shooter, string fightId)
    {
        if (sound == null || shooter.ShotTimes == null) return;
        // One entry per TRIGGER PULL, not per round: an automatic weapon's Body clip is a 16-round loop
        // that must be started once and cut, see GhostShotPlayback.
        var pulls = Api.GhostShotPlayback.GroupTriggerPulls(shooter.ShotTimes, weapon, sound.IsAutoWeapon);
        for (var i = 0; i < pulls.Count; i++)
        {
            _pendingShots.Add(new PendingShot
            {
                FightId = fightId, ProfileId = shooter.ProfileId,
                At = Time.time + pulls[i].At,
                // A shooter shifts around its own spot between shots, it never teleports.
                Pos = shooter.Position + new Vector3(Random.Range(-1.5f, 1.5f), 0f, Random.Range(-1.5f, 1.5f)),
                Sound = sound,
                Rounds = pulls[i].Rounds,
            });
        }
    }

    private Weapon WeaponFromProfile(string profileId)
    {
        try
        {
#if SPT5
            return profileId == null ? null : _gameWorld.GetAlivePlayerByProfileID(profileId)?.HandsController?.Item?.TryCast<Weapon>();
#else
            return profileId == null ? null : _gameWorld.GetAlivePlayerByProfileID(profileId)?.HandsController?.Item as Weapon;
#endif
        }
        catch
        {
            return null;
        }
    }

    private WeaponSoundPlayer WeaponSoundFromProfile(string profileId)
    {
        try
        {
#if SPT5
            return profileId == null ? null : Il2Cpp.AliveBridge(_gameWorld, profileId)?.WeaponSoundPlayer;
#else
            return profileId == null ? null : _gameWorld.GetAlivePlayerBridgeByProfileID(profileId)?.WeaponSoundPlayer;
#endif
        }
        catch
        {
            return null;
        }
    }

    /// <summary>Distant gunshots in EFT come from the BODY bank: it blends its clips by distance
    /// (PickClips inside PlayAtPoint picks the far "crack" variants), exactly like FireBullet
    /// does for real shots. Tails are only the close-range reverb layer: playing them alone at distance
    /// sounds dull and identical for every weapon (community report: "everything sounds like .50BMG").
    /// A suppressed weapon's sound player is flagged IsSilenced by the game, so its ghost shots use the
    /// silenced body and stay authentically quiet.</summary>
    private static SoundBank PickGhostBank(WeaponSoundPlayer sound)
    {
        // SPT 5.0 port: 1.3.5's WeaponSoundPlayer has no Tail/TailSilenced banks.
        return sound.IsSilenced
#if SPT5
            ? (sound.BodySilenced != null ? sound.BodySilenced : sound.Body)
            : sound.Body;
#else
            ? (sound.BodySilenced != null ? sound.BodySilenced
                : sound.Body != null ? sound.Body : sound.TailSilenced)
            : (sound.Body != null ? sound.Body : sound.Tail);
#endif
    }

    /// <summary>Debug-level description of one side of a ghost fight: who fires what, through which
    /// bank. Lets a raid log confirm the shots match the weapon actually in the shooter's hands.</summary>
    private string DescribeShooter(string profileId, WeaponSoundPlayer sound)
    {
        try
        {
            var player = profileId == null ? null : _gameWorld.GetAlivePlayerByProfileID(profileId);
            var nick = player?.Profile?.Nickname ?? "?";
#if SPT5
            var weapon = player?.HandsController?.Item?.TryCast<Weapon>() is { } w ? w.LocalizedName() : "(nothing in hands)";
#else
            var weapon = player?.HandsController?.Item is Weapon w ? w.LocalizedName() : "(nothing in hands)";
#endif
            var bank = PickGhostBank(sound);
            return $"{nick} firing {weapon}: {(sound.IsAutoWeapon ? "auto" : "semi/bolt")}, " +
                   $"{(sound.IsSilenced ? "suppressed" : "unsuppressed")}, bank '{(bank != null ? bank.name : "none")}'" +
                   $"{(bank != null ? $" rolloff {bank.Rolloff:F0}m" : "")}";
        }
        catch
        {
            return "(shooter despawned)";
        }
    }

    private void PumpGhostFightShots()
    {
        using var phaseTiming = TransitionPerformance.Measure(TransitionPhase.GhostShots);
        var audio = Singleton<BetterAudio>.Instance;
        if (audio == null)
        {
            _pendingShots.Clear();
            return;
        }
        for (var i = _pendingShots.Count - 1; i >= 0; i--)
        {
            var shot = _pendingShots[i];
            if (Time.time < shot.At) continue;
            _pendingShots.RemoveAt(i);
            try
            {
                var listenerDist = Mathf.Sqrt(MinSqrDistanceToHumans(shot.Pos));
                if (shot.IsTail)
                {
                    using (TransitionPerformance.Measure(TransitionPhase.GhostAudioTail))
                        Api.GhostShotPlayback.PlayTail(audio, shot.Sound, shot.LoopSource, shot.Pos, listenerDist);
                    continue;
                }
                if (!GhostShooterCanPlay(shot.ProfileId))
                {
                    CancelGhostShooter(shot.ProfileId);
                    // Cancellation may remove earlier entries in this reverse iteration.
                    i = Mathf.Min(i, _pendingShots.Count);
                    continue;
                }
                var rounds = Mathf.Max(1, shot.Rounds);
                BetterSource source;
                float tailDelay;
                using (TransitionPerformance.Measure(TransitionPhase.GhostAudioPlay))
                    source = Api.GhostShotPlayback.Play(audio, shot.Sound, shot.Pos, listenerDist, rounds, out tailDelay);
                if (source == null)
                {
                    _windowShotsDropped += rounds;
                    continue;
                }
                _windowShotsPlayed += rounds;
                if (tailDelay > 0f)
                {
                    _pendingShots.Add(new PendingShot
                    {
                        At = Time.time + tailDelay, Pos = shot.Pos, Sound = shot.Sound, IsTail = true, LoopSource = source,
                        FightId = shot.FightId, ProfileId = shot.ProfileId,
                    });
                }
            }
            catch
            {
                // A despawned weapon/sound player mid-burst — drop the shot.
            }
        }
    }

    /// <summary>
    /// The fight itself is gated on LoS between the two CLOSEST members, but casualties are attributed
    /// per-pair: the victim must be visible to its killer or RR draws kill lines through mountains
    /// (raid 8: one Rat credited with 300m+ kills on bots behind a ridge). Victims are tried in random
    /// order, the killer is the nearest opposing survivor with clear terrain LoS; if no pair sees each
    /// other, the casualty is dropped.
    /// </summary>
    private void KillRandomMember(GhostUnit unit, GhostUnit opposing)
    {
        if (unit.Count == 0) return;
        var start = Random.Range(0, unit.Count);
        for (var n = 0; n < unit.Count; n++)
        {
            var idx = (start + n) % unit.Count;
            // Mid-window kill: a victim that woke since the fight started is no longer a valid
            // scripted casualty (imagine one dropping dead in front of the player) — try another.
            var stillDormant = idx < unit.Agents.Count
                ? unit.Agents[idx].IsDormant
                : _vanillaDormant.Contains(unit.VanillaBots[idx - unit.Agents.Count]);
            if (!stillDormant) continue;
            var killer = PickEligibleKiller(opposing, unit, MemberBot(unit, idx));
            if (killer == null) continue;
            if (idx < unit.Agents.Count)
            {
                var victim = unit.Agents[idx];
                unit.Agents.RemoveAt(idx);
                KillGhostAgent(victim, killer);
            }
            else
            {
                var victim = unit.VanillaBots[idx - unit.Agents.Count];
                unit.VanillaBots.Remove(victim);
                KillGhostVanilla(victim, killer);
            }
            return;
        }
        Log.Debug($"GHOST SKIRMISH: no in-range line-of-sight killer/victim pair between {opposing.Label} and {unit.Label} — casualty dropped");
    }

    /// <summary>Strict fight line-of-sight: three rays (head height, chest height, head height
    /// shifted 1.2m sideways) must all be clear. Catches the tree-trunk gaps a single ray slips through.</summary>
    private static bool ClearFightLos(Vector3 posA, Vector3 posB)
    {
        var side = Vector3.Cross((posB - posA).normalized, Vector3.up) * 1.2f;
        return RayClear(posA + new Vector3(0f, 1.6f, 0f), posB + new Vector3(0f, 1.6f, 0f))
               && RayClear(posA + new Vector3(0f, 0.8f, 0f), posB + new Vector3(0f, 0.8f, 0f))
               && RayClear(posA + new Vector3(0f, 1.6f, 0f) + side, posB + new Vector3(0f, 1.6f, 0f) + side);
    }

    private static bool RayClear(Vector3 from, Vector3 to)
    {
        var d = to - from;
        return !Physics.Raycast(from, d.normalized, d.magnitude, LayersMaskController.HighPolyWithTerrainMask);
    }

    private readonly List<(Player player, float weight)> _killerCandidates = new();

    /// <summary>Credited killer for a simulated casualty: a weighted random draw among the opposing
    /// survivors whose gun can plausibly make the shot (a buckshot shotgun never gets a 300m kill even
    /// when its SVD squadmate is dead) and who have a clear line of sight, or form a nearby extract
    /// camper contact. Weighted by gun fitness at
    /// that distance, not "the closest", so kills spread across the squad: with nearest-wins every
    /// simulated kill of a squad landed on whoever walked in front (release-raid logs).</summary>
    private Player PickEligibleKiller(GhostUnit unit, GhostUnit targets, BotOwner target)
    {
        _killerCandidates.Clear();
        var targetPos = target.GetPlayer.Position;
        var total = 0f;
        for (var i = 0; i < unit.Count; i++)
        {
            var p = i < unit.Agents.Count ? unit.Agents[i].Player : unit.VanillaBots[i - unit.Agents.Count].GetPlayer;
            if (p == null) continue;
            var d = Vector3.Distance(p.Position, targetPos);
            var maxShot = WeaponKillRange(p) * 1.3f;
            if (d > maxShot || !CanEngageGhostTarget(unit, MemberBot(unit, i), targets, target)) continue;
            // Same fitness curve as the fight roll: a gun comfortably inside its reach is favoured,
            // one at the edge of it still gets a share.
            var weight = Mathf.Lerp(0.3f, 1f, Mathf.Clamp01(maxShot / Mathf.Max(d, 10f) - 1f));
            _killerCandidates.Add((p, weight));
            total += weight;
        }
        if (_killerCandidates.Count == 0) return null;

        var roll = Random.value * total;
        for (var i = 0; i < _killerCandidates.Count; i++)
        {
            roll -= _killerCandidates[i].weight;
            if (roll <= 0f) return _killerCandidates[i].player;
        }
        return _killerCandidates[_killerCandidates.Count - 1].player;
    }

    /// <summary>
    /// Lethal chest hit carrying the killer's player bridge, so EFT routes the death through
    /// OnBeenKilledByAggressor: raid-review gets its kill feed entry and death marker, and ORBIT's
    /// corpse registration credits the killer squad, exactly like a real firefight kill.
    /// </summary>
    private void KillWithAttribution(Player victim, Player killer)
    {
        // Includes synchronous engine and mod death callbacks, not only ORBIT's own work.
        using var timing = TransitionPerformance.Measure(TransitionPhase.GhostDeathDamage);
        using var deathContext = GhostDeathDiagnostics.Begin(victim);
        EFT.Ballistics.DamageInfo damageInfo;
        using (TransitionPerformance.Measure(TransitionPhase.GhostDeathInfo))
        {
            damageInfo = new EFT.Ballistics.DamageInfo
            {
                DamageType = EDamageType.Bullet,
                Damage = 500f,
                HitPoint = victim.Position + new Vector3(0f, 1.3f, 0f),
                Direction = killer != null ? (victim.Position - killer.Position).normalized : Vector3.forward,
            };
            if (killer != null)
            {
#if SPT5
                try { damageInfo.Player = Il2Cpp.AliveBridge(_gameWorld, killer.ProfileId); }
#else
                try { damageInfo.Player = _gameWorld.GetAlivePlayerBridgeByProfileID(killer.ProfileId); }
#endif
                catch { }
                // Killfeed cosmetics: name the killer's in-hands weapon when there is one.
                try { damageInfo.Weapon = killer.HandsController?.Item; }
                catch { }
            }

        }

        // MUST go through the Player-level entry point: ApplyDamageInfo is what sets LastAggressor
        // before the health controller kills, and OnDead only routes through OnBeenKilledByAggressor
        // (raid-review's kill feed hook, EFT's own aggressor stats) when LastAggressor is non-null.
        // Hitting ActiveHealthController.ApplyDamage directly produces an anonymous death: real corpse,
        // no kill feed, no death marker (raid 7 lesson).
        using (TransitionPerformance.Measure(TransitionPhase.GhostDeathChest))
            victim.ApplyDamageInfo(damageInfo, EBodyPart.Chest, EBodyPartColliderType.RibcageUp, 0f);
        if (victim.ActiveHealthController is { IsAlive: true })
            using (TransitionPerformance.Measure(TransitionPhase.GhostDeathHead))
                victim.ApplyDamageInfo(damageInfo, EBodyPart.Head, EBodyPartColliderType.HeadCommon, 0f);
        if (victim.ActiveHealthController is { IsAlive: true })
            using (TransitionPerformance.Measure(TransitionPhase.GhostDeathFallback))
                victim.ActiveHealthController.Kill(EDamageType.Bullet); // last-resort unattributed
    }

    /// <summary>Re-activates the body, then kills it through the normal death pipeline: ragdoll, corpse
    /// registration, RemoveAgent (which also finalises our dormancy bookkeeping via OnAgentRemoved).</summary>
    private void KillGhostAgent(Agent victim, Player killer)
    {
        using var timing = PerformanceJournal.Measure(TransitionPhase.GhostDeath, "ghost-death",
            profile: victim.Player?.ProfileId, always: true, details: true);
        using (TransitionPerformance.Measure(TransitionPhase.GhostDeathPrepare))
        {
            GhostWeaponVisuals.Wake(victim.Player);
            victim.IsDormant = false;
            _dormantAgents.Remove(victim);
            DormantProfileIds.Remove(victim.Player.ProfileId);
            CancelGhostShooter(victim.Player.ProfileId);
        }
        try
        {
            using (TransitionPerformance.Measure(TransitionPhase.GhostDeathRestore))
            {
                var bot = victim.Bot;
                UnthrottleBrain(bot);
                using (TransitionPerformance.Measure(TransitionPhase.WakeBody))
                    bot.gameObject.SetActive(true);
#if SPT5
                UnpausePatrol(bot);
#else
                bot.PatrollingData.Unpause();
#endif
                bot.PostActivate();
            }
            Log.Info($"GHOST SKIRMISH: {victim} killed in action by {killer?.Profile?.Nickname ?? "?"}");
            KillWithAttribution(victim.Player, killer);
        }
        catch (System.Exception e)
        {
            Log.Error($"GHOST SKIRMISH: killing {victim} failed: {e}");
        }
    }

    private void KillGhostVanilla(BotOwner victim, Player killer)
    {
        using var timing = PerformanceJournal.Measure(TransitionPhase.GhostDeath, "ghost-death",
            profile: victim.ProfileId, always: true, details: true);
        bool native;
        using (TransitionPerformance.Measure(TransitionPhase.GhostDeathPrepare))
        {
            GhostWeaponVisuals.Wake(victim.GetPlayer);
            native = _nativeGhosts.Remove(victim);
            _vanillaDormant.Remove(victim);
            UnthrottleBrain(victim);
            DormantProfileIds.Remove(victim.GetPlayer?.ProfileId);
            CancelGhostShooter(victim.GetPlayer?.ProfileId);
        }
        try
        {
            using (TransitionPerformance.Measure(TransitionPhase.GhostDeathRestore))
            {
                using (TransitionPerformance.Measure(TransitionPhase.WakeBody))
                    victim.gameObject.SetActive(true);
#if SPT5
                if (!native) UnpausePatrol(victim);
#else
                if (!native) victim.PatrollingData.Unpause();
#endif
                victim.PostActivate();
                if (native) NativeGhostSystem.ResyncAfterWake(victim);
            }
            Log.Info($"GHOST SKIRMISH: vanilla {victim.GetPlayer?.Profile?.Nickname} killed in action by {killer?.Profile?.Nickname ?? "?"}");
            KillWithAttribution(victim.GetPlayer, killer);
        }
        catch (System.Exception e)
        {
            Log.Error($"GHOST SKIRMISH: killing vanilla {victim.GetPlayer?.Profile?.Nickname} failed: {e}");
        }
    }

    // ── Vanilla (non-ORBIT) sleepers ────────────────────────────────────

    /// <summary>
    /// Native side of the per-type policy: eligible AI without an ORBIT Agent retain their own driver.
    /// Standard types use the normal distance and population floor; other native types require their
    /// type toggle. Native movement preserves supported decisions and routes without takeover.
    /// Groups sleep and wake per BSG BotsGroup. Disabling native movement restores stationary sleep.
    /// </summary>
    private void CollectVanillaGroups()
    {
        foreach (var group in _vanillaGroups.Values) { group.Clear(); _vanillaGroupPool.Push(group); }
        _vanillaGroups.Clear();

        var players = _gameWorld.AllAlivePlayersList;
        for (var i = 0; i < players.Count; i++)
        {
            var player = players[i];
            if (player == null) continue;
            try
            {
                if (!player.AIData.IsAI) continue;
                var owner = player.AIData.BotOwner;
                if (owner == null) continue;
                if (Orbit.Api.OrbitBotControl.IsBotSleepBlocked(owner)) continue;
                AwakeVisionDiagnostics.Observe(owner);
                var agent = _botRoster.GetAgent(owner);
                if (agent != null)
                {
                    NativeAwakeGrenadeDiagnostics.ObserveAgent(owner, agent.IsDormant);
                    // A late brain registration transfers ownership back to the normal circuit.
                    if (WakeVanillaBot(owner) && agent.Squad != null)
                        ProtectWake(agent.Squad, agent.Squad, new GhostWakeReason(GhostWakeCause.GroupChanged, null));
                    continue;
                }
                var role = owner.Profile?.Info?.Settings?.Role;
                if (role == WildSpawnType.shooterBTR) continue; // never touch the BTR
                // Keep explicitly awake members in the group and in the awake count.
                // Dropping them here would let the rest of the group sleep without them.
                if (!UsesNativeSleepPolicy(owner) && AllowsGhost(owner)) continue;

                // A dead body that is still dormant must be re-activated NOW (hidden corpse otherwise).
                if (player.HealthController is not { IsAlive: true } || owner.IsDead)
                {
                    NativePatrolDiagnostics.Forget(owner);
                    NativeGhostDiagnostics.Forget(owner);
                    if (_vanillaDormant.Remove(owner))
                    {
                        GhostWeaponVisuals.Wake(owner.GetPlayer);
                        _nativeGhosts.Remove(owner);
                        UnthrottleBrain(owner);
                        DormantProfileIds.Remove(player.ProfileId);
                        CancelGhostShooter(player.ProfileId);
                        if (!owner.gameObject.activeSelf) owner.gameObject.SetActive(true);
                        Log.Info($"vanilla sleeper {player.Profile?.Nickname} died while dormant — body re-activated");
                    }
                    continue;
                }

                NativePatrolDiagnostics.Observe(owner, _vanillaDormant.Contains(owner), _nativeGhosts.InFight(owner));
                var key = (object)owner.BotsGroup ?? owner;
                if (!_vanillaGroups.TryGetValue(key, out var list))
                    _vanillaGroups[key] = list = _vanillaGroupPool.Count > 0 ? _vanillaGroupPool.Pop() : new List<BotOwner>(4);
                list.Add(owner);
            }
            catch
            {
                // Despawning player mid-teardown — skip it this poll.
            }
        }

    }

    private readonly Stack<List<BotOwner>> _vanillaGroupPool = new();

    private void UpdateVanilla(ref int awakeStandard, int floor)
    {
        foreach (var kv in _vanillaGroups)
        {
            var group = kv.Value;
            if (IsWaking(kv.Key))
            {
                var pendingReason = VanillaWakeReason(kv.Key, group, proximity: false);
                if (pendingReason.HasValue) WakeVanillaGroup(kv.Key, group, pendingReason.Value);
                continue;
            }
            var dormant = 0;
            for (var i = 0; i < group.Count; i++)
                if (_vanillaDormant.Contains(group[i])) dormant++;
            if (dormant > 0)
            {
                var reason = dormant == group.Count ? VanillaWakeReason(kv.Key, group)
                    : new GhostWakeReason(GhostWakeCause.GroupChanged, "group membership changed");
                if (reason != null)
                {
                    var asleepStandard = 0;
                    foreach (var bot in group)
                        if (_vanillaDormant.Contains(bot) && !IsDefaultDormant(bot)) asleepStandard++;
                    WakeVanillaGroup(kv.Key, group, reason.Value);
                    awakeStandard += asleepStandard;
                }
            }
            else if (CanVanillaSleep(kv.Key, group))
            {
                var standard = NativeStandardCount(group);
                if (WouldBreakFloor(awakeStandard, standard, floor)) { _blockedFloor++; continue; }
                if (DeferDistanceWake(kv.Key) && NearAwakeNeighbour(group)) { _blockedProximity++; continue; }
                SleepVanillaGroup(kv.Key, group);
                for (var i = 0; i < group.Count; i++)
                    if (_vanillaDormant.Contains(group[i]) && !IsDefaultDormant(group[i])) awakeStandard--;
            }
        }
    }

    private bool CanVanillaSleep(object key, List<BotOwner> group, bool joining = false, bool ignoreDistance = false)
    {
        if (IsWaking(key) || !NativeGroupAllowed(group)) return false;
        if (!joining && !ignoreDistance && _cfg.MaxAwakeBots > 0 && _sleepChecks.TryGetValue(key, out var ready))
            return ready;
        if (_vanillaSleepAllowedAt.TryGetValue(key, out var allowedAt) && Time.time < allowedAt)
            return NativeGhostDiagnostics.Refuse(group[0], "wake-cooldown", groupSize: group.Count);

        var gate = NativeStandardCount(group) > 0 ? _sleepDistanceSqr : _scavSleepDistanceSqr;
        for (var i = 0; i < group.Count; i++)
        {
            var bot = group[i];
            if (Orbit.Api.OrbitBotControl.IsBotSleepBlocked(bot)) return false;
            if (joining && (_vanillaDormant.Contains(bot)
                || bot.BotState is EBotState.PreActive or EBotState.NonActive)) continue;
            var player = bot.GetPlayer;
            var humanDistance = Mathf.Sqrt(MinSqrDistanceToHumans(player.Position));
            bool Refuse(string reason) => NativeGhostDiagnostics.Refuse(bot, reason, humanDistance, group.Count);
            if (bot.BotState != EBotState.Active || !bot.gameObject.activeSelf) return Refuse("bot-state");
            // A bot SAIN's combat layer currently drives is in a fight or about to be: deactivating its body would freeze it (no animator, no animation event, the mover cannot move it) and the combat layer would take
            // a ghost its owner cannot wake. The layer is the direct signal; GoalEnemy and IsUnderFire can lag behind it.
            if (OrbitBrainLayer.InCombatLayer(bot)) { _farBlockedCombatLayer++; return Refuse("combat-layer"); }
            if (bot.Memory?.IsUnderFire == true) return Refuse("under-fire");
            if (bot.Memory?.GoalEnemy != null && !(_cfg.NativeGhostMovement && GhostMovementEnabled
                && NativeGhostSystem.CanRetainEnemy(bot))) return Refuse("goal-enemy");
            if (_targetedBy.ContainsKey(player.ProfileId)) return Refuse("targeted");
            if (!ignoreDistance && !DeferDistanceWake(key) && humanDistance * humanDistance <= gate) return Refuse("human-distance");
            if (InScopedView(player.Position, out _)) return Refuse("scoped-view");
            if (!GhostSleepReadiness.Ready(bot)) return Refuse("hands-not-settled");
            if (_cfg.NativeGhostMovement && GhostMovementEnabled && !_nativeGhosts.CanSleep(bot, humanDistance, group.Count)) return false;

            // Same bleed gate as ORBIT squads.
            var hp = VanillaHp(bot);
            if (_vanillaLastHp.TryGetValue(bot, out var lastHp) && hp < lastHp - 0.5f) _vanillaHpDropAt[bot] = Time.time;
            _vanillaLastHp[bot] = hp;
            if (_vanillaHpDropAt.TryGetValue(bot, out var dropAt) && Time.time - dropAt < HpStableSeconds)
            {
                TryGhostPatchUpVanilla(bot);
                return Refuse("health-unstable");
            }
        }
        return true;
    }

    private GhostWakeReason? VanillaWakeReason(object key, List<BotOwner> group, bool proximity = true)
    {
        if (!NativeGroupAllowed(group)) return new(GhostWakeCause.GroupChanged, "bot type must stay awake");
        GhostWakeReason? reason = null;
        var awakeBotTriggerArmed = !_vanillaGroupSleptAt.TryGetValue(key, out var sleptAt)
                                   || Time.time - sleptAt >= SleepGraceSeconds;

        for (var i = 0; i < group.Count; i++)
        {
            var bot = group[i];
            var player = bot.GetPlayer;
            var nativeReason = _nativeGhosts.WakeReason(bot);
            if (nativeReason != null) return new(GhostWakeCause.NativeFallback, nativeReason);
            if (_targetedBy.TryGetValue(player.ProfileId, out var targetingPlayer))
                return new(GhostWakeCause.Targeted, $"{player.Profile?.Nickname} targeted by {targetingPlayer.Profile?.Nickname} [{targetingPlayer.ProfileId}]", targetingPlayer, player.ProfileId, Vector3.Distance(player.Position, targetingPlayer.Position));
            var hp = VanillaHp(bot);
            if (_vanillaHpBaseline.TryGetValue(bot, out var baseline) && hp < baseline - 1f)
            {
                return new(GhostWakeCause.Damage, $"{player.Profile?.Nickname} took {baseline - hp:F0} damage while dormant at {player.Position}" +
                       (DangerZones.IsInside(player.Position) ? " (inside a border/minefield zone)" : ""));
            }
            var humanSqr = MinSqrDistanceToHumans(player.Position);
            if (humanSqr <= _wakeDistanceSqr && !DeferDistanceWake(key)) reason ??= new GhostWakeReason(GhostWakeCause.HumanProximity, $"human at {Mathf.Sqrt(humanSqr):F0}m");
            if (!reason.HasValue && InScopedView(player.Position, out var scopeDist)) reason = new(GhostWakeCause.ScopedView, $"in scoped view at {scopeDist:F0}m");
            if (!reason.HasValue && proximity && awakeBotTriggerArmed && FindAwakeBotNear(player.Position, null) is { } neighbour) reason = NeighbourWake(player, neighbour);
        }
        return reason ?? (_atAwakeLimit ? null : PreWakeReason(key, group));
    }

    private void SleepVanillaGroup(object key, List<BotOwner> group)
    {
        if (IsWaking(key) || !NativeGroupAllowed(group)) return;
        using var timing = TransitionPerformance.Measure(TransitionPhase.SleepGroup);
        var native = _cfg.NativeGhostMovement && GhostMovementEnabled;
        var joining = VanillaDormantCount(group) > 0;
        // The stationary fallback freezes the same body and needs the same hands guard.
        // Check the whole group before changing any member.
        for (var i = 0; i < group.Count; i++)
        {
            var bot = group[i];
            if (Orbit.Api.OrbitBotControl.IsBotSleepBlocked(bot)) return;
            if (_vanillaDormant.Contains(bot)) continue;
            if (joining && bot.BotState is EBotState.PreActive or EBotState.NonActive) continue;
            if (!GhostSleepReadiness.Ready(bot)) return;
        }
        var added = 0;
        for (var i = 0; i < group.Count; i++)
        {
            var bot = group[i];
            if (_vanillaDormant.Contains(bot)) continue;
            if (joining && bot.BotState is EBotState.PreActive or EBotState.NonActive) continue;
            try
            {
                if (native)
                    _nativeGhosts.Add(bot);
                else
                {
                    bot.DecisionQueue.Clear();
                    bot.Memory.GoalEnemy = null;
                    bot.PatrollingData.Pause();
                }
                GhostWeaponVisuals.Sleep(bot.GetPlayer);
                using (TransitionPerformance.Measure(TransitionPhase.SleepBody))
                    bot.gameObject.SetActive(false);
            }
            catch (System.Exception e)
            {
                Log.Error($"vanilla sleeper {bot.GetPlayer?.Profile?.Nickname} sleep recipe failed: {e}");
                // Roll back the entire group, including this member if deactivation partly succeeded.
                _vanillaDormant.Add(bot);
                WakeVanillaGroup(key, group, new(GhostWakeCause.NativeFallback, "sleep failed"));
                return;
            }
            ThrottleBrain(bot);
            _vanillaDormant.Add(bot);
            _vanillaHpBaseline[bot] = VanillaHp(bot);
            DormantProfileIds.Add(bot.GetPlayer.ProfileId);
            PerformanceJournal.Event("sleep", bot.ProfileId);
            FinishSpawnProtection(bot);
            added++;
        }
        if (added == 0) return;
        if (!joining) _vanillaGroupSleptAt[key] = Time.time;
        _windowSleeps++;
        if (joining)
        {
            Log.Info($"GHOST GROUP JOIN: {added} members joined sleeping group ({group[0].GetPlayer?.Profile?.Nickname} +{group.Count - 1}); existing Ghost state preserved");
            return;
        }
        Log.Info($"vanilla group ({group[0].GetPlayer?.Profile?.Nickname} +{group.Count - 1}) dormant {(native ? "with native movement" : "in place")} ({_vanillaDormant.Count} vanilla dormant) policy={(NativeStandardCount(group) > 0 ? "standard" : "default")}");
    }

    private void WakeVanillaGroup(object key, List<BotOwner> group, GhostWakeReason reason)
    {
        if (TryStageWake(key, group, reason)) return;
        CancelStagedWake(key);
        _wakeFrameBudget.Urgent(Time.frameCount);
        try
        {
            using var timing = TransitionPerformance.Measure(TransitionPhase.WakeGroup);
            var activated = 0;
            for (var i = 0; i < group.Count; i++)
                if (WakeVanillaBotWithReason(group[i], reason)) activated++;
            RetainGroundWake(key, null, group, reason);
            if (activated == 0) return;
            ProtectWake(key, null, reason);
            _windowWakes++;
            RecordWake(reason.Cause);
            Log.Info($"vanilla group ({group[0].GetPlayer?.Profile?.Nickname} +{group.Count - 1}) awake: {reason.Message} ({_vanillaDormant.Count} vanilla dormant) wakeCause={reason.Cause} retryAfter={reason.CooldownSeconds:F0}s");
        }
        finally { _wakeFrameBudget.Complete(System.Diagnostics.Stopwatch.GetTimestamp(), _cfg.WakeIntervalMs); }
    }

    private bool WakeVanillaBot(BotOwner bot)
    {
        return WakeVanillaBotWithReason(bot, new(GhostWakeCause.GroupChanged, "ownership changed"));
    }

    private bool WakeVanillaBotWithReason(BotOwner bot, GhostWakeReason reason)
    {
        if (_vanillaDormant.Contains(bot) && !BotLandingGuard.PrepareWake(bot)) return false;
        if (!_vanillaDormant.Remove(bot)) return false;
        _vanillaHpBaseline.Remove(bot);
        var wakePose = new GhostWakePose(bot.GetPlayer);
        GhostWakeActivationDiagnostics.Track(bot);
        RecordWakeEvent(bot.GetPlayer, reason);
        var native = _nativeGhosts.Remove(bot);
        UnthrottleBrain(bot);
        DormantProfileIds.Remove(bot.GetPlayer.ProfileId);
        CancelGhostShooter(bot.GetPlayer.ProfileId);
        _vanillaLastHp[bot] = VanillaHp(bot);
        GhostWeaponVisuals.Wake(bot.GetPlayer);
        // A dead member also needs its body back, but must not reactivate its brain.
        if (bot.IsDead) { bot.gameObject.SetActive(true); return true; }
        try
        {
            using (TransitionPerformance.Measure(TransitionPhase.WakeBody))
                bot.gameObject.SetActive(true);
            wakePose.RestoreIfMoved("native body activation");
#if SPT5
            if (!native) UnpausePatrol(bot);
#else
            if (!native) bot.PatrollingData.Unpause();
#endif
            wakePose.RestoreIfMoved("native patrol resume");
            bot.PostActivate();
            wakePose.RestoreIfMoved("native post activation");
#if SPT5
            wakePose.SyncSteering(bot);
#endif
            if (native) NativeGhostSystem.ResyncAfterWake(bot);
        }
        catch (System.Exception e)
        {
            Log.Error($"vanilla sleeper {bot.GetPlayer?.Profile?.Nickname} wake recipe failed: {e}");
        }
        return true;
    }

    private static float VanillaHp(BotOwner bot)
    {
        var hc = bot.GetPlayer?.HealthController;
        if (hc == null || !hc.IsAlive) return 0f;
        return hc.GetBodyPartHealth(EBodyPart.Common, true).Current;
    }

    public void OnVanillaRemoved(BotOwner bot)
    {
        GhostWeaponVisuals.Wake(bot.GetPlayer);
        ForgetStagedBot(bot);
        NativeReloadRecovery.Forget(bot);
        AwakeVisionDiagnostics.Forget(bot);
        NativePatrolDiagnostics.Forget(bot);
        var dormant = _vanillaDormant.Remove(bot);
        _nativeGhosts.Remove(bot);
        _vanillaHpBaseline.Remove(bot);
        _vanillaLastHp.Remove(bot);
        _vanillaHpDropAt.Remove(bot);
        if (!dormant) return;
        UnthrottleBrain(bot);
        DormantProfileIds.Remove(bot.ProfileId);
        CancelGhostShooter(bot.ProfileId);
        try { if (bot.gameObject != null) bot.gameObject.SetActive(true); }
        catch { }
    }
}
