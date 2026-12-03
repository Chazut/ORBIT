using EFT;
using EFT.InventoryLogic;
using UnityEngine;

public interface IResult { bool Succeed { get; } }
public record LootResult(bool Succeed) : IResult;
public class NativeLootMind {public float HEAL_DELAY_SEC = 3; public int HOW_WORK_OVER_DEAD_BODY;public float DEADBODYWORK_INITIAL_DELAY=.1f,DEADBODYWORK_CHECK_ITEMS_DELAY=.1f; public float DEADBODYWORK_MOVE_ITEMS_DELAY = .1f, DEADBODYWORK_DROP_ITEMS_DELAY = .1f; }
public static class NativeLootRandom { public static float Range(float min, float max) => min; }
public enum EAiLootPointType { Item, Container }
public class AILootPointsCluster { }
public class NativeLootContainer { public NativeLootOwner ItemOwner = new(); }
public class NativeLootOwner { public Item RootItem; }
public class AILootPoint
{
    public int Id = 7, Disposed;
    public Vector3 Position;
    public EAiLootPointType Type;
    public Item SpawnedItem;
    public NativeLootContainer LootableContainer;
    public bool Empty() => SpawnedItem == null && LootableContainer?.ItemOwner.RootItem == null;
    public void DisposeSpawnedItem() { Disposed++; SpawnedItem = null; }
}
public partial class PatrolLootPointsData
{
    public void SetPoint(AILootPoint point) => _cachedLootPoint = point;
    public void BeginOperation(int state = 0) { _atPointNow = true; _lootingNow = true; _lootState = (EBotLootState)state; }
    public Task Pending => _moveItemTask;
    public bool AtPoint => _atPointNow;
    public bool Looting => _lootingNow;
    public int MoveIndex => _moveItemIndex;
    public void SetPending(Task<IResult> task) => _moveItemTask = task;
    public void SetState(int state) => _lootState = (EBotLootState)state;
}
namespace EFT.InventoryLogic
{
    public class Weapon : Item
    {
        public int ChamberAmmoCount = 1;
        public Magazine Magazine = new();
        public Magazine GetCurrentMagazine() => Magazine;
    }
    public class Magazine { public int Count = 29; }
    public partial class Item
    {
        public bool QuestItem, CanBePickedUp = true, Equip, RejectedEquipment, InInventory;
        public List<Item> Contents = new();
        public ItemTemplate Template=new();public ItemSize CalculateCellSize()=>new(){X=1,Y=1};public void GetAllAssembledItems(List<Item> result){result.AddRange(Contents);}
        public void GetAllAssembledItemsNonAlloc(List<Item> result) { result.Add(this); result.AddRange(Contents); }
    }
    public class CompoundItem : Item { }
    public enum EquipmentSlot { Backpack, FirstPrimaryWeapon, SecondPrimaryWeapon, Holster, TacticalVest, Pockets }
    public class Slot {public ItemAddress CreateItemAddress()=>new(); public Item ContainedItem = new CompoundItem(); }
    public class InventoryEquipment { public Slot Backpack = new(); public Dictionary<EquipmentSlot,Slot> Other=new(); public Slot GetSlot(EquipmentSlot slot) {if(slot==EquipmentSlot.Backpack)return Backpack;if(!Other.TryGetValue(slot,out var s))Other[slot]=s=new(){ContainedItem=null};return s;} }
    public class InventoryData { public InventoryEquipment Equipment = new(); }
    public class ItemAddress { }
    public class OperationResult { public bool Succeeded; public Item Item; }
    public class ItemController { public List<ItemEventArgs> ActiveEvents = new(); }
    public class InventoryController : ItemController
    { public ItemAddress FindSlotToPickUp(Item item)=>Space?new():null;
        public List<ItemEventArgs> Events => ActiveEvents;
        public IEnumerable<T> SelectEvents<T>() => Events.OfType<T>();
        public InventoryData Inventory = new();
        public int Transactions, Throws, Transfers;
        public bool Space = true, Delay, Fail, DropExisting;
        public TaskCompletionSource<IResult> Completion;
        public Item CurrentItem;
        public ItemEventArgs CurrentEvent;
        public ItemAddress FindEquipmentSlotToReplaceWithBetterItem(Item item, bool withoutPrimaryWeaponSlot, out Item itemToThrow)
        {
            itemToThrow = DropExisting || item.RejectedEquipment ? new Item() : null;
            return item.Equip && !item.RejectedEquipment ? new ItemAddress() : null;
        }
        public void ThrowItem(Item item) => Throws++;
        public Task<IResult> TryRunNetworkTransaction(OperationResult op)
        {
            Transactions++; CurrentItem = op.Item;
            Completion = new();
            Events.Add(CurrentEvent = new ItemEventArgs { Item = op.Item });
            if (!Delay) Complete();
            return Completion.Task;
        }
        public void Complete()
        {
            if (!Fail) { Transfers++; CurrentItem.InInventory = true; }
            Events.Remove(CurrentEvent);
            Completion.SetResult(new LootResult(!Fail));
        }
    }
    public static class ItemManipulator
    {
        public enum EMoveItemOrder { Apply, PickUp }
        public static OperationResult QuickFindAppropriatePlace(Item item, InventoryController inventory, List<CompoundItem> containers, EMoveItemOrder order, bool simulate)
            => new() { Item = item, Succeeded = inventory.Space && containers.Count > 0 && !item.InInventory };
        public static OperationResult Move(Item item, ItemAddress address, InventoryController inventory, bool simulate)
            => new() { Item = item, Succeeded = !item.InInventory };
    }
}

namespace Orbit.Systems { internal static class OperationInteraction { internal static readonly HashSet<EFT.Interactive.Door> Held = new(); internal static bool IsOwned(EFT.Interactive.Door door) => Held.Contains(door); } }
