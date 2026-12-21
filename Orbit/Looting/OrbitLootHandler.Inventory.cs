using System;
using System.Threading;
using System.Threading.Tasks;
using EFT.InventoryLogic;
using Orbit.Helpers;
using UnityEngine;

namespace Orbit.Looting;

public partial class OrbitLootHandler
{
    internal void CheckInventoryForSession(CancellationToken ct)
    {
        if (OwnsSession(ct) && LootTaskRunning) EnsureInventoryAvailable(ct);
    }

    private string InventoryBusyReason()
    {
        var inventory = _player.InventoryController;
        if (inventory.IsInventoryBlocked()) return "inventory-blocked";
        return InventoryEvents.Any(inventory) ? "active-item-event" : null;
    }

    internal void EnsureInventoryAvailable(CancellationToken ct)
    {
        CheckSession(ct);
        var reason = InventoryBusyReason();
        if (reason == null) return;
        NeedsAwakeInventory |= DormantMode;
        ReportInventoryFailure(ct, true);
        throw new LootInventoryBusyException(reason);
    }

    // A draw can begin during the reveal delay. Keep the current queue entry and
    // its pickup roll. Never keep a simulated operation across an inventory change.
    private async ValueTask<bool> ReadyForCorpseTransferAsync(Item item, CancellationToken ct, bool optionalRig = false)
    {
        if (DormantMode) return true; // Keep the existing wake and retry path.
        var reason = InventoryBusyReason();
        if (reason == null) return true;

        var inventory = _player.InventoryController;
        var corpse = CurrentTarget;
        float deadline = Time.realtimeSinceStartup + 2.5f;
        if (Log.DebugEnabled)
            Log.Debug($"LOOT WAIT: {Nick} target={corpse.name} reason={reason} rig={optionalRig}");
        do
        {
            await Task.Delay(50, ct);
            CheckSession(ct);
            LootActorGuard.RequireOrbitOwned(_bot, ct);
            if (!ReferenceEquals(CurrentTarget, corpse) || !ReferenceEquals(_player.InventoryController, inventory)
                || _bot.Memory?.HaveEnemy == true || _bot.Memory?.IsUnderFire == true)
                throw new OperationCanceledException(ct);
            if (item.CurrentAddress == null || _currentSourceRoot == null || !item.IsChildOf(_currentSourceRoot)) return false;
            reason = InventoryBusyReason();
            if (reason == null) return true;
        }
        while (Time.realtimeSinceStartup < deadline);

        // A rig upgrade is optional. No carry has moved yet, so leave both rigs
        // untouched instead of restarting the whole search for the same upgrade.
        if (!optionalRig) throw new LootInventoryBusyException(reason);
        if (Log.DebugEnabled)
            Log.Debug($"LOOT SKIP: {Nick} target={corpse.name} reason={reason} rig upgrade deferred");
        return false;
    }
}
