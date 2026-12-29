using Orbit.Helpers;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using BepInEx.Logging;
using Comfort.Common;
using DrakiaXYZ.BigBrain.Brains;
using EFT;
using Orbit.Brain;
using Orbit.Config;
using Orbit.Core;
using Orbit.Interop;
using Orbit.Looting;
using Orbit.Patches;
using Orbit.Systems;
using UnityEngine;
#if SPT5
using BepInEx.Unity.IL2CPP;
using BepInEx.Unity.IL2CPP.Configuration;
using Il2CppInterop.Runtime.Injection;
using SPTushonka.Reflection.Patching;
#else
using SPT.Reflection.Patching;
#endif

namespace Orbit;

/// <summary>
/// BepInEx entry point. The F12 surface now only holds client-side logging knobs plus a button
/// to the server web UI; every behaviour tunable lives in the ORBIT server mod's config, fetched
/// via Helpers.ServerConfig. <see cref="LogSource"/> exposes the BepInEx ManualLogSource consumed by
/// <see cref="Log"/> — named <c>LogSource</c> rather than
/// <c>Log</c> so the static <see cref="Orbit.Log"/> helper class doesn't
/// collide.
/// </summary>
#if SPT5
[BepInPlugin(PluginGuid, PluginName, ReleaseVersion)]
#else
// BepInEx 5 parses this attribute with System.Version.
[BepInPlugin(PluginGuid, PluginName, OrbitVersion)]
#endif
[BepInDependency("xyz.drakia.bigbrain")]
#if SPT5
[BepInDependency("com.fums.pathingfixes")] // Pathing Fixes (door links, padlocks, live-navmesh paths)
// SAIN-OPTIONAL: soft on SPT 5.0 so ORBIT can ship before SAIN (4.1 requires it). How to undo: SAIN-OPTIONAL.md
[BepInDependency(SainGuid, BepInDependency.DependencyFlags.SoftDependency)]
#else
[BepInDependency("xyz.drakia.waypoints")]
[BepInDependency("me.sol.sain")]
#endif
[BepInDependency("com.fika.core", BepInDependency.DependencyFlags.SoftDependency)]
[SuppressMessage("ReSharper", "MemberCanBePrivate.Global")]
#if SPT5
public class Plugin : BasePlugin
#else
public class Plugin : BaseUnityPlugin
#endif
{
    public const string PluginGuid = "com.chazut.orbit";
    public const string PluginName = "ORBIT";
    public const string OrbitVersion = "4.0.0";
    public const string ReleaseVersion = OrbitVersion + "-rc2";

#if SPT5
    private const string SainGuid = "me.sol.sain"; // SAIN-OPTIONAL
    internal static bool CometLoaded { get; private set; }
    /// <summary>SAIN-OPTIONAL. False: no SAIN, so awake bots fight with the game's own AI and every PMC squad is Average.</summary>
    internal static bool SainLoaded { get; private set; }
    /// <summary>Upstream merge 2026-12-17: who takes over awake patrols (COMET, or a SAIN that offers GetPatrolHandoffCapabilities; 5.0 SAIN doesn't yet).</summary>
#endif
    internal static PatrolHandoff TacticalHandoff { get; private set; } = new(false, null);
    public static ManualLogSource LogSource;

    // ╔══════════════════════════════════════════════════════════════╗
    // ║ F12 ConfigEntries                                              ║
    // ╚══════════════════════════════════════════════════════════════╝

    // Client-side knobs only. Everything that drives bot behaviour lives in the ORBIT server
    // mod's config (web UI at /orbit), fetched through Helpers.ServerConfig at boot + raid start.
    public static ConfigEntry<bool> QuietLogging;
    public static ConfigEntry<OrbitLogLevel> LogLevels;
    public static ConfigEntry<bool> PerfLogging;
    public static ConfigEntry<bool> DoorCaptureEnabled;
    public static ConfigEntry<KeyboardShortcut> DoorCaptureKey;

    // Faction-mod plugin GUIDs — same Chainloader detection raid-review uses.
    private const string UntarPluginGuid = "com.untargh.tacticaltoaster";
    private const string RuafPluginGuid = "com.ruafcomehome.tacticaltoaster";
    private const string BlackDivPluginGuid = "com.blackdiv.tacticaltoaster";
    // ISB's BepInEx entry is ISBNotify.dll ("ISB SOF Notifier") — the spawn-patch + role-detection
    // core, present whenever ISB bots are. The companion ISBSpecialForcesPlugin.dll is a plain library
    // (no BepInPlugin), so this is the GUID to detect. Matched as a substring (see
    // ApplyFactionTakeoverToggle) so a future com.-prefixed variant ("com.samc137.ISBinfo") still registers.
    private const string IsbPluginGuid = "samc137.ISBinfo";
    private const string CombineSoldiersPluginGuid = "com.manimal.combinesoldiers";

    private readonly EmbeddedFika _embeddedFika = new();
    private RaidDiagnostics.DiagnosticStorage _diagnosticStorage;

#if SPT5
    // SPT 5.0 port: BasePlugin has no Unity messages; OrbitRunner (an injected MonoBehaviour) forwards them.
    internal void Tick()
#else
    private void Update()
#endif
    {
        _diagnosticStorage?.Tick(Singleton<EFT.GameWorld>.Instantiated || DebugExport.Busy, Time.realtimeSinceStartup);
        _embeddedFika.Update();
#if SPT5
        Orbit.Log.Refresh();
#else
        Log.Refresh();
#endif
        PerformanceJournal.RefreshWriter();
        DebugExport.Refresh();
        DoorCaptureTool.Update();
    }

#if SPT5
    // IMGUI is not usable on SPT 5.0 (its icalls are unresolved), so DoorCaptureTool.DrawStatus is not called.
    internal void Shutdown() { _diagnosticStorage?.Dispose(); _embeddedFika.Dispose(); DebugExport.Shutdown(); Orbit.Log.Shutdown(); }

    public override void Load()
    {
        LogSource = base.Log;
        Orbit.Log.Initialize();
        ClassInjector.RegisterTypeInIl2Cpp<OrbitRunner>();
        // SPT 5.0: every MonoBehaviour ORBIT adds must be injected before AddComponent.
        try { ClassInjector.RegisterTypeInIl2Cpp<Orbit.Looting.OrbitLootHandler>(); }
        catch (Exception e) { LogSource.LogError($"OrbitLootHandler injection failed, bot looting off: {e}"); }
        OrbitRunner.Owner = this;
        AddComponent<OrbitRunner>();
    }

    internal void Started()
#else
    private void OnGUI() => DoorCaptureTool.DrawStatus();

    private void OnApplicationQuit() { _diagnosticStorage?.Dispose(); _embeddedFika.Dispose(); DebugExport.Shutdown(); Log.Shutdown(); }
    private void OnDestroy() { _diagnosticStorage?.Dispose(); _embeddedFika.Dispose(); DebugExport.Shutdown(); Log.Shutdown(); }

    private void Awake()
    {
        LogSource = Logger;
        Log.Initialize();
        StartCoroutine(DelayedLoad());
    }

    private void Start()
#endif
    {
        // Wait until the chainloader has also registered legacy addons depending
        // on ORBIT, so an upgrade cannot initialize two transports.
#if SPT5
        CometLoaded = Chainloader.PluginInfos.ContainsKey("com.chazut.comet");
        SainLoaded = Chainloader.PluginInfos.ContainsKey(SainGuid); // SAIN-OPTIONAL
        Chainloader.PluginInfos.TryGetValue(SainGuid, out var sain);
        TacticalHandoff = PatrolHandoff.Bind(CometLoaded, sain?.Instance?.GetType().Assembly.GetType("SAIN.Interop.SAINExternal"));
#else
        Chainloader.PluginInfos.TryGetValue("me.sol.sain", out var sain);
        TacticalHandoff = PatrolHandoff.Bind(Chainloader.PluginInfos.ContainsKey("com.chazut.comet"),
            sain?.Instance?.GetType().Assembly.GetType("SAIN.Interop.SAINExternal"));
#endif
        _embeddedFika.Start(Chainloader.PluginInfos.ContainsKey("com.fika.core"),
            Chainloader.PluginInfos.ContainsKey("com.chazut.orbit.fika"),
            () => EmbeddedFika.Load(typeof(Plugin).Assembly, "ORBIT.Fika.Integration.dll", "Orbit.Fika.OrbitFikaPlugin"),
#if SPT5
            LogSource, message => LogSource.LogInfo(message), message => LogSource.LogError(message));

    }

    // Run by OrbitRunner 5 s after the first frame (was a coroutine): wait for the user's other 500 mods to
    // settle before binding config and registering patches — early-boot races against handlers other mods
    // install in Awake are otherwise too easy to lose.
    internal void DelayedLoad()
    {
#else
            Logger, message => Logger.LogInfo(message), message => Logger.LogError(message));

    }

    private IEnumerator DelayedLoad()
    {
        // Wait for the user's other 500 mods to settle before binding config and registering patches —
        // early-boot races against handlers other mods install in Awake are otherwise too easy to lose.
        yield return new WaitForSeconds(5);
#endif

        try
        {
            SetupConfig();
            _diagnosticStorage = new RaidDiagnostics.DiagnosticStorage(Config,
                System.IO.Path.Combine(BepInEx.Paths.BepInExRootPath, "ORBIT"), "ORBIT",
#if SPT5
                message => LogSource.LogInfo(message), message => LogSource.LogWarning(message));
            Orbit.Log.ReportSettings("startup");
            QuietLogging.SettingChanged += (_, _) => { Orbit.Log.ReportSettings("quiet-changed"); RefreshDiagnosticPatches(); };
            LogLevels.SettingChanged += (_, _) => { Orbit.Log.ReportSettings("levels-changed"); RefreshDiagnosticPatches(); };
            PerfLogging.SettingChanged += (_, _) => { Orbit.Log.ReportSettings("performance-changed"); RefreshDiagnosticPatches(); };
#else
                message => Logger.LogInfo(message), message => Logger.LogWarning(message));
            Log.ReportSettings("startup");
            QuietLogging.SettingChanged += (_, _) => Log.ReportSettings("quiet-changed");
            LogLevels.SettingChanged += (_, _) => Log.ReportSettings("levels-changed");
            PerfLogging.SettingChanged += (_, _) => Log.ReportSettings("performance-changed");
#endif
        }
        catch (Exception ex)
        {
            // Config binding errors must not crash boot — they'd block the entire plugin from registering.
            // Log and continue with defaults.
#if SPT5
            Orbit.Log.Error($"ORBIT config bind failed (sub-systems will degrade to defaults): {ex}");
#else
            Log.Error($"ORBIT config bind failed (sub-systems will degrade to defaults): {ex}");
#endif
        }

        // Item pricing: ItemPriceLookup prefers EFT's Singleton<EFT.HandBook.Handbook> when present, else the
        // server-fetched price cache below. EFT.HandBook.Handbook is built by the main-menu/profile flow, which a
        // FIKA headless client skips, so we can't depend on it (issue #5).
#if SPT5
        WaitForHandbook();

        Orbit.Log.Always($"ORBIT {ReleaseVersion} initialised");
#else
        StartCoroutine(WaitForHandbook());

        Log.Always($"ORBIT {ReleaseVersion} initialised");
#endif
        PipDisablerCompat.Initialize();

        // Patches — wrap each in EnableSafe so one bad patch (wrong Harmony parameter name, missing target
        // method after a game update) can't collapse the rest of init. Without the guard a single failure
        // skips every subsequent .Enable() AND the BrainManager.AddCustomLayer call, leaving bots stranded on
        // BSG's vanilla brain.
        EnableSafe(new OrbitInitPatch());
#if SPT5
        // SPT 5.0: OrbitTickPatch is driven by OrbitRunner.Update (see Patches/Lifecycle.cs).
#else
        EnableSafe(new OrbitTickPatch());
#endif
        EnableSafe(new OrbitDisposePatch());

        EnableSafe(new QuestTriggerCreatedPatch(typeof(EFT.Interactive.TriggerWithId), "Awake"));
        EnableSafe(new QuestTriggerCreatedPatch(typeof(EFT.Interactive.ExperienceTrigger), "Awake"));
#if SPT5
        EnableSafe(new LateContainerInitPatch());
#else
        EnableSafe(new QuestTriggerCreatedPatch(typeof(EFT.Interactive.TriggerWithId), nameof(EFT.Interactive.TriggerWithId.SetId)));
#endif
        EnableSafe(new DoorCarverShrinkPatch());
        EnableSafe(new DoorUnlockTracePatch());
        EnableSafe(new DoorInteractionCollisionPatch());
#if SPT5
        // SPT 5.0: DoorInteractionCollisionEndPatch removed (UnignoreCollision is inlined); see DoorInteractionCollisionPatch.
#else
        EnableSafe(new DoorInteractionCollisionEndPatch());
#endif

        EnableSafe(new SoftTeleportTracePatch());
#if SPT5
        // Rotation diagnostics and ghost activation timing: RefreshDiagnosticPatches (installed only when their output is on).
#else
        EnableSafe(new RotationRequestDiagnosticPatch());
        EnableSafe(new RotationStateDiagnosticPatch());
#endif
        EnableSafe(new OrbitMoverHandoffFallbackPatch());
        EnableSafe(new OrbitMoverHandoffLinkedPatch());
        EnableSafe(new HardTeleportTracePatch());
        EnableSafe(new MovementContextHumanizePatch());
        EnableSafe(new BotVaultingPatch());
        EnableSafe(new ManualFixedUpdateSkipPatch());
#if SPT5
        EnableSafe(new NavMeshLinkScopePatch());
        EnableSafe(new NavMeshLinkTeleportPatch());
        EnableSafe(new RailGatePositionPatch());
        EnableSafe(new EmptyMainWeaponPatch());
#endif
        EnableSafe(new OrbitMoverMotionPatch());

        // Ghost Mode: awake bots must not raycast dormant (deactivated) ones. Inert while the limiter is
        // OFF — the dormant set stays empty and the prefix falls through.
        EnableSafe(new DormantVisionPatch());
        EnableSafe(new GhostWeaponParentPatch());
        EnableSafe(new GhostWeaponPoolPatch());
        EnableSafe(new GhostSpawnRegistrationPatch());
        EnableSafe(new GhostSpawnActivationPatch());
        EnableSafe(new GhostSpawnContactPatch());
        EnableSafe(new GhostSpawnFirstSightPatch());
#if SPT5
        EnableSafe(new BirdEyeHoldTargetPatch());
        EnableSafe(new DormantMagazineCheckPatch());
        if (SainLoaded) EnableSafe(new GhostSpawnSainContactPatch()); // SAIN-OPTIONAL
        if (DormantBrainThrottleDirectPatch.BigBrainPatchesAgentUpdate) EnableSafe(new DormantBrainThrottlePatch());
        else EnableSafe(new DormantBrainThrottleDirectPatch()); // official BigBrain 2.x
#else
        EnableSafe(new GhostSpawnSainContactPatch());
        EnableSafe(new DormantBrainThrottlePatch());
#endif
        EnableSafe(new NativeGhostDecisionPatch());
#if SPT5
        if (SainLoaded) EnableSafe(new NativeGhostSainCleanupPatch()); // SAIN-OPTIONAL
        else NativeGhostSystem.SainCleanupScopeReady = true; // SAIN-OPTIONAL: no SAIN cleanup to guard against
#else
        EnableSafe(new NativeGhostSainCleanupPatch());
#endif
        EnableSafe(new NativeGhostSainStopPatch());
        EnableSafe(new NativeGhostMoveOrderPatch());
        EnableSafe(new NativeGhostPointOrderPatch());
        EnableSafe(new NativeGhostWayOrderPatch());
        EnableSafe(new NativeGhostZigzagGoalPatch());
        EnableSafe(new NativeGhostReachDistancePatch());
        EnableSafe(new NativePatrolArrivalDiagnosticPatch());
        EnableSafe(new NativeFollowerArrivalDiagnosticPatch());
        EnableSafe(new NativeGlukharChoiceDiagnosticPatch());
        NativeGhostBodyPatches.Enable();
        BotHealingFixesCompat.Enable();
        SanitarPatrolMedicinePatch.Enable();
#if SPT5
        if (SainLoaded) SniperSainDecisionPatch.Enable(); // SAIN-OPTIONAL
#else
        SniperSainDecisionPatch.Enable();
#endif
        EnableSafe(new SniperContactRangePatch());
        LootPatrolResumePatch.Enable();
        EnableSafe(new DormantDamageProbePatch());
        EnableSafe(new DormantGroundCollisionPatch());
        EnableSafe(new DormantAvoidDangerBypassPatch());
#if SPT5
        // SPT 5.0: BoarAvoidDangerLayer inherits ShallUseNow on 1.3.5, so DormantAvoidDangerBypassPatch covers it
        // (HarmonyX refuses the inherited target). DormantBoarAvoidDangerBypassPatch is kept for reference only.
#else
        EnableSafe(new DormantBoarAvoidDangerBypassPatch());
#endif
        EnableSafe(new ParkedBtrPatch());

        // Inventory subsystem patches
        EnableSafe(new AirdropLandedPatch());
        EnableSafe(new AirdropReleasedPatch());
        EnableSafe(new InventoryChangePatch());
        EnableSafe(new CorpseSwapPatch());
        EnableSafe(new LootItemKilledPatch());
        EnableSafe(new CorpseRegistrationPatch());
#if SPT5
        EnableSafe(new DespawnedPlayerCleanupPatch());
#endif
        GhostDeathDiagnostics.Enable();
        new SpawnDeathPatch().Enable();
        NativeExtractionDiagnostics.Enable();
#if SPT5
        RefreshDiagnosticPatches();
#else
        GhostWakeActivationDiagnostics.Enable();
#endif
        EnableSafe(new RescueInterceptPatch());

        // BSG layer bypasses
        EnableSafe(new AssaultEnemyFarBypassPatch());  // takes over scavs at long range
        EnableSafe(new ExfilLayerBypassPatch());       // high-priority layer (79) that strands bots near exfils
#if SPT5
        EnableSafe(new LootPatrolBypassPatch());       // renamed on 1.3.5, so the RemoveLayer("LootPatrol") below misses it
        if (TacticalHandoff.Installed)
        {
            try { ManagedLayerSelectionPatch.Enable(); }
            catch (Exception ex) { LogSource.LogError($"Patch ManagedLayerSelectionPatch failed to enable: {ex.Message} — ORBIT will continue without it"); }
        }
#else
        if (TacticalHandoff.Installed) EnableSafe(new ManagedLayerSelectionPatch());
        EnableSafe(new PtrlBirdEyeBypassPatch());      // splits Bird Eye away from the Goons
#endif

        // Faction behaviour now lives server-side (ORBIT server mod, web UI at /orbit) so it applies
        // wherever the bots run — headless included. One synchronous fetch at boot, defaults on failure.
        ServerConfig.Fetch();

        // Faction-mod takeover toggles. OrbitBrainLayer always registers against the standard PMC / Scav /
        // Goon brain names, so mods like UNTAR / RUAF / BlackDiv whose bots use BaseBrain="PMC" are hijacked
        // by default. When a toggle is OFF we publish the mod's WildSpawnType-name substring to
        // OrbitBrainLayer's exclusion list, and the layer stays inert for matching bots so their own custom
        // layers (GoToCheckpoint / HuntTarget / …) win instead.
        ApplyFactionTakeoverToggle(UntarPluginGuid,    "UNTAR",         ServerConfig.Factions.TakeOverUntar,        "untar");
        // RUAF Come Home ships two factions: the base RUAF roles (ruaf*) and the RUAF Hardcore "Remnant"
        // roles (remnant*). Both belong to the same mod, so the toggle must exclude both substrings.
        ApplyFactionTakeoverToggle(RuafPluginGuid,     "RUAF",          ServerConfig.Factions.TakeOverRuaf,         "ruaf", "remnant");
        ApplyFactionTakeoverToggle(BlackDivPluginGuid, "BlackDivision", ServerConfig.Factions.TakeOverBlackDivision, "blackDiv");
        // ISB's WildSpawnType members all begin with "ISB" (ISBSpecialForces, ISBTeamLeader,
        // ISBFirefly*, …), so the single substring covers the whole faction (match is case-insensitive
        // and no vanilla role name contains "isb").
        ApplyFactionTakeoverToggle(IsbPluginGuid,      "ISB",           ServerConfig.Factions.TakeOverIsb,           "ISB");
        ApplyFactionTakeoverToggle(CombineSoldiersPluginGuid, "CombineSoldiers", ServerConfig.Factions.TakeOverCombineSoldiers, "Combine");

        OrbitBrainLayer.SetVanillaScavExclusion(ServerConfig.Factions.VanillaScavs);
        OrbitBrainLayer.SetVanillaGoonExclusion(ServerConfig.Factions.VanillaGoons);
        OrbitBrainLayer.SetVanillaCultistExclusion(ServerConfig.Factions.VanillaCultists);
        OrbitBrainLayer.SetVanillaRaiderExclusion(ServerConfig.Factions.VanillaRaiders);
        OrbitBrainLayer.SetVanillaRogueExclusion(ServerConfig.Factions.VanillaRogues);
        OrbitBrainLayer.SetVanillaBloodhoundExclusion(ServerConfig.Factions.VanillaBloodhounds);
#if SPT5
        OrbitBrainLayer.SetVanillaBlackDivisionExclusion(ServerConfig.Factions.VanillaBlackDivision);
        OrbitBrainLayer.SetVanillaRuafExclusion(ServerConfig.Factions.VanillaRuaf);
        LogSource.LogInfo($"FACTION CONTROL: black division={(ServerConfig.Factions.VanillaBlackDivision ? "native" : "ORBIT")} ruaf={(ServerConfig.Factions.VanillaRuaf ? "native" : "ORBIT")}");
        if (ServerConfig.Factions.VanillaScavs) LogSource.LogInfo("Disable ORBIT on scavs ON — bot scavs running on BSG's vanilla brain (PlayerScavs unaffected).");
        if (ServerConfig.Factions.VanillaGoons) LogSource.LogInfo("Disable ORBIT on goons ON — Goons (Knight / Big Pipe / Bird Eye) running on BSG's vanilla brain.");
        if (ServerConfig.Factions.VanillaCultists) LogSource.LogInfo("Disable ORBIT on cultists ON — Cultists (Priest / Warriors / cursed scavs) running on BSG's vanilla brain.");
        LogSource.LogInfo($"FACTION CONTROL: raiders={(ServerConfig.Factions.VanillaRaiders ? "native" : "ORBIT")} rogues={(ServerConfig.Factions.VanillaRogues ? "native" : "ORBIT")}");
        if (ServerConfig.Factions.VanillaBloodhounds) LogSource.LogInfo("Disable ORBIT on bloodhounds ON — Bloodhounds (Smugglers / arena spawns) running on BSG's vanilla brain.");
#else
        if (ServerConfig.Factions.VanillaScavs) Logger.LogInfo("Disable ORBIT on scavs ON — bot scavs running on BSG's vanilla brain (PlayerScavs unaffected).");
        if (ServerConfig.Factions.VanillaGoons) Logger.LogInfo("Disable ORBIT on goons ON — Goons (Knight / Big Pipe / Bird Eye) running on BSG's vanilla brain.");
        if (ServerConfig.Factions.VanillaCultists) Logger.LogInfo("Disable ORBIT on cultists ON — Cultists (Priest / Warriors / cursed scavs) running on BSG's vanilla brain.");
        Logger.LogInfo($"FACTION CONTROL: raiders={(ServerConfig.Factions.VanillaRaiders ? "native" : "ORBIT")} rogues={(ServerConfig.Factions.VanillaRogues ? "native" : "ORBIT")}");
        if (ServerConfig.Factions.VanillaBloodhounds) Logger.LogInfo("Disable ORBIT on bloodhounds ON — Bloodhounds (Smugglers / arena spawns) running on BSG's vanilla brain.");
#endif

        var brains = new List<string>
        {
            nameof(BsgBrain.PMC),
            nameof(BsgBrain.PmcUsec),
            nameof(BsgBrain.PmcBear),
            nameof(BsgBrain.Assault),
            nameof(BsgBrain.Knight),
            nameof(BsgBrain.BigPipe),
            nameof(BsgBrain.BirdEye),
            nameof(BsgBrain.SectantPriest),
            nameof(BsgBrain.SectantWarrior)
        };
#if SPT5
        // SPT 5.0: the game's own Black Division and RUAF have brains of their own (names from the game's ShortName(),
        // proven 2026-12-06). With their Vanilla switch ON ORBIT doesn't join those brains at all; vsRFSniper's sniper
        // brain (VSRFSnipe) is never joined, like scav snipers.
        if (!ServerConfig.Factions.VanillaBlackDivision)
        {
            brains.Add("BlackDiv");
            brains.Add("PmcBotBlackDiv");
            brains.Add("PmcBotBlackDivSeason");
            brains.Add("BossBullyBlackDiv");
            brains.Add("FollowerBullyBlackDiv");
        }
        if (!ServerConfig.Factions.VanillaRuaf) brains.Add("VSRF");
#endif

        // BSG's native LootPatrol layer (priority 3) steals control from OrbitBrainLayer whenever we briefly go
        // inactive post-combat, stranding bots in vanilla loot wandering. Strip it only for the brains ORBIT
        // fully owns, not the borrowed brains added below whose shared vanilla bots must stay 100% vanilla.
        // Pass a COPY: BigBrain keeps the list reference, so the brains.Add(...) below for the borrowed
        // brains would silently extend the LootPatrol strip to them too.
        BrainManager.RemoveLayer("LootPatrol", new List<string>(brains));

        // Custom factions borrow these brains. Rogues use their own opt-out; Gluhar and his scouts
        // remain excluded by role. Keep native LootPatrol on these shared brains for excluded bots.
        // SPT also hands player scavs (role assault) the Killa brain (bot.json playerScavBrainType,
        // Interchange weight 1 of 6), so ORBIT registers on it too; the real Killa stays excluded by role.
        brains.Add(nameof(BsgBrain.Killa));
        brains.Add(nameof(BsgBrain.ExUsec));
        brains.Add(nameof(BsgBrain.BossGluhar));
        brains.Add(nameof(BsgBrain.FollowerGluharScout));
#if SPT5
        // SAIN-OPTIONAL: scavs' native "go and check that sound" layer is priority 20. SAIN removes it; without SAIN it took
        // sleeping scavs, whose bodies can't move, so ORBIT goes just above it (the native fight layers start at 47).
        BrainManager.AddCustomLayer(typeof(OrbitBrainLayer), brains, SainLoaded ? 19 : 21);
#else
        BrainManager.AddCustomLayer(typeof(OrbitBrainLayer), brains, 19);
#endif
        if (TacticalHandoff.Installed) BrainManager.AddCustomLayer(typeof(OrbitTreatmentLayer), brains, 0);

#if SPT5
        if (!SainLoaded) Orbit.Log.Always( // SAIN-OPTIONAL
            "SAIN not installed: awake bots fight with the game's own AI, PMC squads use the Average personality");
        Orbit.Log.Always($"ORBIT {ReleaseVersion} fully loaded, BrainManager wired");
        Orbit.Helpers.NativeShare.Audit("load");
        Orbit.Helpers.PatchHitLogger.Install("load");
    }

    private static void WaitForHandbook()
#else
        Log.Always($"ORBIT {ReleaseVersion} fully loaded, BrainManager wired");
    }

    private IEnumerator WaitForHandbook()
#endif
    {
        // Populate the server-backed price cache up front so headless clients (where EFT.HandBook.Handbook never
        // appears) still have loot values. The SPT HTTP backend is up well before any raid; if the fetch
        // somehow fails it falls back to the on-disk handbook.json (see HandbookPriceCache).
        Looting.HandbookPriceCache.Init();

        // Normal clients also get Singleton<EFT.HandBook.Handbook> once the menu builds it; ItemPriceLookup uses it
        // directly when present. This is just a log — pricing already works via the cache either way, so we
        // don't block on it forever like before (headless would never satisfy the old loop).
#if SPT5
        OrbitRunner.HandbookChecks = 0;
    }

    // Called by OrbitRunner once a second until the handbook appears or 60 checks pass (was a coroutine).
    internal static void HandbookChecked(int attempts)
    {
        Orbit.Log.Info(Singleton<EFT.HandBook.Handbook>.Instance != null
#else
        var attempts = 0;
        while (Singleton<EFT.HandBook.Handbook>.Instance == null && attempts < 60)
        {
            attempts++;
            yield return new WaitForSeconds(1f);
        }
        Log.Info(Singleton<EFT.HandBook.Handbook>.Instance != null
#endif
            ? $"EFT.HandBook.Handbook ready after {attempts}s — ItemPriceLookup using it directly"
            : "EFT.HandBook.Handbook absent (headless client?) — ItemPriceLookup using the server price cache");
    }

    /// <summary>
    /// Detects a faction-mod by BepInEx plugin GUID. When OFF AND the mod is present, the role-name substring
    /// is registered with OrbitBrainLayer's exclusion list so matching bots stay on their mod's behaviour
    /// layers.
    /// </summary>
    private static void ApplyFactionTakeoverToggle(string pluginGuid, string label, bool takeoverOn, params string[] roleSubstrings)
    {
        // Exact GUID match first, then a case-insensitive substring fallback so a faction whose
        // plugin GUID gains/loses a prefix (e.g. a "com." on ISB's notifier) is still detected.
        var detected = Chainloader.PluginInfos.ContainsKey(pluginGuid);
        if (!detected)
        {
            foreach (var key in Chainloader.PluginInfos.Keys)
            {
                if (key.IndexOf(pluginGuid, StringComparison.OrdinalIgnoreCase) >= 0) { detected = true; break; }
            }
        }
        if (!detected)
        {
            LogSource.LogDebug($"{label}: plugin '{pluginGuid}' not present — toggle inert");
            return;
        }
        if (pluginGuid == UntarPluginGuid) OrbitBrainLayer.LegacyUntarHunts = true;
        if (takeoverOn)
        {
            LogSource.LogInfo($"{label}: detected and takeover ON — ORBIT will run its bots");
        }
        else
        {
            foreach (var sub in roleSubstrings)
                OrbitBrainLayer.AddExcludedRoleSubstring(sub);
            LogSource.LogInfo($"{label}: detected and takeover OFF — bots with role containing [{string.Join(", ", roleSubstrings)}] will skip ORBIT");
        }
    }

#if SPT5
    private static bool _rotationDiagnostics, _activationTiming;

    /// <summary>
    /// SPT 5.0 performance (2026-12-14): these hooks only feed diagnostics. Rotation diagnostics log at Debug level, the ghost
    /// activation timing only with Performance logging. Installed on every frame's Player.Rotate and BotOwner.UpdateManual,
    /// they cost a native-to-managed call per bot per frame even when their output is off (the default). Install them when
    /// their output is first turned on (at load or from F12) and keep them; detours are never removed at runtime.
    /// </summary>
    private static void RefreshDiagnosticPatches()
    {
        try
        {
            if (!_rotationDiagnostics && Orbit.Log.DebugEnabled)
            {
                _rotationDiagnostics = true;
                EnableSafe(new RotationRequestDiagnosticPatch());
                EnableSafe(new RotationStateDiagnosticPatch());
            }
            if (!_activationTiming && PerfLogging is { Value: true })
            {
                _activationTiming = true;
                GhostWakeActivationDiagnostics.Enable();
            }
        }
        catch (Exception ex) { LogSource.LogWarning("Diagnostic hooks unavailable: " + ex.Message); }
    }

#endif
    private static void EnableSafe(ModulePatch patch)
    {
        try
        {
#if SPT5
            // SPT 5.0: never detour a target whose native code is folded with other methods (crash risk), and
            // skip all game-method patches if that can't be checked.
            var shared = Orbit.Helpers.NativeShare.SharedWith(patch);
            if (shared != 0)
            {
                LogSource.LogWarning($"Patch {patch.GetType().Name} skipped: " + (shared < 0
                    ? "shared-code check unavailable" : $"its target shares native code with {shared} other methods"));
                return;
            }
#endif
            patch.Enable();
            if (patch is NativeGhostDecisionPatch) NativeGhostSystem.DecisionGuardReady = true;
#if SPT5
            if (patch is LateContainerInitPatch) LateContainerInitPatch.Ready = true;
            if (patch is DormantBrainThrottlePatch or DormantBrainThrottleDirectPatch) NativeGhostSystem.BrainBridgeReady = true;
#else
            if (patch is DormantBrainThrottlePatch) NativeGhostSystem.BrainBridgeReady = true;
#endif
            if (patch is NativeGhostSainCleanupPatch) NativeGhostSystem.SainCleanupScopeReady = true;
            if (patch is NativeGhostSainStopPatch) NativeGhostSystem.SainStopGuardReady = true;
            if (patch is NativeGhostMoveOrderPatch) NativeGhostSystem.MoveOrderReady = true;
            if (patch is NativeGhostPointOrderPatch) NativeGhostSystem.PointOrderReady = true;
            if (patch is NativeGhostWayOrderPatch) NativeGhostSystem.WayOrderReady = true;
            if (patch is NativeGhostZigzagGoalPatch) NativeGhostSystem.GoalOrderReady = true;
            if (patch is NativeGhostReachDistancePatch) NativeGhostSystem.ReachOrderReady = true;
        }
        catch (Exception ex)
        {
            LogSource.LogError($"Patch {patch.GetType().Name} failed to enable: {ex.Message} — ORBIT will continue without it");
        }
    }

    private void SetupConfig()
    {
        // Cfg-FILE section (kept so existing values persist); the F12 DISPLAY category is
        // blanked via Category="" — with a single section the header was pure noise.
        const string essentials = "01. Essentials";

        Config.Bind(essentials, "Server config", string.Empty, new ConfigDescription(
            "Every behaviour setting (factions, looting, extraction, Ghost Mode...) lives in the ORBIT server web UI.",
            null, new ConfigurationManagerAttributes { Category = "", Order = 2, HideDefaultButton = true, CustomDrawer = DrawWebConfigButton }));

        QuietLogging = Config.Bind(essentials, "Quiet logging", true, new ConfigDescription(
            "ON (default): clean log - only warnings & errors, regardless of the Log levels below. Turn it OFF to use the Log levels (e.g. tick Debug there before sending a bug report).",
            null, new ConfigurationManagerAttributes { Category = "", Order = 1 }));
        LogLevels = Config.Bind(essentials, "Log levels", OrbitLogLevel.Info | OrbitLogLevel.Warning | OrbitLogLevel.Error, new ConfigDescription(
            "Which message levels ORBIT writes when Quiet logging is OFF. Info and Debug are queued for background writing; warnings and errors remain immediate. Debug works in Release builds. Full logging still has a CPU cost; sustained overload reports dropped verbose messages.",
            null, new ConfigurationManagerAttributes { Category = "", Order = 0 }));
        PerfLogging = Config.Bind(essentials, "Performance logging", false, new ConfigDescription(
            "ON: records every frame over the 60 FPS budget (16.67 ms), slow bot decisions and Ghost transitions, even with Quiet logging. Automatically saves a performance journal in BepInEx/ORBIT/diagnostics during the raid and a final summary when it ends. Larger stalls also save a detailed JSON capture.",
            null, new ConfigurationManagerAttributes { Category = "", Order = -1 }));
        Config.Bind(essentials, "Debug report", string.Empty, new ConfigDescription(
            "Creates a ZIP with this client's log and the selected raid's diagnostics/replay. On Fika clients, requests matching host/headless files through your SPT server only when clicked. Keep the host running for the first collection. Completed snapshots are cached on the server for 24 hours. Transfers run in the background, limited to 1 MiB/s per direction. Saved in BepInEx/ORBIT/debug.",
            null, new ConfigurationManagerAttributes { Category = "", Order = -2, HideDefaultButton = true, CustomDrawer = DrawDebugExportButton }));

        const string authoring = "02. Authoring tools";
        DoorCaptureEnabled = Config.Bind(authoring, "Capture Marked Rush doors", false, new ConfigDescription(
            "Enable the in-raid door capture shortcut. Facing a door copies its scene ID and saves a prefilled Marked Rush point in the active server preset. Protected presets become a personal copy. Uncertain room placement is saved disabled for review. Applies next raid.",
            null, new ConfigurationManagerAttributes { Order = 2, DispName = "Capture Rush door" }));
        DoorCaptureKey = Config.Bind(authoring, "Capture door shortcut", new KeyboardShortcut(KeyCode.F8, KeyCode.LeftControl), new ConfigDescription(
            "Close menus and face a door until its interaction prompt appears, then press this shortcut. Requires the matching ORBIT server mod. Existing doors keep their settings; save or discard web editor changes before capturing.",
            null, new ConfigurationManagerAttributes { Order = 1 }));
        Config.Bind(authoring, "Last door capture", string.Empty, new ConfigDescription("Result of the last capture.",
            null, new ConfigurationManagerAttributes { Order = 0, HideDefaultButton = true,
                CustomDrawer = _ => GUILayout.Label(DoorCaptureTool.Status, new GUIStyle(GUI.skin.label) { wordWrap = true }) }));
    }

    private static void DrawDebugExportButton(ConfigEntryBase entry)
    {
        GUILayout.BeginVertical();
        var enabled = GUI.enabled;
        try
        {
            GUI.enabled = enabled && !DebugExport.Busy;
            if (GUILayout.Button(DebugExport.Busy ? "Creating debug ZIP..." : "Create debug ZIP", GUILayout.ExpandWidth(true)))
                DebugExport.Start();
        }
        finally { GUI.enabled = enabled; }
        if (DebugExport.Busy)
        {
            var progress = DebugExport.Progress;
            if (progress != null && progress.Fraction >= 0)
            {
                var track = GUILayoutUtility.GetRect(1f, 18f, GUILayout.ExpandWidth(true));
                GUI.Box(track, GUIContent.none);
                var fill = new Rect(track.x + 2, track.y + 2, (track.width - 4) * progress.Fraction, track.height - 4);
                var oldColor = GUI.color;
                GUI.color = new Color(0.35f, 0.65f, 0.9f, 1f);
                GUI.DrawTexture(fill, Texture2D.whiteTexture);
                GUI.color = oldColor;
            }
            if (DebugExport.CanCancelHost && GUILayout.Button("Cancel host transfer (keep local ZIP)", GUILayout.ExpandWidth(true))) DebugExport.Cancel();
        }
        GUILayout.Label(DebugExport.Status, new GUIStyle(GUI.skin.label) { wordWrap = true });
        if (DebugExport.LastPath != null && GUILayout.Button("Open debug folder", GUILayout.ExpandWidth(true)))
            Application.OpenURL(new Uri(DebugExport.Folder + System.IO.Path.DirectorySeparatorChar).AbsoluteUri);
        GUILayout.EndVertical();
    }

    // F12 helper: a real button that opens the server web UI in the default browser. The drawer
    // replaces the value field entirely (the entry's string value is never used).
    private static void DrawWebConfigButton(ConfigEntryBase entry)
    {
        if (!GUILayout.Button("Open web config UI", GUILayout.ExpandWidth(true))) return;
        var host = "https://127.0.0.1:6969";
        try
        {
#if SPT5
            if (!string.IsNullOrEmpty(SPTushonka.Common.Http.RequestHandler.Host))
                host = SPTushonka.Common.Http.RequestHandler.Host;
#else
            if (!string.IsNullOrEmpty(SPT.Common.Http.RequestHandler.Host))
                host = SPT.Common.Http.RequestHandler.Host;
#endif
        }
        catch
        {
            // spt-common quirk — fall back to the default SPT address.
        }
        Application.OpenURL(host + "/orbit");
    }

}
#if SPT5

// SPT 5.0 port: the Unity side of the plugin. BasePlugin isn't a MonoBehaviour, so this injected component
// forwards Update/OnDestroy/OnApplicationQuit and replaces the 4.1 coroutines with frame checks.
public sealed class OrbitRunner : MonoBehaviour
{
    public OrbitRunner(IntPtr pointer) : base(pointer) { }

    internal static Plugin Owner;
    internal static int HandbookChecks = -1;
    private bool _started;
    private float _loadAt = -1f;
    private float _nextHandbook;

    private void Update()
    {
        var owner = Owner;
        if (owner == null) return;
        Orbit.Helpers.MainThread.Pump();
        Orbit.Patches.DoorCollisionCleanup.Tick();
        Orbit.Patches.OrbitTickPatch.Tick();
        var now = Time.realtimeSinceStartup;
        if (!_started)
        {
            _started = true;
            _loadAt = now + 5f;
            owner.Started();
        }
        if (_loadAt >= 0f && now >= _loadAt)
        {
            _loadAt = -1f;
            owner.DelayedLoad();
        }
        if (HandbookChecks >= 0 && now >= _nextHandbook)
        {
            _nextHandbook = now + 1f;
            if (Singleton<EFT.HandBook.Handbook>.Instance != null || HandbookChecks >= 60)
            {
                Plugin.HandbookChecked(HandbookChecks);
                HandbookChecks = -1;
            }
            else HandbookChecks++;
        }
        owner.Tick();
    }

    private void OnApplicationQuit() => Owner?.Shutdown();

    private void OnDestroy() => Owner?.Shutdown();
}
#endif
