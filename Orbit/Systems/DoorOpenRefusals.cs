using System.Collections.Generic;
using UnityEngine;

namespace Orbit.Systems;

// A rejected open belongs to this approach and this bot. Other bots can use the door immediately.
internal sealed class DoorOpenRefusals
{
    private readonly Dictionary<int, (Vector3 Position, float Until)> _entries = new();

    internal bool Contains(int agent, Vector3 position, float now)
    {
        if (!_entries.TryGetValue(agent, out var entry)) return false;
        if (now < entry.Until && (entry.Position - position).sqrMagnitude < 1f) return true;
        _entries.Remove(agent);
        return false;
    }

    internal void Record(int agent, Vector3 position, float now)
        => _entries[agent] = (position, now + 1f);
}
