using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Comfort.Common;
using EFT.InventoryLogic;
using Orbit.Core;
using Orbit.Entities;
using Orbit.Looting.WeaponSwap;
using Orbit.Tasks.Actions;

namespace Orbit.Looting;

public partial class OrbitLootHandler
{
#if SPT5
    // SPT 5.0: keyed by the native object (two wrappers of one item are one entry)
    private readonly Dictionary<Item, EquipmentSlot?> _inspected = new(Orbit.Helpers.GameKeyComparer.Instance);
#else
    private readonly Dictionary<Item, EquipmentSlot?> _inspected = new();
#endif
    private readonly HashSet<int> _eligibleFollowers = new();
    internal bool ReviewedCorpse { get; private set; }
    internal bool HasCorpseRemainderFor(Agent member) => member != null && _eligibleFollowers.Contains(member.Id);

    // Check only revealed items, after the last transfer. Never inspect a hidden pocket
    // or roll a teammate's loot dice as a side effect of planning.
    private async Task ReviewCorpseRemainder(CancellationToken ct)
    {
        var owner = _currentSourceRoot?.Owner;
        if (owner == null) return;
#if SPT5
        var self = OrbitSingleton<BotRoster>.Instance?.GetAgent(_bot);
#else
        var self = Singleton<BotRoster>.Instance?.GetAgent(_bot);
#endif
        if (self?.Squad == null || self.Squad.Members.Count < 2 || IsBotScav(_bot)) return;
        var squad = self.Squad;
        var members = squad.Members.ToArray();
        foreach (var member in members)
        {
            if (member == self || member?.Bot == null || member.Bot.IsDead) continue;
            var inventory = member.Bot.GetPlayer?.InventoryController;
            if (inventory?.Inventory?.Equipment == null) continue;
            var threshold = LootContainerAction.GetOrResolveAgentMiniLootThreshold(member);
            foreach (var entry in _inspected)
            {
                await LootWorkBudget.Checkpoint(ct);
                CheckSession(ct);
                if (member.Bot == null || member.Bot.IsDead || member.Squad != squad) break;
                var item = entry.Key;
#if SPT5
                if (item?.CurrentAddress == null || !Orbit.Helpers.Same.Ref(item.Owner, owner)) continue;
#else
                if (item?.CurrentAddress == null || !ReferenceEquals(item.Owner, owner)) continue;
#endif
                if (!UsefulRemainder(member, inventory, item, entry.Value, threshold)) continue;
                _eligibleFollowers.Add(member.Id);
                break;
            }
        }
#if SPT5
        ReviewedCorpse = self.Squad == squad && Orbit.Helpers.Same.Ref(_currentSourceRoot?.Owner, owner);
#else
        ReviewedCorpse = self.Squad == squad && ReferenceEquals(_currentSourceRoot?.Owner, owner);
#endif
    }

    private bool UsefulRemainder(Agent member, InventoryController inventory, Item item, EquipmentSlot? slot, float threshold)
    {
        var bot = member.Bot;
#if SPT5
        // SPT 5.0: game items are interop wrappers; type checks use TryCast (`is`/`as` miss subtypes)
        if (item.TryCast<Weapon>() is { } weapon)
#else
        if (item is Weapon weapon)
#endif
            return WeaponSwapper.WouldSwap(bot, weapon, _currentSourceRoot, null, member.IsDormant).WouldSwap;
        if (slot.HasValue)
            return slot.Value switch
            {
                EquipmentSlot.ArmorVest or EquipmentSlot.Headwear => ArmorSwapper.WouldSwap(bot, item, slot.Value).WouldSwap,
                EquipmentSlot.TacticalVest => RigSwapper.WouldSwap(bot, item).WouldSwap,
                EquipmentSlot.Backpack => BackpackSwapper.WouldSwap(bot, item).WouldSwap,
                EquipmentSlot.Earpiece => HeadsetSwapper.WouldSwap(bot, item).WouldSwap,
                _ => false
            };

        bool wanted = ItemPriceLookup.GetPricePerSlot(item) >= threshold || IsValueGateBypass(item, out _);
#if SPT5
        if (!wanted && item.TryCast<Meds>() is { } kit)
#else
        if (!wanted && item is Meds kit)
#endif
            wanted = (_medicalReserve ??= new MedicalLootReserve()).Needed(inventory, kit, out _) != null;
#if SPT5
        if (!wanted && (item.TryCast<Magazine>() != null || item.TryCast<Ammo>() != null))
#else
        if (!wanted && item is Magazine or Ammo)
#endif
        {
            foreach (var position in CorpseLoadout)
            {
#if SPT5
                if (inventory.Inventory.Equipment.GetSlot(position)?.ContainedItem?.TryCast<Weapon>() is not { } held) continue;
                if (item.TryCast<Magazine>() is { } mag && held.GetMagazineSlot() != null && MagazineCompatibility.Fits(held, mag) ||
                    item.TryCast<Ammo>() is { } ammo && string.Equals(held.AmmoCaliber, ammo.Caliber, System.StringComparison.OrdinalIgnoreCase))
#else
                if (inventory.Inventory.Equipment.GetSlot(position)?.ContainedItem is not Weapon held) continue;
                if (item is Magazine mag && held.GetMagazineSlot() != null && MagazineCompatibility.Fits(held, mag) ||
                    item is Ammo ammo && string.Equals(held.AmmoCaliber, ammo.Caliber, System.StringComparison.OrdinalIgnoreCase))
#endif
                {
                    wanted = true;
                    break;
                }
            }
        }
        return wanted && RaidLootPlacement.Find(item, inventory).Succeeded;
    }

    private static readonly EquipmentSlot[] CorpseLoadout =
        { EquipmentSlot.FirstPrimaryWeapon, EquipmentSlot.SecondPrimaryWeapon, EquipmentSlot.Holster };
}
