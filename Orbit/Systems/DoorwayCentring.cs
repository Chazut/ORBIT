#if SPT5
using System.Collections.Generic;
using EFT.Interactive;
using Orbit.Helpers;
using Orbit.Navigation;
using UnityEngine;
using UnityEngine.AI;

namespace Orbit.Systems;

/// <summary>
/// Steers awake paths through the middle of a narrow open doorway.
///
/// The navmesh string-pull puts the corner of a path that turns through a doorway on the doorway's edge, and the
/// navmesh does not see every leaf or frame collider. Customs gas station (door_custom_AZS_old_00003, 2026-12-17): the
/// clear gap between the open leaf/hinge and the gate post is 0.98 m, capsule-clear only for about 0.25 m in the
/// middle, while the path corners sat 0.15 m off it on the hinge side. Bots walked into the leaf and stalled there
/// several times a raid.
///
/// When a new path crosses the doorway segment (Open1-Open2) of an open door, the clear run along that segment is
/// measured once per door state with body capsules (static and door colliders only), and the path gets three
/// corners: an approach point in front of the doorway, the middle of the clear run, and an exit point behind it.
/// These corners are held: the path follower must reach them and may not cut to the next corner early.
/// Doorways wide enough that the crossing already sits well inside the clear run are left alone.
/// </summary>
internal static class DoorwayCentring
{
    private const float BodyRadius = 0.3f;
    private const float CapsuleLow = 0.65f;   // bottom sphere centre: clears thresholds and kerbs
    private const float CapsuleHigh = 1.6f;
    private const float SampleStep = 0.05f;
    private const float Overhang = 0.35f;     // sample this far past each end of the link segment
    private const float DepthProbe = 0.45f;   // also test this far in front of and behind the door line
    private const float ApproachMeters = 0.8f;
    private const float WideMargin = 0.35f;   // crossing at least this far inside the clear run: leave the path
    private const float LinkReach = 2.5f;
    private const float StateRecheckSeconds = 20f;
    private const int MaxInserts = 4;

    private struct Gap
    {
        public EDoorState State;
        public float MeasuredAt;
        public bool Ok;
        public bool PumpSill;
        public Vector3 Centre;   // y = floor at the threshold
        public Vector3 Along;    // unit, XZ
        public Vector3 Normal;   // unit, XZ
        public float RunStart, RunEnd, CentreS;
    }

    private static readonly Dictionary<int, Gap> _gaps = new();
    private static readonly Dictionary<int, int> _routeLogs = new();
    private static readonly List<Vector3> _out = new();
    private static readonly List<bool> _held = new();
    private static int _mask = -1;
    private static Door _pumpDoor;
    private static Gap _pumpGap;

    internal static void Clear()
    {
        _gaps.Clear();
        _routeLogs.Clear();
        _pumpDoor = null;
        _pumpGap = default;
        _mask = -1;
    }

    internal static bool NearPumpSill(Vector3 point)
        => _pumpGap.Ok && (point - _pumpGap.Centre).sqrMagnitude <= 1f;

    // At the missing polygon the native mover keeps returning an aligned body
    // to the bank behind it. Only ignore short rewinds along a held crossing.
    internal static bool IsPumpBackwardSnap(Vector3 feet, Vector3 corner, Vector3 correction)
    {
        if (!NearPumpSill(feet) || !NearPumpSill(corner)
            || Mathf.Abs(Vector3.Dot(corner - _pumpGap.Centre, _pumpGap.Along)) > .1f
            || _pumpDoor == null || _pumpDoor.DoorState != EDoorState.Open) return false;
        var delta = correction - feet;
        if (delta.sqrMagnitude > .75f * .75f || Mathf.Abs(delta.y) > .3f) return false;
        float along = Vector3.Dot(delta, _pumpGap.Normal);
        float forward = Vector3.Dot(corner - feet, _pumpGap.Normal);
        return (along > .04f && forward < -.04f) || (along < -.04f && forward > .04f);
    }

    private static int Mask()
    {
        if (_mask != -1) return _mask;
        var mask = 0;
        foreach (var name in new[] { "HighPolyCollider", "LowPolyCollider", "DoorLowPolyCollider", "Interactive" })
        {
            var layer = LayerMask.NameToLayer(name);
            if (layer >= 0) mask |= 1 << layer;
        }
        return _mask = mask;
    }

    /// <summary>
    /// Returns the path with held doorway corners added, or the same array when no narrow open doorway is crossed.
    /// <paramref name="heldMask"/> gets one bit per held corner index (corners past 63 are never held).
    /// </summary>
    internal static Vector3[] Apply(Vector3[] path, string who, out ulong heldMask)
    {
        heldMask = 0;
        if (path == null || path.Length < 2) return path;
        var links = DoorNavMesh.AllLinks;
        if (links.Count == 0) return path;

        _out.Clear();
        _held.Clear();
        var inserts = 0;
        _out.Add(path[0]);
        _held.Add(false);
        for (var i = 0; i < path.Length - 1; i++)
        {
            var a = path[i];
            var b = path[i + 1];
            if (inserts < MaxInserts && TryDoorway(links, a, b, out var gap, out var doorId))
            {
                var side = Vector3.Dot(Flat(a - gap.Centre), gap.Normal) >= 0f ? 1f : -1f;
                var crossY = Mathf.Lerp(a.y, b.y, 0.5f);
                var centre = new Vector3(gap.Centre.x, Mathf.Abs(gap.Centre.y - crossY) < 1f ? gap.Centre.y : crossY, gap.Centre.z);
                if (!gap.PumpSill && OnMesh(centre, out var snapped)) centre = snapped;
                var added = 0;
                if (Mathf.Abs(Vector3.Dot(Flat(a - gap.Centre), gap.Normal)) > ApproachMeters + 0.2f
                    && Surface(centre + gap.Normal * (side * ApproachMeters), gap.PumpSill, out var approach))
                { _out.Add(approach); _held.Add(true); added++; }
                _out.Add(centre); _held.Add(true); added++;
                if (Mathf.Abs(Vector3.Dot(Flat(b - gap.Centre), gap.Normal)) > ApproachMeters + 0.2f
                    && Surface(centre - gap.Normal * (side * ApproachMeters), gap.PumpSill, out var exit))
                { _out.Add(exit); _held.Add(true); added++; }
                inserts++;
                LogRoute(doorId, who, gap, added);
            }
            _out.Add(b);
            _held.Add(false);
        }

        if (inserts == 0) return path;
        for (var i = 0; i < _held.Count && i < 64; i++)
            if (_held[i]) heldMask |= 1UL << i;
        return _out.ToArray();
    }

    private static bool TryDoorway(List<NavMeshDoorLink> links, Vector3 a, Vector3 b, out Gap gap, out string doorId)
    {
        gap = default;
        doorId = null;
        var minX = Mathf.Min(a.x, b.x) - LinkReach; var maxX = Mathf.Max(a.x, b.x) + LinkReach;
        var minZ = Mathf.Min(a.z, b.z) - LinkReach; var maxZ = Mathf.Max(a.z, b.z) + LinkReach;
        var minY = Mathf.Min(a.y, b.y) - 1.5f; var maxY = Mathf.Max(a.y, b.y) + 1.5f;
        for (var k = 0; k < links.Count; k++)
        {
            var link = links[k];
            if (link == null) continue;
            var mid = link.MidOpen;
            if (mid.x < minX || mid.x > maxX || mid.z < minZ || mid.z > maxZ || mid.y < minY || mid.y > maxY) continue;
            var o1 = link.Open1;
            var o2 = link.Open2;
            if (!PathHelper.Segments2dIntersectXZ(a, b, o1, o2)) continue;
            var door = link.Door;
            if (door == null || door.DoorState != EDoorState.Open) continue;
            if (!GetGap(link, door, o1, o2, out gap)) continue;

            // Where the segment crosses the door line, measured along it.
            var cross = CrossS(a, b, o1, gap.Along);
            if (cross > gap.RunStart + WideMargin && cross < gap.RunEnd - WideMargin) continue;
            doorId = door.Id;
            return true;
        }
        return false;
    }

    private static float CrossS(Vector3 a, Vector3 b, Vector3 o1, Vector3 along)
    {
        // Intersection of a-b with the door line through o1 (XZ), as distance along the line from o1.
        var normal = new Vector3(-along.z, 0f, along.x);
        var da = Vector3.Dot(Flat(a - o1), normal);
        var db = Vector3.Dot(Flat(b - o1), normal);
        var t = Mathf.Abs(da - db) < 1e-5f ? 0.5f : da / (da - db);
        var p = Vector3.Lerp(a, b, Mathf.Clamp01(t));
        return Vector3.Dot(Flat(p - o1), along);
    }

    private static bool GetGap(NavMeshDoorLink link, Door door, Vector3 o1, Vector3 o2, out Gap gap)
    {
        var key = link.GetInstanceID();
        var now = Time.time;
        if (_gaps.TryGetValue(key, out gap) && gap.State == door.DoorState && now - gap.MeasuredAt < StateRecheckSeconds)
            return gap.Ok;

        var first = !_gaps.ContainsKey(key);
        var pump = door.Id == "door_custom_Pump_Station_00001";
        gap = Measure(link, o1, o2, pump && PadlockBridge.HasTwoWayLink(door));
        if (pump)
        {
            _pumpDoor = door;
            _pumpGap = gap.PumpSill ? gap : default;
        }
        gap.State = door.DoorState;
        gap.MeasuredAt = now;
        _gaps[key] = gap;
        if (first)
            Log.Info(gap.Ok
                ? $"DOORWAY CENTRE: door={door.Id} width={(o2 - o1).magnitude:F2} run=[{gap.RunStart:F2},{gap.RunEnd:F2}] centre={gap.Centre:F2}"
                : $"DOORWAY CENTRE: door={door.Id} width={(o2 - o1).magnitude:F2} no clear run, path left alone bottom={link.BottomY:F2} mid={link.MidOpen:F2}");
        return gap.Ok;
    }

    internal static bool TryOpenCentre(Door door, out Vector3 centre)
    {
        centre = default;
        var link = DoorNavMesh.GetLink(door);
        if (link == null || door.DoorState != EDoorState.Open
            || !GetGap(link, door, link.Open1, link.Open2, out var gap)) return false;
        centre = gap.Centre;
        return true;
    }

    // The path assigned before opening the door knows nothing about its swung leaf.
    // Replace only the immediate turn through this opening. Never skip a held corner,
    // move the goal, or steer through an unverified shortcut to the remaining path.
    internal static bool TryAlignOpenedDoor(Door door, Vector3 position, Vector3[] path, int current, ulong held,
        out Vector3[] adjusted, out ulong adjustedHeld)
    {
        adjusted = path;
        adjustedHeld = held;
        if (door == null || door.DoorState != EDoorState.Open || path == null || current < 0 || current >= path.Length)
            return false;
        var link = DoorNavMesh.GetLink(door);
        if (link == null || Mathf.Abs(link.MidOpen.y - position.y - 1f) > .6f
            || Flat(link.MidOpen - position).sqrMagnitude > 3.6f * 3.6f) return false;

        // A diagonal turn from the backed-off position can run just outside
        // the jamb. Extend only the detection line, never the clear opening.
        var line = Flat(link.Open2 - link.Open1);
        if (line.magnitude < .3f) return false;
        var jamb = line * (.45f / line.magnitude);
        // A door can close and reopen in the opposite direction within the cache lifetime.
        _gaps.Remove(link.GetInstanceID());
        var from = position;
        var crossed = false;
        // Opening the leaf can back the bot 2.9 m from the hinge and
        // over 3 m from the centre. Allow a short dogleg to the far jamb.
        var remaining = 5f;
        for (var i = current; i < path.Length && i < current + 6; i++)
        {
            if (i < 64 && (held & (1UL << i)) != 0) return false;
            var to = path[i];
            if (Mathf.Abs(to.y - position.y) > .55f) return false;
            var leg = Flat(to - from);
            var length = leg.magnitude;
            var end = length > remaining ? from + leg * (remaining / length) : to;
            crossed |= PathHelper.Segments2dIntersectXZ(from, end, link.Open1 - jamb, link.Open2 + jamb);
            remaining -= length;
            from = to;
            if (!crossed)
            {
                if (remaining <= 0f) return false;
                continue;
            }

            if (!GetGap(link, door, link.Open1, link.Open2, out var gap)
                || gap.RunEnd - gap.RunStart > 2f * WideMargin
                || !Surface(gap.Centre, gap.PumpSill, out var centre)) return false;
            var depth = Vector3.Dot(position - centre, gap.Normal);
            if (Mathf.Abs(depth) < .15f) return false;
            var outward = gap.Normal * (depth > 0f ? 1f : -1f);
            var beyond = Vector3.Dot(centre - to, outward);
            if (beyond < ApproachMeters && remaining > 0f && i + 1 < path.Length) continue;
            if (beyond < .25f || Mathf.Abs(centre.y - position.y) > .55f) return false;

            // A lateral approach along the corridor may have to go around the leaf tip first.
            if (!TryEntry(position, centre, outward, gap.PumpSill, out var entry)
                || !ClearLeg(entry, centre, gap.PumpSill)) return false;
            var addExit = beyond > ApproachMeters + .2f;
            var exit = centre;
            if (addExit && (!Surface(centre - outward * ApproachMeters, gap.PumpSill, out exit)
                || !ClearLeg(centre, exit, gap.PumpSill)))
                return false;
            if (!ClearLeg(exit, to, gap.PumpSill)) return false;

            var prefix = addExit ? 4 : 3;
            var tail = i < 64 ? held >> i : 0UL;
            if ((tail >> (64 - prefix)) != 0) return false;
            adjusted = new Vector3[prefix + path.Length - i];
            adjusted[0] = position;
            adjusted[1] = entry;
            adjusted[2] = centre;
            if (addExit) adjusted[3] = exit;
            System.Array.Copy(path, i, adjusted, prefix, path.Length - i);
            adjustedHeld = ((1UL << prefix) - 2UL) | (tail << prefix);
            return true;
        }
        return false;
    }

    private static bool TryEntry(Vector3 position, Vector3 centre, Vector3 outward, bool pumpSill, out Vector3 entry)
    {
        // The second sample leaves room for a one-metre leaf plus a body radius.
        for (var attempt = 0; attempt < 2; attempt++)
        {
            var distance = attempt == 0 ? ApproachMeters : 1.55f;
            if (Surface(centre + outward * distance, pumpSill, out entry)
                && ClearLeg(position, entry, pumpSill)) return true;
        }
        entry = default;
        return false;
    }

    // The Pump Station link spans a step without a centre polygon. Its BottomY
    // is zero. Keep the actual floor and hold the line through the measured gap.
    private static bool Surface(Vector3 point, bool pumpSill, out Vector3 feet) => pumpSill
        ? PhysicalWalk.Ground(point, out feet) : OnMesh(point, out feet);

    private static bool ClearLeg(Vector3 from, Vector3 to, bool pumpSill)
    {
        var delta = to - from;
        var distance = delta.magnitude;
        if (!Clear(to, Mask())) return false;
        if (pumpSill)
        {
            // Validate both sides of the short concrete step without relying on
            // a mesh ray across the missing polygon.
            if (distance > 4f) return false;
            var steps = Mathf.CeilToInt(distance / .4f);
            var previous = from;
            for (var i = 1; i <= steps; i++)
            {
                if (!PhysicalWalk.Ground(Vector3.Lerp(from, to, i / (float)steps), out var floor)
                    || Mathf.Abs(floor.y - previous.y) > .36f) return false;
                previous = floor;
            }
            if (Mathf.Abs(previous.y - to.y) > .36f) return false;
        }
        else if (NavMeshCompat.Raycast(from, to, out _, NavMesh.AllAreas)) return false;
        return distance < .01f || !Physics.CapsuleCast(from + Vector3.up * CapsuleLow, from + Vector3.up * CapsuleHigh,
            BodyRadius, delta / distance, distance, Mask(), QueryTriggerInteraction.Ignore);
    }

    private static Gap Measure(NavMeshDoorLink link, Vector3 o1, Vector3 o2, bool pumpSill)
    {
        var gap = new Gap();
        var line = Flat(o2 - o1);
        var width = line.magnitude;
        if (width < 0.3f) return gap;
        gap.Along = line / width;
        gap.Normal = new Vector3(-gap.Along.z, 0f, gap.Along.x);
        // Open1/Open2 are chest-height markers (see WantsPassDoor). Falling back to
        // their Y puts the capsule through the lintel when BottomY is stale upstairs.
        var feet = (o1 + o2) * .5f - Vector3.up;
        var baseY = link.BottomY;
        gap.PumpSill = pumpSill;
        if (Surface(feet, pumpSill, out var floor)) baseY = floor.y;
        else if (pumpSill || float.IsNaN(baseY) || Mathf.Abs(baseY - feet.y) > .6f) return gap;
        var mask = Mask();

        float bestStart = 0, bestEnd = -1, runStart = float.NaN;
        for (var s = -Overhang; s <= width + Overhang + 1e-4f; s += SampleStep)
        {
            var p = new Vector3(o1.x, baseY, o1.z) + gap.Along * s;
            var clear = Clear(p, mask) && Clear(p + gap.Normal * DepthProbe, mask) && Clear(p - gap.Normal * DepthProbe, mask);
            if (clear)
            {
                if (float.IsNaN(runStart)) runStart = s;
                if (s - runStart > bestEnd - bestStart) { bestStart = runStart; bestEnd = s; }
            }
            else runStart = float.NaN;
        }

        // A run of a single sample is a sliver; a run that never reaches the doorway is beside it.
        if (bestEnd - bestStart < SampleStep || bestEnd < 0f || bestStart > width) return gap;
        gap.Ok = true;
        gap.RunStart = bestStart;
        gap.RunEnd = bestEnd;
        gap.CentreS = (bestStart + bestEnd) * 0.5f;
        gap.Centre = new Vector3(o1.x, baseY, o1.z) + gap.Along * gap.CentreS;
        return gap;
    }

    private static bool Clear(Vector3 feet, int mask)
        => !Physics.CheckCapsule(feet + Vector3.up * CapsuleLow, feet + Vector3.up * CapsuleHigh, BodyRadius, mask,
            QueryTriggerInteraction.Ignore);

    private static bool OnMesh(Vector3 want, out Vector3 at)
    {
        at = want;
        if (!NavMesh.SamplePosition(want, out var hit, 0.6f, NavMesh.AllAreas)) return false;
        if (Flat(hit.position - want).sqrMagnitude > 0.2f * 0.2f) return false;
        at = hit.position;
        return true;
    }

    private static void LogRoute(string doorId, string who, Gap gap, int added)
    {
        var key = doorId?.GetHashCode() ?? 0;
        _routeLogs.TryGetValue(key, out var n);
        if (n >= 3) return;
        _routeLogs[key] = n + 1;
        Log.Info($"DOORWAY CENTRE ROUTE: {who} door={doorId} centre={gap.Centre:F2} corners+{added}");
    }

    private static Vector3 Flat(Vector3 v) => new(v.x, 0f, v.z);
}
#endif
