#if SPT5
using System.Collections.Generic;
using EFT.Interactive;
using Orbit.Helpers;
using UnityEngine;

namespace Orbit.Systems;

// The Customs shootable prefabs have two copies of the leaf. The real Door swings,
// but separate collision and ballistic meshes stay across the opening. Only hide
// the duplicate when the door is fully open, never when the lock is shot.
internal sealed class ShootableDoorLeaf
{
    private readonly string _doorId;
    private readonly List<Collider> _duplicates = new(2);
    private bool _cleared;

    private ShootableDoorLeaf(string id) => _doorId = id;

    internal static ShootableDoorLeaf Find(Door door)
    {
        string model;
        Vector3 centre;
        switch (door.Id)
        {
            case "door_custom_AZS_old_00003":
                model = "Outside_Door_Metal_20_R_210-100";
                centre = new Vector3(285.435f, 4.9f, -172.05f);
                break;
            case "door_custom_Pump_Station_00001":
                model = "Outside_Door_Metal_17_R_210-100";
                centre = new Vector3(604.71f, 2.26f, -120.94f);
                break;
            default:
                return null;
        }

        try
        {
            var leaf = door.transform;
            var parent = leaf.parent;
            if (parent == null) return null;
            var found = new ShootableDoorLeaf(door.Id);
            for (var i = 0; i < parent.childCount; i++)
            {
                var child = parent.GetChild(i);
                if (child == null || Same.Ref(child, leaf)) continue;
                var name = child.name;
                if (name != model + "_COLLIDER" && !name.StartsWith(model + "_BALLISTIC_", System.StringComparison.Ordinal))
                    continue;
                var collider = child.GetComponent<Collider>();
                if (collider == null || !collider.enabled || collider.isTrigger || collider == door.Collider) continue;
                var bounds = collider.bounds;
                var delta = bounds.center - centre;
                var e = bounds.extents;
                if (delta.x * delta.x + delta.z * delta.z > .25f || delta.y * delta.y > .36f
                    || e.y < .75f || e.y > 1.3f || e.x > .7f || e.z > .7f) continue;
                found._duplicates.Add(collider);
            }
            if (found._duplicates.Count != 0) return found;
        }
        catch (System.Exception e)
        {
            Log.Warning($"DOOR LEAF: {door.Id} duplicate lookup failed: {e.Message}");
        }
        return null;
    }

    internal void Sync(bool open)
    {
        if (open == _cleared) return;
        foreach (var collider in _duplicates)
            if (collider != null) collider.enabled = !open;
        _cleared = open;
        Log.Info($"DOOR LEAF: door={_doorId} duplicate colliders {(open ? "off" : "restored")} count={_duplicates.Count}");
    }
}
#endif
