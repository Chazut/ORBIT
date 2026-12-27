#if SPT5
using System.Collections.Generic;
using EFT.Interactive;

namespace Orbit.Systems;

// One queue per raid. Recheck unfilled and inactive objects plus new Init calls at the
// second pass. WaypointGatherer still owns instance deduplication and off-mesh retries.
internal sealed class LateContainerQueue
{
    private readonly Queue<LootableContainer> _pending = new();
    private List<LootableContainer> _retry;

    internal int Count => _pending.Count;

    internal void Remember(LootableContainer container) => _retry?.Add(container);

    internal void StartPass(bool rescan, bool observesInit)
    {
        if (rescan && _retry != null)
        {
            foreach (var container in _retry) _pending.Enqueue(container);
            _retry = null;
            return;
        }

        // Keep the original discovery path if native patch registration failed.
        if (!rescan && observesInit) _retry = new();
        foreach (var container in UnityEngine.Object.FindObjectsOfType<LootableContainer>(_retry != null))
            _pending.Enqueue(container);
    }

    internal LootableContainer Dequeue()
    {
        var container = _pending.Dequeue();
        if (container == null) return null;
        if (container.gameObject.activeInHierarchy) return container;
        Remember(container);
        return null;
    }
}
#endif
