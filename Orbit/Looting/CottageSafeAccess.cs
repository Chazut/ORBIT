using System;
using System.Threading;
using System.Threading.Tasks;
using EFT.Interactive;
using Orbit.Entities;
using Orbit.Navigation;

namespace Orbit.Looting;

internal static class CottageSafeAccess
{
    internal static bool Matches(Door entry, LootableContainer safe) =>
        entry != null && entry.Id == "door_Shoreline_Middle_00018" && safe != null
        && safe.Id == "Lootable_00004" && safe.KeyId == "5a0f068686f7745b0d4ea242";

    internal static bool AtAssignedSafe(Agent actor, Waypoint point)
    {
        if (actor.UnlockedRooms is not { Count: > 0 } jobs || point?.Target is not LootableContainer safe)
            return false;
        var job = jobs.Peek();
        var order = actor.Objective;
        if (job.Current != point || order.Location != point || order.RoomLootTarget != point
            || !Matches(job.Door, safe)) return false;
        var feet = actor.Position;
        // If the map exposes only recorded door access, use the physical floor and reach.
        // The session still checks structural occlusion before each interaction.
        var offset = LootVisibility.ItemPosition(safe) - feet;
        return (order.RoomLootStand?.Invoke(feet) ?? System.Math.Abs(offset.y) <= LootProximity.MaxHeight)
            && offset.sqrMagnitude <= LootProximity.NavSnapRadius * LootProximity.NavSnapRadius;
    }

    // Both EFT operations can finish several frames after the request. Read the actual
    // state before issuing the next operation or allowing access to the inventory.
    internal static async Task<bool> OpenAsync(LootableContainer safe, Action unlock, Action open,
        Action checkAccess, CancellationToken token)
    {
        bool requestedUnlock = false, requestedOpen = false;
        for (int elapsed = 0; elapsed <= 6000; elapsed += 100)
        {
            token.ThrowIfCancellationRequested();
            checkAccess();
            switch (safe.DoorState)
            {
                case EDoorState.Open:
                    return true;
                case EDoorState.Locked when !requestedUnlock && !requestedOpen:
                    requestedUnlock = true;
                    unlock();
                    break;
                case EDoorState.Shut when !requestedOpen:
                    requestedOpen = true;
                    open();
                    break;
            }
            if (elapsed < 6000) await Task.Delay(100, token);
        }
        return false;
    }
}
