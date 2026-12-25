namespace Orbit.Server.Config;

/// <summary>
/// Server-side ORBIT configuration. Source of truth for everything that drives bot behaviour --
/// the client fetches it at game start and again at every raid start, which also makes headless
/// setups work: the config applies wherever the bots actually run. Client-only concerns (log
/// levels, performance logging) stay in the BepInEx F12 config.
///
/// v2 scope: every behaviour section (factions, looting, player scav, main objectives, POI guard,
/// zones and SAIN personalities). Defaults must stay identical to the client's fallback defaults
/// in Orbit/Helpers/ServerConfig.cs -- a client without the server mod behaves exactly like a
/// fresh server config.
/// </summary>
public class OrbitServerConfig
{
    public Orbit.Settings.AmbushSettings Ambush { get; set; } = new();
    public Orbit.Settings.MultiStepSettings MultiStep { get; set; } = new();
    public Orbit.Settings.RushSettings Rush { get; set; } = new();
    public int ConfigVersion { get; set; } = 2;
    public Orbit.Settings.MovementSettings Movement { get; set; } = new();
    public Dictionary<string, Orbit.Settings.MapBehaviorOverride> MapOverrides { get; set; } = new();
    public FactionsConfig Factions { get; set; } = new();
    public GeneralConfig General { get; set; } = new();
    public LootConfig Loot { get; set; } = new();
    public PlayerScavConfig PlayerScav { get; set; } = new();
    public MainObjectivesConfig MainObjectives { get; set; } = new();
    public PoiGuardConfig PoiGuard { get; set; } = new();
    public ZonesConfig Zones { get; set; } = new();
    public PersonalitiesConfig Personalities { get; set; } = new();
    // Serialized as "ai_limiter": the wire/file key predates the Ghost Mode rename and RC2 configs
    // must keep loading as-is.
    [System.Text.Json.Serialization.JsonPropertyName("ai_limiter")]
    public GhostModeConfig GhostMode { get; set; } = new();
}

/// <summary>
/// Ghost Mode (serialized "ai_limiter"): far-away ORBIT squads sleep body-first (the bot GameObject is disabled,
/// killing the per-bot BSG/SAIN cost) while ORBIT keeps thinking for them. ON by default since the
/// 2.0 RC. Not compatible with external limiters (AILimit) or Questing Bots
/// sleeping: two SetActive owners fight each other.
/// </summary>
public class GhostModeConfig
{
    public bool WakeForSpectators { get; set; } = true;
    // ON by default — decided after the 2.0 RC: unanimous community feedback, and the limiter is
    // the release's headline feature. Release notes call it out with where to turn it off.
    public bool Enabled { get; set; } = true;
    public bool GhostMovement { get; set; } = true;
    public bool NativeGhostMovement { get; set; } = true;
    // "simulated" (statistical resolution, zero cost) | "real" (wake both units on contact and let
    // the AI fight it out) | "off" (ghosts ignore each other).
    public string GhostFightsMode { get; set; } = "simulated";
    public string GhostAwakeBehavior { get; set; } = "sleep_awake";
    // Audible distant gunfire when a simulated fight resolves (the fighters' real weapon sounds).
    public bool GhostFightSounds { get; set; } = true;

    // A disabled type keeps its squad awake without changing who controls the bots.
#if SPT5
    [System.Text.Json.Serialization.JsonObjectCreationHandling(System.Text.Json.Serialization.JsonObjectCreationHandling.Populate)]
#endif
    public Dictionary<string, bool> AllowGhostByType { get; set; } = Orbit.Settings.GhostBotTypes.Defaults();

    // For eligible types, ON uses the shorter sleep distance and skips the awake minimum.
    // OFF uses standard distances for ORBIT squads and leaves native bots awake.
    // PMCs and player Scavs always use standard distances when allowed.
    public bool DormantScavs { get; set; } = true;
    public bool DormantGoons { get; set; } = true;
    public bool DormantBosses { get; set; } = true;
    public bool DormantCultists { get; set; } = true;
    public bool DormantRaiders { get; set; } = true;
    public bool DormantBloodhounds { get; set; } = true;
#if SPT5
    public bool DormantBlackDivision { get; set; } = true;
    public bool DormantRuaf { get; set; } = true;
#endif
    public bool DormantOthers { get; set; } = true;
    // ON (default): no population floor at all, far from every human the whole map may sleep.
    // OFF: MinAwakeBots standard-policy bots stay awake as a permanent "real world" backdrop.
    public bool FullSleep { get; set; } = true;
    public int MinAwakeBots { get; set; } = 6;
    // Zero disables the shared awake budget, independently of FullSleep.
    public int MaxAwakeBots { get; set; } = 0;
    public float SleepDistance { get; set; } = 250f;
    public float WakeDistance { get; set; } = 200f;
    public float HostileWakeDistance { get; set; } = 75f;
    public float WakeIntervalMs { get; set; } = 50f;

    // ON (default): sleeping ORBIT squads keep looting along their routes. OFF: sleepers walk past
    // everything and the loot waits for the players.
    public bool GhostLooting { get; set; } = true;
    // Sleeping squads hear real and simulated firefights. PMC odds follow personality;
    // every other bot uses its category.
    public bool GhostHearing { get; set; } = true;
    // Hearing ranges belong to the listening group, independently of investigation odds.
    public float GhostHearingPlayersRange { get; set; } = 350f;
    public float GhostHearingPlayersSuppressedRange { get; set; } = 120f;
    public float GhostHearingVanillaRange { get; set; } = 200f;
    public float GhostHearingVanillaSuppressedRange { get; set; } = 80f;
#if !SPT5
    public float GhostHearingFactionsRange { get; set; } = 350f;
    public float GhostHearingFactionsSuppressedRange { get; set; } = 120f;
#endif
    public int GhostHearingMinShots { get; set; } = 4;
    public float GhostHearingCooldownSeconds { get; set; } = 150f;
    public float GhostHearingMemorySeconds { get; set; } = 45f;
    public float GhostHearingClusterRadius { get; set; } = 60f;
    // Base investigation odds in percent; distance still reduces the final roll.
    public int GhostHearingVeryAggressivePct { get; set; } = 85;
    public int GhostHearingAggressivePct { get; set; } = 60;
    public int GhostHearingAveragePct { get; set; } = 30;
    public int GhostHearingCautiousPct { get; set; } = 8;
    public int GhostHearingTimmyPct { get; set; } = 3;
    public int GhostHearingPlayerScavPct { get; set; } = 20;
    public int GhostHearingScavPct { get; set; } = 30;
    public int GhostHearingGoonsPct { get; set; } = 75;
    public int GhostHearingBossesPct { get; set; } = 30;
    public int GhostHearingCultistsPct { get; set; } = 0;
    public int GhostHearingRaidersPct { get; set; } = 50;
    public int GhostHearingRoguesPct { get; set; } = 50;
    public int GhostHearingBloodhoundsPct { get; set; } = 50;
#if SPT5
    public int GhostHearingRuafPct { get; set; } = 50;
#else
    public int GhostHearingUntarRuafHuntersPct { get; set; } = 50;
    public int GhostHearingRoguesVsRaidersPct { get; set; } = 50;
    public int GhostHearingArmyOfTwoPct { get; set; } = 75;
    public int GhostHearingIsbPct { get; set; } = 75;
#endif
    public int GhostHearingBlackDivisionPct { get; set; } = 75;
    // "rare" | "normal" | "frequent": scales the ghost-fight contact odds and the per-pair cooldown.
    public string GhostFightFrequency { get; set; } = "normal";
    // 0.5 to 2.0: casualty multiplier for simulated fights (0.5 = often bloodless, 2 = bloodbaths).
    public float GhostFightLethality { get; set; } = 1f;
    // ON (default): aiming through a magnified optic stretches the wake ring forward, capped below.
    public bool ScopedWake { get; set; } = true;
    public float ScopedWakeMaxDistance { get; set; } = 800f;
}

/// <summary>
#if SPT5
/// Which bots keep their vanilla behaviour (ON = ORBIT leaves them alone) and how far each faction may roam.
#else
/// Mirrors the F12 "02. Factions" section: faction-mod takeover toggles (OFF = the faction mod's
/// own behaviour wins), vanilla-behaviour opt-outs (ON = ORBIT leaves those vanilla bots alone)
/// and the roaming toggles.
#endif
/// </summary>
public class FactionsConfig
{
#if !SPT5
    public bool TakeOverUntar { get; set; }
    public bool TakeOverRuaf { get; set; }
    public bool TakeOverBlackDivision { get; set; }
    public bool TakeOverIsb { get; set; } = true;
    public bool TakeOverCombineSoldiers { get; set; }

#endif
    public bool VanillaScavs { get; set; }
    public bool VanillaGoons { get; set; }
    public bool VanillaCultists { get; set; }
    public bool VanillaRaiders { get; set; } = true;
    public bool VanillaRogues { get; set; } = true;
    public bool VanillaBloodhounds { get; set; }
#if SPT5
    // blackDivision, pmcBotBlackDiv; vsRF, vsRFFight.
    public bool VanillaBlackDivision { get; set; }
    public bool VanillaRuaf { get; set; }
#endif

    // Percentage of each faction's squads that roll permission to leave their spawn area and use
    // the map-wide waypoint fallback (rolled once per squad per raid). 0 = whole faction stays
    // local while still running ORBIT; 100 = unrestricted roaming. (Community PR #18 by Andrewgdewar.)
    public int ScavAreaRoamingPct { get; set; } = 20;
    public int GoonAreaRoamingPct { get; set; } = 100;
    public int BloodhoundAreaRoamingPct { get; set; } = 100;
#if SPT5
    public int BlackDivisionAreaRoamingPct { get; set; } = 100;
    public int RuafAreaRoamingPct { get; set; } = 100;
#endif
}

/// <summary>General behaviour toggles (F12 "01. Essentials" gameplay entries).</summary>
public class GeneralConfig
{
    public bool SquadRally { get; set; } = true;
    public bool EmergencyExtractEnabled { get; set; } = true;
}

/// <summary>F12 "04. Looting". The faction flag enums are flattened into per-faction booleans.</summary>
public class LootConfig
{
    public bool LootPmc { get; set; } = true;
    public bool LootScav { get; set; } = true;
    public bool LootPlayerScav { get; set; } = true;
    public bool LootGoons { get; set; }
#if SPT5
    public bool LootBlackDivision { get; set; }
    public bool LootRuaf { get; set; }
#endif

    public float DetectDistance { get; set; } = 80f;
    public bool CorpseRequiresSightOrSquadKill { get; set; } = true;
    public bool KeepSpawnWeapons { get; set; }
    public bool ReserveMagazineOnSwap { get; set; } = true;
    public bool CleanMagazinesOnSwap { get; set; } = true;
    public bool LootPlayerBeltContents { get; set; }

    public bool ExtractPmc { get; set; } = true;
    public bool ExtractPlayerScav { get; set; } = true;
    public bool AllowNoBackpackExfils { get; set; } = true;
    public int SoloLootExtractChancePct { get; set; } = 50;
    public int ScavLootChancePct { get; set; } = 30;
}

/// <summary>F12 "03. PlayerScav". PlayerScavs get no SAIN archetype, so these drive them directly.</summary>
public class PlayerScavConfig
{
    public bool Enabled { get; set; } = true;
    public int MainCountMin { get; set; } = 1;
    public int MainCountMax { get; set; } = 5;
    public float MainMixQuest { get; set; } = 0.10f;
    public float MainMixKills { get; set; } = 0.30f;
    public float MainMixLootValue { get; set; } = 0.60f;
    public float TimeExtractWindowMin { get; set; } = 10f;
    public float TimeExtractWindowMax { get; set; } = 30f;
    public float ExtractAtLootValue { get; set; } = 200_000f;
}

/// <summary>F12 "08. Main objectives" global knobs (per-archetype values live in Personalities).</summary>
public class MainObjectivesConfig : Orbit.Quests.QuestSelectionSettings
{
    public float QuestWeightScale { get; set; } = 1f;
    public float KillsWeightScale { get; set; } = 1f;
    public float LootWeightScale { get; set; } = 1f;
    public bool Enabled { get; set; } = true;
    public bool EnabledForPmc { get; set; } = true;
    public bool ExtractOnAllCompleted { get; set; } = true;
    public float AttractionMagnitude { get; set; } = 4.0f;
    public float KillsRoamForceMagnitude { get; set; } = 3.0f;
    public float FullLootSweepChance { get; set; } = 0.20f;
    public float LootValueTimeoutSeconds { get; set; } = 300f;
    public float CombatCallerGraceSeconds { get; set; } = 5f;
    public float RoamSplinterRadius { get; set; } = 50f;
    public float SameFloorLootYTolerance { get; set; } = 2.5f;
    public float CrossFloorSplinterChance { get; set; } = 0.1f;
    public float TimeExtractWindowMin { get; set; } = 10f;
    public float TimeExtractWindowMax { get; set; } = 30f;
    public float PmcLootCellCooldownSeconds { get; set; } = 600f;
    public float SyntheticVisitCooldownSeconds { get; set; } = 180f;
    public float OpportunisticCorpseScanIntervalSeconds { get; set; } = 2.5f;
}

/// <summary>F12 "06. POI guard": how long squads hold a spot before moving on.</summary>
public class PoiGuardConfig
{
    public float GuardDurationMin { get; set; } = 60f;
    public float GuardDurationMax { get; set; } = 180f;
    public float SyntheticGuardDurationMin { get; set; } = 3.5f;
    public float SyntheticGuardDurationMax { get; set; } = 6.5f;
    public float GuardDurationCutMin { get; set; } = 0.2f;
    public float GuardDurationCutMax { get; set; } = 0.5f;
}

/// <summary>F12 "07. Advection &amp; convergence" plus the convergence master toggle.</summary>
public class ZonesConfig
{
    public bool QuestScavAttraction { get; set; } = true;
    public float QuestScavRadius { get; set; } = 700f;
    public float ZoneRadiusScale { get; set; } = 1f;
    public float ZoneForceScale { get; set; } = 1f;
    public float ZoneFalloffScale { get; set; } = 1f;
    public bool ConvergenceEnabled { get; set; }
    public float ConvergenceRadiusScale { get; set; } = 1f;
    public float ConvergenceForceScale { get; set; } = 1f;
}

/// <summary>
/// F12 "09.x SAIN personality". Brain-name lists are read once at game start on the client, so
/// changing them still needs a game restart; the numeric archetype values apply on the next raid.
/// </summary>
public class PersonalitiesConfig
{
    public bool Enabled { get; set; } = true;
    public bool TimmyExtrasEnabled { get; set; } = true;

    public string BrainsTimmy { get; set; } = "Timmy";
    public string BrainsCautious { get; set; } = "Rat, Coward, SnappingTurtle";
    public string BrainsAverage { get; set; } = "Normal";
    public string BrainsAggressive { get; set; } = "Wreckless, Chad";
    public string BrainsVeryAggressive { get; set; } = "GigaChad";

    public ArchetypeConfig Timmy { get; set; } = new()
    {
        Travel = Orbit.Settings.TravelStyle.For("Timmy"),
        SquadLootWait = Orbit.Settings.SquadLootWaitStyle.For("Timmy"),
        MainMixQuest = 0.29f, MainMixKills = 0.29f, MainMixLootValue = 0.42f,
        MainCountMin = 1, MainCountMax = 2,
        ExtractThresholdMin = 250_000f, ExtractThresholdMax = 500_000f,
        LootCoverageMin = 0.30f, LootCoverageMax = 0.50f,
        SprintPropensity = 0.0f, LockedDoorChance = 0.10f, MiniLootThreshold = 0,
        ScavengeSweepRadius = 10f, SplinterSearchRadius = 30f,
        KillsRoamDurationMin = 30f, KillsRoamDurationMax = 150f, TopLootCellsMax = 10,
    };

    public ArchetypeConfig Cautious { get; set; } = new()
    {
        Travel = Orbit.Settings.TravelStyle.For("Cautious"),
        SquadLootWait = Orbit.Settings.SquadLootWaitStyle.For("Cautious"),
        MainMixQuest = 0.23f, MainMixKills = 0.06f, MainMixLootValue = 0.71f,
        MainCountMin = 2, MainCountMax = 4,
        ExtractThresholdMin = 400_000f, ExtractThresholdMax = 800_000f,
        LootCoverageMin = 0.85f, LootCoverageMax = 0.95f,
        SprintPropensity = 0.2f, LockedDoorChance = 0.10f, MiniLootThreshold = 5000,
        ScavengeSweepRadius = 15f, SplinterSearchRadius = 18f,
        KillsRoamDurationMin = 30f, KillsRoamDurationMax = 150f, TopLootCellsMax = 10,
    };

    public ArchetypeConfig Average { get; set; } = new()
    {
        Travel = Orbit.Settings.TravelStyle.For("Average"),
        SquadLootWait = Orbit.Settings.SquadLootWaitStyle.For("Average"),
        MainMixQuest = 0.34f, MainMixKills = 0.33f, MainMixLootValue = 0.33f,
        MainCountMin = 1, MainCountMax = 5,
        ExtractThresholdMin = 500_000f, ExtractThresholdMax = 1_000_000f,
        LootCoverageMin = 0.65f, LootCoverageMax = 0.75f,
        SprintPropensity = 0.5f, LockedDoorChance = 0.30f, MiniLootThreshold = 10000,
        ScavengeSweepRadius = 10f, SplinterSearchRadius = 30f,
        KillsRoamDurationMin = 60f, KillsRoamDurationMax = 300f, TopLootCellsMax = 10,
    };

    public ArchetypeConfig Aggressive { get; set; } = new()
    {
        Travel = Orbit.Settings.TravelStyle.For("Aggressive"),
        SquadLootWait = Orbit.Settings.SquadLootWaitStyle.For("Aggressive"),
        MainMixQuest = 0.18f, MainMixKills = 0.64f, MainMixLootValue = 0.18f,
        MainCountMin = 2, MainCountMax = 4,
        ExtractThresholdMin = 1_000_000f, ExtractThresholdMax = 1_500_000f,
        LootCoverageMin = 0.50f, LootCoverageMax = 0.60f,
        SprintPropensity = 0.8f, LockedDoorChance = 0.45f, MiniLootThreshold = 15000,
        ScavengeSweepRadius = 8f, SplinterSearchRadius = 39f,
        KillsRoamDurationMin = 90f, KillsRoamDurationMax = 450f, TopLootCellsMax = 5,
    };

    public ArchetypeConfig VeryAggressive { get; set; } = new()
    {
        Travel = Orbit.Settings.TravelStyle.For("VeryAggressive"),
        SquadLootWait = Orbit.Settings.SquadLootWaitStyle.For("VeryAggressive"),
        MainMixQuest = 0.06f, MainMixKills = 0.83f, MainMixLootValue = 0.11f,
        MainCountMin = 2, MainCountMax = 5,
        ExtractThresholdMin = 1_500_000f, ExtractThresholdMax = 3_000_000f,
        LootCoverageMin = 0.30f, LootCoverageMax = 0.45f,
        SprintPropensity = 1.0f, LockedDoorChance = 0.60f, MiniLootThreshold = 20000,
        ScavengeSweepRadius = 5f, SplinterSearchRadius = 45f,
        KillsRoamDurationMin = 150f, KillsRoamDurationMax = 750f, TopLootCellsMax = 3,
    };
}

/// <summary>The 13 per-archetype knobs (min/max pairs flattened from the old Vector2 entries).</summary>
public class ArchetypeConfig
{
    public Orbit.Settings.TravelStyle Travel { get; set; } = new();
    public Orbit.Settings.SquadLootWaitStyle SquadLootWait { get; set; } = new();
    public float MainMixQuest { get; set; }
    public float MainMixKills { get; set; }
    public float MainMixLootValue { get; set; }
    public float MainCountMin { get; set; }
    public float MainCountMax { get; set; }
    public float ExtractThresholdMin { get; set; }
    public float ExtractThresholdMax { get; set; }
    public float LootCoverageMin { get; set; }
    public float LootCoverageMax { get; set; }
    public float SprintPropensity { get; set; }
    public float LockedDoorChance { get; set; }
    public int MiniLootThreshold { get; set; }
    public float ScavengeSweepRadius { get; set; }
    public float SplinterSearchRadius { get; set; }
    public float KillsRoamDurationMin { get; set; }
    public float KillsRoamDurationMax { get; set; }
    public int TopLootCellsMax { get; set; }
}
