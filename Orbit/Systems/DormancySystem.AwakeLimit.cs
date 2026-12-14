using System;
using System.Collections.Generic;
using EFT;
using Orbit.Entities;
using UnityEngine;

namespace Orbit.Systems;

public partial class DormancySystem
{
    // One bot costs one slot, but groups enter and leave Ghost together.
    private readonly struct AwakeCandidate : IComparable<AwakeCandidate>
    {
        internal readonly object Key;
        internal readonly int Size, Standard, Asleep;
        private readonly float _priority;
        private readonly int _order;

        internal AwakeCandidate(object key, int size, int standard, float distanceSqr, int asleep, int order)
        {
            Key = key;
            Size = size;
            Standard = standard;
            Asleep = asleep;
            // Keep the current group when two groups hover at the same distance.
            _priority = Mathf.Sqrt(distanceSqr) + (asleep == size ? 10f : 0f);
            _order = order;
        }

        public int CompareTo(AwakeCandidate other)
        {
            var byDistance = _priority.CompareTo(other._priority);
            return byDistance != 0 ? byDistance : _order.CompareTo(other._order);
        }
    }

    private readonly List<AwakeCandidate> _awakeCandidates = new();
    private readonly HashSet<object> _deferredGroups = new();
    // A readiness check can update hands and health tracking. Reuse its result only
    // for intact awake groups in the current poll, never across wake transitions.
    private readonly Dictionary<object, bool> _sleepChecks = new();
    private bool _atAwakeLimit;
    private int _floorLimit;
    private int _preWakeSlots = int.MaxValue;

    private bool ReservePreWake(int size)
    {
        if (_preWakeSlots == int.MaxValue) return true;
        if (size > _preWakeSlots) return false;
        _preWakeSlots -= size;
        if (_preWakeSlots == 0) _atAwakeLimit = true;
        return true;
    }

    // A chain of otherwise idle neighbours can wake the whole map. Keep close
    // encounters physical when slots run out, respecting smaller configured rings.
    private float EncounterRangeSqr => _atAwakeLimit
        ? Mathf.Min(_hostileWakeDistanceSqr, 25f * 25f) : _hostileWakeDistanceSqr;

    private bool DeferDistanceWake(object key) => _atAwakeLimit && _deferredGroups.Contains(key);

    private int PopulationFloor(int total)
    {
        var minimum = _cfg.MaxAwakeBots > 0 ? Mathf.Min(_minAwakeBots, _floorLimit) : _minAwakeBots;
        return Mathf.Min(minimum, (total + 1) / 2);
    }

    private bool NearAwakeNeighbour(List<BotOwner> group)
    {
        foreach (var bot in group)
            if (FindAwakeBotNear(bot.GetPlayer.Position, null, ownNative: group) != null) return true;
        return false;
    }

    private bool WouldBreakFloor(int awake, int standard, int floor) =>
        standard > 0 && awake - standard < floor && (_cfg.MaxAwakeBots <= 0 || awake <= _floorLimit);

    // New real fights are optional. Count pending wake jobs as occupied slots
    // before offering the remaining capacity to pairs of sleeping groups.
    private int SpareAwakeSlots(List<Squad> squads)
    {
        int spare = _cfg.MaxAwakeBots;
        if (spare <= 0) return int.MaxValue;
        foreach (var squad in squads)
            if (squad != null)
                spare -= squad.Members.Count - (IsWaking(squad) ? 0 : SquadDormantCount(squad));
        foreach (var kv in _vanillaGroups)
            spare -= kv.Value.Count - (IsWaking(kv.Key) ? 0 : VanillaDormantCount(kv.Value));
        return Math.Max(0, spare);
    }

    private void PlanAwakeLimit(List<Squad> squads)
    {
        _atAwakeLimit = false;
        _preWakeSlots = int.MaxValue;
        int remaining = _cfg.MaxAwakeBots;
        if (remaining <= 0) return;
        _floorLimit = remaining;
        _awakeCandidates.Clear();
        _deferredGroups.Clear();
        _sleepChecks.Clear();

        int population = 0;
        foreach (var squad in squads)
            if (squad != null) population += squad.Members.Count;
        foreach (var group in _vanillaGroups.Values) population += group.Count;
        if (population <= remaining) return;

        foreach (var squad in squads)
        {
            if (squad == null || squad.Members.Count == 0) continue;
            var nearest = float.MaxValue;
            var standard = 0;
            foreach (var member in squad.Members)
            {
                nearest = Mathf.Min(nearest, MinSqrDistanceToHumans(member.Position));
                if (!IsDefaultDormant(member.Bot)) standard++;
            }
            Consider(squad, squad.Members.Count, standard, SquadDormantCount(squad), nearest);
        }
        foreach (var kv in _vanillaGroups)
        {
            var nearest = float.MaxValue;
            foreach (var bot in kv.Value)
                nearest = Mathf.Min(nearest, MinSqrDistanceToHumans(bot.GetPlayer.Position));
            Consider(kv.Key, kv.Value.Count, NativeStandardCount(kv.Value),
                VanillaDormantCount(kv.Value), nearest);
        }

        // Try the farthest groups first. Stop testing visibility and readiness
        // once the retained groups fit, then fill any gap with whole smaller groups.
        if (remaining < 0)
        {
            _awakeCandidates.Sort();
            for (int i = _awakeCandidates.Count - 1; i >= 0 && remaining < 0; i--)
            {
                var choice = _awakeCandidates[i];
                if (!CanDefer(choice)) continue;
                _deferredGroups.Add(choice.Key);
                remaining += choice.Size;
                _floorLimit += choice.Size - choice.Standard;
            }
            foreach (var choice in _awakeCandidates)
            {
                if (remaining <= 0) break;
                if (choice.Size > remaining || !_deferredGroups.Remove(choice.Key)) continue;
                _sleepChecks.Remove(choice.Key);
                remaining -= choice.Size;
                _floorLimit -= choice.Size - choice.Standard;
            }
        }
        _atAwakeLimit = remaining <= 0 || _deferredGroups.Count != 0;
        _preWakeSlots = _atAwakeLimit ? 0 : remaining;
        _floorLimit = Math.Max(0, _floorLimit);

        void Consider(object key, int size, int standard, int asleep, float nearest)
        {
            var gate = asleep == size ? _wakeDistanceSqr : standard > 0 ? _sleepDistanceSqr : _scavSleepDistanceSqr;
            if (!IsWaking(key) && nearest > Mathf.Min(_wakeDistanceSqr, 50f * 50f))
            {
                if (nearest > gate)
                {
                    // A group outside the regular rings needs no slot unless a
                    // physical action prevents the normal transition to Ghost.
                    if (asleep == size || ReadyForGhost(key, asleep)) return;
                }
                else
                    _awakeCandidates.Add(new AwakeCandidate(key, size, standard, nearest, asleep, _awakeCandidates.Count));
            }
            remaining -= size;
            _floorLimit -= size - standard;
        }
    }

    private bool CanDefer(AwakeCandidate choice)
    {
        var squad = choice.Key as Squad;
        var native = squad == null ? _vanillaGroups[choice.Key] : null;
        for (int i = 0; i < choice.Size; i++)
        {
            var position = squad != null ? squad.Members[i].Position : native[i].GetPlayer.Position;
            if (InScopedView(position, out _) || ViewUrgency(position) != null) return false;
        }
        return choice.Asleep == choice.Size || ReadyForGhost(choice.Key, choice.Asleep);
    }

    private bool ReadyForGhost(object key, int asleep)
    {
        bool ready = key is Squad squad
            ? CanSleep(squad, joining: asleep > 0, ignoreDistance: true)
            : CanVanillaSleep(key, _vanillaGroups[key], joining: asleep > 0, ignoreDistance: true);
        if (asleep == 0) _sleepChecks[key] = ready;
        return ready;
    }
}
