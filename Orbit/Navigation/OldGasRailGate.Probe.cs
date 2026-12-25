#if SPT5
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using EFT.Interactive;
using Orbit.Helpers;
using UnityEngine;
using UnityEngine.AI;

namespace Orbit.Navigation;

internal sealed partial class OldGasRailGate
{
    // SPT 5.0 diagnostic (2026-12-08): the steer through the middle is refused by a gate-shaped collider
    // (Outside_Door_Metal_20_R_210-100_COLLIDER, 0.2 x 2.1 x 1.0 m on the threshold) that is not under the Door while
    // the door reads Open at 130. Once per raid, the first time the gate is open, list every collider in the doorway.
    private void ProbeDoorway()
    {
        _probed = true;
        try
        {
            var found = new Il2CppReferenceArray<Collider>(32);
            int count = Physics.OverlapBoxNonAlloc(Threshold + Vector3.up * 1.1f, new Vector3(.6f, 1.2f, .8f), found,
                Quaternion.identity, ~0, QueryTriggerInteraction.Collide);
            var dc = Door.Collider;
            Log.Info($"RAIL GATE PROBE: door={Path(Door.transform)} state={Door.DoorState} rot={Door.transform.rotation.eulerAngles}"
                + $" collider={(dc != null ? dc.name + " bounds=" + dc.bounds.center + "/" + dc.bounds.size + " enabled=" + dc.enabled : "none")} hits={count}");
            for (int i = 0; i < count && i < found.Length; i++)
            {
                var c = found[i];
                if (c == null) continue;
                Log.Info($"RAIL GATE PROBE: {Path(c.transform)} layer={LayerMask.LayerToName(c.gameObject.layer)} trigger={c.isTrigger}"
                    + $" active={c.gameObject.activeInHierarchy} enabled={c.enabled} leaf={Leaf(c)} bounds={c.bounds.center}/{c.bounds.size}");
            }
        }
        catch (System.Exception e)
        {
            Log.Info($"RAIL GATE PROBE failed: {e.Message}");
        }
    }

    private static string Path(Transform t)
    {
        var path = t.name;
        for (int depth = 0; depth < 6 && t.parent != null; depth++)
        {
            t = t.parent;
            path = t.name + "/" + path;
        }
        return path;
    }
}
#endif
