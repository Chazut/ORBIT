using System;
using System.Collections.Generic;
using EFT;
using EFT.Ballistics;
using EFT.HealthSystem;
using EFT.InventoryLogic;
using Orbit.Entities;
using Orbit.Helpers;
using Orbit.Looting;
using Orbit.Systems;
using UnityEngine;

namespace Orbit.Brain;

// A patrol has no SAIN medical action running. Select from the current inventory, including
// newly looted backpack contents, and let EFT own the hands, resource debit and treatment.
internal sealed class PatrolMedicalCare
{
    private static readonly EBodyPart[] Parts = {
        EBodyPart.Head, EBodyPart.Chest, EBodyPart.Stomach, EBodyPart.LeftArm,
        EBodyPart.RightArm, EBodyPart.LeftLeg, EBodyPart.RightLeg
    };
    private readonly List<Meds> _items = new();
    private float _nextBleedReport, _nextStim;
    internal readonly PatrolSurgery Surgery = new();
    internal bool FollowUp { get; private set; }
    internal bool OwnsTreatment { get; private set; }
    private EBodyPart? _repairedPart;
    private Meds _lastAid;
    private EBodyPart _lastPart;
    // A second copy of the kit is not a new treatment for the same unchanged wound.
    // Track each part separately so alternating injuries cannot erase the backoff.
    private struct FailedCare
    {
        internal double Hp;
        internal int Effects;
        internal bool RestoresHp;
        internal float Until;
        internal float Delay;
    }
    private FailedCare[] _failures;
    private int _lastIndex;
    private double _hpBefore, _stockBefore;
    private bool _pendingAid;
    private int _effectsBefore;
    private Player.MedsController _idleKit;
    private float _idleSince, _lastIdleCheck;
    private int _returnAttempts;
    private const int BleedMask = 2 | 4;

    private static int Effects(Agent agent, EBodyPart part)
    {
        var health = agent.Player.HealthController;
        return (health.FindActiveEffect<IFracture>(part) != null ? 1 : 0) |
            (health.FindActiveEffect<ILightBleeding>(part) != null ? 2 : 0) |
            (health.FindActiveEffect<IHeavyBleeding>(part) != null ? 4 : 0);
    }

    private void ObserveResult(Agent agent, float now)
    {
        _pendingAid = false;
        double hp = agent.Player.HealthController.GetBodyPartHealth(_lastPart, false).Current;
        int effects = Effects(agent, _lastPart);
        double stock = _lastAid.MedKitComponent?.HpResource ?? _lastAid.StackObjectsCount;
        bool useful = hp > _hpBefore || (_effectsBefore & ~effects) != 0;
        Log.Debug($"{agent} patrol medicine result: part={_lastPart}, hp={_hpBefore:F4}->{hp:F4}, effects={_effectsBefore}->{effects}, spent={_stockBefore-stock:F3}, useful={useful}");
        if (useful || hp != _hpBefore || effects != _effectsBefore)
        {
            if (_failures != null) _failures[_lastIndex] = default;
        }
        else
        {
            _failures ??= new FailedCare[Parts.Length];
            ref var failed = ref _failures[_lastIndex];
            // A refused kit must not keep another dressing from stopping a bleed.
            float delay = (effects & BleedMask) != 0 ? 4f
                : failed.Hp == hp && failed.Effects == effects && failed.Delay > 0f
                    ? Math.Min(60f, failed.Delay * 2f) : 12f;
            failed = new FailedCare { Hp = hp, Effects = effects, Until = now + delay, Delay = delay,
                RestoresHp = _lastAid.MedKitComponent?.HpResourceRate > 0 };
        }
        _lastAid = null;
    }
    private float _keepAwakeUntil;
    internal bool AwaitingCare(float now) => Surgery.Requested || FollowUp && now < _keepAwakeUntil;
    private enum Need { None, Hp, Surgery, RepairedHp, VitalHp, Fracture, LightBleed, HeavyBleed }

    internal void ObserveHands(bool usingMeds, bool medicalHands)
    {
        if (!usingMeds && !medicalHands) OwnsTreatment = false;
    }

    internal void Release()
    {
        OwnsTreatment = false;
        _idleKit = null;
        _returnAttempts = 0;
        Surgery.Cancel();
        _keepAwakeUntil = 0f;
    }

    internal static bool Ready(Agent agent)
        => agent is { IsActive: true, IsDormant: false } && agent.Player?.HealthController?.IsAlive == true
            && agent.Bot.Settings.FileSettings.Mind.CAN_USE_MEDS && agent.Player.InventoryController != null;

    internal static bool HasMedicalHands(Player player)
#if SPT5
        => player?.HandsController?.TryCast<IMedsController>() != null;
#else
        => player?.HandsController is IMedsController;
#endif

    // EFT normally restores the previous weapon from the first-aid callback. On Customs
    // the medicine flag cleared but the kit stayed in the hands for several minutes.
    // Only recover our own dressing, never another layer's surgery, food or medication.
    private void CheckWeaponReturn(Agent agent, Player.MedsController hands, float now)
    {
        var player = agent.Player;
        var bot = agent.Bot;
        var selector = bot.WeaponManager?.Selector;
        if (_returnAttempts >= 2 || !Ready(agent)
            || !LootActorGuard.IsCurrent(bot, player) || bot.BotState != EBotState.Active || !bot.gameObject.activeInHierarchy
#if SPT5
            || bot.Medecine.FirstAid.Using || bot.Memory.HaveEnemy || !Same.Ref(hands.Item, _lastAid)
#else
            || bot.Medecine.FirstAid.Using || bot.Memory.HaveEnemy || !ReferenceEquals(hands.Item, _lastAid)
#endif
            || hands.Destroyed || hands.CurrentHandsOperation == null || hands.GetOnUsedCallback() != null
            || selector == null || !selector.IsWeaponReady || selector.IsChanging)
        {
            _idleKit = null;
            return;
        }
#if SPT5
        if (!Same.Ref(_idleKit, hands) || now < _lastIdleCheck || now - _lastIdleCheck > 2f)
#else
        if (!ReferenceEquals(_idleKit, hands) || now < _lastIdleCheck || now - _lastIdleCheck > 2f)
#endif
        {
            _idleKit = hands;
            _idleSince = now;
        }
        _lastIdleCheck = now;
        if (now - _idleSince < 6f) return;
        _idleKit = null;
        _returnAttempts++;
        try
        {
            selector.UpdateWeaponsList();
            var slot = selector._mainWeapon;
#if SPT5
            if (player.Inventory?.Equipment?.GetSlot(slot)?.ContainedItem?.TryCast<Weapon>() == null) return;
#else
            if (player.Inventory?.Equipment?.GetSlot(slot)?.ContainedItem is not Weapon) return;
#endif
            // A request alone never clears OwnsTreatment. ObserveHands checks the real controller.
            var accepted = selector.TryChangeToSlot(slot, true);
            Log.Info($"{agent} patrol medicine redraw: part={_lastPart} slot={slot} accepted={accepted} attempt={_returnAttempts}");
        }
        catch (Exception e)
        {
            Log.Warning($"{agent} patrol medicine redraw failed: {e.Message}");
        }
    }

    internal void Check(Agent agent, float now)
    {
        var bot = agent.Bot;
        var player = agent.Player;
        var health = player.HealthController;
        var med = bot.Medecine;
        bool heavyBleed = health.FindActiveEffect<IHeavyBleeding>() != null;
        bool activeBleed = heavyBleed || health.FindActiveEffect<ILightBleeding>() != null;
        bool busy = med == null || med.Using || player.HandsController == null
            || bot.Memory.IsUnderFire || bot.Memory.GoalEnemy?.IsVisible == true || bot.ShootData.Shooting
            || agent.GrenadeInterruptions?.Armed(now) == true || bot.WeaponManager.Reload.Reloading
            || bot.WeaponManager.Grenades?.ThrowindNow == true || bot.DoorOpener.Interacting
            || agent.Objective.Status == ObjectiveStatus.Extracting || agent.LootHandler?.LootTaskRunning == true
            || (agent.LootHandler != null ? !agent.LootHandler.CanEnterGhost : GhostBodyTransition.Busy(player))
            || player.HandsController.IsHandsProcessing() || player.InventoryController.IsInventoryBlocked()
            || InventoryEvents.Any(player.InventoryController);
        if (busy || HasMedicalHands(player))
        {
#if SPT5
            if (!busy && _pendingAid && OwnsTreatment && player.HandsController?.TryCast<Player.MedsController>() is { } hands)
#else
            if (!busy && _pendingAid && OwnsTreatment && player.HandsController is Player.MedsController hands)
#endif
                CheckWeaponReturn(agent, hands, now);
            else _idleKit = null;
            if (activeBleed)
            {
                FollowUp = true;
                ReportBleed(agent, now, "waiting for safe, free hands");
            }
            return;
        }

        _idleKit = null;
        if (_pendingAid) ObserveResult(agent, now);
        bool canUseFirstAid = med.FirstAid.CanUseByTime();
        FollowUp = activeBleed && !canUseFirstAid;
        Need best = Need.None;
        double bestHp = -1;
        Meds selected = null;
        EBodyPart target = default;
        bool scanned = false, wounded = false, surgicalKitReady = false;
        bool? readyAtCover = null;
        try
        {
            for (int index = 0; index < Parts.Length; index++)
            {
                var part = Parts[index];
                var hp = health.GetBodyPartHealth(part, false);
                double missing = Math.Max(0, hp.Maximum - hp.Current);
                // Discard float residue, but retain real fractional top-ups after surgery.
                if (missing < .001) missing = 0;
                bool destroyed = hp.Current <= 0 || health.IsBodyPartDestroyed(part);
                bool heavy = health.FindActiveEffect<IHeavyBleeding>(part) != null;
                bool light = health.FindActiveEffect<ILightBleeding>(part) != null;
                bool fracture = health.FindActiveEffect<IFracture>(part) != null;
                if (_repairedPart == part && (destroyed || missing <= 0)) _repairedPart = null;
                bool? skipFailedKit = null;
                if (_failures != null)
                {
                    ref var failed = ref _failures[index];
                    int effects = (fracture ? 1 : 0) | (light ? 2 : 0) | (heavy ? 4 : 0);
                    if (failed.Hp != hp.Current || failed.Effects != effects)
                        failed = default;
                    else if (now < failed.Until)
                    {
                        if (!heavy && !light) continue;
                        skipFailedKit = failed.RestoresHp;
                        FollowUp = true;
                    }
                }
                wounded |= !destroyed && missing > 0;
                if (!heavy && !light && !fracture && !destroyed && missing <= 0) continue;
                if (!scanned)
                {
#if SPT5
                    Il2Cpp.AcceptableItems<Meds>(player.InventoryController, MedicalLootReserve.Carried, _items);
#else
                    player.InventoryController.GetAcceptableItemsNonAlloc<Meds>(MedicalLootReserve.Carried, _items);
#endif
                    scanned = true;
                }
                foreach (var item in _items)
                {
#if SPT5
                    if (item?.TryCast<Stimulator>() != null) continue; // Do not inject a buff just because a limb is damaged.
#else
                    if (item is Stimulator) continue; // Do not inject a buff just because a limb is damaged.
#endif
                    var kit = item.MedKitComponent;
                    if (skipFailedKit.HasValue && skipFailedKit.Value == (kit?.HpResourceRate > 0)) continue;
                    double available = kit?.HpResource ?? item.StackObjectsCount;
                    if (!(available > 0) || double.IsInfinity(available)) continue;
                    bool isSurgery = item.HealthEffectsComponent.DamageEffects.ContainsKey(EDamageEffectType.DestroyedPart)
                        && destroyed && part != EBodyPart.Head && part != EBodyPart.Chest;
                    Need priority = Need.None;
                    if (isSurgery)
                    {
                        // Surgery restores one HP. The next bleed tick can immediately destroy the limb again.
                        if (!activeBleed && now >= med.SurgicalKit._nextPosibleUseTime && Treats(item, EDamageEffectType.DestroyedPart, available))
                            priority = Need.Surgery;
                    }
                    else if (canUseFirstAid && (!destroyed || heavy || light))
                    {
                        // A destroyed part consumes no HP restoration. EFT can still accept the kit for its bleed effect.
                        double hpSpend = destroyed ? 0 : Math.Min(missing, Math.Max(0, kit?.HpResourceRate ?? 0));
                        if (heavy && Treats(item, EDamageEffectType.HeavyBleeding, available - hpSpend))
                            priority = Need.HeavyBleed;
                        else if (light && Treats(item, EDamageEffectType.LightBleeding, available - hpSpend))
                            priority = Need.LightBleed;
                        else if (!destroyed && fracture && Treats(item, EDamageEffectType.Fracture, available - hpSpend))
                            priority = Need.Fracture;
                        else if (hpSpend > 0)
                            priority = part == EBodyPart.Head || part == EBodyPart.Chest ? Need.VitalHp
                                : _repairedPart == part ? Need.RepairedHp : Need.Hp;
                    }
                    else if (!destroyed && missing > 0 && kit?.HpResourceRate > 0)
                        FollowUp = true; // Retry the native cooldown without waiting for the next healthy patrol poll.
                    if (priority < best || priority == Need.None || priority == best && missing <= bestHp) continue;
                    if (!health.CanApplyItem(item, part))
                    {
                        if (priority >= Need.LightBleed && Log.DebugEnabled && now >= _nextBleedReport)
                            ReportBleed(agent, now, $"native refusal for {item.TemplateId} on {part}");
                        continue;
                    }
                    if (priority == Need.Surgery)
                    {
                        surgicalKitReady = true;
                        readyAtCover ??= Surgery.Prepare(agent, now);
                        if (!readyAtCover.Value) continue;
                    }
                    best = priority;
                    bestHp = missing;
                    target = part;
                    selected = item;
                }
            }

            if (!surgicalKitReady && Surgery.Requested) Surgery.Cancel();
            if ((activeBleed && best < (heavyBleed ? Need.HeavyBleed : Need.LightBleed) || best == Need.None && wounded)
                && now >= _nextStim && med.Stimulators.CanUseNow() && TryStim(agent, now, activeBleed)) return;
            if (selected == null)
            {
                if (activeBleed) ReportBleed(agent, now, "no applicable treatment ready");
                return;
            }
            FollowUp = true;
            if (best == Need.Surgery)
            {
                med.SurgicalKit.CurUsingMeds = selected;
                med.SurgicalKit._bodyPartToHeal = target;
                med.SurgicalKit.ApplyToCurrentPart();
                OwnsTreatment = med.SurgicalKit.Using;
                if (OwnsTreatment) { _repairedPart = target; Surgery.Started(); }
                else Surgery.Cancel();
            }
            else
            {
                med.FirstAid.CurUsingMeds = selected;
                med.FirstAid._bodyPartToHeal = target;
                _hpBefore = health.GetBodyPartHealth(target, false).Current;
                _effectsBefore = Effects(agent, target);
                _stockBefore = selected.MedKitComponent?.HpResource ?? selected.StackObjectsCount;
                _lastIndex = Array.IndexOf(Parts, target);
                _lastPart = target;
                _lastAid = selected;
                _returnAttempts = 0;
                _pendingAid = true;
#if SPT5
                med.FirstAid.TryApplyToCurrentPart(new Il2CppSystem.Nullable<int>()); // SPT 5.0: a left-out Nullable defaults to null and throws
#else
                med.FirstAid.TryApplyToCurrentPart();
#endif
                OwnsTreatment = med.FirstAid.Using;
                if (OwnsTreatment && Surgery.Requested) Surgery.Cancel();
            }
            if (OwnsTreatment) _keepAwakeUntil = now + 30f;
            Log.Debug($"{agent} patrol medicine: {selected.TemplateId} on {target}, need={best}, started={med.Using}");
        }
        finally { _items.Clear(); }
    }

    private bool TryStim(Agent agent, float now, bool bleeding)
    {
        foreach (var med in _items)
        {
#if SPT5
            if (med?.TryCast<Stimulator>() is not { } stim || (med.MedKitComponent?.HpResource ?? med.StackObjectsCount) <= 0
#else
            if (med is not Stimulator stim || (med.MedKitComponent?.HpResource ?? med.StackObjectsCount) <= 0
#endif
                || string.IsNullOrEmpty(med.HealthEffectsComponent.StimulatorBuffs)
                || !agent.Player.HealthController.CanApplyItem(stim, EBodyPart.Chest)) continue;
            foreach (var buff in med.HealthEffectsComponent.BuffSettings)
            {
                if (buff.Chance < 1 || buff.Duration <= 0) continue;
                if (bleeding ? buff.BuffType != EStimulatorBuffType.RemoveAllBloodLosses
                    : buff.BuffType != EStimulatorBuffType.HealthRate || buff.Value <= 0) continue;
                var stims = agent.Bot.Medecine.Stimulators;
                stims._stimulator = stim;
#if SPT5
                stims.TryApply(false, new Il2CppSystem.Nullable<int>()); // SPT 5.0: a left-out Nullable defaults to null and throws
#else
                stims.TryApply();
#endif
                if (stims.Using)
                {
                    OwnsTreatment = true;
                    if (Surgery.Requested) Surgery.Cancel();
                    FollowUp = true;
                    _nextStim = now + Math.Max(10f, buff.Delay + buff.Duration);
                    Log.Debug($"{agent} patrol medicine: {stim.TemplateId} on Chest, need={buff.BuffType}, started=True");
                }
                return stims.Using;
            }
        }
        return false;
    }

    private void ReportBleed(Agent agent, float now, string reason)
    {
        if (now < _nextBleedReport || !Log.DebugEnabled) return;
        _nextBleedReport = now + 30f;
        foreach (var part in Parts)
        {
            int effects = Effects(agent, part);
            if ((effects & BleedMask) == 0) continue;
            Log.Debug($"{agent} patrol medicine: active bleeding, {reason}, part={part}, effects={effects}, destroyed={agent.Player.HealthController.IsBodyPartDestroyed(part)}");
            return;
        }
        Log.Debug($"{agent} patrol medicine: active bleeding, {reason}");
    }

    private static bool Treats(Meds item, EDamageEffectType effect, double available)
        => item.HealthEffectsComponent.DamageEffects.TryGetValue(effect, out var treatment)
            && (item.MedKitComponent == null || treatment.Cost <= available);
}
