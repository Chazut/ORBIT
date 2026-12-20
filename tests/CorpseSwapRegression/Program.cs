using System.Reflection;
using System.Runtime.CompilerServices;
using EFT.InventoryLogic;
using EFT.InventoryLogic.Operations;
using Orbit.Looting;

// Real client types. Set up only the references present after SwapOperation.Execute()
// so the test needs neither a Unity scene nor a running inventory backend.
static T Empty<T>() => (T)RuntimeHelpers.GetUninitializedObject(typeof(T));
static void Set<T>(T target, string name, object value) =>
    typeof(T).GetField(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance).SetValue(target, value);

static Slot EquipmentSlot(ItemController owner, Item item)
{
    var slot = Empty<Slot>();
    var gear = Empty<InventoryEquipment>();
    Set(owner, "_rootItem", gear);
    Set(slot, "<ParentItem>k__BackingField", gear);
    slot.ContainedItem = item;
    item.CurrentAddress = slot.CreateItemAddress();
    return slot;
}

int checks = 0;
void Check(bool passes, string context)
{
    if (!passes) throw new Exception(context);
    checks++;
}

var corpse = Empty<CorpseItemController>();
corpse._containerCollectionView = Empty<ContainerCollectionView>();
var controller = Empty<InventoryController>();
var taken = Empty<Item>();
var left = Empty<Item>();
var source = EquipmentSlot(controller, taken);
var destination = EquipmentSlot(corpse, left);
var swap = Empty<SwapResult>();
Set(swap, nameof(SwapResult.Item), taken);
Set(swap, nameof(SwapResult.Item2), left);
Set(swap, nameof(SwapResult.To), source.CreateItemAddress());
Set(swap, nameof(SwapResult.To2), destination.CreateItemAddress());
var operation = Empty<SwapOperation>();
operation._simulatedResult = swap;
var incoming = new RemoveSuboperation(left, swap.To2, operation);
var completed = 0;
bool Native(bool success = true) => CorpseSwapPatch.Prefix(corpse, controller, left, swap.To2, success, incoming, answer =>
{
    Check(answer.Succeed, "Callback failed");
    completed++;
});

var target = typeof(CorpseSwapPatch).GetMethod("GetTargetMethod", BindingFlags.NonPublic | BindingFlags.Instance);
var patched = (MethodBase)target.Invoke(Empty<CorpseSwapPatch>(), null);
Check(patched.DeclaringType == typeof(CorpseItemController)
    && patched.GetParameters().Select(p => p.ParameterType)
        .SequenceEqual(typeof(CorpseSwapPatch).GetMethod("Prefix").GetParameters().Skip(1).Select(p => p.ParameterType)),
    "Corpse InProcess signature changed");
Check(destination.Add(left, simulate: false).Error is Slot.SlotNotEmptyError, "Native repeat must fail");
Check(Native(), "Unrelated swap was intercepted");
CorpseSwapPatch.Track(swap, controller);
Check(!Native(), "Should skip repeated deposit after successful ORBIT swap");
Check(completed == 1, "Completion callback must fire once");
Check(ReferenceEquals(destination.ContainedItem, left) && ReferenceEquals(source.ContainedItem, taken), "Equipment changed");
corpse._containerCollectionView = null;
Check(Native(), "Body without a view must run normally");
corpse._containerCollectionView = Empty<ContainerCollectionView>();
var otherBody = Empty<CorpseItemController>();
otherBody._containerCollectionView = Empty<ContainerCollectionView>();
Check(Native(false), "A failed operation was intercepted");
Check(CorpseSwapPatch.Prefix(corpse, controller, left, swap.To2, true, operation, _ => completed++), "Parent operation was intercepted");
Check(CorpseSwapPatch.Prefix(corpse, controller, left, swap.To2, true, incoming, null), "No callback available");
Check(CorpseSwapPatch.Prefix(corpse, Empty<InventoryController>(), left, swap.To2, true, incoming, _ => completed++), "Wrong executor");
Check(CorpseSwapPatch.Prefix(otherBody, controller, left, swap.To2, true, incoming, _ => completed++), "Wrong body");
Check(CorpseSwapPatch.Prefix(corpse, controller, Empty<Item>(), swap.To2, true, incoming, _ => completed++), "Wrong item");
Check(CorpseSwapPatch.Prefix(corpse, controller, left, swap.To, true, incoming, _ => completed++), "Wrong address");
destination.ContainedItem = null;
Check(Native(), "Missing deposit must still run");
destination.ContainedItem = Empty<Item>();
Check(Native(), "Real slot conflict must still run");
destination.ContainedItem = left;
left.CurrentAddress = null;
Check(Native(), "Broken return address");
left.CurrentAddress = destination.CreateItemAddress();
source.ContainedItem = null;
Check(Native(), "Missing pickup");
source.ContainedItem = taken;
taken.CurrentAddress = destination.CreateItemAddress();
Check(Native(), "Pickup moved elsewhere");
Check(completed == 1, "Callback also fired on a native branch");
Console.WriteLine($"Corpse swap regression passed ({checks} checks)");
