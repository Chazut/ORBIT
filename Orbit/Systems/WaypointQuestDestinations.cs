using System;
using System.Collections.Generic;
using Comfort.Common;
using EFT;
using EFT.Interactive;
using EFT.Quests;
using Orbit.Entities;
using ServerConfig = Orbit.Helpers.ServerConfig;
using Orbit.Navigation;
using Orbit.Quests;
using Orbit.Sain;
using UnityEngine;
#if SPT5
using Orbit.Helpers;
using System.Text.Json;
using System.Text.Json.Serialization;
using SPTushonka.Common.Http;
#else
using Newtonsoft.Json;
using SPT.Common.Http;
#endif

namespace Orbit.Systems;

public partial class WaypointSystem
{
    private readonly Dictionary<string, List<QuestDestination>> _questDestinations = new(StringComparer.OrdinalIgnoreCase);
    private List<TriggerWithId> _lateTriggers;
    private bool _lateSnapshotTaken;
    internal void TrackQuestTrigger(TriggerWithId trigger)
    {
        if (!_lateSnapshotTaken && _waypointGatherer != null && _waypointGatherer.NewQuestTrigger(trigger))
            _waypointGatherer.LateTriggerCandidates.Add(trigger);
    }
    private int _lateCursor;
    private readonly Queue<LootItem> _lateQuestItems = new();
    private bool _scanAfterStart;
    private int _questPointRevision;

    internal void WorldStartedQuestTriggers() => _scanAfterStart = true;

    private void UpdateLateQuestTriggers()
    {
        // Mods such as WTT create volumes in their OnGameStarted postfix. Scan on the
        // following update so Harmony patch order does not determine which quests exist.
        if (_scanAfterStart)
        {
            using var scan = Orbit.Helpers.TransitionPerformance.Measure(Orbit.Helpers.TransitionPhase.QuestLateDiscovery);
            _scanAfterStart = false;
            _lateQuestItems.Clear();
#if SPT5
            // SetId shares its native body with unrelated setters. A mod can override
            // Awake, so reconcile active triggers once after every OnGameStarted postfix.
            if (!_lateSnapshotTaken)
            {
                foreach (var trigger in UnityEngine.Object.FindObjectsByType<TriggerWithId>(FindObjectsSortMode.None))
                    TrackQuestTrigger(trigger);
            }
#endif
            _lateSnapshotTaken = true;
            _lateTriggers = _waypointGatherer.LateTriggerCandidates;
            _lateTriggers.RemoveAll(t => t == null || !t.gameObject.activeInHierarchy);
            _lateTriggers.Sort((a, b) => a.GetInstanceID().CompareTo(b.GetInstanceID()));
            _lateCursor = 0;
            using var lootScan = Orbit.Helpers.TransitionPerformance.Measure(Orbit.Helpers.TransitionPhase.QuestLateLootSnapshot);
            var world = Singleton<GameWorld>.Instance;
            if (world != null)
                foreach (var entry in world.LootList)
                    if (entry is LootItem item && item.Item?.QuestItem == true)
                        _lateQuestItems.Enqueue(item);
        }
        if (_lateTriggers == null) return;
        using var additions = Orbit.Helpers.TransitionPerformance.Measure(Orbit.Helpers.TransitionPhase.QuestLateRegistration);
        // Keep the live LootList enumerator out of subsequent frames. Preserve item
        // order and leave _lateTriggers set until the complete quest pool is ready.
        int budget = 2;
        while (budget > 0 && _lateQuestItems.Count > 0)
        {
            var item = _lateQuestItems.Dequeue();
            budget--;
            if (item != null && _waypointGatherer.CollectQuestItem(item) is { } target && AddRuntimeWaypoint(target))
                _questPointRevision++;
        }
        if (_lateQuestItems.Count != 0) return;
        for (int inspected = 0; _lateCursor < _lateTriggers.Count && budget > 0 && inspected++ < 64;)
        {
            var trigger = _lateTriggers[_lateCursor++];
            if (!_waypointGatherer.NewQuestTrigger(trigger)) continue;
            budget--;
            var point = _waypointGatherer.CollectQuestTrigger(trigger, _questScavs == null ? null : _questScavs.Register);
            if (point != null && AddRuntimeWaypoint(point)) _questPointRevision++;
        }
        if (_lateCursor == _lateTriggers.Count)
        {
            _lateTriggers.Clear();
            _lateTriggers = null;
        }
    }

#if SPT5
    // SPT 5.0: loot spawns after the builtin gather (see WaypointGatherer.CollectLateContainer). Index it from
    // the world start, then once more 20 s later for anything filled or dropped late, a few objects a frame.
    private const float LateLootRescanDelay = 20f;
    private const int LateLootPerFrame = 24;
    private readonly LateContainerQueue _lateContainers = new();
    private readonly Queue<LootItem> _lateLooseItems = new();
    private float _lateLootRescanAt = -1f;
    private int _lateLootScans, _lateContainersAdded, _lateLooseAdded;

    internal void TrackLateContainer(LootableContainer container) => _lateContainers.Remember(container);

    // Off-mesh loot recheck: every 2 s, a slice of the loot that had no NavMesh (rooms whose floor comes with the door).
    private const float OffMeshRecheckInterval = 2f;
    private const int OffMeshRecheckBudget = 64;
    private float _offMeshRecheckAt;
    private bool _offMeshReported;
    private int _offMeshAdded;
    private readonly List<Waypoint> _offMeshFound = new();

    private void UpdateOffMeshLoot()
    {
        if (_lateLootScans == 0 || _lateContainers.Count > 0 || _lateLooseItems.Count > 0) return;
        if (!_offMeshReported)
        {
            _offMeshReported = true;
            Log.Info($"Loot off the NavMesh: {_waypointGatherer.OffMeshCount} objects, rechecked every {OffMeshRecheckInterval:0} s (rooms that get a floor when their door opens)");
        }
        if (_waypointGatherer.OffMeshCount == 0 || Time.time < _offMeshRecheckAt) return;
        _offMeshRecheckAt = Time.time + OffMeshRecheckInterval;
        _offMeshFound.Clear();
        _waypointGatherer.RetryOffMesh(OffMeshRecheckBudget, _offMeshFound);
        foreach (var point in _offMeshFound)
            if (AddRuntimeWaypoint(point))
            {
                _offMeshAdded++;
                Log.Info($"LOOT ON MESH: {point.Category} {point.Name} at {point.Position} now has NavMesh, indexed ({_offMeshAdded} so far, {_waypointGatherer.OffMeshCount} still off)");
            }
    }

    private void UpdateLateLoot()
    {
        UpdateOffMeshLoot();
        bool rescan = _lateLootRescanAt > 0f && Time.time >= _lateLootRescanAt;
        if (_lateLootScans == 0 && _lateSnapshotTaken || rescan)
        {
            _lateLootRescanAt = _lateLootScans == 0 ? Time.time + LateLootRescanDelay : -1f;
            _lateLootScans++;
            _lateContainers.StartPass(rescan, Patches.LateContainerInitPatch.Ready);
            var world = Singleton<GameWorld>.Instance;
            if (world != null)
                foreach (var entry in world.LootList)
                    if (entry is LootItem item && item.Item?.QuestItem != true)
                        _lateLooseItems.Enqueue(item);
        }
        if (_lateContainers.Count == 0 && _lateLooseItems.Count == 0) return;
        for (int budget = LateLootPerFrame; budget > 0 && (_lateContainers.Count > 0 || _lateLooseItems.Count > 0); budget--)
        {
            if (_lateContainers.Count > 0)
            {
                var container = _lateContainers.Dequeue();
                if (container == null) continue;
                var point = _waypointGatherer.CollectLateContainer(container);
                if (point == null) _lateContainers.Remember(container);
                else if (AddRuntimeWaypoint(point)) _lateContainersAdded++;
            }
            else if (_waypointGatherer.CollectLateLooseItem(_lateLooseItems.Dequeue()) is { } point && AddRuntimeWaypoint(point))
                _lateLooseAdded++;
        }
        if (_lateContainers.Count == 0 && _lateLooseItems.Count == 0)
            Log.Info($"Loot indexed after the loot spawn (pass {_lateLootScans}): {_lateContainersAdded} containers, {_lateLooseAdded} loose items in total");
    }

#endif
    private void LoadQuestDestinations()
    {
        try
        {
#if SPT5
            var rows = OrbitJson.Deserialize<List<QuestDestination>>(RequestHandler.GetJson("/orbit/quest-destinations"));
#else
            var rows = JsonConvert.DeserializeObject<List<QuestDestination>>(RequestHandler.GetJson("/orbit/quest-destinations"));
#endif
            foreach (var row in rows)
            {
                if (row.Maps.Length != 0 && !Array.Exists(row.Maps, m =>
                    string.Equals(m, _mapId, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(m, RecordedMap, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(m, "any", StringComparison.OrdinalIgnoreCase))) continue;
                foreach (var target in row.Targets)
                {
                    if (!_questDestinations.TryGetValue(target, out var list)) _questDestinations[target] = list = new();
                    list.Add(row);
                }
            }
        }
        catch (Exception e)
        {
            Log.Warning($"Quest destinations unavailable for {_mapId}: {e.Message}. "
                + (ServerConfig.MainObjectives.IncludeModdedQuests ? "Using scene triggers." : "Vanilla quest locations cannot be verified."));
        }
    }

    internal QuestMainPool BuildQuestDraw(Squad squad, List<Waypoint> points, ISet<int> reachable)
    {
        var config = ServerConfig.MainObjectives;
        float multiplier = config.BoostActivePlayerQuests ? config.ActivePlayerQuestMultiplier : 1f;
#if SPT5
        Dictionary<string, List<QuestStatusData>> active = null;
#else
        Dictionary<string, List<QuestDataClass>> active = null;
#endif
        var world = Singleton<GameWorld>.Instance;
        if (multiplier > 1f && world != null)
        {
            active = new(StringComparer.OrdinalIgnoreCase);
            foreach (var p in world.AllAlivePlayersList)
            {
                if (p == null || p.IsAI || p.Profile?.QuestsData == null) continue;
                foreach (var q in p.Profile.QuestsData)
                {
                    if (q?.Status != EQuestStatus.Started || string.IsNullOrEmpty(q.Id)) continue;
                    if (!active.TryGetValue(q.Id, out var states)) active.Add(q.Id, states = new());
                    states.Add(q);
                }
            }
        }
        var spawn = squad.SpawnPosition;
        var pool = new QuestMainPool(multiplier, reachable != null || spawn == Vector3.zero
            ? null : position => IsReachableFromPosition(spawn, position));
        foreach (var point in points)
        {
            if (string.IsNullOrEmpty(point.Name) || point.Target is LootItem item && (item == null || item.Item == null)
                || reachable != null && !reachable.Contains(point.Id)) continue;
            var trigger = point.Target as TriggerWithId;
            string key = point.Target is LootItem loot ? QuestDestination.ItemKey(loot.Item.TemplateId)
                : !string.IsNullOrEmpty(trigger?.Id) ? trigger.Id : point.Name;
            if (!_questDestinations.TryGetValue(key, out var quests)
                && !_questDestinations.TryGetValue(trigger != null ? trigger.name : point.Name, out quests))
            {
                // A scene-only marker has no proven origin. In vanilla-only mode an addon
                // trigger must not get a second chance as an anonymous quest objective.
                if (config.IncludeModdedQuests) pool.Add(point, null, false);
                continue;
            }
            foreach (var quest in quests)
            {
                if (!config.IncludeModdedQuests && !quest.IsVanilla) continue;
                bool needed = false;
                if (active != null && active.TryGetValue(quest.QuestId, out var states))
                    foreach (var state in states)
                        if (state.CompletedConditions?.Contains(quest.ConditionId) != true) { needed = true; break; }
                pool.Add(point, quest, needed);
            }
        }
        return pool;
    }
}
