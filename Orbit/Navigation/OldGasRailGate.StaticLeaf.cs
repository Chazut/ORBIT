#if SPT5
using System.Collections.Generic;
using Orbit.Helpers;
using UnityEngine;

namespace Orbit.Navigation;

internal sealed partial class OldGasRailGate
{
    // SPT 5.0 (game 1.3.5): the gate's prefab carries a second, static copy of the shut leaf beside the leaf that swings:
    // Outside_Door_Metal_20_R_210-100_COLLIDER and ..._BALLISTIC_metalthin, siblings of the Door's own object, 0.2 x 2.1 x
    // 1.0 m on the threshold (RAIL GATE PROBE, Customs 2026-12-08). It never moves, so the open gate stays shut in its
    // middle for everyone: only the hinge gap is left, where bots jam. While the gate is open those two are turned off;
    // they are turned back on when it shuts. Checked once a second with the rest of the gate.
    private List<Collider> _staticLeaf;
    private bool _staticLeafOff;

    private void SyncStaticLeaf()
    {
        bool open = Open;
        if (open == _staticLeafOff) return;
        _staticLeaf ??= FindStaticLeaf();
        foreach (var c in _staticLeaf)
        {
            if (c != null) c.enabled = !open;
        }
        _staticLeafOff = open;
        if (_staticLeaf.Count > 0)
            Log.Info($"RAIL GATE: static shut-leaf colliders {(open ? "off (gate open)" : "on (gate shut)")} count={_staticLeaf.Count}");
    }

    private List<Collider> FindStaticLeaf()
    {
        var list = new List<Collider>();
        try
        {
            var leaf = Door.transform;
            var parent = leaf.parent;
            if (parent == null) return list;
            for (int i = 0; i < parent.childCount; i++)
            {
                var child = parent.GetChild(i);
                if (child == null || Same.Ref(child, leaf)) continue;
                var name = child.name;
                if (!name.EndsWith("_COLLIDER") && !name.Contains("_BALLISTIC")) continue;
                var c = child.GetComponent<Collider>();
                if (c == null || c.isTrigger) continue;
                var b = c.bounds;
                var flat = b.center - Threshold;
                flat.y = 0f;
                // only the shut leaf's shape on the threshold: thin, door-high, about a door wide
                if (flat.magnitude > .5f || b.size.y < 1.5f || b.size.y > 2.6f || Mathf.Max(b.size.x, b.size.z) > 1.4f) continue;
                list.Add(c);
            }
        }
        catch (System.Exception e)
        {
            Log.Warning($"RAIL GATE: static shut-leaf lookup failed: {e.Message}");
        }
        return list;
    }
}
#endif
