using EFT;
using EFT.InventoryLogic;

namespace Orbit.Looting.WeaponSwap;

/// <summary>
/// Score body armor and helmets for the swap decision. Armor class dominates the result (1-6 BSG classes scale
/// to 100 points each), durability ratio contributes a smaller bonus, handbook price acts as a tie-breaker.
#if SPT5
/// Items with no ArmorComponent anywhere (cosmetic-only hats, balaclavas, etc.) return 0.
/// SPT 5.0 [2026-12-08]: since game 0.14 the class and durability sit on the plates and soft inserts in the
/// item's slots; the carrier or helmet shell itself reports class 0 (6B23, Zhuk-6a, Altyn on 1.3.5), so every
/// armour scored about the same and swaps came down to price. The class and durability now come from the
/// best-class part (<see cref="EffectiveClass"/>).
#else
/// Items with no ArmorComponent (cosmetic-only hats, balaclavas, etc.) return 0.
#endif
/// </summary>
public static class ArmorScorer
{
    private const float ArmorClassWeight = 100f;
    private const float DurabilityWeight = 30f;
    private const float PriceTieBreakerWeight = 0.00002f;

    public static float Score(Item item, string logTag = null)
    {
        if (item == null) return 0f;
#if SPT5
        var armorClass = EffectiveClass(item, out var durabilityRatio, out var anyArmor);
        if (!anyArmor) return 0f;

#else
        var armor = item.GetItemComponent<ArmorComponent>();
        if (armor == null) return 0f;

        var armorClass = armor.ArmorClass;
#endif
        var classScore = armorClass * ArmorClassWeight;
#if !SPT5

        var repairable = item.GetItemComponent<RepairableComponent>();
        var durabilityRatio = 1f;
        if (repairable != null && repairable.MaxDurability > 0f)
            durabilityRatio = UnityEngine.Mathf.Clamp01(repairable.Durability / repairable.MaxDurability);
#endif
        var durabilityScore = durabilityRatio * DurabilityWeight;

        var price = ItemPriceLookup.GetPrice(item);
        var priceTie = price * PriceTieBreakerWeight;

        var total = classScore + durabilityScore + priceTie;

        if (!string.IsNullOrEmpty(logTag))
            Orbit.Log.Debug($"ArmorScorer[{logTag}] {item.LocalizedName()}: class={armorClass} durRatio={durabilityRatio:F2} → classScore={classScore:F1} dur={durabilityScore:F1} priceTie={priceTie:F1} = {total:F1}");

        return total;
    }
#if SPT5

    /// <summary>
    /// Best armor class among the item and the items in its slots (plates, soft inserts, helmet parts).
    /// durabilityRatio is the lowest durability ratio among the best-class parts (the weakest plate is the one
    /// that fails). anyArmor is false for an item with no armor part at all.
    /// </summary>
    internal static int EffectiveClass(Item item, out float durabilityRatio, out bool anyArmor)
    {
        int best = 0;
        durabilityRatio = 1f;
        anyArmor = false;
        Visit(item, ref best, ref durabilityRatio, ref anyArmor, 0);
        return best;
    }

    private static void Visit(Item part, ref int best, ref float durabilityRatio, ref bool anyArmor, int depth)
    {
        if (part == null || depth > 4) return;
        var armor = part.GetItemComponent<ArmorComponent>();
        if (armor != null)
        {
            anyArmor = true;
            var armorClass = armor.ArmorClass;
            var repairable = part.GetItemComponent<RepairableComponent>();
            var ratio = 1f;
            if (repairable != null && repairable.MaxDurability > 0f)
                ratio = UnityEngine.Mathf.Clamp01(repairable.Durability / repairable.MaxDurability);
            if (armorClass > best) { best = armorClass; durabilityRatio = ratio; }
            else if (armorClass == best && ratio < durabilityRatio) durabilityRatio = ratio;
        }
        // Slots only (plates, inserts, helmet parts): spare plates in a rig pocket are cargo, not protection.
        if (part?.TryCast<CompoundItem>() is { } compound && compound.Slots != null)
            foreach (var slot in compound.Slots)
                Visit(slot?.ContainedItem, ref best, ref durabilityRatio, ref anyArmor, depth + 1);
    }
}
#else
}
#endif
