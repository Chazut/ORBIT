using System;
using System.Collections.Generic;

namespace Orbit.Systems;

// Only a transfer from an assigned room waypoint counts. A missing item could
// have been taken by someone else, and opening a container proves no transfer.
internal sealed class MarkedRoomProgress
{
    [Flags]
    internal enum Evidence
    {
        None = 0, Taken = 1, NoPlacement = 2, Blocked = 4, NoRoute = 8,
        NoTransfer = 16, Failed = 32, Ineligible = 64
    }

    private readonly Dictionary<int, Evidence> _observations = new();
    private bool tookLoot;
    private int partialRooms;
    private string lastPartial;

    internal void Record(int point, Evidence evidence)
    {
        tookLoot |= (evidence & Evidence.Taken) != 0;
        _observations[point] = At(point) | evidence;
    }

    internal Evidence At(int point) => _observations.TryGetValue(point, out var value) ? value : Evidence.None;

    internal void Transfer(int point, bool taken, bool noPlacement, bool blocked, bool failed)
    {
        var outcome = taken ? Evidence.Taken : Evidence.NoTransfer;
        if (noPlacement) outcome |= Evidence.NoPlacement;
        if (blocked) outcome |= Evidence.Blocked;
        if (failed) outcome |= Evidence.Failed;
        Record(point, outcome);
    }

    internal static string Remainder(int count) =>
        count == 1 ? "1 loot point remaining" : $"{count} loot points remaining";

    internal string Incomplete(string reason)
    {
        if (!tookLoot) return null;
        partialRooms++;
        return lastPartial = "partial: " + reason;
    }

    internal string Summary(int skipped) => partialRooms == 0 ? null
        : partialRooms == 1 && skipped == 0 ? lastPartial
        : $"partial: {partialRooms} partially looted, {skipped} skipped";

    internal void NextRoom()
    {
        tookLoot = false;
        _observations.Clear();
    }
}
