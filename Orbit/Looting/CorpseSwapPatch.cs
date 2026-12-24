using System.Reflection;
using System.Collections.Concurrent;
using Orbit.Helpers;
using Comfort.Common;
using Diz.LanguageExtensions;
using EFT.InventoryLogic;
using EFT.InventoryLogic.Operations;
using SPTushonka.Reflection.Patching;

namespace Orbit.Looting;

internal sealed class CorpseSwapPatch : ModulePatch
{
    // A different managed wrapper may deliver the callback on SPT 5. Keep the
    // native swap alive until EFT finishes, including after an ORBIT timeout.
    private static readonly ConcurrentDictionary<nint, (SwapResult Result, ItemController Owner)> Swaps = new();

    internal static void Reset() => Swaps.Clear();

    internal static void Track(SwapResult result, ItemController executor)
    {
        if (result.To2?.Container?.TryCast<Slot>()?.ParentItem?.TryCast<InventoryEquipment>() != null
            && result.To?.Container?.TryCast<Slot>() != null)
            Swaps[result.Pointer] = (result, executor);
    }

    internal static void Finished(SwapResult result) => Swaps.TryRemove(result.Pointer, out _);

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
            || (operation as ISubOperation)?.BaseInventoryOperation?.TryCast<SwapOperation>() is not { } swap
            || swap._simulatedResult is not { } result || !Swaps.TryGetValue(result.Pointer, out var pending)
            || !Same.Ref(pending.Owner, executor) || !Same.Ref(item, result.Item2)
            || !Same.Ref(to, result.To2) || !Equipped(__instance, to, item)
            || !Equipped(executor, result.To, result.Item))
            return true;

        // Same completion as ItemController.InProcess. EFT still owns the
        // transaction, its final events and any subsequent rollback.
        callback.Succeed();
        return false;
    }

    private static bool Equipped(ItemController owner, ItemAddress address, Item item) =>
        address?.Container?.TryCast<Slot>() is { } slot && Same.Ref(slot.ParentItem, owner.RootItem)
        && Same.Ref(slot.ContainedItem, item) && Same.Ref(item?.CurrentAddress?.Container, slot);
}
