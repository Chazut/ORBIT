using System;
using System.Collections.Generic;
using EFT.HealthSystem;
using EFT.InventoryLogic;
#if SPT5
using Orbit.Helpers;
#endif

namespace Orbit.Looting;

// Reserve independent future treatments, with the same resource costs as EFT. A
// single charge of a Surv12 can fund surgery or a splint, but cannot fund both.
internal sealed class MedicalLootReserve
{
    private const float FirstAidTarget = 400f;
    private const int TreatmentTarget = 3;
    internal static readonly EquipmentSlot[] Carried = {
        EquipmentSlot.Pockets, EquipmentSlot.TacticalVest, EquipmentSlot.Backpack,
        EquipmentSlot.SecuredContainer, EquipmentSlot.ArmBand
    };
    private static readonly EDamageEffectType[] Injuries = {
        EDamageEffectType.HeavyBleeding, EDamageEffectType.LightBleeding, EDamageEffectType.DestroyedPart,
        EDamageEffectType.Fracture, EDamageEffectType.Pain, EDamageEffectType.Contusion,
        EDamageEffectType.Intoxication, EDamageEffectType.LethalIntoxication, EDamageEffectType.RadExposure
    };
    private static readonly string[] Names = {
        "heavy bleed", "light bleed", "surgery", "fracture", "pain", "contusion",
        "intoxication", "lethal intoxication", "radiation", "regeneration", "antidote"
    };
    private static readonly int Regeneration = 1 << Injuries.Length;
    private static readonly int Antidote = Regeneration << 1;
    private const int BothBleeds = (1 << 0) | (1 << 1); // First two entries in Injuries.

    private readonly List<Meds> _carried = new();
    private readonly List<Supply> _supplies = new();
    private readonly byte[] _before = new byte[Names.Length];
    private readonly byte[] _after = new byte[Names.Length];

    private struct Supply
    {
        internal Meds Item;
        internal float Resource, Remaining;
        internal bool RestoresHp;
        internal int Effects, Choices, BuffEffects;

        internal static Supply Read(Meds item)
        {
            var kit = item.MedKitComponent;
            var s = new Supply {
                Item = item, Resource = kit?.HpResource ?? item.StackObjectsCount, RestoresHp = kit?.HpResourceRate > 0f
            };
            if (!(s.Resource > 0f) || float.IsInfinity(s.Resource)) return default;
            var effects = item.HealthEffectsComponent;
            if (!string.IsNullOrEmpty(effects.StimulatorBuffs))
            {
                float regen = 0;
                foreach (var buff in effects.BuffSettings)
                {
                    if (buff.Chance < 1f || buff.Duration <= 0f) continue;
                    switch (buff.BuffType)
                    {
                        case EStimulatorBuffType.HealthRate: regen += buff.Value * buff.Duration; break;
                        case EStimulatorBuffType.RemoveAllBloodLosses: s.BuffEffects |= BothBleeds; break;
                        case EStimulatorBuffType.Antidote: s.BuffEffects |= Antidote; break;
                    }
                }
                if (regen > 0f) s.BuffEffects |= Regeneration;
            }
            s.Choices = s.RestoresHp ? 1 : 0;
            for (int i = 0; i < Names.Length; i++)
            {
                if (s.Cost(i, s.Resource) > s.Resource) continue;
                s.Effects |= 1 << i;
                s.Choices++;
            }
            return s;
        }

        internal readonly float Cost(int i, float available)
        {
            if ((BuffEffects & (1 << i)) != 0) return 1f;
            if (i >= Injuries.Length || !Item.HealthEffectsComponent.DamageEffects.TryGetValue(Injuries[i], out var effect))
                return float.PositiveInfinity;
            if (Item.MedKitComponent == null) return 1f; // Single-use bandage, splint or injector.
            if (effect.Cost > available) return float.PositiveInfinity;
            // EFT deducts the effect cost, then one charge for items with no HP healing.
            return Math.Min(available, Math.Max(0, effect.Cost) + (RestoresHp ? 0f : 1f));
        }
    }

    internal string Needed(InventoryController inventory, Meds candidate, out bool usable)
    {
        var incoming = Supply.Read(candidate);
        usable = incoming.Choices != 0;
        if (!usable) return null;
        try
        {
#if SPT5
            Il2Cpp.AcceptableItems<Meds>(inventory, Carried, _carried);
#else
            inventory.GetAcceptableItemsNonAlloc<Meds>(Carried, _carried);
#endif
            foreach (var med in _carried)
            {
#if SPT5
                if (Orbit.Helpers.Same.Ref(med, candidate)) return null;
#else
                if (ReferenceEquals(med, candidate)) return null;
#endif
                var supply = Supply.Read(med);
                if (supply.Choices != 0) _supplies.Add(supply);
            }
            var before = Coverage(_before);
            for (int i = 0; i < Names.Length; i++)
                if (_before[i] < TreatmentTarget && (incoming.Effects & (1 << i)) != 0) return Names[i];
            if (before.Hp < FirstAidTarget && incoming.RestoresHp) return "first aid";
            // A dedicated dressing can free up a kit's points for another injury or for HP.
            if (incoming.Effects == 0 || before.Count == Names.Length * TreatmentTarget && before.Hp == FirstAidTarget)
                return null;
            _supplies.Add(incoming);
            var after = Coverage(_after);
            if (after.Count < before.Count || after.Count == before.Count && after.Hp <= before.Hp) return null;
            for (int i = 0; i < Names.Length; i++)
                if (_after[i] > _before[i]) return Names[i];
            return "first aid";
        }
        finally
        {
            _supplies.Clear();
            _carried.Clear();
        }
    }

    private (int Count, float Hp) Coverage(byte[] doses)
    {
        for (int j = 0; j < _supplies.Count; j++)
        {
            var s = _supplies[j];
            s.Remaining = s.Resource;
            _supplies[j] = s;
        }
        Array.Clear(doses, 0, doses.Length);
        int count = 0;
        // Fund one treatment of each kind before reserving a second or third.
        for (int round = 0; round < TreatmentTarget; round++)
        {
            int previous = count;
            for (int i = 0; i < Names.Length; i++)
            {
                if (doses[i] != round || !ReserveDose(i)) continue;
                doses[i]++;
                count++;
            }
            if (count == previous) break;
        }
        float hp = 0;
        foreach (var s in _supplies)
            if (s.RestoresHp) hp += s.Remaining;
        return (count, Math.Min(FirstAidTarget, hp));
    }

    private bool ReserveDose(int type)
    {
        int best = -1, choices = int.MaxValue;
        float bestCost = float.PositiveInfinity;
        for (int j = 0; j < _supplies.Count; j++)
        {
            var s = _supplies[j];
            if ((s.Effects & (1 << type)) == 0 || s.Remaining <= 0f || s.Choices > choices) continue;
            float cost = s.Cost(type, s.Remaining);
            if (cost > s.Remaining || s.Choices == choices && cost >= bestCost) continue;
            best = j;
            choices = s.Choices;
            bestCost = cost;
        }
        if (best < 0) return false;
        var used = _supplies[best];
        used.Remaining -= bestCost;
        _supplies[best] = used;
        return true;
    }
}
