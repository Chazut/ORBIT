using System.Collections.Generic;
using UnityEngine;

namespace Orbit.Navigation;

// Per member, independent of loot value and consumption. A different approach or
// a later retry can succeed, so an access failure must not blacklist the loot forever.
public sealed class MemberWaypointRejections
{
    private const float RetryCooldown = 15f;
    private const float MinimumRetryDelay = 3f;
    private enum Reason { Route, Door, Temporary, Edge, BlockedEdge, LootRoute, InventoryWait }
    private struct Entry
    {
        public Vector3 Origin, Target;
        public float Until, Minimum;
        public Reason Reason;
    }
    private readonly Dictionary<int, Entry> entries = new();
    private static bool Active(Entry e, Vector3 origin, float now)
        => (e.Reason is Reason.LootRoute or Reason.BlockedEdge || now < e.Until)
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
        => entries.TryGetValue(id, out var e) && e.Reason is (Reason.Edge or Reason.BlockedEdge) && Active(e, origin, now);
    public void DoorOpened(int id){if(entries.TryGetValue(id,out var e)&&e.Reason == Reason.Door)entries.Remove(id);}
    public void ClearTemporary(int id){if(entries.TryGetValue(id,out var e)&&e.Reason == Reason.Temporary)entries.Remove(id);}
    public bool Reject(int id, Vector3 origin, float now, bool door=false)
        => Record(id, origin, now, RetryCooldown, MinimumRetryDelay, door ? Reason.Door : Reason.Route);
    private readonly Dictionary<int, Entry> edgeAttempts = new();

    internal bool BlockedApproach(int id, Vector3 origin, float now)
        => entries.TryGetValue(id, out var e) && e.Reason is (Reason.BlockedEdge or Reason.LootRoute)
            && Active(e, origin, now);

    public bool RejectEdge(int id, Vector3 origin, float now) => RejectEdge(id, origin, now, origin);

    public bool RejectEdge(int id, Vector3 origin, float now, Vector3 target)
    {
        if (Contains(id, origin, now)) return false;
        // A second independent refusal from this landing needs a different approach.
        if (edgeAttempts.TryGetValue(id, out var prior) && now >= prior.Minimum && now <= prior.Until &&
            (origin - prior.Origin).sqrMagnitude < 25f && (target - prior.Target).sqrMagnitude < 4f)
        {
            edgeAttempts.Remove(id);
            return Record(id, origin, now, RetryCooldown, MinimumRetryDelay, Reason.BlockedEdge, target);
        }
        if (edgeAttempts.Count >= 64) edgeAttempts.Clear();
        edgeAttempts[id] = new Entry { Origin = origin, Target = target, Minimum = now + 3f, Until = now + 60f };
        return Record(id, origin, now, 10f, 0f, Reason.Edge, target);
    }
    // A disconnected building can supply dozens of different loot IDs from one approach.
    // Back off only the failed cluster, without consuming the points for another member.
    private Vector3 clusterOrigin, clusterTarget;
    private int clusterFailures;
    private float clusterStart, clusterUntil;

    public bool RejectLootRoute(int id, Vector3 origin, Vector3 target, float now)
    {
        if (!Record(id, origin, now, RetryCooldown, MinimumRetryDelay, Reason.LootRoute, target)) return false;
        if (clusterFailures == 0 || now - clusterStart > 8f ||
            (origin - clusterOrigin).sqrMagnitude >= 25f || (target - clusterTarget).sqrMagnitude > 625f)
        {
            clusterStart = now;
            clusterFailures = 0;
            clusterOrigin = origin;
            clusterTarget = target;
        }
        if (++clusterFailures >= 3) clusterUntil = now + 20f;
        return true;
    }

    internal bool DeferLoot(Vector3 origin, Vector3 target, float now)
        => clusterFailures >= 3 && now < clusterUntil &&
            (origin - clusterOrigin).sqrMagnitude < 25f && (target - clusterTarget).sqrMagnitude <= 625f;

    public void AccessOpenedNear(Vector3 door)
    {
        if ((door - clusterOrigin).sqrMagnitude <= 144f || (door - clusterTarget).sqrMagnitude <= 625f)
            clusterFailures = 0;
        expired.Clear();
        foreach (var pair in edgeAttempts)
            if ((door - pair.Value.Target).sqrMagnitude <= 144f || (door - pair.Value.Origin).sqrMagnitude <= 144f)
                expired.Add(pair.Key);
        foreach (int id in expired) edgeAttempts.Remove(id);
        if (entries.Count == 0) return;
        expired.Clear();
        foreach (var pair in entries)
        {
            var e = pair.Value;
            if (e.Reason is (Reason.LootRoute or Reason.BlockedEdge or Reason.Edge) &&
                ((door - e.Target).sqrMagnitude <= 144f || (door - e.Origin).sqrMagnitude <= 144f))
                expired.Add(pair.Key);
        }
        foreach (int id in expired) entries.Remove(id);
    }
#if SPT5
    // SPT 5.0 [2026-12-09]: a rescue hop moves the bot off the spot its route verdicts were taken from. Loot-route
    // entries only lift once the bot is 5 m from that origin, so a 2-4 m hop left every nearby loot route blocked
    // and the bot idle on its new spot. Route, edge and loot-route entries are geometry: drop them. Door entries
    // wait for their door, and temporary ones (claims, inventory) do not depend on where the bot stands.
    public int ClearAfterRescue()
    {
        if (entries.Count == 0) return 0;
        expired.Clear();
        foreach (var pair in entries)
            if (pair.Value.Reason is Reason.Route or Reason.Edge or Reason.LootRoute) expired.Add(pair.Key);
        foreach (int id in expired) entries.Remove(id);
        return expired.Count;
    }
    public int Count => entries.Count;
#endif
    // Claims and inventory eligibility are not evidence of a broken route.
    // A body whose hands never became available should not reclaim the same
    // corpse on the next assignment, even after moving or waking elsewhere.
    public bool DeferInventory(int id, Vector3 origin, float now)
        => Record(id, origin, now, 120f, 120f, Reason.InventoryWait);

    public bool RejectTemporarily(int id, Vector3 origin, float now)
        => Record(id, origin, now, 1f, 1f, Reason.Temporary);
    private bool Record(int id, Vector3 origin, float now, float delay, float minimum, Reason reason, Vector3 target = default)
    {
        if (Contains(id, origin, now)) return false;
        // On Streets one disconnected floor can expose over 100 points. Reclaim
        // old approaches before evicting an active per-member route verdict.
        if (entries.Count >= 64 && (entries.Count & 31) == 0)
        {
            expired.Clear();
            foreach (var pair in entries)
                if (!Active(pair.Value,origin,now)) expired.Add(pair.Key);
            foreach (int key in expired) entries.Remove(key);
        }
        if (entries.Count >= 192)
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
