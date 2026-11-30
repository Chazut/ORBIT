using System.Collections.Generic;
using EFT.Interactive;
using UnityEngine;
using UnityEngine.AI;

namespace Orbit.Navigation;

// A marked-room search uses the room linked to its door, not a sphere spanning nearby rooms.
internal sealed class MarkedRoomScope
{
    private readonly List<(Matrix4x4 Inverse, Bounds Bounds)> _volumes = new();
    private readonly float _floor;
    private readonly System.Func<Vector3, bool> _physicalBoundary;
    internal bool UsesPhysicalLoot => _physicalBoundary != null;
    internal Vector3 Center { get; private set; }
    internal float Radius { get; private set; }
    internal string Source { get; private set; } = "configured area";

    internal MarkedRoomScope(Vector3 entry, float radius, System.Func<Vector3, bool> boundary, string source)
        : this(entry, radius)
    {
        _physicalBoundary = boundary;
        Source = source;
    }

    internal MarkedRoomScope(Vector3 center, float radius, SpatialAudioRoom room = null)
    {
        Center = center; _floor = center.y; Radius = radius;
        if (room == null) return;
        AddVolume(room);
        Source = "native room " + room.name;
        if (!Contains(center)) Center = new Vector3(room.Bounds.center.x, center.y, room.Bounds.center.z);
        if (NavMesh.SamplePosition(Center, out var hit, 2f, NavMesh.AllAreas) && Contains(hit.position)) Center = hit.position;
        Radius = Mathf.Max(radius, room.Bounds.extents.magnitude + Vector3.Distance(Center, room.Bounds.center));
    }

    private void AddVolume(SpatialAudioRoom room)
    {
        var before = _volumes.Count;
        if (room.Colliders != null)
            foreach (var box in room.Colliders)
                if (box != null) _volumes.Add((box.transform.worldToLocalMatrix, new Bounds(box.center, box.size)));
        if (_volumes.Count == before) _volumes.Add((Matrix4x4.identity, room.Bounds));
    }

    internal void IncludeOffice(SpatialAudioRoom hallway, SpatialAudioRoom front, SpatialAudioRoom back,
        BoxCollider doorway, EDoorState state)
    {
        if (state != EDoorState.Shut && state != EDoorState.Open) return;
        var office = front == hallway ? back : back == hallway ? front : null;
        if (office == null || office == hallway || office.IsOutdoor || office.Bounds.size.sqrMagnitude == 0) return;
        AddVolume(office);
        // Audio volumes can stop at opposite faces of the door frame.
        if (doorway != null) _volumes.Add((doorway.transform.worldToLocalMatrix, new Bounds(doorway.center, doorway.size)));
        Radius = Mathf.Max(Radius, office.Bounds.extents.magnitude + Vector3.Distance(Center, office.Bounds.center));
        Source += " + " + office.name;
    }

    internal bool Contains(Vector3 point)
    {
        if (_physicalBoundary != null) return _physicalBoundary(point);
        if (Mathf.Abs(point.y - _floor) > 2.5f) return false;
        if (_volumes.Count == 0) return (point - Center).sqrMagnitude <= Radius * Radius;
        return InNativeVolume(point);
    }

    internal bool HasNativeVolume => _volumes.Count != 0;

    internal bool ContainsLoot(Vector3 stand, InteractableObject item) => UsesPhysicalLoot
        ? item != null && Contains(LootVisibility.ItemPosition(item)) : Contains(stand);

    internal bool InNativeVolume(Vector3 point)
    {
        // Waypoints and path corners lie on the floor, while room triggers start just above it.
        point += Vector3.up * .4f;
        foreach (var volume in _volumes)
            if (volume.Bounds.Contains(volume.Inverse.MultiplyPoint3x4(point))) return true;
        return false;
    }

    internal bool ContainsPath(Vector3[] corners)
    {
        if (corners == null || corners.Length == 0) return false;
        var samples = 0;
        for (var i = 0; i < corners.Length; i++)
        {
            if (!Contains(corners[i])) return false;
            if (i == 0) continue;
            var steps = Mathf.Max(1, Mathf.CeilToInt(Vector3.Distance(corners[i - 1], corners[i])));
            if ((samples += steps) > 128) return false;
            for (var n = 1; n < steps; n++)
                if (!Contains(corners[i - 1] + (corners[i] - corners[i - 1]) * (n / (float)steps))) return false;
        }
        return true;
    }
}
