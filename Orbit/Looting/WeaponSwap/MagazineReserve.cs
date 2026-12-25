using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Comfort.Common;
using Diz.LanguageExtensions;
using EFT;
using EFT.InventoryLogic;
using Orbit.Core;
using Orbit.Helpers;

namespace Orbit.Looting.WeaponSwap;

/// <summary>
/// The ammo a bot takes along with a weapon it swaps in from a corpse: at least one magazine that fits the weapon
/// (the one with the most rounds), or loose rounds of its caliber when no magazine of the corpse fits. The swap's
/// score counts exactly this reserve plus the weapon's own loaded magazine, so a candidate is never rated on ammo
/// the bot will not own. When the inventory has no free cell for a reserve item, room is made first: a
/// non-essential item moves from the rig or pockets into the backpack, and when that is not enough the cheapest
/// looted item (never meds, grenades, magazines or rounds of a carried weapon, keys, quest items or dogtags) goes
/// back into the corpse, or onto the ground when the corpse has no room either. Every action logs one
/// <c>MAG RESERVE</c> line. After a swap that sent a weapon to the corpse, <see cref="CleanMagazinesAsync"/> tidies
/// the bot's magazines against the weapons it still carries (<c>MAG CLEAN</c> lines).
/// </summary>
internal static partial class MagazineReserve
{
    private const ItemManipulator.EMoveItemOrder RelocateOrder = ItemManipulator.EMoveItemOrder.TryMerge
        | ItemManipulator.EMoveItemOrder.IgnoreItemParent
        | ItemManipulator.EMoveItemOrder.PrioritizeTargetsOrder;

    // One magazine's worth of rounds when the weapon's own magazine does not say.
    private const int DefaultReserveRounds = 30;
    private const int MaxReserveRoundStacks = 2;
    private const int MaxRoomActions = 2;
    private const int MaxUnloadSteps = 12;

    // Lifting a stack off a magazine to put it back: no merging, or the stack's identity would be lost.
    private const ItemManipulator.EMoveItemOrder UnmergedOrder = ItemManipulator.EMoveItemOrder.IgnoreItemParent
        | ItemManipulator.EMoveItemOrder.PrioritizeTargetsOrder;

    private static readonly EquipmentSlot[] MoveSourceSlots = { EquipmentSlot.TacticalVest, EquipmentSlot.Pockets };
    private static readonly EquipmentSlot[] DropSourceSlots = { EquipmentSlot.TacticalVest, EquipmentSlot.Pockets, EquipmentSlot.Backpack };
    private static readonly EquipmentSlot[] CorpseContainerSlots = { EquipmentSlot.Backpack, EquipmentSlot.TacticalVest, EquipmentSlot.Pockets };

    private enum RoomKind
    {
        None,
        MoveToBackpack,
        ReturnToCorpse,
        DropOnGround,
    }

    private readonly struct Room(RoomKind kind, Item item)
    {
        public readonly RoomKind Kind = kind;
        public readonly Item Item = item;
    }

    #region Planning

    /// <summary>
    /// The corpse items the reserve wants, in take order, ignoring whether the bot has room for them. Empty when the
    /// bot needs nothing (<paramref name="note"/> says why) or the corpse has nothing that fits.
    /// </summary>
    /// <param name="candidate">The weapon about to be swapped in.</param>
    /// <param name="rootSource">The corpse's equipment.</param>
    /// <param name="inventoryItems">Every item the bot carries now (equipment tree, secure container included).</param>
    /// <param name="note">Why the list is empty; null when it is not.</param>
    internal static List<Item> WantedItems(Weapon candidate, Item rootSource, List<Item> inventoryItems, out string note)
    {
        note = null;
        var wanted = new List<Item>(3);
        var caliber = candidate.AmmoCaliber;
        var looseOwned = 0;
        foreach (var item in inventoryItems)
        {
#if SPT5
            if (item?.TryCast<Magazine>() is { } owned)
#else
            if (item is Magazine owned)
#endif
            {
                // A magazine seated in one of the bot's weapons is not a spare.
#if SPT5
                if (owned.Count > 0 && MagazineCompatibility.Fits(candidate, owned) && owned.Parent?.Container?.ParentItem?.TryCast<Weapon>() == null)
#else
                if (owned.Count > 0 && MagazineCompatibility.Fits(candidate, owned) && owned.Parent?.Container?.ParentItem is not Weapon)
#endif
                {
                    note = $"the bot already carries a loaded spare magazine ({Describe(owned)})";
                    return wanted;
                }
            }
#if SPT5
            else if (item?.TryCast<Ammo>() is { } ammo && IsLoose(ammo) && SameCaliber(ammo, caliber))
#else
            else if (item is Ammo ammo && IsLoose(ammo) && SameCaliber(ammo, caliber))
#endif
            {
                looseOwned += ammo.StackObjectsCount;
            }
        }

        Magazine bestMagazine = null;
        var looseStacks = new List<Ammo>();
        foreach (var item in WeaponScorer.Walk(rootSource))
        {
#if SPT5
            if (Orbit.Helpers.Same.Ref(item, candidate) || IsInside(item, candidate)) continue;
            if (item?.TryCast<Magazine>() is { } magazine)
#else
            if (ReferenceEquals(item, candidate) || IsInside(item, candidate)) continue;
            if (item is Magazine magazine)
#endif
            {
                // Magazines the game does not let a raid detach stay on their weapon.
                if (!MagazineCompatibility.Fits(candidate, magazine) || !magazine.RaidModdable) continue;
                if (bestMagazine == null || magazine.Count > bestMagazine.Count) bestMagazine = magazine;
            }
#if SPT5
            else if (item?.TryCast<Ammo>() is { } ammo && IsLoose(ammo) && SameCaliber(ammo, caliber))
#else
            else if (item is Ammo ammo && IsLoose(ammo) && SameCaliber(ammo, caliber))
#endif
            {
                looseStacks.Add(ammo);
            }
        }

        if (bestMagazine != null) wanted.Add(bestMagazine);

        var magazineCapacity = candidate.GetCurrentMagazine()?.MaxCount ?? 0;
        var targetRounds = magazineCapacity > 0 ? magazineCapacity : DefaultReserveRounds;
        var needRounds = (bestMagazine == null || bestMagazine.Count == 0) && looseOwned < targetRounds;
        if (needRounds)
        {
            looseStacks.Sort(CompareRoundsBestFirst);
            var planned = looseOwned;
            for (var i = 0; i < looseStacks.Count && i < MaxReserveRoundStacks && planned < targetRounds; i++)
            {
                wanted.Add(looseStacks[i]);
                planned += looseStacks[i].StackObjectsCount;
            }
        }

        if (wanted.Count == 0)
        {
            note = bestMagazine == null && looseOwned >= targetRounds
                ? $"no magazine of the corpse fits, and the bot already carries {looseOwned} loose {caliber} rounds"
                : $"nothing on the corpse fits: no magazine for the weapon and no loose {caliber} rounds";
        }
        return wanted;
    }

    /// <summary>
    /// The part of <see cref="WantedItems"/> the bot can really take: items that fit its inventory now or after room
    /// is made (a dry run, nothing moves). This is the ammo a swap candidate's score may count besides its own
    /// loaded magazine. The wanted items are planned together: free cells and room candidates used for one item are
    /// not counted again for the next. <paramref name="dormant"/> mirrors <see cref="TakeAsync"/>: a sleeper cannot
    /// drop onto the ground.
    /// </summary>
    internal static List<Item> ReachableItems(BotOwner bot, Weapon candidate, Item rootSource, List<Item> inventoryItems, ISet<string> lootedIds, bool dormant)
    {
        var wanted = WantedItems(candidate, rootSource, inventoryItems, out _);
        var reachable = new List<Item>(wanted.Count);
        var equipment = Equipment(bot);
        if (wanted.Count == 0 || equipment == null) return reachable;
        var carried = CarriedWeapons(bot, candidate);
        var freeCells = FreeCells(equipment);
        var claimed = new HashSet<string>();
        foreach (var item in wanted)
        {
            var cells = item.Width * item.Height;
            // A round stack can merge into a stack the bot holds and need no cell.
#if SPT5
            if (FitsNow(bot, item) && (item?.TryCast<Ammo>() != null || freeCells >= cells))
#else
            if (FitsNow(bot, item) && (item is Ammo || freeCells >= cells))
#endif
            {
                freeCells -= cells;
                reachable.Add(item);
                continue;
            }
            var room = FindRoom(bot, item, carried, lootedIds, rootSource, !dormant, claimed);
            if (room.Kind == RoomKind.None) continue;
            claimed.Add(room.Item.Id);
            freeCells += room.Item.Width * room.Item.Height - cells;
            reachable.Add(item);
        }
        return reachable;
    }

    #endregion

    #region Taking

    /// <summary>
    /// Takes the reserve for <paramref name="candidate"/> from <paramref name="rootSource"/> into the bot, making room
    /// when needed. Runs after the weapon swap returned Swapped, so the weapon is really carried (the dormant and
    /// hands refusals have run by then) and the displaced weapon is gone from the bot's slots. Each outcome is one
    /// <c>MAG RESERVE</c> line; a refusal changes nothing about the swap.
    /// </summary>
    /// <param name="lootedIds">Ids of the items this bot looted; only those may be dropped to make room.</param>
    /// <param name="dormant">A sleeping bot never drops onto the ground (its body is inactive).</param>
    internal static async Task TakeAsync(BotOwner bot, Weapon candidate, Item rootSource, ISet<string> lootedIds, bool dormant, CancellationToken ct)
    {
        LootActorGuard.RequireOrbitOwned(bot, ct);
        if (!ServerConfig.Loot.ReserveMagazineOnSwap || candidate == null) return;
        var nick = bot.Profile?.Nickname ?? "(no-nick)";
        var weaponName = candidate.LocalizedName();
        var wanted = WantedItems(candidate, rootSource, WeaponSwapper.CollectBotInventoryAmmoPool(bot), out var note);
        if (wanted.Count == 0)
        {
            Log.Always($"MAG RESERVE({nick}): {weaponName}: nothing to take, {note}");
            return;
        }
        var carried = CarriedWeapons(bot, candidate);
        foreach (var item in wanted)
        {
            ct.ThrowIfCancellationRequested();
            await TakeOneAsync(bot, item, weaponName, carried, lootedIds, rootSource, dormant, nick, ct);
        }
    }

    private static async Task TakeOneAsync(BotOwner bot, Item item, string weaponName, List<Weapon> carried,
        ISet<string> lootedIds, Item corpseRoot, bool dormant, string nick, CancellationToken ct)
    {
        var ic = bot.GetPlayer?.InventoryController;
        if (ic == null) return;
        var name = Describe(item);
        var tried = new HashSet<string>();
        string roomLog = null;
        for (var action = 0; action <= MaxRoomActions; action++)
        {
            LootActorGuard.RequireOrbitOwned(bot, ct);
            var place = RaidLootPlacement.Find(item, ic);
            if (place.Succeeded)
            {
                var taken = await WeaponSwapper.RunGuardedTransactionAsync(bot, place, $"MagReserve({name})", nick, ct);
                Log.Always(taken
                    ? $"MAG RESERVE({nick}): took {name} for {weaponName}{roomLog}"
                    : $"MAG RESERVE({nick}): refused {name} for {weaponName}, the transaction failed{roomLog}");
                return;
            }
            if (action == MaxRoomActions) break;

            var room = FindRoom(bot, item, carried, lootedIds, corpseRoot, !dormant, tried);
            if (room.Kind == RoomKind.None)
            {
                Log.Always($"MAG RESERVE({nick}): refused {name} for {weaponName}, no room and nothing to move or drop{roomLog}");
                return;
            }
            tried.Add(room.Item.Id);
            var done = await MakeRoomAsync(bot, ic, room, corpseRoot, nick, ct);
            if (done != null) roomLog += done;
        }
        Log.Always($"MAG RESERVE({nick}): refused {name} for {weaponName}, still no room after making room{roomLog}");
    }

    /// <summary>
    /// Performs one room-making action. Returns the log fragment describing what was done, or null when the
    /// transaction failed (the caller tries the next candidate).
    /// </summary>
    private static async Task<string> MakeRoomAsync(BotOwner bot, InventoryController ic, Room room, Item corpseRoot, string nick, CancellationToken ct)
    {
        var moved = room.Item;
        var movedName = $"{moved.LocalizedName()} ({ItemPriceLookup.GetPrice(moved):N0}₽)";
        switch (room.Kind)
        {
            case RoomKind.MoveToBackpack:
            {
                var from = moved.Parent?.Container?.ParentItem?.LocalizedName() ?? "?";
#if SPT5
                var backpack = Equipment(bot)?.GetSlot(EquipmentSlot.Backpack)?.ContainedItem?.TryCast<CompoundItem>();
                var place = ItemManipulator.QuickFindAppropriatePlace(moved, ic, Il2Cpp.Compounds(new[] { backpack }), RelocateOrder, true);
#else
                var backpack = Equipment(bot)?.GetSlot(EquipmentSlot.Backpack)?.ContainedItem as CompoundItem;
                var place = ItemManipulator.QuickFindAppropriatePlace(moved, ic, new[] { backpack }, RelocateOrder, true);
#endif
                if (!place.Succeeded) return null;
                var ok = await WeaponSwapper.RunGuardedTransactionAsync(bot, place, $"MagReserveRoom({moved.LocalizedName()})", nick, ct);
                return ok ? $"; made room by moving {movedName} from {from} to the backpack" : null;
            }
            case RoomKind.ReturnToCorpse:
            {
#if SPT5
                var place = ItemManipulator.QuickFindAppropriatePlace(moved, ic, Il2Cpp.Compounds(CorpseContainers(corpseRoot)), RelocateOrder, true);
#else
                var place = ItemManipulator.QuickFindAppropriatePlace(moved, ic, CorpseContainers(corpseRoot), RelocateOrder, true);
#endif
                if (!place.Succeeded) return null;
                var ok = await WeaponSwapper.RunGuardedTransactionAsync(bot, place, $"MagReserveRoom({moved.LocalizedName()})", nick, ct);
                return ok ? $"; made room by returning looted {movedName} to the corpse" : null;
            }
            default:
            {
                var ok = await ThrowAsync(bot, ic, moved, nick, ct);
                return ok ? $"; made room by dropping looted {movedName} on the ground" : null;
            }
        }
    }

    /// <summary>
    /// Throws <paramref name="item"/> onto the ground with the same native inventory operation the no-backpack
    /// exfil drop uses, under the same guard as <see cref="WeaponSwapper.RunGuardedTransactionAsync{T}"/>: the callback
    /// is tracked as an in-flight transaction, a timeout fast-forwards the hands, and a late callback is observed.
    /// </summary>
    private static async Task<bool> ThrowAsync(BotOwner bot, InventoryController ic, Item item, string nick, CancellationToken ct)
    {
        LootActorGuard.RequireOrbitOwned(bot, ct);
        var done = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var timeoutCts = new CancellationTokenSource(WeaponSwapper.NetworkTransactionTimeoutMs);
        using var waitCts = CancellationTokenSource.CreateLinkedTokenSource(ct, timeoutCts.Token);
        try
        {
            var transaction = LootActorGuard.TrackTransaction(bot, done.Task);
            ic.ThrowItem(item, false, result => done.TrySetResult(result.Succeed));
            var thrown = await LootActorGuard.AwaitTransaction(transaction, waitCts.Token);
            LootActorGuard.RequireOrbitOwned(bot, ct);
            if (!thrown)
            {
                Log.Warning($"MAG RESERVE.Throw({nick}): throwing {item.LocalizedName()} was refused");
                return false;
            }
#if SPT5
            OrbitSingleton<BotRoster>.Instance?.GetAgent(bot)?.LootHandler?.ReportInventoryProgress(ct);
#else
            Singleton<BotRoster>.Instance?.GetAgent(bot)?.LootHandler?.ReportInventoryProgress(ct);
#endif
            await Task.Delay(WeaponSwapper.PostTransactionSettleMs, ct);
            LootActorGuard.RequireOrbitOwned(bot, ct);
            return true;
        }
        catch (System.OperationCanceledException) when (!ct.IsCancellationRequested && timeoutCts.IsCancellationRequested)
        {
            LootActorGuard.RequireOrbitOwned(bot, ct);
            Log.Warning($"MAG RESERVE.Throw({nick}): throwing {item.LocalizedName()} timed out after {WeaponSwapper.NetworkTransactionTimeoutMs}ms, fast-forwarding hands controller");
            try { bot.GetPlayer.FastForwardCurrentOperations(); }
            catch (System.Exception ffEx) { Log.Warning($"MAG RESERVE.Throw({nick}): FastForward THREW {ffEx.Message}"); }
            return false;
        }
        catch (System.OperationCanceledException) { throw; }
        catch (System.Exception e)
        {
            done.TrySetResult(false); // a synchronous throw after TrackTransaction must not leave the tracked transaction open
            LootActorGuard.RequireOrbitOwned(bot, ct);
            Log.Warning($"MAG RESERVE.Throw({nick}): throwing {item.LocalizedName()} THREW {e}");
            return false;
        }
    }

    #endregion

    #region Room

    /// <summary>
    /// Picks the cheapest way to free a spot for <paramref name="item"/> (which does not fit now): the smallest
    /// non-essential item of the rig or pockets that the backpack can take, else the lowest-value looted item that
    /// the corpse (or, when <paramref name="allowGround"/>, the ground) can take. A candidate qualifies only when the
    /// spot it leaves fits <paramref name="item"/> (see <see cref="Frees"/>). Candidates in <paramref name="tried"/>
    /// are skipped. No side effects.
    /// </summary>
    private static Room FindRoom(BotOwner bot, Item item, List<Weapon> carried, ISet<string> lootedIds,
        Item corpseRoot, bool allowGround, ISet<string> tried)
    {
        var ic = bot.GetPlayer?.InventoryController;
        var equipment = Equipment(bot);
        if (ic == null || equipment == null) return default;

#if SPT5
        if (equipment.GetSlot(EquipmentSlot.Backpack)?.ContainedItem?.TryCast<CompoundItem>() is { } backpack)
#else
        if (equipment.GetSlot(EquipmentSlot.Backpack)?.ContainedItem is CompoundItem backpack)
#endif
        {
            var movable = new List<Item>();
            foreach (var candidate in GridItems(equipment, MoveSourceSlots))
            {
                if (tried != null && tried.Contains(candidate.Id)) continue;
                if (!IsEssential(candidate, carried) && Frees(candidate, item)) movable.Add(candidate);
            }
            // Smallest footprint first, then the cheaper one: the least disruptive item that frees enough.
            movable.Sort((a, b) =>
            {
                var area = (a.Width * a.Height).CompareTo(b.Width * b.Height);
                return area != 0 ? area : ItemPriceLookup.GetPrice(a).CompareTo(ItemPriceLookup.GetPrice(b));
            });
            foreach (var candidate in movable)
            {
#if SPT5
                var place = ItemManipulator.QuickFindAppropriatePlace(candidate, ic, Il2Cpp.Compounds(new[] { backpack }), RelocateOrder, true);
#else
                var place = ItemManipulator.QuickFindAppropriatePlace(candidate, ic, new[] { backpack }, RelocateOrder, true);
#endif
                if (place.Succeeded) return new Room(RoomKind.MoveToBackpack, candidate);
            }
        }

        if (lootedIds == null || lootedIds.Count == 0) return default;
        var droppable = new List<Item>();
        foreach (var candidate in GridItems(equipment, DropSourceSlots))
        {
            if (tried != null && tried.Contains(candidate.Id)) continue;
            if (lootedIds.Contains(candidate.Id) && !IsEssential(candidate, carried) && Frees(candidate, item)) droppable.Add(candidate);
        }
        droppable.Sort((a, b) => ItemPriceLookup.GetPrice(a).CompareTo(ItemPriceLookup.GetPrice(b)));
        var corpseContainers = CorpseContainers(corpseRoot);
        foreach (var candidate in droppable)
        {
            if (corpseContainers.Count > 0
#if SPT5
                && ItemManipulator.QuickFindAppropriatePlace(candidate, ic, Il2Cpp.Compounds(corpseContainers), RelocateOrder, true).Succeeded)
#else
                && ItemManipulator.QuickFindAppropriatePlace(candidate, ic, corpseContainers, RelocateOrder, true).Succeeded)
#endif
                return new Room(RoomKind.ReturnToCorpse, candidate);
            if (allowGround) return new Room(RoomKind.DropOnGround, candidate);
        }
        return default;
    }

    /// <summary>True when <paramref name="item"/> has a free spot in the bot's inventory right now.</summary>
    private static bool FitsNow(BotOwner bot, Item item)
    {
        var ic = bot.GetPlayer?.InventoryController;
        return ic != null && RaidLootPlacement.Find(item, ic).Succeeded;
    }

    /// <summary>
    /// What the bot must keep: a magazine or rounds of a carried weapon, meds, grenades, keys and keycards, quest
    /// items and dogtags. An item holding one of those counts as essential too.
    /// </summary>
    private static bool IsEssential(Item item, List<Weapon> carried)
    {
        foreach (var part in item.GetAllItems())
            if (IsEssentialPart(part, carried)) return true;
        return false;
    }

    /// <summary>The bot's weapons after the swap's room is needed: every weapon in its slots plus the candidate.</summary>
    private static List<Weapon> CarriedWeapons(BotOwner bot, Weapon candidate)
    {
        return CarriedWeapons(Equipment(bot), candidate);
    }

    private static IEnumerable<Item> GridItems(InventoryEquipment equipment, EquipmentSlot[] slots)
    {
        foreach (var slotKind in slots)
        {
#if SPT5
            if (equipment.GetSlot(slotKind)?.ContainedItem?.TryCast<CompoundItem>() is not { } container || container.Grids == null) continue;
#else
            if (equipment.GetSlot(slotKind)?.ContainedItem is not CompoundItem container || container.Grids == null) continue;
#endif
            foreach (var grid in container.Grids)
            {
                if (grid?.Items == null) continue;
                foreach (var child in grid.Items)
                    if (child != null) yield return child;
            }
        }
    }

    private static List<CompoundItem> CorpseContainers(Item corpseRoot)
    {
        var containers = new List<CompoundItem>(3);
#if SPT5
        if (corpseRoot?.TryCast<InventoryEquipment>() is not { } equipment) return containers;
#else
        if (corpseRoot is not InventoryEquipment equipment) return containers;
#endif
        foreach (var slotKind in CorpseContainerSlots)
#if SPT5
            if (equipment.GetSlot(slotKind)?.ContainedItem?.TryCast<CompoundItem>() is { } container) containers.Add(container);
#else
            if (equipment.GetSlot(slotKind)?.ContainedItem is CompoundItem container) containers.Add(container);
#endif
        return containers;
    }

    private static InventoryEquipment Equipment(BotOwner bot) => bot.GetPlayer?.Inventory?.Equipment;

    /// <summary>
    /// True when taking <paramref name="freed"/> out of its grid leaves a spot <paramref name="item"/> fits, either way
    /// up, and the grid's filter accepts <paramref name="item"/>. Read from the grid's real layout (each neighbour's
    /// location and rotated size), so cells next to the freed item count too.
    /// </summary>
    private static bool Frees(Item freed, Item item)
    {
#if SPT5
        if (freed.Parent?.Container?.TryCast<Grid>() is not { } grid) return false;
#else
        if (freed.Parent?.Container is not Grid grid) return false;
#endif
        try
        {
            if (!grid.CheckCompatibility(item)) return false;
            var width = grid.GridWidth;
            var height = grid.GridHeight;
            var used = new bool[width, height];
            foreach (var child in grid.Items)
            {
#if SPT5
                if (child == null || Orbit.Helpers.Same.Ref(child, freed)) continue;
#else
                if (child == null || ReferenceEquals(child, freed)) continue;
#endif
                // A neighbour whose place cannot be read makes the answer unknown: no.
#if SPT5
                if (child.Parent?.TryCast<GridItemAddress>() is not { } address || address.LocationInGrid == null) return false;
#else
                if (child.Parent is not GridItemAddress address || address.LocationInGrid == null) return false;
#endif
                var location = address.LocationInGrid;
                var size = child.CalculateRotatedSize(location.r);
                for (var x = location.x; x < location.x + size.X && x < width; x++)
                    for (var y = location.y; y < location.y + size.Y && y < height; y++)
                        used[x, y] = true;
            }
            return FitsAnywhere(used, item.Width, item.Height) || FitsAnywhere(used, item.Height, item.Width);
        }
        catch (System.Exception)
        {
            return false; // BSG's grid and filter probes can throw on odd containers; unknown means no
        }
    }

    private static bool FitsAnywhere(bool[,] used, int itemWidth, int itemHeight)
    {
        var width = used.GetLength(0);
        var height = used.GetLength(1);
        for (var x = 0; x + itemWidth <= width; x++)
        {
            for (var y = 0; y + itemHeight <= height; y++)
            {
                var free = true;
                for (var dx = 0; dx < itemWidth && free; dx++)
                    for (var dy = 0; dy < itemHeight && free; dy++)
                        free = !used[x + dx, y + dy];
                if (free) return true;
            }
        }
        return false;
    }

    /// <summary>Free cells in the grids of the rig, pockets and backpack.</summary>
    private static int FreeCells(InventoryEquipment equipment)
    {
        var free = 0;
        foreach (var slotKind in DropSourceSlots)
        {
#if SPT5
            if (equipment.GetSlot(slotKind)?.ContainedItem?.TryCast<CompoundItem>() is not { } container || container.Grids == null) continue;
#else
            if (equipment.GetSlot(slotKind)?.ContainedItem is not CompoundItem container || container.Grids == null) continue;
#endif
            foreach (var grid in container.Grids)
            {
                if (grid == null) continue;
                free += grid.GridWidth * grid.GridHeight;
                if (grid.Items == null) continue;
                foreach (var child in grid.Items)
                    if (child != null) free -= child.Width * child.Height;
            }
        }
        return free;
    }

    #endregion

    #region Cleaning

    /// <summary>
    /// After a swap that sent a weapon of the bot to the corpse: tidies the bot's own magazines (rig, pockets and
    /// backpack; the secure container is left alone) against the weapons it carries now.
    /// <list type="number">
    /// <item>A magazine no carried weapon accepts: the rounds a carried weapon chambers are unloaded into the
    /// inventory as loose ammo (when there is room), then the magazine is dropped.</item>
    /// <item>A magazine a carried weapon accepts, holding rounds no weapon that accepts it can chamber: those
    /// rounds are unloaded, kept as loose ammo when another carried weapon chambers them, dropped otherwise. The
    /// empty magazine stays.</item>
    /// <item>A magazine with mixed rounds: only the rounds that do not fit are unloaded.</item>
    /// </list>
    /// Unloading is the game's own unload: <c>InventoryController.UnloadAmmoInstantly</c> takes the top cartridge
    /// stack (it must be an <c>Ammo</c>, else AmmoContainerIsEmptyError), finds a place with
    /// <c>ItemManipulator.QuickFindAppropriatePlace(ammo, controller, [Equipment], EMoveItemOrder.UnloadAmmo, simulate: true)</c>
    /// (no place ends the unload with that error) and runs the move through <c>TryRunNetworkTransaction</c>, once per
    /// stack. Here that same place-and-transaction pair runs per selected stack, so only the stacks that do not fit
    /// are touched, and each one goes through the swapper's guarded transaction (timeout, settle delay).
    /// </summary>
    /// <param name="corpseRoot">The corpse's equipment; a sleeping bot returns what it discards there.</param>
    /// <param name="dormant">A sleeping bot never throws onto the ground (its body is inactive).</param>
    internal static async Task CleanMagazinesAsync(BotOwner bot, Item corpseRoot, bool dormant, CancellationToken ct)
    {
        LootActorGuard.RequireOrbitOwned(bot, ct);
        if (!ServerConfig.Loot.CleanMagazinesOnSwap) return;
        var ic = bot.GetPlayer?.InventoryController;
        var equipment = Equipment(bot);
        if (ic == null || equipment == null) return;
        var nick = bot.Profile?.Nickname ?? "(no-nick)";

        var carried = new List<Weapon>(3);
        foreach (var slotKind in WeaponSlots)
#if SPT5
            if (equipment.GetSlot(slotKind)?.ContainedItem?.TryCast<Weapon>() is { } weapon) carried.Add(weapon);
#else
            if (equipment.GetSlot(slotKind)?.ContainedItem is Weapon weapon) carried.Add(weapon);
#endif
        if (carried.Count == 0) return;

        var magazines = new List<Magazine>();
        foreach (var item in GridItems(equipment, DropSourceSlots))
#if SPT5
            if (item?.TryCast<Magazine>() is { } magazine) magazines.Add(magazine);
#else
            if (item is Magazine magazine) magazines.Add(magazine);
#endif
        foreach (var magazine in magazines)
        {
            ct.ThrowIfCancellationRequested();
            if (magazine.Parent == null) continue;
            await CleanOneAsync(bot, ic, magazine, carried, corpseRoot, dormant, nick, ct);
        }
    }

    private static async Task CleanOneAsync(BotOwner bot, InventoryController ic, Magazine magazine, List<Weapon> carried,
        Item corpseRoot, bool dormant, string nick, CancellationToken ct)
    {
        var acceptors = carried.FindAll(weapon => FitsSlot(weapon.GetMagazineSlot(), magazine));
        var description = Describe(magazine);
        // A stack must leave when no weapon that accepts the magazine chambers it. With no accepting weapon the
        // magazine is dropped, so only the stacks a carried weapon chambers must leave (the rest goes with it).
        bool Leaves(Ammo stack) => acceptors.Count > 0 ? !Chambers(acceptors, stack) : Chambers(carried, stack);

        string unloaded = null, dropped = null, stuck = null, putBack = null, leftLoose = null;
        var lifted = new List<Ammo>();
        // StackSlot.Remove only takes the top stack, so the magazine is emptied from Cartridges.Last downward and
        // re-read after every transaction (as UnloadAmmoInstantly does), until no stack that must leave remains.
        for (var step = 0; step < MaxUnloadSteps && AnyLeaves(magazine, Leaves); step++)
        {
            LootActorGuard.RequireOrbitOwned(bot, ct);
#if SPT5
            if (magazine.Cartridges.Last?.TryCast<Ammo>() is not { } top) break;
#else
            if (magazine.Cartridges.Last is not Ammo top) break;
#endif
            var label = $"{top.StackObjectsCount}x {top.LocalizedName()}";
            bool done;
            if (Leaves(top) && Chambers(carried, top))
            {
                done = await UnloadStackAsync(bot, ic, top, ItemManipulator.EMoveItemOrder.UnloadAmmo, nick, ct);
                if (done) unloaded += Append(unloaded, label);
            }
            else if (Leaves(top) || acceptors.Count == 0)
            {
                // Rounds nobody chambers, or (no accepting weapon) a stack lying above one that must leave.
                done = await DiscardAsync(bot, ic, top, corpseRoot, dormant, nick, ct);
                if (done) dropped += Append(dropped, label);
            }
            else
            {
                // A stack that stays lies above one that must leave: lift it off and put it back afterwards.
                done = await UnloadStackAsync(bot, ic, top, UnmergedOrder, nick, ct);
                if (done) lifted.Add(top);
            }
            if (done) continue;
            stuck = label;
            break;
        }

        for (var i = lifted.Count - 1; i >= 0; i--)
        {
            LootActorGuard.RequireOrbitOwned(bot, ct);
            var label = $"{lifted[i].StackObjectsCount}x {lifted[i].LocalizedName()}";
            if (await ReloadStackAsync(bot, ic, magazine, lifted[i], nick, ct)) putBack += Append(putBack, label);
            else leftLoose += Append(leftLoose, label);
        }

        // Never drop a magazine that still holds rounds a carried weapon chambers.
        var magazineDropped = false;
        var canDrop = acceptors.Count == 0 && stuck == null && !AnyLeaves(magazine, Leaves);
        if (canDrop)
        {
            LootActorGuard.RequireOrbitOwned(bot, ct);
            magazineDropped = await DiscardAsync(bot, ic, magazine, corpseRoot, dormant, nick, ct);
        }

        if (acceptors.Count > 0 && unloaded == null && dropped == null && stuck == null && lifted.Count == 0) return;
        var reason = acceptors.Count == 0 ? "no carried weapon accepts it" : "it holds rounds no weapon that accepts it chambers";
        var outcome = (unloaded != null ? $"; unloaded {unloaded} as loose rounds" : "")
            + (dropped != null ? $"; dropped rounds {dropped}" : "")
            + (putBack != null ? $"; lifted {putBack} off and put it back" : "")
            + (leftLoose != null ? $"; could not put back {leftLoose}, left as loose rounds" : "")
            + (stuck != null ? $"; could not move {stuck} (no room or refused), magazine left as it is" : "")
            + (acceptors.Count == 0 ? (magazineDropped ? "; dropped the magazine" : (stuck == null ? "; could not drop the magazine" : "; kept the magazine")) : "; the magazine stays");
        Log.Always($"MAG CLEAN({nick}): {description}: {reason}{outcome}");
    }

    private static string Append(string list, string label) => list == null ? label : $", {label}";

    private static bool AnyLeaves(Magazine magazine, System.Func<Ammo, bool> leaves)
    {
        if (magazine.Cartridges?.Items == null) return false;
        foreach (var round in magazine.Cartridges.Items)
#if SPT5
            if (round?.TryCast<Ammo>() is { } ammo && leaves(ammo)) return true;
#else
            if (round is Ammo ammo && leaves(ammo)) return true;
#endif
        return false;
    }

    /// <summary>
    /// Moves the top cartridge stack of a magazine into the bot's inventory (<c>StackSlot.Remove</c> accepts only the
    /// top stack, so <paramref name="stack"/> must be <c>Cartridges.Last</c>). <paramref name="order"/> is the game's
    /// <c>UnloadAmmo</c> for rounds the bot keeps as loose ammo, and a no-merge order for a stack that is put back.
    /// </summary>
    private static async Task<bool> UnloadStackAsync(BotOwner bot, InventoryController ic, Ammo stack, ItemManipulator.EMoveItemOrder order, string nick, CancellationToken ct)
    {
#if SPT5
        var place = ItemManipulator.QuickFindAppropriatePlace(stack, ic, Il2Cpp.Compounds(new[] { Equipment(bot) }), order, true);
#else
        var place = ItemManipulator.QuickFindAppropriatePlace(stack, ic, new[] { Equipment(bot) }, order, true);
#endif
        if (!place.Succeeded) return false;
        return await WeaponSwapper.RunGuardedTransactionAsync(bot, place, $"MagClean(unload {stack.LocalizedName()})", nick, ct);
    }

    /// <summary>Puts a stack that was lifted off a magazine back on its top (a stack added to a StackSlot lands on top).</summary>
    private static async Task<bool> ReloadStackAsync(BotOwner bot, InventoryController ic, Magazine magazine, Ammo stack, string nick, CancellationToken ct)
    {
        if (magazine.Cartridges == null) return false;
        var op = ItemManipulator.Move(stack, magazine.Cartridges.CreateItemAddress(), ic, true);
        if (!op.Succeeded) return false;
        return await WeaponSwapper.RunGuardedTransactionAsync(bot, op, $"MagClean(reload {stack.LocalizedName()})", nick, ct);
    }

    /// <summary>Throws <paramref name="item"/> onto the ground; a sleeping bot returns it to the corpse instead.</summary>
    private static async Task<bool> DiscardAsync(BotOwner bot, InventoryController ic, Item item, Item corpseRoot, bool dormant, string nick, CancellationToken ct)
    {
        if (!dormant) return await ThrowAsync(bot, ic, item, nick, ct);
        var containers = CorpseContainers(corpseRoot);
        if (containers.Count == 0) return false;
#if SPT5
        var place = ItemManipulator.QuickFindAppropriatePlace(item, ic, Il2Cpp.Compounds(containers), RelocateOrder, true);
#else
        var place = ItemManipulator.QuickFindAppropriatePlace(item, ic, containers, RelocateOrder, true);
#endif
        if (!place.Succeeded) return false;
        return await WeaponSwapper.RunGuardedTransactionAsync(bot, place, $"MagClean(return {item.LocalizedName()})", nick, ct);
    }

    private static bool Chambers(List<Weapon> weapons, Ammo ammo)
    {
        foreach (var weapon in weapons)
        {
            var chambers = weapon.Chambers;
            if (chambers == null || chambers.Length == 0)
            {
                if (SameCaliber(ammo, weapon.AmmoCaliber)) return true;
                continue;
            }
            foreach (var chamber in chambers)
            {
                try { if (chamber != null && chamber.CheckCompatibility(ammo)) return true; }
                catch { /* BSG's filter probe can throw; no fit then */ }
            }
        }
        return false;
    }

    #endregion

    #region Item tests

    /// <summary>Rounds lying in a grid (a box, a pouch), as opposed to cartridges in a magazine or a chamber.</summary>
#if SPT5
    private static bool IsLoose(Ammo ammo) => ammo.Parent?.Container?.TryCast<Grid>() != null;
#else
    private static bool IsLoose(Ammo ammo) => ammo.Parent?.Container is Grid;
#endif

    private static bool IsInside(Item item, Item ancestor)
    {
        var address = item.CurrentAddress;
        // BSG's InventoryEquipment loops back on itself as a root, so the walk is bounded.
        for (var depth = 0; address != null && depth < 32; depth++)
        {
            var parent = address.Container?.ParentItem;
            if (parent == null) return false;
#if SPT5
            if (Orbit.Helpers.Same.Ref(parent, ancestor)) return true;
#else
            if (ReferenceEquals(parent, ancestor)) return true;
#endif
            address = parent.CurrentAddress;
        }
        return false;
    }

    private static int CompareRoundsBestFirst(Ammo a, Ammo b)
    {
        var pen = b.PenetrationPower.CompareTo(a.PenetrationPower);
        return pen != 0 ? pen : b.StackObjectsCount.CompareTo(a.StackObjectsCount);
    }

#if SPT5
    private static string Describe(Item item)
        => item?.TryCast<Magazine>() is { } magazine ? $"{magazine.LocalizedName()} ({magazine.Count}/{magazine.MaxCount} rounds)"
        : item?.TryCast<Ammo>() is { } ammo ? $"{ammo.LocalizedName()} x{ammo.StackObjectsCount}"
        : item.LocalizedName();
#else
    private static string Describe(Item item) => item switch
    {
        Magazine magazine => $"{magazine.LocalizedName()} ({magazine.Count}/{magazine.MaxCount} rounds)",
        Ammo ammo => $"{ammo.LocalizedName()} x{ammo.StackObjectsCount}",
        _ => item.LocalizedName(),
    };
#endif

    #endregion
}
