using System.Collections.Generic;
using System.Linq;
using Comfort.Common;
using EFT;
using Orbit.Config;
using Orbit.Entities;
using Orbit.Helpers;
using Orbit.Navigation;
using Orbit.Systems;
using Orbit.Tasks;
using Orbit.Tasks.Actions;
using Orbit.Tasks.Strategies;

namespace Orbit.Core;

/// <summary>
/// The wire-everything orchestrator. Owns one instance of every subsystem (waypoint grid, movement, look,
/// doors, navmesh jobs, action/strategy managers, squad + bot rosters), drives them per- frame from the BSG
/// game loop, and routes Add/RemoveAgent through the right ECS datasets + registries.
///
/// External integrations (e.g. raid-review hooks, custom F12 actions) can extend the action / strategy /
/// component registries by handling the static <see cref="OnRegisterActions"/> etc. callbacks.
/// </summary>
public class OrbitManager
{
    public delegate void RegisterComponentsDelegate(DefinitionRegistry<IComponentArray> definitionRegistry);
    public delegate void RegisterActionsDelegate(DefinitionRegistry<Task<Agent>> actions);
    public delegate void RegisterStrategiesDelegate(DefinitionRegistry<Task<Squad>> strategies);

    public static RegisterComponentsDelegate OnRegisterAgentComponents;
    public static RegisterComponentsDelegate OnRegisterSquadComponents;

    public static RegisterActionsDelegate OnRegisterActions;
    public static RegisterStrategiesDelegate OnRegisterStrategies;

    public readonly string MapId;
#if !SPT5
    /// <summary>"" on the vanilla layout, else the rework suffix detected by <see cref="Orbit.Helpers.MapVariants"/>.</summary>
    public readonly string MapVariant;
    /// <summary><see cref="MapId"/>, or "MapId@variant" on a rework: the key zones, geometry and renders are read under.</summary>
    public readonly string ZoneKey;
#endif
    public readonly WaypointConfig Waypoints;

    public readonly AgentData AgentData;
    public readonly SquadData SquadData;

    public readonly NavJobExecutor NavJobExecutor;

    public readonly MovementSystem MovementSystem;
    public readonly LookSystem LookSystem;
    public readonly WaypointSystem WaypointSystem;
    public readonly DoorSystem DoorSystem;
    public readonly DormancySystem DormancySystem;

    public readonly ActionManager ActionManager;
    public readonly StrategyManager StrategyManager;

    public readonly SquadRegistry SquadRegistry;

    private readonly BotRoster _botRoster;
    internal readonly BotExclusions BotExclusions;
    private readonly BotsController _botsController;
    private readonly List<Agent> _destroyedScratch = new();
    private readonly List<Agent> _liveAgents;
    private readonly List<Squad> _liveSquads;

    private const float EmergencyExtractExfilProximitySqr = 12f * 12f;
    private const float EmergencyExtractStuckMoveRadiusSqr = 2f * 2f;
    // Kept above GotoObjectiveStrategy.EmergencyBleedStoppedSeconds (12s) so a bot that recovers can be cancelled
    // and rejoin its squad before this fires, instead of being force-despawned just for bleeding near an exfil.
    private const float EmergencyExtractStuckSeconds = 14f;
    private readonly List<Agent> _emergencyExtractDespawn = new();

    public OrbitManager(BotsController botsController, BotRoster botRoster)
    {
        Orbit.Helpers.PerfMonitor.Reset();
        Orbit.Looting.ItemPriceLookup.Reset();
        Orbit.Looting.LootWorkBudget.Reset(true);

        var gameWorld = Singleton<GameWorld>.Instance;
        BotExclusions = new BotExclusions(this, botRoster);

        MapId = gameWorld.LocationId;
#if SPT5
        Orbit.Helpers.ServerConfig.ApplyMap(MapId);
        Orbit.Helpers.DiagnosticCapture.Reset(MapId);
#else
        MapVariant = Orbit.Helpers.MapVariants.Detect(MapId);
        ZoneKey = Orbit.Helpers.MapVariants.ZoneKey(MapId, MapVariant);
        Orbit.Helpers.ServerConfig.ApplyMap(MapId, ZoneKey);
        Orbit.Helpers.DiagnosticCapture.Reset(ZoneKey);
#endif
        DeathCodePreparation.Prepare(gameWorld.AllAlivePlayersList);
#if !SPT5
        if (MapVariant.Length > 0)
            Log.Always($"Map variant '{MapVariant}' detected on {MapId}: zones and geometry come from '{ZoneKey}' (base map as fallback)");
#endif
        Waypoints = new WaypointConfig();

        // Human players list — passed to MovementSystem's stuck-rescue path so teleports never happen within
        // line-of-sight of a real player.
        List<Player> humanPlayers = [];
        var allPlayers = gameWorld.AllAlivePlayersList;
        for (var i = 0; i < allPlayers.Count; i++)
        {
            var player = allPlayers[i];
            if (player != null && !player.AIData.IsAI)
                humanPlayers.Add(player);
        }

        AgentData = new AgentData();
        SquadData = new SquadData();

        _liveAgents = AgentData.Entities.Values;
        _liveSquads = SquadData.Entities.Values;

        NavJobExecutor = new NavJobExecutor();

#if SPT5
        WaypointSystem = new WaypointSystem(MapId, Waypoints, botsController, humanPlayers);
#else
        WaypointSystem = new WaypointSystem(MapId, ZoneKey, Waypoints, botsController, humanPlayers);
#endif
        DoorSystem = new DoorSystem();
        DoorSystem.AccessOpened += OnDoorAccessOpened;
        MovementSystem = new MovementSystem(NavJobExecutor, humanPlayers, WaypointSystem, DoorSystem);
#if SPT5
        if (string.Equals(MapId, "bigmap", System.StringComparison.OrdinalIgnoreCase))
#else
        if (string.Equals(ZoneKey, "bigmap", System.StringComparison.OrdinalIgnoreCase))
#endif
            MovementSystem.RailGate = new OldGasRailGate(DoorSystem.Doors);
        LookSystem = new LookSystem();
        DormancySystem = new DormancySystem(MovementSystem, DoorSystem, botRoster);

        RegisterComponents();
        var actions = RegisterActions();
        var strategies = RegisterStrategies();
        Orbit.Patches.AirdropLandedPatch.OnAirdropLanded += WaypointSystem.RegisterLandedAirdrop;
        Orbit.Patches.AirdropReleasedPatch.OnAirdropReleased += OnAirdropReleased;

        ActionManager = new ActionManager(AgentData, actions);
        StrategyManager = new StrategyManager(SquadData, strategies);

        SquadRegistry = new SquadRegistry(SquadData, StrategyManager, WaypointSystem);
        _botRoster = botRoster;
        _botsController = botsController;
        // A despawn never reaches Player.OnPlayerDead; the spawner's event fires for deaths and despawns alike.
        botsController.BotSpawner.OnBotRemoved += OnBotRemoved;
    }

    public void Dispose()
    {
        MovementSystem.RailGate?.Remove();
        BotExclusions.Dispose();
        foreach (var agent in _liveAgents) agent.LootHandler?.Retire();
        Orbit.Navigation.OperationSwitchReach.Reset();
        OperationInteraction.Clear();
        Orbit.Navigation.DangerZones.Clear();
        Orbit.Helpers.DoorNavMesh.Clear();
        SniperCombat.Clear();
        Orbit.Patches.AirdropLandedPatch.OnAirdropLanded -= WaypointSystem.RegisterLandedAirdrop;
        Orbit.Patches.AirdropReleasedPatch.OnAirdropReleased -= OnAirdropReleased;
        try { _botsController.BotSpawner.OnBotRemoved -= OnBotRemoved; } catch { }
        try { DormancySystem?.Dispose(); } catch { }
        DoorSystem.AccessOpened -= OnDoorAccessOpened;
        DoorSystem.Dispose();
        foreach (var task in ActionManager.Tasks)
            if (task is System.IDisposable disposable)
                try { disposable.Dispose(); }
                catch (System.Exception e) { Log.Warning($"Action cleanup failed: {e}"); }
        Orbit.Helpers.PerfMonitor.Finish(_liveAgents.Count, DormancySystem.DormantCount);
        Orbit.Looting.LootWorkBudget.Reset(false);
        Orbit.Helpers.DiagnosticCapture.Finish();
    }

    private void OnDoorAccessOpened(UnityEngine.Vector3 position)
    {
        foreach (var agent in _liveAgents) agent.AccessRejectedPoiIds.AccessOpenedNear(position);
    }

    private void OnAirdropReleased(EFT.Interactive.LootableContainer container, UnityEngine.Vector3 ground)
    {
        var site = WaypointSystem.RegisterReleasedAirdrop(container, ground);
        if (site == null) return;
        foreach (var task in StrategyManager.Tasks)
            if (task is GotoObjectiveStrategy strategy) strategy.OnAirdropReleased(site);
    }

    public Agent AddAgent(BotOwner bot)
    {
        if (BotExclusions.BlocksRegistration(bot)) return null;
        // A runtime brain swap (e.g. MoreBotsAPI on custom bots) makes BigBrain rebuild the brain and re-enter
        // here for a BotOwner that already has an Agent. Without this dedup each swap leaves an orphan agent that
        // holds a squad slot and never moves (its layer is dead), stalling the squad on the "all arrived" gate.
        var existing = _botRoster.GetAgent(bot);
        if (existing != null)
        {
#if SPT5
            if (!Orbit.Helpers.Same.Ref(existing.Bot, bot)) return null;
#else
            if (!ReferenceEquals(existing.Bot, bot)) return null;
#endif
            Log.Debug($"AddAgent: reusing {existing} (brain re-instantiation, no duplicate agent created)");
            return existing;
        }

        DormancySystem.OnVanillaRemoved(bot);
        var agent = AgentData.AddEntity(bot, ActionManager.Tasks.Length);
        SquadRegistry.AddAgent(agent);
        _botRoster.AddAgent(agent);
        return agent;
    }

    /// <summary>
    /// The game dropped this bot: death, or a despawn by another mod (ABPS distance despawn, bot cyclers).
    /// Death already reaches <see cref="RemoveAgent"/> through Player.OnPlayerDead, a despawn does not: the
    /// body is destroyed while the agent stays registered, its cached body transform throws on every read
    /// and the whole tick dies with it, every ORBIT bot on the map frozen (Marksman765's raid, 2,847
    /// NullReferenceExceptions from GotoObjectiveAction.UpdateScore in four minutes).
    /// </summary>
    private void OnBotRemoved(BotOwner bot)
    {
        BotExclusions.Forget(bot);
        DormancySystem.OnVanillaRemoved(bot);
        var agent = _botRoster.GetAgent(bot);
#if SPT5
        if (agent == null || !Same.Ref(agent.Bot, bot)) return;
#else
        if (agent == null || !ReferenceEquals(agent.Bot, bot)) return;
#endif
        var cause = agent.ExtractionInProgress ? AgentRemoval.Extracted : AgentRemoval.Death;
        Log.Info($"{agent} removed by the game ({(cause == AgentRemoval.Extracted ? "extraction" : "death or despawn")}), dropping the agent");
        RemoveAgent(agent, cause);
    }

    /// <summary>
    /// Safety net for bodies that vanish without any event: a Player whose GameObject is gone or a BotOwner
    /// already disposed. Cheap (a Unity liveness check per agent), runs every tick and again whenever the
    /// tick throws. Returns how many agents were dropped.
    /// </summary>
    public int PurgeDestroyedAgents()
    {
        _destroyedScratch.Clear();
        for (var i = 0; i < _liveAgents.Count; i++)
        {
            var agent = _liveAgents[i];
            if (agent == null) continue;
            bool gone;
            try
            {
                gone = agent.Player == null || !agent.Player || agent.Bot == null || agent.Bot.BotState == EBotState.Disposed;
            }
            catch
            {
                gone = true;
            }
            if (gone) _destroyedScratch.Add(agent);
        }
        for (var i = 0; i < _destroyedScratch.Count; i++)
        {
            var agent = _destroyedScratch[i];
            Log.Warning($"{agent} body is gone without a death event (despawned by another mod?), dropping the agent");
            try { RemoveAgent(agent); }
            catch (System.Exception e) { Log.Warning($"{agent} removal after despawn threw: {e.GetType().Name}: {e.Message}"); }
        }
        return _destroyedScratch.Count;
    }

    public void RemoveAgent(Agent agent) => RemoveAgent(agent, AgentRemoval.Death);

    internal bool HasAgent(Agent agent)
#if SPT5
        => agent != null && Orbit.Helpers.Same.Ref(_botRoster.GetAgent(agent.Bot), agent);
#else
        => agent != null && ReferenceEquals(_botRoster.GetAgent(agent.Bot), agent);
#endif

    internal void RemoveAgent(Agent agent, AgentRemoval cause)
    {
        using var timing = TransitionPerformance.Measure(TransitionPhase.AgentRemove);
        // Death can fire RemoveAgent once per brain layer wired for this bot (each layer's OnPlayerDead survives
        // brain swaps), but the teardown below is not idempotent (id slots get recycled). Bail unless this agent
        // is still the live registration; the first pass nulls the roster slot and later passes no-op.
        if (!HasAgent(agent)) return;

        agent.LootHandler?.Retire();
        WaypointSystem.ReleaseAirdropClaims(agent.Id);

        // First, so a dormant body is re-activated before teardown (corpses must never stay hidden
        // inside an inactive GameObject).
        DormancySystem.OnAgentRemoved(agent);

        // A live handoff can be retried. Stop tasks before removing their entity/component storage.
        if (cause == AgentRemoval.Detached) ActionManager.RemoveEntity(agent);
        AgentData.RemoveEntity(agent);
        SquadRegistry.RemoveAgent(agent, cause);
        if (cause != AgentRemoval.Detached) ActionManager.RemoveEntity(agent);
        _botRoster.RemoveAgent(agent);
    }

    private float _nextVehicleSample;

    public void Update()
    {
        var captureStart = Orbit.Helpers.DiagnosticCapture.BeginFrame();
        try
        {
            BotExclusions.Tick();
            if (UnityEngine.Time.time >= _nextVehicleSample)
            {
                _nextVehicleSample = UnityEngine.Time.time + .5f;
                Orbit.Patches.ParkedBtrPatch.ObserveVehicle();
            }
            using (TransitionPerformance.Measure(TransitionPhase.UpdatePurge))
                PurgeDestroyedAgents();
            using (TransitionPerformance.Measure(TransitionPhase.UpdateLanding))
                BotLandingGuard.Tick();
            using (TransitionPerformance.Measure(TransitionPhase.UpdateTelemetry))
                Orbit.Helpers.PerfMonitor.Tick(_liveAgents.Count, DormancySystem.DormantCount);
            using (TransitionPerformance.Measure(TransitionPhase.UpdateStrategy))
                StrategyManager.Update();
            using (TransitionPerformance.Measure(TransitionPhase.UpdateActions))
            {
                using (TransitionPerformance.Measure(TransitionPhase.LootResume)) Orbit.Looting.LootWorkBudget.Pump();
                ActionManager.Update();
            }
            using (TransitionPerformance.Measure(TransitionPhase.UpdateExtract))
                TickEmergencyExtractWatchdog();
            // Sleep/wake decisions before movement so this frame's mover tick sees fresh dormancy state.
            using (TransitionPerformance.Measure(TransitionPhase.UpdateDormancy))
                DormancySystem.Update(_liveAgents, _liveSquads);
            using (TransitionPerformance.Measure(TransitionPhase.UpdateMovement))
                MovementSystem.Update(_liveAgents);
            using (TransitionPerformance.Measure(TransitionPhase.UpdateLook))
                LookSystem.Update(_liveAgents);
            using (TransitionPerformance.Measure(TransitionPhase.UpdateWaypoints))
                WaypointSystem.Update();
            using (TransitionPerformance.Measure(TransitionPhase.UpdateNavigation))
                NavJobExecutor.Update();
        }
        finally { Orbit.Helpers.DiagnosticCapture.EndFrame(captureStart); }
    }

    // Force-despawn (= extract) an emergency extracter sat still at its exfil, out of combat, past the timeout.
    // Covers the case where ORBIT is detached (healing / SAIN) so the normal arrival -> Extracting path never runs.
    private void TickEmergencyExtractWatchdog()
    {
        var now = UnityEngine.Time.time;
        for (var i = 0; i < _liveAgents.Count; i++)
        {
            var agent = _liveAgents[i];
            if (agent == null) continue;
            // Committed extracters (solo emergency, or squad extract with the exfil as current objective)
            // sitting still within 12m of the exit, out of combat, are despawned past the timeout — covers
            // partial navmesh paths that end just outside the trigger volume. SharedTimer exits (V-Ex / BTR)
            // are excluded: their group wait+countdown flow owns the despawn.
            Waypoint target = null;
            if (agent.SoloExtractRequested && agent.SoloExtractIsEmergency)
            {
                target = agent.SoloExtractTarget;
            }
            else if (agent.Squad is { ExtractRequested: true }
                     && agent.Objective.Location is { Category: WaypointCategory.Exfil } squadExfil
                     && !(squadExfil.Target is EFT.Interactive.ExfiltrationPoint
                          { Settings.ExfiltrationType: EFT.Interactive.EExfiltrationType.SharedTimer }))
            {
                target = squadExfil;
            }
            if (target == null || agent.Objective.Location != target)
            {
                agent.EmergencyExtractStillSince = now;
                agent.EmergencyExtractLastPos = agent.Position;
                continue;
            }
            var bot = agent.Bot;
            var inCombat = bot?.Memory != null && (bot.Memory.HaveEnemy || bot.Memory.IsUnderFire)
                || agent.Squad != null && now < agent.Squad.GhostFightUntil;
            var atExfil = target != null && (agent.Position - target.Position).sqrMagnitude <= EmergencyExtractExfilProximitySqr;
            var moved = (agent.Position - agent.EmergencyExtractLastPos).sqrMagnitude > EmergencyExtractStuckMoveRadiusSqr;
            // Any state other than sitting still at the exfil resets the clock, so it's never despawned elsewhere.
            if (!atExfil || inCombat || moved)
            {
                agent.EmergencyExtractLastPos = agent.Position;
                agent.EmergencyExtractStillSince = now;
                continue;
            }
            if (agent.Objective.Status != ObjectiveStatus.Extracting
                && now - agent.EmergencyExtractStillSince >= EmergencyExtractStuckSeconds)
                _emergencyExtractDespawn.Add(agent);
        }
        // Despawn after the scan, since ForceDespawn -> RemoveAgent mutates _liveAgents.
        for (var i = 0; i < _emergencyExtractDespawn.Count; i++)
        {
            var agent = _emergencyExtractDespawn[i];
            var identity = agent.ToString();
            var target = agent.Objective.Location;
            var waited = now - agent.EmergencyExtractStillSince;
            // Restart the wait even when removal is refused. Conditional exits can
            // need more movement or a bag drop; never retry at the frame rate.
            agent.EmergencyExtractStillSince = now;
            if (ExtractAction.ForceDespawn(agent))
                Log.Info($"{identity} extract watchdog: removed at exfil {target} after {waited:F0}s stuck (counts as extracted)");
            else
                Log.Info($"{identity} extract watchdog: deferred at exfil {target} after {waited:F0}s; keeping approach and exit requirements");
        }
        _emergencyExtractDespawn.Clear();
    }

    private void RegisterComponents()
    {
        var agentComponentDefs = new DefinitionRegistry<IComponentArray>();
        var squadComponentDefs = new DefinitionRegistry<IComponentArray>();

        OnRegisterAgentComponents?.Invoke(agentComponentDefs);
        foreach (var value in agentComponentDefs.Values)
            AgentData.RegisterComponent(value);

        OnRegisterSquadComponents?.Invoke(squadComponentDefs);
        foreach (var value in squadComponentDefs.Values)
            SquadData.RegisterComponent(value);
    }

    private Task<Agent>[] RegisterActions()
    {
        var actions = new DefinitionRegistry<Task<Agent>>();

        actions.Add(new GotoObjectiveAction(AgentData, MovementSystem, WaypointSystem, 0.15f));
        actions.Add(new LootContainerAction(AgentData, WaypointSystem, 0.1f, MovementSystem));
        actions.Add(new ExtractAction(AgentData, 0.1f));
        actions.Add(new GuardAction(AgentData, MovementSystem, 0.1f));
        actions.Add(new PatrolSurgeryAction(AgentData, MovementSystem));

        OnRegisterActions?.Invoke(actions);

        return actions.Values.ToArray();
    }

    private Task<Squad>[] RegisterStrategies()
    {
        var strategies = new DefinitionRegistry<Task<Squad>>();

        strategies.Add(new GotoObjectiveStrategy(SquadData, WaypointSystem, 0.25f));

        OnRegisterStrategies?.Invoke(strategies);

        return strategies.Values.ToArray();
    }
}
