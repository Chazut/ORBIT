using EFT.InventoryLogic;

namespace Orbit.Helpers;

/// <summary>
/// Allocation-free reads of an inventory controller's active operations (<see cref="ItemController.ActiveEvents"/>).
/// </summary>
/// <remarks>
/// EFT's <c>ItemController.SelectEvents&lt;T&gt;()</c> is a LINQ query (<c>OfType</c> + <c>Where</c> + closure) that allocates
/// several objects per call even when no operation is active. Per-frame bot checks called it about 2,200 times per second
/// (SPT-Profiler allocation capture, 2026-11-23: 12-18 MB per 30 s). These helpers walk the list directly and skip null entries,
/// as <c>OfType</c> does.
/// </remarks>
internal static class InventoryEvents
{
    /// <summary>Returns whether the controller has at least one active operation.</summary>
    internal static bool Any(ItemController controller)
    {
        var events = controller.ActiveEvents;
        for (var i = 0; i < events.Count; i++)
            if (events[i] != null) return true;
        return false;
    }

    /// <summary>Counts the controller's active operations and returns the first one, or null when there is none.</summary>
    internal static int Count(ItemController controller, out ItemEventArgs first)
    {
        first = null;
        var count = 0;
        var events = controller.ActiveEvents;
        for (var i = 0; i < events.Count; i++)
        {
            var activeEvent = events[i];
            if (activeEvent == null) continue;
            first ??= activeEvent;
            count++;
        }
        return count;
    }
}
