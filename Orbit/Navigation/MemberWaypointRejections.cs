using System.Collections.Generic;
using UnityEngine;

namespace Orbit.Navigation;

// Per member, independent of loot value and consumption. A different approach or
// a later retry can succeed, so an access failure must not blacklist the loot forever.
public sealed class MemberWaypointRejections
{
    private const float RetryCooldown = 15f;
    private const float MinimumRetryDelay = 3f;
    private enum Reason { Route, Door, Temporary, Edge, LootRoute }
    private struct Entry
    {
        public Vector3 Origin, Target;
        public float Until, Minimum;
        public Reason Reason;
    }
    private readonly Dictionary<int, Entry> entries = new();
    private static bool Active(Entry e, Vector3 origin, float now)
        => (e.Reason == Reason.LootRoute || now < e.Until)
            && (now < e.Minimum || (origin - e.Origin).sqrMagnitude < (e.Reason == Reason.Edge ? 4f : 25f));
    private readonly List<int> expired = new();
    public bool Contains(int id, Vector3 origin, float now)
    {
        if (!entries.TryGetValue(id, out var e)) return false;
        // A moving ghost cannot retry the same failed anchor on consecutive ticks.
        // Allow a changed approach after three seconds, or the normal 15s expiry.
        if (Active(e, origin, now)) return true;
        entries.Remove(id); return false;
    }
    internal bool ContainsEdge(int id, Vector3 origin, float now)
        => entries.TryGetValue(id, out var e) && e.Reason == Reason.Edge && Active(e, origin, now);
    public void DoorOpened(int id){if(entries.TryGetValue(id,out var e)&&e.Reason == Reason.Door)entries.Remove(id);}
    public void ClearTemporary(int id){if(entries.TryGetValue(id,out var e)&&e.Reason == Reason.Temporary)entries.Remove(id);}
    public bool Reject(int id, Vector3 origin, float now, bool door=false)
        => Record(id, origin, now, RetryCooldown, MinimumRetryDelay, door ? Reason.Door : Reason.Route);
    public bool RejectEdge(int id, Vector3 origin, float now)
        => Record(id, origin, now, 10f, 0f, Reason.Edge);
    public bool RejectLootRoute(int id, Vector3 origin, Vector3 target, float now)
        => Record(id, origin, now, RetryCooldown, MinimumRetryDelay, Reason.LootRoute, target);

    public void AccessOpenedNear(Vector3 door)
    {
        if (entries.Count == 0) return;
        expired.Clear();
        foreach (var pair in entries)
        {
            var e = pair.Value;
            if (e.Reason == Reason.LootRoute &&
                ((door - e.Target).sqrMagnitude <= 144f || (door - e.Origin).sqrMagnitude <= 144f))
                expired.Add(pair.Key);
        }
        foreach (int id in expired) entries.Remove(id);
    }
    // Claims and inventory eligibility are not evidence of a broken route.
    public bool RejectTemporarily(int id, Vector3 origin, float now)
        => Record(id, origin, now, 1f, 1f, Reason.Temporary);
    private bool Record(int id, Vector3 origin, float now, float delay, float minimum, Reason reason, Vector3 target = default)
    {
        if (Contains(id, origin, now)) return false;
        if (entries.Count >= 64)
        {
            int oldest = 0; float until = float.MaxValue;
            foreach (var e in entries) if (e.Value.Until < until) { oldest = e.Key; until = e.Value.Until; }
            entries.Remove(oldest);
        }
        entries[id] = new Entry { Origin = origin, Target = target, Until = now + delay, Minimum = now + minimum, Reason = reason };
        return true;
    }
    public void AddTo(HashSet<int> excluded, Vector3 origin, float now)
    {
        expired.Clear();
        foreach (var e in entries)
            if (Active(e.Value, origin, now)) excluded.Add(e.Key);
            else expired.Add(e.Key);
        foreach (int id in expired) entries.Remove(id);
    }
}
