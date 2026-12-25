using System.Collections.Generic;
using EFT;
using Orbit.Entities;
using Orbit.Helpers;
using UnityEngine;

namespace Orbit.Systems;

// Only the awake contact handed off by a Ghost sniper receives this short, renewable allowance.
// Native/SAIN sight rays, field of view, visibility accumulation and shooting remain untouched.
internal sealed class SniperContactRange
{
#if SPT5
    // SPT 5.0: keyed by native object (a wrapper can be replaced), cleared per raid.
    private static readonly GameTable<BotOwner, SniperContactRange> Active = new();
#else
    private static readonly Dictionary<BotOwner, SniperContactRange> Active = new();
#endif
    internal readonly Agent Observer;
    internal readonly SniperPlan Plan;
    internal readonly Player Target;
    internal readonly EnemyInfo Enemy;
    internal float Reach, Until, NextPoll, LastSeen, NextReport, LastReport;
    internal float NativeCheckAt = -1, InputRange, EffectiveRange;
    internal readonly float Started = Time.time;
    internal int LastState = -1;

    internal SniperContactRange(Agent observer, SniperPlan plan, Player target, EnemyInfo enemy, float reach)
    {
        Observer = observer; Plan = plan; Target = target; Enemy = enemy; Reach = reach;
        Until = Time.time + 2f; LastSeen = Time.time;
#if SPT5
        Active.Set(observer.Bot, this);
#else
        Active[observer.Bot] = this;
#endif
    }

    internal void Remove()
    {
#if SPT5
        if (Active.TryGetValue(Observer.Bot, out var value) && Orbit.Helpers.Same.Ref(value, this))
#else
        if (Active.TryGetValue(Observer.Bot, out var value) && ReferenceEquals(value, this))
#endif
            Active.Remove(Observer.Bot);
    }

    internal bool IsValid => ServerConfig.Rush.Enabled && Time.time <= Until
        && Plan.ContactObserver == Observer && !Observer.IsDormant && !Observer.Bot.IsDead
        && Observer.Bot.BotState == EBotState.Active && Observer.Bot.gameObject.activeInHierarchy
#if SPT5
        && Orbit.Helpers.Same.Ref(Observer.Bot.Memory.GoalEnemy, Enemy)
#else
        && ReferenceEquals(Observer.Bot.Memory.GoalEnemy, Enemy)
#endif
        && Target.HealthController is { IsAlive: true } && !DormancySystem.IsDormantProfile(Target.ProfileId)
        && Target.AIData?.BotOwner is { IsDead: false, BotState: EBotState.Active } other
        && Observer.Bot.BotsGroup is { } group && other.BotsGroup != null
        && other.gameObject.activeInHierarchy && other.BotsGroup != group
        && group.IsEnemy(Enemy.Person);

#if SPT5
    // SPT 5.0: EnemyInfo.GetAdditionalSensorDistance is inlined into CheckLookEnemy on 1.3.5. Its result reaches
    // EnemyPartVision.CalculatePartVisibility as addSensorDistance (once per body part), so the allowance is added there.
    internal static void Extend(BotOwner owner, IPlayer enemyPlayer, ref float additional)
    {
        if (Active.Count == 0 || owner == null || !Active.TryGetValue(owner, out var contact)
            || !Orbit.Helpers.Same.Ref(contact.Target, enemyPlayer) || !contact.IsValid) return;
        if (owner.LookSensor == null) return;
        var baseline = owner.LookSensor.VisibleDist;
#else
    internal static void Extend(EnemyInfo enemy, ref float additional)
    {
        if (enemy?.Owner == null || !Active.TryGetValue(enemy.Owner, out var contact)
            || !ReferenceEquals(contact.Enemy, enemy) || !contact.IsValid) return;
        if (enemy.Owner.LookSensor == null) return;
        var baseline = enemy.Owner.LookSensor.VisibleDist;
#endif
        var reach = contact.Reach;
        // A negative value means the bot can't sense this part at all (flashed); keep it.
        if (!(reach > 0f && reach <= 400f) || float.IsNaN(baseline) || float.IsInfinity(baseline)
#if SPT5
            || float.IsNaN(additional) || float.IsInfinity(additional) || additional < 0f) return;
#else
            || float.IsNaN(additional) || float.IsInfinity(additional)) return;
#endif
        contact.NativeCheckAt = Time.time;
        contact.InputRange = baseline + additional;
        // Do not widen other enemies, or remove a larger legitimate SAIN bonus.
        if ((contact.Target.Position - contact.Observer.Position).sqrMagnitude <= reach * reach)
            additional = Mathf.Max(additional, reach - baseline);
        contact.EffectiveRange = baseline + additional;
    }
#if SPT5

    internal static bool AnyActive => Active.Count > 0;
#endif
}
