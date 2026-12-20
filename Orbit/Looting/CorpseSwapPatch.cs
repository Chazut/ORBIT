using System.Reflection;
using System.Runtime.CompilerServices;
using Comfort.Common;
using Diz.LanguageExtensions;
using EFT.InventoryLogic;
using EFT.InventoryLogic.Operations;
using SPT.Reflection.Patching;

namespace Orbit.Looting;

internal sealed class CorpseSwapPatch : ModulePatch
{
    // The operation may finish after the looter has yielded or timed out. Follow the
    // exact operation result without retaining items, corpses or bots across raids.
    private static readonly ConditionalWeakTable<SwapResult, ItemController> Swaps = new();

    internal static void Track(SwapResult result, ItemController executor)
    {
        if (result.To2?.Container is Slot { ParentItem: InventoryEquipment } && result.To?.Container is Slot)
            Swaps.Add(result, executor);
    }

    protected override MethodBase GetTargetMethod() =>
        typeof(CorpseItemController).GetMethod(nameof(CorpseItemController.InProcess),
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly);

    [PatchPrefix]
    public static bool Prefix(CorpseItemController __instance, ItemController executor, Item item,
        ItemAddress to, bool succeed, IInventoryOperation operation, Callback callback)
    {
        // SwapOperation.ExecuteInternal has already moved both items when it calls
        // InProcess. A corpse with a view then tries Add again on its equipment slot.
        if (!succeed || callback == null || __instance._containerCollectionView == null
            || operation is not ISubOperation { BaseInventoryOperation: SwapOperation swap }
            || swap._simulatedResult is not { } result || !Swaps.TryGetValue(result, out var owner)
            || !ReferenceEquals(owner, executor) || !ReferenceEquals(item, result.Item2)
            || !ReferenceEquals(to, result.To2) || !Equipped(__instance, to, item)
            || !Equipped(executor, result.To, result.Item))
            return true;

        // Same completion as ItemController.InProcess. EFT still owns the
        // transaction, its final events and any subsequent rollback.
        callback.Succeed();
        return false;
    }

    private static bool Equipped(ItemController owner, ItemAddress address, Item item) =>
        address?.Container is Slot slot && ReferenceEquals(slot.ParentItem, owner.RootItem)
        && ReferenceEquals(slot.ContainedItem, item) && ReferenceEquals(item?.CurrentAddress?.Container, slot);
}
