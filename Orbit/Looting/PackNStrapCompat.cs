using BepInEx.Bootstrap;
using Comfort.Common;
using EFT;
using EFT.InventoryLogic;
using Orbit.Helpers;

namespace Orbit.Looting;

internal static class PackNStrapCompat
{
    private const string PluginId = "com.wtt.packnstrap";

    // The optional mod equips its searchable belt in ArmBand. Inspect the existing item type
    // rather than resolving optional types by scanning all loaded assemblies.
    internal static Item CorpseBelt(InventoryEquipment equipment)
    {
        if (!Chainloader.PluginInfos.ContainsKey(PluginId)) return null;
        var item = equipment?.GetSlot(EquipmentSlot.ArmBand)?.ContainedItem;
#if SPT5
        if (item?.TryCast<CompoundItem>() == null) return null;
#else
        if (item is not CompoundItem) return null;
#endif
        for (var type = item.GetType(); type != null; type = type.BaseType)
            if (type.FullName == "PackNStrap.Core.Items.CustomBeltItemClass") return item;
        return null;
    }

    internal static bool CanSearchBelt(CorpseItemController owner)
    {
        if (ServerConfig.Loot.LootPlayerBeltContents) return true;
        // The raid keeps this lookup after death, including players on a Fika host.
        var id = owner?.KilledProfileID;
#if SPT5
        return !string.IsNullOrEmpty(id) && Singleton<GameWorld>.Instance?.GetEverExistedPlayerByProfileId(id)?.IsAI == true;
#else
        return !string.IsNullOrEmpty(id) && Singleton<GameWorld>.Instance?.GetEverExistedPlayerByID(id)?.IsAI == true;
#endif
    }

    internal static Item ProtectedBelt(Item root)
    {
#if SPT5
        if (root?.TryCast<InventoryEquipment>() is not { } equipment) return null;
#else
        if (root is not InventoryEquipment equipment) return null;
#endif
        var belt = CorpseBelt(equipment);
#if SPT5
        return belt != null && !CanSearchBelt(equipment.Owner?.TryCast<CorpseItemController>()) ? belt : null;
#else
        return belt != null && !CanSearchBelt(equipment.Owner as CorpseItemController) ? belt : null;
#endif
    }

    // A co-op player can move a queued item into the belt during the bot's search delay.
    internal static bool TakesProtectedItem(IOperationResult operation)
    {
        if (!Chainloader.PluginInfos.ContainsKey(PluginId)) return false;
#if SPT5
        if (operation?.TryCast<SwapResult>() is { } swap) return IsProtected(swap.Item) || IsProtected(swap.Item2);
        return operation?.TryCast<IItemOperationResult>() is { } pickup && IsProtected(pickup.Item);
#else
        if (operation is SwapResult swap) return IsProtected(swap.Item) || IsProtected(swap.Item2);
        return operation is IItemOperationResult pickup && IsProtected(pickup.Item);
#endif
    }

    internal static bool IsProtected(Item item)
    {
#if SPT5
        if (item?.Owner?.TryCast<CorpseItemController>() is not { } owner || owner.RootItem?.TryCast<InventoryEquipment>() is not { } equipment)
#else
        if (item?.Owner is not CorpseItemController owner || owner.RootItem is not InventoryEquipment equipment)
#endif
            return false;
        var belt = equipment.GetSlot(EquipmentSlot.ArmBand)?.ContainedItem;
#if SPT5
        if (belt == null || !(Orbit.Helpers.Same.Ref(item, belt) || item.IsChildOf(belt))) return false;
        return CorpseBelt(equipment) != null && (Orbit.Helpers.Same.Ref(item, belt) || !CanSearchBelt(owner));
#else
        if (belt == null || !(ReferenceEquals(item, belt) || item.IsChildOf(belt))) return false;
        return CorpseBelt(equipment) != null && (ReferenceEquals(item, belt) || !CanSearchBelt(owner));
#endif
    }
}
