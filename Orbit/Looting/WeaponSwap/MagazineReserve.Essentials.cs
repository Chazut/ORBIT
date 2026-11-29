using System.Collections.Generic;
using EFT.InventoryLogic;

namespace Orbit.Looting.WeaponSwap;

internal static partial class MagazineReserve
{
    private static readonly EquipmentSlot[] WeaponSlots =
    {
        EquipmentSlot.FirstPrimaryWeapon, EquipmentSlot.SecondPrimaryWeapon, EquipmentSlot.Holster,
    };

    internal static List<Weapon> CarriedWeapons(InventoryEquipment equipment, Weapon candidate = null)
    {
        var carried = new List<Weapon>(4);
        if (candidate != null) carried.Add(candidate);
        if (equipment == null) return carried;
        foreach (var slotKind in WeaponSlots)
            if (equipment.GetSlot(slotKind)?.ContainedItem is Weapon weapon && !carried.Contains(weapon)) carried.Add(weapon);
        return carried;
    }

    internal static bool IsEssentialPart(Item part, List<Weapon> carried)
    {
        if (part is Meds || part is ThrowWeap || part.QuestItem) return true;
        if (part.GetItemComponent<KeyComponent>() != null || part.GetItemComponent<DogtagComponent>() != null) return true;
        if (part is Magazine magazine)
        {
            foreach (var weapon in carried)
                if (FitsSlot(weapon.GetMagazineSlot(), magazine)) return true;
        }
        else if (part is Ammo ammo)
        {
            foreach (var weapon in carried)
                if (SameCaliber(ammo, weapon.AmmoCaliber)) return true;
        }
        return false;
    }

    private static bool FitsSlot(Slot magSlot, Magazine magazine)
    {
        if (magSlot == null) return false;
        try { return magSlot.CheckCompatibility(magazine); }
        catch { return false; } // BSG's filter probe can throw; no fit then
    }

    private static bool SameCaliber(Ammo ammo, string caliber)
        => !string.IsNullOrEmpty(caliber) && string.Equals(ammo.Caliber, caliber, System.StringComparison.OrdinalIgnoreCase);
}
