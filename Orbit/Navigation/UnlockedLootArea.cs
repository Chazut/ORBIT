using System;
using System.Collections.Generic;
using Audio.SpatialSystem;
using EFT.Interactive;
using UnityEngine;

namespace Orbit.Navigation;

// Walk the room graph from the far side of the lock. Windows transmit sound but
// do not connect loot areas. The outdoor node can span an entire neighbourhood.
internal sealed class UnlockedLootArea
{
    private readonly HashSet<SpatialAudioRoom> _rooms = new();
    internal Bounds Bounds { get; private set; }
    internal int RoomCount => _rooms.Count;

    internal static bool Contains(SpatialAudioRoom room, Vector3 position)
    {
        if (room == null || room.IsOutdoor || !room.Bounds.Contains(position)) return false;
        if (room.Colliders is not { Length: > 0 }) return true;
        foreach (var box in room.Colliders)
            if (box != null && new Bounds(box.center, box.size).Contains(box.transform.InverseTransformPoint(position))) return true;
        return false;
    }

    internal bool Contains(Vector3 position)
    {
        foreach (var room in _rooms)
            if (Contains(room, position)) return true;
        return false;
    }

    internal static UnlockedLootArea From(SpatialAudioRoom inside, SpatialAudioRoom approach, Door opened,
        Func<string, Door> findDoor)
    {
        if (inside == null || inside.IsOutdoor || inside == approach) return null;
        var area = new UnlockedLootArea();
        var queue = new Queue<SpatialAudioRoom>();
        area._rooms.Add(inside);
        queue.Enqueue(inside);
        var bounds = inside.Bounds;
        while (queue.Count != 0)
        {
            var room = queue.Dequeue();
            bounds.Encapsulate(room.Bounds);
            if (room.roomConnections == null) continue;
            foreach (var edge in room.roomConnections)
            {
                var next = edge?.connectedRoom;
                if (next == null || next.IsOutdoor || next == approach || area._rooms.Contains(next)
                    || edge.connectingPortals == null) continue;
                foreach (var portal in edge.connectingPortals)
                {
                    if (!Traversable(portal, opened, findDoor)) continue;
                    area._rooms.Add(next);
                    queue.Enqueue(next);
                    break;
                }
            }
        }
        area.Bounds = bounds;
        return area;
    }

    private static bool Traversable(BaseSpatialAudioPortal portal, Door opened, Func<string, Door> findDoor)
    {
        if (portal == null || portal.ToOutdoor || portal.portalType == BaseSpatialAudioPortal.PortalType.Window) return false;
        if (portal is not SpatialAudioPortal link || string.IsNullOrEmpty(link.DoorID))
            return portal.portalType == BaseSpatialAudioPortal.PortalType.Static || portal.state == BaseSpatialAudioPortal.PortalState.Open;
        var door = findDoor(link.DoorID);
        return door != null && door != opened && (door.DoorState == EDoorState.Open
            || door.DoorState == EDoorState.Shut && door.Operatable);
    }

    // Use the narrow horizontal axis of the stationary doorway, even on rotated buildings.
    internal static Vector3 DoorNormal(BoxCollider frame)
    {
        var t = frame.transform;
        var x = t.TransformVector(Vector3.right * frame.size.x);
        var z = t.TransformVector(Vector3.forward * frame.size.z);
        // Many EFT portals are zero-depth planes. Use their rotation for the normal,
        // since TransformVector of the collapsed dimension is exactly zero.
        var normal = x.sqrMagnitude < z.sqrMagnitude ? t.right : t.forward;
        return new Vector3(normal.x, 0f, normal.z).normalized;
    }
}
