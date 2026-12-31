using EFT;
using Orbit.Entities;
using Orbit.Helpers;
using UnityEngine;

namespace Orbit.Systems;

public partial class DormancySystem
{
    private readonly GhostVisibility _visibility = new();
    private const float ExtractCampContactRadius = 30f;
    private const float SniperMinimumDetectRange = 200f;
    private static float SniperDetectionReach(BotOwner bot, float weaponReach)
        => bot?.Profile?.Info?.Settings?.Role == WildSpawnType.marksman
            ? Mathf.Clamp(weaponReach, SniperMinimumDetectRange, SkirmishReachCap) : 0f;
    private static BotOwner MemberBot(GhostUnit unit, int index)
        => index < unit.Agents.Count ? unit.Agents[index].Bot : unit.VanillaBots[index - unit.Agents.Count];
    private GhostVisibilityModel.Result MemberVisibility(BotOwner observer, BotOwner target, bool sniper = true)
    {
        var raw = UnitMemberReach(observer);
        if (sniper) raw = Mathf.Max(raw, SniperDetectionReach(observer, raw));
        return _visibility.Read(observer, target, raw, _darkness, HasNightVision(observer));
    }

    // Weather and darkness can only shorten the raw reach. Avoid sampling them
    // for distant pairs, especially when many PMCs stay awake across the map.
    private GhostVisibilityModel.Result ContactVisibility(BotOwner observer, BotOwner target,
        float flat, float full, out bool sniper)
    {
        var raw = UnitMemberReach(observer);
        var sniperReach = SniperDetectionReach(observer, raw);
        sniper = sniperReach > 0;
        raw = Mathf.Max(raw, sniperReach);
        return (sniper ? flat : full) > raw * raw ? default
            : _visibility.Read(observer, target, raw, _darkness, HasNightVision(observer));
    }

    private bool TryFindGhostContact(GhostUnit a, GhostUnit b, out Vector3 closestA, out Vector3 closestB,
        out float distanceSqr, out float reach, out bool sniperDetection, out float acquisition,
        out bool extractContact, bool allowExtractContact = true, bool requireSight = false)
        => TryFindGhostContact(a, b, out closestA, out closestB, out distanceSqr, out reach,
            out sniperDetection, out acquisition, out extractContact, out _, false, allowExtractContact, requireSight);

    private readonly struct GhostPostContact(Agent observer, Player target, bool reverse)
    {
        internal readonly Agent Observer = observer;
        internal readonly Player Target = target;
        internal readonly bool Reverse = reverse;
    }

    private static Agent PostObserver(GhostUnit unit, int index)
    {
        if (index >= unit.Agents.Count || !ServerConfig.Rush.Enabled) return null;
        var agent = unit.Agents[index];
        return agent.IsDormant && unit.Squad?.Rush?.Sniper?.ContactObserver == agent ? agent : null;
    }

    private bool ClearContactSight(Vector3 a, Vector3 b, ref GhostPostContact post)
    {
        // Check the optic only when we would actually cast rays. The lateral ray in
        // ClearFightLos changes sides when reversed, so cast all three from the post.
        if (post.Observer != null && !SniperEquipment.Eligible(post.Observer, ServerConfig.Rush.SniperMinZoom))
            post = default;
        return post.Reverse ? ClearFightLos(b, a) : ClearFightLos(a, b);
    }

    private bool TryFindGhostContact(GhostUnit a, GhostUnit b, out Vector3 closestA, out Vector3 closestB,
        out float distanceSqr, out float reach, out bool sniperDetection, out float acquisition,
        out bool extractContact, out GhostPostContact post, bool realSleepingPair,
        bool allowExtractContact = true, bool requireSight = false)
    {
        post = default;
        distanceSqr = float.MaxValue; reach = acquisition = 0;
        closestA = closestB = default; sniperDetection = extractContact = false;
        for (var i = 0; i < a.Count; i++)
        {
            var botA = MemberBot(a, i);
            if (botA == null || botA.IsDead || botA.GetPlayer == null) continue;
            var pa = botA.GetPlayer.Position;
            for (var j = 0; j < b.Count; j++)
            {
                var botB = MemberBot(b, j);
                if (botB == null || botB.IsDead || botB.GetPlayer == null) continue;
                var pb = botB.GetPlayer.Position;
                var delta = pa - pb;
                if (allowExtractContact && IsExtractCampContact(a, botA, b, botB))
                {
                    if (extractContact && delta.sqrMagnitude >= distanceSqr) continue;
                    distanceSqr = delta.sqrMagnitude; closestA = pa; closestB = pb;
                    reach = ExtractCampContactRadius; acquisition = 1f;
                    sniperDetection = false; extractContact = true;
                    post = default;
                    continue;
                }
                // A nearby heard contact takes priority over a visual candidate elsewhere.
                if (extractContact) continue;
                var flat = delta.x * delta.x + delta.z * delta.z;
                if (flat > SkirmishReachCap * SkirmishReachCap || flat >= distanceSqr) continue;
                var va = ContactVisibility(botA, botB, flat, delta.sqrMagnitude, out var sniperA);
                var vb = ContactVisibility(botB, botA, flat, delta.sqrMagnitude, out var sniperB);
                var seesA = va.Reach > 0 && (sniperA ? flat : delta.sqrMagnitude) <= va.Reach * va.Reach;
                var seesB = vb.Reach > 0 && (sniperB ? flat : delta.sqrMagnitude) <= vb.Reach * vb.Reach;
                if (!seesA && !seesB) continue;
                var useSniper = seesA && sniperA || seesB && sniperB;
                var distance = useSniper ? flat : delta.sqrMagnitude;
                if (distance >= distanceSqr) continue;
                GhostPostContact candidate = default;
                if (realSleepingPair)
                {
                    if (seesA && PostObserver(a, i) is { } first)
                        candidate = new(first, botB.GetPlayer, false);
                    else if (seesB && PostObserver(b, j) is { } second)
                        candidate = new(second, botA.GetPlayer, true);
                }
                if (requireSight && !ClearContactSight(pa, pb, ref candidate)) continue;
                post = candidate;
                distanceSqr = distance; closestA = pa; closestB = pb;
                reach = Mathf.Max(seesA ? va.Reach : 0, seesB ? vb.Reach : 0);
                acquisition = Mathf.Max(seesA ? va.Acquisition : 0, seesB ? vb.Acquisition : 0);
                sniperDetection = useSniper;
            }
        }
        return distanceSqr < float.MaxValue;
    }
    private bool CanSeeGhostTarget(BotOwner observer, BotOwner target)
    {
        if (observer == null || target == null || observer.IsDead || target.IsDead
            || observer.GetPlayer == null || target.GetPlayer == null) return false;
        var reach = MemberVisibility(observer, target).Reach;
        var delta = observer.GetPlayer.Position - target.GetPlayer.Position;
        var distance = SniperDetectionReach(observer, 0) > 0 ? delta.x * delta.x + delta.z * delta.z : delta.sqrMagnitude;
        return reach > 0 && distance <= reach * reach && ClearFightLos(observer.GetPlayer.Position, target.GetPlayer.Position);
    }
    private bool IsExtractCampContact(GhostUnit a, BotOwner botA, GhostUnit b, BotOwner botB)
    {
        if (a.ExtractCampers?.Contains(botA) != true && b.ExtractCampers?.Contains(botB) != true) return false;
        if (botA == null || botB == null || botA.IsDead || botB.IsDead
            || botA.GetPlayer == null || botB.GetPlayer == null) return false;
        return (botA.GetPlayer.Position - botB.GetPlayer.Position).sqrMagnitude <= ExtractCampContactRadius * ExtractCampContactRadius
            && IsGhostMember(a, botA) && IsGhostMember(b, botB);
    }
    private bool IsGhostMember(GhostUnit unit, BotOwner bot)
    {
        foreach (var agent in unit.Agents)
            if (agent.Bot == bot) return agent.IsDormant;
        return unit.VanillaBots.Contains(bot) && _vanillaDormant.Contains(bot);
    }
    private bool CanEngageGhostTarget(GhostUnit observers, BotOwner observer, GhostUnit targets, BotOwner target)
        => IsExtractCampContact(observers, observer, targets, target) || CanSeeGhostTarget(observer, target);

    private bool HasEligibleAttacker(GhostUnit opposing, GhostUnit targets, BotOwner target)
    {
        for (var i = 0; i < opposing.Count; i++)
        {
            var attacker = MemberBot(opposing, i);
            if (CanEngageGhostTarget(opposing, attacker, targets, target)
                && Vector3.Distance(attacker.GetPlayer.Position, target.GetPlayer.Position) <= WeaponKillRange(attacker.GetPlayer) * 1.3f) return true;
        }
        return false;
    }
}
