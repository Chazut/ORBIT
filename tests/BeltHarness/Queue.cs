using EFT.InventoryLogic;
using Orbit.Helpers;
using Random=UnityEngine.Random;
namespace Orbit.Looting;
public class QueueBuilder {
 const int InstantGrabDelayMs=800, InitialSearchMs=1500, PerItemRevealMs=400, MaxRevealCapMs=8000;
 Item _currentSourceRoot; string Nick="tester";
 static HashSet<string> _cycleWarningSeen=new();
    private static readonly EquipmentSlot[] CorpseLootableSlotsPmc =
    {
        EquipmentSlot.FirstPrimaryWeapon, EquipmentSlot.SecondPrimaryWeapon, EquipmentSlot.Holster,
        EquipmentSlot.Headwear, EquipmentSlot.Earpiece, EquipmentSlot.FaceCover, EquipmentSlot.Eyewear,
        EquipmentSlot.ArmorVest, EquipmentSlot.TacticalVest, EquipmentSlot.Backpack,
        EquipmentSlot.Pockets, EquipmentSlot.Dogtag,
    };

    // Non-PMC corpses keep Scabbard (melee) lootable. PMC melee is body-bound in live and excluded above.
    private static readonly EquipmentSlot[] CorpseLootableSlotsNonPmc =
    {
        EquipmentSlot.FirstPrimaryWeapon, EquipmentSlot.SecondPrimaryWeapon, EquipmentSlot.Holster,
        EquipmentSlot.Headwear, EquipmentSlot.Earpiece, EquipmentSlot.FaceCover, EquipmentSlot.Eyewear,
        EquipmentSlot.ArmorVest, EquipmentSlot.TacticalVest, EquipmentSlot.Backpack,
        EquipmentSlot.Pockets, EquipmentSlot.Scabbard, EquipmentSlot.Dogtag,
    };

    // Slots that require a search animation (contents hidden until inspected). Other slots are visible on the
    // body and grabbed without a reveal cycle.
    private static readonly HashSet<EquipmentSlot> SearchableCorpseSlots = new()
    {
        EquipmentSlot.TacticalVest, EquipmentSlot.ArmorVest,
        EquipmentSlot.Backpack, EquipmentSlot.Pockets,
    };


 public async Task<(List<(int revealMs, EquipmentSlot slot, DrainEntry entry)> queue,List<(string path, Weapon weapon)> weapons)> Build(Corpse corpse) {
 var ct=CancellationToken.None;
 var inventoryEquipment=corpse.Item;
        var isPmc = corpse.Side == EPlayerSide.Bear || corpse.Side == EPlayerSide.Usec;
        var lootableSlots = isPmc ? CorpseLootableSlotsPmc : CorpseLootableSlotsNonPmc;
        var corpseBelt = PackNStrapCompat.CorpseBelt(inventoryEquipment);
        _currentSourceRoot = inventoryEquipment;

        // Two interleaved timelines merged into one chronological queue: visible-track grabs are spaced by
        // InstantGrabDelayMs, search-track slots are sequential with progressive per-item reveal. Slot order
        // is randomised per track for natural variation.
        var visibleOrder = lootableSlots.Where(s => !SearchableCorpseSlots.Contains(s)).OrderBy(_ => Random.value).ToList();
        var searchSlots = lootableSlots.Where(s => SearchableCorpseSlots.Contains(s));
        if (corpseBelt != null) searchSlots = searchSlots.Concat(new[] { EquipmentSlot.ArmBand });
        var searchOrder = searchSlots.OrderBy(_ => Random.value).ToList();
        Log.Debug($"OrbitLootHandler.Corpse({Nick}, {corpse.name}): side={corpse.Side} pmc={isPmc} visibleOrder=[{string.Join(",", visibleOrder)}] searchOrder=[{string.Join(",", searchOrder)}]");

        // Loot session phases: 1 — drain non-weapon equipment + searchable grids; 2 — pre-classify every
        // corpse weapon (synchronous WouldSwap); 3 — strip mods of non-best weapons; 4 — fire the single best
        // swap, last BSG op of the session.
        bool IsWeaponSlot(EquipmentSlot s)
            => s == EquipmentSlot.FirstPrimaryWeapon || s == EquipmentSlot.SecondPrimaryWeapon || s == EquipmentSlot.Holster;
        bool IsGearSlot(EquipmentSlot s)
            => s == EquipmentSlot.ArmorVest || s == EquipmentSlot.Headwear || s == EquipmentSlot.Earpiece;

        // Hoist every weapon found on the corpse — slot-equipped or nested in a container — out of the drain
        // queue and into the phase 2/4 swap pipeline. Keeps swap dispatch separated from mid-drain pickup tx.
        var corpseWeapons = new List<(string sourcePath, Weapon weapon)>();
        foreach (var slotKind in new[] { EquipmentSlot.FirstPrimaryWeapon, EquipmentSlot.SecondPrimaryWeapon, EquipmentSlot.Holster })
        {
            var slot = inventoryEquipment.GetSlot(slotKind);
            if (slot?.ContainedItem is Weapon weaponInSlot)
                corpseWeapons.Add((slotKind.ToString(), weaponInSlot));
        }
        // Same hoisting for body armor, helmet and rig so they go through the gear swap paths instead of
        // being looted as loose items by the regular drain.
        Item corpseArmorItem = null;
        Item corpseHelmetItem = null;
        Item corpseRigItem = null;
        Item corpseBackpackItem = null;
        Item corpseHeadsetItem = null;
        var armorSlot = inventoryEquipment.GetSlot(EquipmentSlot.ArmorVest);
        if (armorSlot?.ContainedItem != null) corpseArmorItem = armorSlot.ContainedItem;
        var headwearSlot = inventoryEquipment.GetSlot(EquipmentSlot.Headwear);
        if (headwearSlot?.ContainedItem != null) corpseHelmetItem = headwearSlot.ContainedItem;
        var corpseRigSlot = inventoryEquipment.GetSlot(EquipmentSlot.TacticalVest);
        if (corpseRigSlot?.ContainedItem != null) corpseRigItem = corpseRigSlot.ContainedItem;
        var corpseBackpackSlot = inventoryEquipment.GetSlot(EquipmentSlot.Backpack);
        if (corpseBackpackSlot?.ContainedItem != null) corpseBackpackItem = corpseBackpackSlot.ContainedItem;
        var earpieceSlot = inventoryEquipment.GetSlot(EquipmentSlot.Earpiece);
        if (earpieceSlot?.ContainedItem != null) corpseHeadsetItem = earpieceSlot.ContainedItem;

        var queue = new List<(int revealMs, EquipmentSlot slot, DrainEntry entry)>();
        var visibleCursorMs = 0;
        foreach (var slotKind in visibleOrder)
        {
            if (IsWeaponSlot(slotKind) || IsGearSlot(slotKind)) continue;
            var slot = inventoryEquipment.GetSlot(slotKind);
            var root = slot?.ContainedItem;
            if (root == null) continue;
            var slotItems = new List<DrainEntry>();
            await EnumerateItemsForDrainAsync(root, slotKind.ToString(), slotItems, ct);
            foreach (var entry in slotItems)
            {
                await LootWorkBudget.Checkpoint(ct);
                if (entry.Item is Weapon nestedWeapon)
                {
                    corpseWeapons.Add((entry.Path, nestedWeapon));
                    continue;
                }
                // The rig (TacticalVest top-level item) is hoisted out for the phase 2/4 rig swap; its
                // contents (mags / grenades / etc.) stay in the drain queue and get looted normally.
                if (slotKind == EquipmentSlot.TacticalVest && ReferenceEquals(entry.Item, corpseRigItem)) continue;
                // Same for the backpack top-level item — contents drained, the bag itself goes through
                // the phase 2/4 backpack swap.
                if (slotKind == EquipmentSlot.Backpack && ReferenceEquals(entry.Item, corpseBackpackItem)) continue;
                queue.Add((visibleCursorMs, slotKind, entry));
                visibleCursorMs += InstantGrabDelayMs;
            }
        }

        var searchCursorMs = 0;
        foreach (var slotKind in searchOrder)
        {
            if (IsWeaponSlot(slotKind) || IsGearSlot(slotKind)) continue;
            var slot = inventoryEquipment.GetSlot(slotKind);
            var root = slot?.ContainedItem;
            if (root == null) continue;
            var slotItems = new List<DrainEntry>();
            await EnumerateItemsForDrainAsync(root, slotKind == EquipmentSlot.ArmBand ? "Belt" : slotKind.ToString(), slotItems, ct);
            // Search nested pouches normally, but leave the equipped belt on its corpse.
            if (slotKind == EquipmentSlot.ArmBand)
            {
                slotItems.RemoveAll(entry => ReferenceEquals(entry.Item, corpseBelt));
                Log.Info($"BELT LOOT: {Nick} corpse={corpse.name} entries={slotItems.Count}");
            }
            var lastRevealOffset = 0;
            for (var i = 0; i < slotItems.Count; i++)
            {
                await LootWorkBudget.Checkpoint(ct);
                if (slotItems[i].Item is Weapon nestedWeapon)
                {
                    corpseWeapons.Add((slotItems[i].Path, nestedWeapon));
                    continue;
                }
                if (slotKind == EquipmentSlot.TacticalVest && ReferenceEquals(slotItems[i].Item, corpseRigItem)) continue;
                if (slotKind == EquipmentSlot.Backpack && ReferenceEquals(slotItems[i].Item, corpseBackpackItem)) continue;
                var offset = System.Math.Min(InitialSearchMs + i * PerItemRevealMs, MaxRevealCapMs);
                queue.Add((searchCursorMs + offset, slotKind, slotItems[i]));
                lastRevealOffset = offset;
            }
            searchCursorMs += lastRevealOffset;
        }

        // Drop any drain entries that descend from a nested weapon — those mods belong to a weapon being
        // evaluated for swap in phase 2 and would otherwise be stripped before the decision.
        var nestedWeaponIds = new HashSet<string>();
        foreach (var (_, w) in corpseWeapons) nestedWeaponIds.Add(w.Id);
        queue.RemoveAll(e => IsDescendantOfWeaponSet(e.entry.Item, nestedWeaponIds));


return(queue,corpseWeapons);
}
private static async Task EnumerateItemsForDrainAsync(Item item, string parentPath, List<DrainEntry> output, CancellationToken ct)
    {
        await LootWorkBudget.Checkpoint(ct);
        if (item == null) return;
        if (item is Mod mod && !mod.RaidModdable)
        {
            Log.Debug($"  drop non-RaidModdable mod {item.LocalizedName()} at {parentPath} (not detachable in-raid)");
            return;
        }

        List<Item> children;
        using (TransitionPerformance.Measure(TransitionPhase.LootPrepare)) children = CollectImmediateChildren(item);
        var hasGridContents = item is CompoundItem ci
                              && ci.Grids != null
                              && ci.Grids.Length > 0
                              && ci.Grids.Any(g => g.Items != null && g.Items.Any());
        var nextPath = string.IsNullOrEmpty(parentPath) ? item.LocalizedName() : $"{parentPath}/{item.LocalizedName()}";

        if (hasGridContents)
        {
            foreach (var child in children)
                await EnumerateItemsForDrainAsync(child, nextPath, output, ct);
            output.Add(new DrainEntry(item, parentPath));
        }
        else
        {
            output.Add(new DrainEntry(item, parentPath));
            foreach (var child in children)
                await EnumerateItemsForDrainAsync(child, nextPath, output, ct);
        }
    }
private static List<Item> CollectImmediateChildren(Item item)
    {
        var list = new List<Item>();
        if (item is CompoundItem compound)
        {
            if (compound.Slots != null)
                foreach (var slot in compound.Slots)
                    if (slot?.ContainedItem != null) list.Add(slot.ContainedItem);
            if (compound.Grids != null)
                foreach (var grid in compound.Grids)
                    if (grid?.Items != null)
                        foreach (var child in grid.Items)
                            if (child != null) list.Add(child);
        }
        return list;
    }
private static bool IsDescendantOfWeaponSet(Item item, HashSet<string> weaponIds)
    {
        if (weaponIds.Count == 0 || item == null) return false;
        const int maxDepth = 32;
        HashSet<string> visited = null;
        var addr = item.CurrentAddress;
        var depth = 0;
        while (addr != null && depth < maxDepth)
        {
            var parent = addr.Container?.ParentItem;
            if (parent == null) return false;
            if (weaponIds.Contains(parent.Id)) return true;
            if (visited == null) visited = new HashSet<string>();
            if (!visited.Add(parent.Id))
            {
                if (_cycleWarningSeen.Add(parent.Id))
                    Log.Debug($"OrbitLootHandler.IsDescendantOfWeaponSet: cycle at parent id={parent.Id} after {depth} hops (BSG-side root self-reference, expected)");
                return false;
            }
            addr = parent.CurrentAddress;
            depth++;
        }
        if (depth >= maxDepth)
            Log.Warning($"OrbitLootHandler.IsDescendantOfWeaponSet: max depth {maxDepth} reached without root — bailing");
        return false;
    }
public readonly struct DrainEntry
    {
        public readonly Item Item;
        public readonly string Path;
        public DrainEntry(Item item, string path) { Item = item; Path = path ?? ""; }
    }
}
