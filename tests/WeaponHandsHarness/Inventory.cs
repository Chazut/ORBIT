using EFT;
using EFT.InventoryLogic;

namespace EFT.InventoryLogic
{
    public class Item
    {
        public int Width = 1, Height = 1;
        public ItemAddress Parent;
        public bool IsChildOf(Item ancestor)
        {
            for (var p = Parent?.Container.ParentItem; p != null; p = p.Parent?.Container?.ParentItem)
                if (p == ancestor) return true;
            return false;
        }
        public string LocalizedName() => GetType().Name;
    }
    public class CompoundItem : Item
    {
        public Grid[] Grids;
        public CompoundItem(int capacity = 0) => Grids = [new Grid(this, capacity)];
    }
    public class Ammo : Item
    {
        public bool IsUsed;
        public int StackObjectsCount = 1;
        public string Caliber;
    }
    public class Magazine : Item
    {
        public int Count;
        public int MaxCount = 20;
        public bool Compatible = true;
        public bool IsAmmoCompatible(Slot[] slots) => Compatible;
    }
    public class Weapon : Item
    {
        public enum EReloadMode { ExternalMagazine, InternalMagazine, ExternalMagazineWithInternalReloadSupport, OnlyBarrel }
        public EReloadMode ReloadMode;
        public string AmmoCaliber;
        public int ChamberAmmoCount;
        public bool IsUnderBarrelDeviceActive;
        public Slot[] Chambers = [new()];
        public Magazine Magazine = new();
        public Magazine GetCurrentMagazine() => Magazine;
        public Slot GetMagazineSlot() => new();
    }
    public class InventoryController : ItemController
    {
        public bool IsChangingWeapon;
        public Inventory Inventory;
        public int FailMove = -1, Moves;
        public bool FailExchange;
        public Action OnMove;
    }
    public interface IContainer
    {
        Item ParentItem { get; }
        bool TryFindLocationForItem(Item item, out ItemAddress address);
    }
    public class ItemAddress(IContainer container)
    {
        public IContainer Container => container;
    }
    public class Grid(Item owner, int capacity) : IContainer
    {
        public int Capacity => capacity;
        public Item ParentItem => owner;
        public List<Item> Items = new();
        public bool TryFindLocationForItem(Item item, out ItemAddress address)
        {
            address = new(this);
            return item.Width <= capacity && Items.Count < capacity;
        }
        public void Add(Item item)
        {
            (item.Parent?.Container as Grid)?.Items.Remove(item);
            item.Parent = new(this);
            Items.Add(item);
        }
    }
    public class Slot(Item owner = null) : IContainer
    {
        public Item ParentItem => owner;
        public bool TryFindLocationForItem(Item item, out ItemAddress address) {address = null;return false;}
        private Item held;
        public Item ContainedItem
        {
            get => held;
            set
            {
                if (held != null) held.Parent = null;
                held = value;
                if (value != null) held.Parent = new(this);
            }
        }
        public bool CanAccept(Ammo ammo) => true;
        public bool CheckCompatibility(Magazine magazine) => true;
    }
    public class InventoryEquipment : Item
    {
        private readonly Dictionary<EquipmentSlot, Slot> slots = new();
        public Slot Main => GetSlot(EquipmentSlot.FirstPrimaryWeapon);
        public Slot Second => GetSlot(EquipmentSlot.SecondPrimaryWeapon);
        public Slot Holster => GetSlot(EquipmentSlot.Holster);
        public Slot GetSlot(EquipmentSlot id) => slots.TryGetValue(id, out var slot) ? slot : slots[id] = new(this);
    }
    public record MoveResult(Item Item, Grid To)
    {
        public bool Succeeded => true;
        public MoveResult Value => this;
        public bool ItemsDestroyRequired => false;
    }
    public static class ItemManipulator
    {
        public static MoveResult Move(Item item, ItemAddress to, InventoryController ic, bool simulate)
            => new(item, (Grid)to.Container);
    }
}

namespace Orbit.Looting.WeaponSwap
{
    static class RigScorer
    {
        public static int UsedCells(Item container) => (container as CompoundItem)?.Grids[0].Items.Count ?? 0;
        public static int TotalCells(CompoundItem container) => container?.Grids[0].Capacity ?? 0;
    }
    public static partial class WeaponSwapper
    {
        internal static bool CanRestoreCarry(BotOwner bot) => !Orbit.Helpers.InventoryEvents.Any(bot.GetPlayer.InventoryController);
        internal static string EquipRefusal(BotOwner bot, Item candidate, Slot slot) => null;
        internal static Task<bool> SwapInPlaceAsync(BotOwner bot, Item candidate, Item current, string nick, CancellationToken ct)
        {
            if (bot.GetPlayer.InventoryController.FailExchange) return Task.FromResult(false);
            if (((CompoundItem)current).Grids[0].Items.Count > 0) throw new Exception("changed a loaded container");
            ((Slot)current.Parent.Container).ContainedItem = candidate;
            return Task.FromResult(true);
        }
        internal static Task<bool> RunGuardedTransactionAsync(BotOwner bot, MoveResult move, string phase, string nick, CancellationToken ct)
        {
            var ic = bot.GetPlayer.InventoryController;
            if (!move.To.ParentItem.IsChildOf(ic.Inventory.Equipment)) throw new Exception("external staging");
            if (++ic.Moves == ic.FailMove) return Task.FromResult(false);
            move.To.Add(move.Item);
            ic.OnMove?.Invoke();
            ct.ThrowIfCancellationRequested();
            return Task.FromResult(true);
        }
    }
}
