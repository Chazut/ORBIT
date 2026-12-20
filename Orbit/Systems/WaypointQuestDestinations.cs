using System;
using System.Collections.Generic;
using Comfort.Common;
using EFT;
using EFT.Interactive;
using EFT.Quests;
using Newtonsoft.Json;
using Orbit.Entities;
using ServerConfig = Orbit.Helpers.ServerConfig;
using Orbit.Navigation;
using Orbit.Quests;
using Orbit.Sain;
using SPT.Common.Http;
using UnityEngine;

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

    private void LoadQuestDestinations()
    {
        try
        {
            var rows = JsonConvert.DeserializeObject<List<QuestDestination>>(RequestHandler.GetJson("/orbit/quest-destinations"));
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
        Dictionary<string, List<QuestDataClass>> active = null;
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
