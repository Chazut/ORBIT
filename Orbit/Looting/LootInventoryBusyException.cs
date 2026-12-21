using System;

namespace Orbit.Looting;

internal sealed class LootInventoryBusyException : Exception
{
    internal LootInventoryBusyException(string reason = "inventory-pending") : base(reason) { }
}
