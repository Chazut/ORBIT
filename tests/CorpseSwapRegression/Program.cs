using EFT.InventoryLogic;
using EFT.InventoryLogic.Operations;
using Orbit.Looting;

static Slot EquipmentSlot(ItemController owner, Item item)
{
    var slot = new Slot();
    var gear = new InventoryEquipment();
    owner.RootItem = gear;
    slot.ParentItem = gear;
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

var corpse = new CorpseItemController();
corpse._containerCollectionView = new ContainerCollectionView();
var controller = new InventoryController();
var taken = new Item();
var left = new Item();
var source = EquipmentSlot(controller, taken);
var destination = EquipmentSlot(corpse, left);
var swap = new SwapResult();
swap.Item = taken;
swap.Item2 = left;
swap.To = source.CreateItemAddress();
swap.To2 = destination.CreateItemAddress();
var operation = new SwapOperation();
operation._simulatedResult = swap;
var incoming = new RemoveSuboperation(left, swap.To2, operation);
var completed = 0;
bool Native(bool success = true) => CorpseSwapPatch.Prefix(corpse, controller, left, swap.To2, success, incoming, answer =>
{
    Check(answer.Succeed, "Callback failed");
    completed++;
});

// Inspect the actual client signature and Harmony binding. Its native inventory
// calls need an active IL2CPP runtime, so exercise the real prefix on doubles below.
var patched = new CorpseSwapPatch().TargetForTests();
using var module = Mono.Cecil.ModuleDefinition.ReadModule(OrbitTestPaths.Spt("BepInEx/interop/Assembly-CSharp.dll"));
var method = module.GetType(patched.DeclaringType.FullName).Methods.Single(m => m.Name == patched.Name && m.IsPublic && !m.IsStatic);
var prefixParameters = typeof(CorpseSwapPatch).GetMethod("Prefix").GetParameters().Skip(1).ToArray();
Check(method.ReturnType.FullName == typeof(void).FullName
    && method.Parameters.Select(p => p.ParameterType.FullName).SequenceEqual(prefixParameters.Select(p => p.ParameterType.FullName))
    && method.Parameters.Select(p => p.Name).SequenceEqual(prefixParameters.Select(p => p.Name)),
    "SPT 5 CorpseItemController.InProcess binding changed");
Check(patched.DeclaringType == typeof(CorpseItemController)
    && patched.GetParameters().Select(p => p.ParameterType)
        .SequenceEqual(typeof(CorpseSwapPatch).GetMethod("Prefix").GetParameters().Skip(1).Select(p => p.ParameterType)),
    "Corpse InProcess signature changed");
Check(destination.Add(left, simulate: false).Error is Slot.SlotNotEmptyError, "The simulated slot must reject a repeated deposit");
Check(Native(), "Unrelated swap was intercepted");
CorpseSwapPatch.Track(swap, controller);
Check(!Native(), "Should skip repeated deposit after successful ORBIT swap");
Check(completed == 1, "Completion callback must fire once");
Check(ReferenceEquals(destination.ContainedItem, left) && ReferenceEquals(source.ContainedItem, taken), "Equipment changed");
corpse._containerCollectionView = null;
Check(Native(), "Body without a view must run normally");
corpse._containerCollectionView = new ContainerCollectionView();
var otherBody = new CorpseItemController();
otherBody._containerCollectionView = new ContainerCollectionView();
Check(Native(false), "A failed operation was intercepted");
Check(CorpseSwapPatch.Prefix(corpse, controller, left, swap.To2, true, operation, _ => completed++), "Parent operation was intercepted");
Check(CorpseSwapPatch.Prefix(corpse, controller, left, swap.To2, true, incoming, null), "No callback available");
Check(CorpseSwapPatch.Prefix(corpse, new InventoryController(), left, swap.To2, true, incoming, _ => completed++), "Wrong executor");
Check(CorpseSwapPatch.Prefix(otherBody, controller, left, swap.To2, true, incoming, _ => completed++), "Wrong body");
Check(CorpseSwapPatch.Prefix(corpse, controller, new Item(), swap.To2, true, incoming, _ => completed++), "Wrong item");
Check(CorpseSwapPatch.Prefix(corpse, controller, left, swap.To, true, incoming, _ => completed++), "Wrong address");
destination.ContainedItem = null;
Check(Native(), "Missing deposit must still run");
destination.ContainedItem = new Item();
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
taken.CurrentAddress = source.CreateItemAddress();
var alias = new SwapResult { Item = taken, Item2 = left, To = swap.To, To2 = swap.To2 };
operation._simulatedResult = alias;
Check(Native(), "Unrelated swap with identical items and addresses");
alias.Pointer = swap.Pointer;
Check(!Native() && completed == 2, "Replacement wrapper lost the same native swap");
CorpseSwapPatch.Finished(swap);
Check(Native(), "A finished swap was intercepted");
CorpseSwapPatch.Track(swap, controller);
CorpseSwapPatch.Reset();
Check(Native(), "A swap survived raid cleanup");
Console.WriteLine($"Corpse swap regression passed ({checks} checks, real SPT 5 signature and production prefix, inventory doubles)");
