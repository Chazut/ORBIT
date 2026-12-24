using EFT.InventoryLogic.Operations;
using Il2CppInterop.Runtime.InteropTypes;

namespace Comfort.Common
{
    public delegate void Callback(Answer result);
    public record Answer(bool Succeed);
}

namespace Diz.LanguageExtensions
{
    internal static class Completion
    {
        public static void Succeed(this Comfort.Common.Callback done) => done(new(true));
    }
}

namespace EFT.InventoryLogic
{
    public class ContainerCollectionView { }
    public class ItemController { public Item RootItem; }
    public class InventoryController : ItemController { }
    public class CorpseItemController : ItemController
    {
        public ContainerCollectionView _containerCollectionView;
        public void InProcess(ItemController executor, Item item, ItemAddress to, bool succeed,
            IInventoryOperation operation, Comfort.Common.Callback callback) => throw new InvalidOperationException();
    }

    public class Item { public ItemAddress CurrentAddress; }
    public class InventoryEquipment : Item { }
    public class ItemAddress { public Slot Container; }
    public class Slot
    {
        public Item ParentItem, ContainedItem;
        public ItemAddress CreateItemAddress() => new() { Container = this };
        public class SlotNotEmptyError { }
        public record Result(object Error);
        public Result Add(Item item, bool simulate, bool ignoreMalfunction = false)
        {
            if (ContainedItem != null) return new(new SlotNotEmptyError());
            if (!simulate) ContainedItem = item;
            return new Result((object)null);
        }
    }

    public class SwapResult : Il2CppObjectBase
    {
        private static int _next;
        public SwapResult() => Pointer = ++_next;
        public Item Item, Item2;
        public ItemAddress To, To2;
    }

    public class RemoveSuboperation : IInventoryOperation, ISubOperation
    {
        public IInventoryOperation BaseInventoryOperation { get; }
        public RemoveSuboperation(Item item, ItemAddress address, SwapOperation swap) => BaseInventoryOperation = swap;
    }
}

namespace EFT.InventoryLogic.Operations
{
    public interface IInventoryOperation { }
    public interface ISubOperation { IInventoryOperation BaseInventoryOperation { get; } }
    public class SwapOperation : IInventoryOperation { public SwapResult _simulatedResult; }
}
