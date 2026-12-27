using EFT;
using EFT.InventoryLogic;
using Orbit.Helpers;

namespace Orbit.Looting.WeaponSwap;

// Loose cartridges are reserve stock, never a detachable magazine. An empty
// SKS with a fixed magazine can, however, accept those cartridges directly.
internal static class WeaponSupply
{
    internal static bool TopLoad(Weapon weapon) =>
        weapon.ReloadMode == Weapon.EReloadMode.OnlyBarrel ||
        (weapon.ReloadMode is Weapon.EReloadMode.InternalMagazine or Weapon.EReloadMode.ExternalMagazineWithInternalReloadSupport
            && weapon.GetCurrentMagazine() != null);

    internal static bool Loaded(Weapon weapon) =>
        weapon != null && (weapon.ChamberAmmoCount > 0 || weapon.GetCurrentMagazine()?.Count > 0);

    internal static bool Accepts(Weapon weapon, Ammo round)
    {
        if (round == null || round.StackObjectsCount <= 0 || round.IsUsed
            || !string.Equals(weapon.AmmoCaliber, round.Caliber, System.StringComparison.OrdinalIgnoreCase)) return false;
        if (weapon.Chambers == null || weapon.Chambers.Length == 0) return true;
        foreach (var chamber in weapon.Chambers)
            if (chamber.CanAccept(round)) return true;
        return false;
    }

    internal static bool SpareFor(Weapon weapon, Magazine magazine)
    {
        if (magazine == null || magazine.Count == 0) return false;
        var parent = magazine.Parent?.Container?.ParentItem;
#if SPT5
        if (parent?.TryCast<Weapon>() != null) return false;
#else
        if (parent is Weapon) return false;
#endif
        return MagazineCompatibility.Fits(weapon, magazine);
    }

    private static readonly EquipmentSlot[] ReloadSlots =
        { EquipmentSlot.TacticalVest, EquipmentSlot.Pockets, EquipmentSlot.Backpack, EquipmentSlot.SecuredContainer };

    internal static bool CanReload(InventoryEquipment equipment, Weapon weapon)
    {
        bool topLoad = TopLoad(weapon);
        foreach (var key in ReloadSlots)
        {
            bool quick = key is EquipmentSlot.TacticalVest or EquipmentSlot.Pockets;
            if (!quick && !topLoad) continue;
            var container = equipment.GetSlot(key)?.ContainedItem;
#if SPT5
            var grids = container?.TryCast<CompoundItem>()?.Grids;
#else
            var grids = (container as CompoundItem)?.Grids;
#endif
            if (grids == null) continue;
            foreach (var grid in grids)
            {
                if (grid?.Items == null) continue;
                foreach (var item in grid.Items)
                {
#if SPT5
                    if (quick && SpareFor(weapon, item?.TryCast<Magazine>())) return true;
                    if (topLoad && Accepts(weapon, item?.TryCast<Ammo>())) return true;
#else
                    if (quick && SpareFor(weapon, item as Magazine)) return true;
                    if (topLoad && Accepts(weapon, item as Ammo)) return true;
#endif
                }
            }
        }
        return false;
    }

    internal static bool CanPack(InventoryEquipment equipment, Weapon weapon)
    {
        bool spare = false;
        bool loose = false;
        foreach (var key in ReloadSlots)
        {
            var container = equipment.GetSlot(key)?.ContainedItem;
#if SPT5
            var grids = container?.TryCast<CompoundItem>()?.Grids;
#else
            var grids = (container as CompoundItem)?.Grids;
#endif
            if (grids == null) continue;
            foreach (var grid in grids)
            {
                if (grid?.Items == null) continue;
                foreach (var item in grid.Items)
                {
#if SPT5
                    var mag = item?.TryCast<Magazine>();
                    var round = item?.TryCast<Ammo>();
#else
                    var mag = item as Magazine;
                    var round = item as Ammo;
#endif
                    if (key is EquipmentSlot.TacticalVest or EquipmentSlot.Pockets && mag?.Count == 0 && MagazineCompatibility.Fits(weapon, mag))
                        spare = true;
                    if (!loose && Accepts(weapon, round)) loose = true;
                    if (spare && loose) return true;
                }
            }
        }
        return false;
    }

    internal static Weapon Gun(InventoryEquipment equipment, EquipmentSlot slot)
#if SPT5
        => equipment?.GetSlot(slot)?.ContainedItem?.TryCast<Weapon>();
#else
        => equipment?.GetSlot(slot)?.ContainedItem as Weapon;
#endif

    internal static EquipmentSlot Preferred(InventoryEquipment equipment, EquipmentSlot main)
    {
        var current = Gun(equipment, main);
        if (current == null || Loaded(current)) return main;
        var alternate = main == EquipmentSlot.SecondPrimaryWeapon ? EquipmentSlot.FirstPrimaryWeapon : EquipmentSlot.SecondPrimaryWeapon;
        var second = Gun(equipment, alternate);
        if (Loaded(second)) return alternate;
        var pistol = Gun(equipment, EquipmentSlot.Holster);
        if (Loaded(pistol)) return EquipmentSlot.Holster;
        if (CanReload(equipment, current)) return main;
        return second != null && CanReload(equipment, second) ? alternate : main;
    }
}
