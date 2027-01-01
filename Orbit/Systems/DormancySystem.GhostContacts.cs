using System.Collections.Generic;
using EFT;
using Orbit.Entities;
using Orbit.Helpers;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Orbit.Systems;

public partial class DormancySystem
{
    private const float SkirmishChanceClose = 0.85f;
    private const float SkirmishChanceFar = 0.25f;
    private const float SkirmishGuaranteedContactRange = GhostContactHistory.GuaranteedRange;
    private readonly Stack<GhostUnit> _freeOpponents = new();
    private readonly Dictionary<object, GhostUnit> _nativeOpponents = new();

    // Only the sleeping prefix can initiate a contact. Awake opponents never
    // enter the casualty simulation or get paired with other awake groups.
    private void ResolveGhostSkirmishes(List<Squad> squads)
    {
        BuildGhostUnits(squads);
        var sleepers = _ghostUnits.Count;
        if (sleepers == 0) return;
        var real = _fightsMode == GhostFightsMode.Real;
        var spare = real ? SpareAwakeSlots(squads) : int.MaxValue;
        if (spare == 0) return;
        if (real && string.Equals(_cfg.GhostAwakeBehavior, "wake_ghost", System.StringComparison.OrdinalIgnoreCase))
            AppendAwakeOpponents(squads);

        for (var i = 0; i < sleepers; i++)
        {
            var a = _ghostUnits[i];
            if (a.Committed || UnitInFight(a) || a.Count > spare) continue;
            for (var j = i + 1; j < _ghostUnits.Count; j++)
            {
                var b = _ghostUnits[j];
                var awake = j >= sleepers;
                var cost = a.Count + (awake ? 0 : b.Count);
                if (b.Committed || cost > spare || UnitInFight(b)) continue;
                // Check room for the entire encounter before rolling. A full queue
                // would otherwise consume the fight cooldown without a wake.
                if (real && _stagedWakes.Count + (awake ? 1 : 2) > MaxQueuedWakeGroups) continue;
                var realSleepingPair = real && !awake;
                if (!TryFindGhostContact(a, b, out var posA, out var posB, out var distSqr,
                    out var reach, out var sniperDetection, out var acquisition, out var extractContact,
                    out var post, realSleepingPair)) continue;
                if (!UnitsHostile(a, b)) continue;

                var dist = Mathf.Sqrt(distSqr);
                var pairKey = string.CompareOrdinal(a.Key, b.Key) < 0 ? a.Key + "|" + b.Key : b.Key + "|" + a.Key;
                if (!_ghostContacts.CanAttempt(pairKey, Time.time, _skirmishCooldown, dist, extractContact)) continue;
                if (!extractContact && !ClearContactSight(posA, posB, ref post))
                {
                    // A wall between the nearest two members need not hide both squads.
                    // Retry with sight checks only when necessary, then roll once using
                    // the visible pair's own distance, optics and weather penalties.
                    if (a.Count == 1 && b.Count == 1) continue;
                    if (!TryFindGhostContact(a, b, out posA, out posB, out distSqr,
                        out reach, out sniperDetection, out acquisition, out extractContact,
                        out post, realSleepingPair, allowExtractContact: false, requireSight: true)) continue;
                    dist = Mathf.Sqrt(distSqr);
                    if (!_ghostContacts.CanAttempt(pairKey, Time.time, _skirmishCooldown, dist, extractContact)) continue;
                }

                var guaranteed = extractContact || dist <= SkirmishGuaranteedContactRange;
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
                    _ghostContacts.Record(pairKey, Time.time, dist, fought: false);
                    Log.Debug($"GHOST SKIRMISH: {a.Label} and {b.Label} shadowed each other at {dist:F0}m, no contact (chance {contactChance:P0})");
                    continue;
                }
                _ghostContacts.Record(pairKey, Time.time, dist, fought: true);

                var fightDistance = sniperDetection ? Vector3.Distance(posA, posB) : dist;
                if (extractContact)
                    Log.Info($"GHOST EXTRACT CONTACT: {a.Label} vs {b.Label} distance={dist:F1}m radius={ExtractCampContactRadius:F0}m");
                if (sniperDetection)
                    Log.Info($"GHOST SNIPER CONTACT: {a.Label} vs {b.Label} horizontal={dist:F0}m actual={fightDistance:F0}m reach={reach:F0}m");
                if (real)
                {
                    spare -= cost;
                    a.Committed = b.Committed = true;
                    StartRealFight(a, b, fightDistance, awake);
                    if (post.Observer != null) QueueSniperPair(post.Observer, post.Target);
                    break;
                }
                ResolveFight(a, b, fightDistance, posA, posB);
                break;
            }
        }

        // A simulated fight can retain sleeping units for its entire duration.
        // Only the extra awake snapshots are safe to recycle after this poll.
        for (var i = sleepers; i < _ghostUnits.Count; i++)
        {
            var unit = _ghostUnits[i];
            unit.Agents.Clear();
            unit.VanillaBots.Clear();
            unit.Squad = null;
            unit.VanillaKey = null;
            _freeOpponents.Push(unit);
        }
        _ghostUnits.RemoveRange(sleepers, _ghostUnits.Count - sleepers);
    }

    // Reuse the current poll's rosters. A partially waking group already
    // has a pending transition and cannot represent either side safely.
    private void AppendAwakeOpponents(List<Squad> squads)
    {
        foreach (var squad in squads)
        {
            if (squad == null || squad.Members.Count == 0 || IsWaking(squad) || SquadDormantCount(squad) != 0) continue;
            GhostUnit unit = null;
            foreach (var agent in squad.Members)
            {
                if (!CanJoinRealFight(agent.Bot)) continue;
                unit ??= AddAwakeOpponent(agent.Player, squad, null);
                unit.Agents.Add(agent);
            }
        }
        _nativeOpponents.Clear();
        foreach (var kv in _vanillaGroups)
        {
            if (IsWaking(kv.Key) || VanillaDormantCount(kv.Value) != 0) continue;
            foreach (var bot in kv.Value) AddNativeOpponent(kv.Key, bot);
        }
        foreach (var bot in _nativeObservers)
        {
            var key = (object)bot.BotsGroup ?? bot;
            if (IsWaking(key) || _vanillaGroups.TryGetValue(key, out var group) && VanillaDormantCount(group) != 0) continue;
            AddNativeOpponent(key, bot);
        }
        _nativeOpponents.Clear();
    }

    private void AddNativeOpponent(object key, BotOwner bot)
    {
        if (!CanJoinRealFight(bot)) return;
        if (!_nativeOpponents.TryGetValue(key, out var unit))
            _nativeOpponents[key] = unit = AddAwakeOpponent(bot.GetPlayer, null, key);
        unit.VanillaBots.Add(bot);
    }

    private bool CanJoinRealFight(BotOwner bot)
        => bot != null && !bot.IsDead && bot.GetPlayer is { HealthController.IsAlive: true } player
            && player.Profile?.Info?.Settings?.Role != WildSpawnType.shooterBTR && IsActivatedNeighbour(player);

    private GhostUnit AddAwakeOpponent(Player lead, Squad squad, object vanillaKey)
    {
        var unit = _freeOpponents.Count > 0 ? _freeOpponents.Pop() : new GhostUnit();
        unit.Committed = false;
        unit.Key = lead.ProfileId;
        unit.Label = lead.Profile?.Nickname ?? lead.ProfileId;
#if SPT5
        unit.IsSavage = BotTypeUtils.IsScavSide(lead.Profile);
#else
        unit.IsSavage = lead.Side == EPlayerSide.Savage;
#endif
        unit.Squad = squad;
        unit.VanillaKey = vanillaKey;
        _ghostUnits.Add(unit);
        return unit;
    }

    private void StartRealFight(GhostUnit a, GhostUnit b, float distance, bool awake)
    {
        _windowFights++;
        Log.Info($"GHOST CONTACT at {distance:F0}m: {a.Label} vs {b.Label} — {(awake ? "awake opponent" : "waking both for a real fight")}");
        WakeGhostUnit(a, $"ghost contact with {b.Label} at {distance:F0}m");
        if (awake)
        {
            // Keep the live opponent awake while its enemy is being activated.
            if (b.Squad != null || _vanillaGroups.ContainsKey(b.VanillaKey))
                ProtectWake(b.Squad ?? b.VanillaKey, b.Squad, new GhostWakeReason(GhostWakeCause.RealFight, null));
        }
        else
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
}
