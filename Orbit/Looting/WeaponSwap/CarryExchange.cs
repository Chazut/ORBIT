using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using EFT;
using EFT.InventoryLogic;
using Orbit.Helpers;

namespace Orbit.Looting.WeaponSwap;

// Each network move commits independently. Keep the bot's items on its own body
// even when combat, death or a refused transaction cancels the rest of the swap.
internal static class CarryExchange
{
    internal static async Task<bool> TrySwapAsync(BotOwner bot, Slot slot, Item current, Item candidate,
        EquipmentSlot kind, string nick, CancellationToken ct)
    {
        LootActorGuard.RequireOrbitOwned(bot, ct);
        var ic = bot.GetPlayer?.InventoryController;
        var source = Compound(current);
        var target = Compound(candidate);
        if (ic == null || source?.Grids == null || target?.Grids == null || !Matches(slot.ContainedItem, current))
            return false;

        var items = new List<Item>();
        foreach (var grid in source.Grids)
            if (grid?.Items != null)
                foreach (var item in grid.Items)
                    if (item != null) items.Add(item);
        if (items.Count == 0) return await WeaponSwapper.SwapInPlaceAsync(bot, candidate, current, nick, ct);

        var equipment = ic.Inventory.Equipment;
        var pockets = Compound(equipment.GetSlot(EquipmentSlot.Pockets)?.ContainedItem);
        var other = Compound(equipment.GetSlot(kind == EquipmentSlot.Backpack
            ? EquipmentSlot.TacticalVest : EquipmentSlot.Backpack)?.ContainedItem);
        if (Free(pockets) + Free(other) < RigScorer.UsedCells(current)) return false;

        items.Sort((a, b) => (b.Width * b.Height).CompareTo(a.Width * a.Height));
        int staged = 0;
        foreach (var item in items)
        {
            LootActorGuard.RequireOrbitOwned(bot, ct);
            if (!Matches(slot.ContainedItem, current) || !item.IsChildOf(current)) return false;
            var destination = Place(item, pockets, ic) ?? Place(item, other, ic);
            if (destination == null) break;
            // Do not start a second operation on a failed or timed-out transfer.
            if (!await Move(item, destination, "Stage")) return false;
            staged++;
        }
        if (Log.DebugEnabled) Log.Debug($"CARRY STAGE: {nick} {kind} staged={staged}/{items.Count} on own equipment");
        bool swapped = false;
        if (staged == items.Count && Matches(slot.ContainedItem, current) && RigScorer.UsedCells(current) == 0
            && WeaponSwapper.EquipRefusal(bot, candidate, slot) == null)
        {
            if (!await WeaponSwapper.SwapInPlaceAsync(bot, candidate, current, nick, ct)) return false;
            swapped = true;
        }

        // If a later item did not fit, restore into the old container. A failed
        // return leaves the item in the bot's pockets or alternate container.
        var equipped = swapped ? target : source;
        for (int i = 0; i < staged; i++)
        {
            LootActorGuard.RequireOrbitOwned(bot, ct);
            if (!Matches(slot.ContainedItem, equipped)) break;
            var item = items[i];
            if (!item.IsChildOf(equipment)) continue;
            var destination = Place(item, equipped, ic);
            if (destination != null && !await Move(item, destination, "Return")) break;
        }
        return swapped;

        async Task<bool> Move(Item item, ItemAddress address, string phase)
        {
            var move = ItemManipulator.Move(item, address, ic, true);
            return move.Succeeded && !move.Value.ItemsDestroyRequired
                && await WeaponSwapper.RunGuardedTransactionAsync(bot, move, $"Carry{phase}({item.LocalizedName()})", nick, ct);
        }
    }

    private static ItemAddress Place(Item item, CompoundItem container, InventoryController ic)
    {
        if (container?.Grids == null || !container.IsChildOf(ic.Inventory.Equipment)) return null;
        foreach (var grid in container.Grids)
        {
#if SPT5
            var dest = grid?.TryCast<IContainer>();
#else
            IContainer dest = grid;
#endif
            if (dest != null && dest.TryFindLocationForItem(item, out var address)
                && Matches(address?.Container?.ParentItem, container)) return address;
        }
        return null;
    }

    private static int Free(CompoundItem container) => RigScorer.TotalCells(container) - RigScorer.UsedCells(container);

#if SPT5
    private static bool Matches(Item item, Item expected) => Same.Ref(item, expected);
    private static CompoundItem Compound(Item item) => item?.TryCast<CompoundItem>();
#else
    private static bool Matches(Item item, Item expected) => ReferenceEquals(item, expected);
    private static CompoundItem Compound(Item item) => item as CompoundItem;
#endif
}
