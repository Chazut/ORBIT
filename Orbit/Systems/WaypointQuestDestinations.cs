using System;
using System.Collections.Generic;
using Comfort.Common;
using EFT;
using EFT.Interactive;
using EFT.Quests;
using Newtonsoft.Json;
using Orbit.Entities;
using Orbit.Navigation;
using Orbit.Quests;
using Orbit.Sain;
using SPT.Common.Http;
using UnityEngine;

namespace Orbit.Systems;

public partial class WaypointSystem
{
    private readonly Dictionary<string, List<QuestDestination>> _questDestinations = new(StringComparer.OrdinalIgnoreCase);
    private TriggerWithId[] _lateTriggers;
    private int _lateCursor;
    private bool _scanAfterStart;
    private int _questPointRevision;

    internal void WorldStartedQuestTriggers() => _scanAfterStart = true;

    private void UpdateLateQuestTriggers()
    {
        // Mods such as WTT create volumes in their OnGameStarted postfix. Scan on the
        // following update so Harmony patch order does not determine which quests exist.
        if (_scanAfterStart)
        {
            _scanAfterStart = false;
            _lateTriggers = UnityEngine.Object.FindObjectsOfType<TriggerWithId>();
            _lateCursor = 0;
            var world = Singleton<GameWorld>.Instance;
            if (world != null)
                foreach (var entry in world.LootList)
                    if (entry is LootItem item && item.Item?.QuestItem == true
                        && _waypointGatherer.CollectQuestItem(item) is { } target && AddRuntimeWaypoint(target))
                        _questPointRevision++;
        }
        if (_lateTriggers == null) return;
        for (int budget = 2; _lateCursor < _lateTriggers.Length && budget > 0;)
        {
            var trigger = _lateTriggers[_lateCursor++];
            if (!_waypointGatherer.NewQuestTrigger(trigger)) continue;
            budget--;
            var point = _waypointGatherer.CollectQuestTrigger(trigger, _questScavs == null ? null : _questScavs.Register);
            if (point != null && AddRuntimeWaypoint(point)) _questPointRevision++;
        }
        if (_lateCursor == _lateTriggers.Length) _lateTriggers = null;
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
            Log.Warning($"Quest destinations unavailable for {_mapId}: {e.Message}. Using scene triggers.");
        }
    }

    internal QuestMainPool BuildQuestDraw(Squad squad, List<Waypoint> points, ISet<int> reachable)
    {
        var active = new Dictionary<string, List<QuestDataClass>>(StringComparer.OrdinalIgnoreCase);
        var world = Singleton<GameWorld>.Instance;
        if (world != null)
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
        var pool = new QuestMainPool();
        foreach (var point in points)
        {
            if (string.IsNullOrEmpty(point.Name) || point.Target is LootItem item && (item == null || item.Item == null)
                || (reachable != null ? !reachable.Contains(point.Id)
                : squad.SpawnPosition != Vector3.zero && !IsReachableFromPosition(squad.SpawnPosition, point.Position))) continue;
            var trigger = point.Target as TriggerWithId;
            string key = point.Target is LootItem loot ? QuestDestination.ItemKey(loot.Item.TemplateId)
                : !string.IsNullOrEmpty(trigger?.Id) ? trigger.Id : point.Name;
            if (!_questDestinations.TryGetValue(key, out var quests)
                && !_questDestinations.TryGetValue(trigger != null ? trigger.name : point.Name, out quests))
            {
                pool.Add(point, null, false);
                continue;
            }
            foreach (var quest in quests)
            {
                bool needed = false;
                if (active.TryGetValue(quest.QuestId, out var states))
                    foreach (var state in states)
                        if (state.CompletedConditions?.Contains(quest.ConditionId) != true) { needed = true; break; }
                pool.Add(point, quest, needed);
            }
        }
        return pool;
    }
}
