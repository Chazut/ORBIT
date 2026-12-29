using System.Collections.Generic;
using System.Linq;
using EFT.Interactive;
using Orbit.Helpers;
using UnityEngine;

namespace Orbit.Systems;

/// <summary>
/// Boot-time scan of every interactable door on the map. The waypoint system reads <see cref="Doors"/> at
/// startup to seed per-POI locked-door detection (paths that cross a Locked door are routed differently).
///
/// Also owns per-door bot collision: bot &lt;-&gt; door collision is toggled as each door opens/closes (via BSG's
/// <c>OnDoorStateChanged</c>) so a bot physically stops at a CLOSED leaf — it can't phase through a locked door
/// whose navmesh carver we opened — and passes freely through an open / mid-swing one so the door never shoves
/// it. Replaces the old blanket "ignore every door forever" which was what let carved-open locked doors be
/// walked through.
/// </summary>
public class DoorSystem
{
    internal event System.Action<Vector3> AccessOpened;
    public readonly Door[] Doors;
    private readonly DoorSpatialIndex _spatial = new();
    // Allocated only for leaves which have actually refused an interaction.
    private readonly Dictionary<int, DoorOpenRefusals> _refusedOpens = new();

    internal bool OpenRecentlyRefused(int door, int agent, Vector3 position)
        => _refusedOpens.TryGetValue(door, out var refusals) && refusals.Contains(agent, position, Time.time);

    internal void RecordOpenRefusal(int door, int agent, Vector3 position)
    {
        if (!_refusedOpens.TryGetValue(door, out var refusals))
            _refusedOpens.Add(door, refusals = new DoorOpenRefusals());
        refusals.Record(agent, position, Time.time);
    }

    internal void Nearby(Vector3 position, float radius, List<Door> result)
        => _spatial.Query(position, radius, result);

    private readonly List<(Collider bot, Collider pom)> _bots = new();
    private readonly Dictionary<Collider, Door> _doorsByCollider = new();
    // Doors Locked at raid start. Used purely to log when one of them physically opens: a locked door is
    // visually identical to a normal one in-game and a bot open never reaches the real "Open" state, so this is
    // the reliable "a bot actually opened a locked door" signal (grep LOCKED-DOOR OPENED).
    private readonly HashSet<int> _startedLocked = new();
#if SPT5
    private readonly Dictionary<int, ShootableDoorLeaf> _staticLeaves = new();
#endif

    public DoorSystem()
    {
        var interactables = Object.FindObjectsOfType<WorldInteractiveObject>();
        Doors = interactables.Where(interactable => interactable.Collider != null).OfType<Door>().ToArray();
        Log.Debug($"Found {Doors.Length} doors on the map");

        for (var i = 0; i < Doors.Length; i++)
        {
            _doorsByCollider[Doors[i].Collider] = Doors[i];
            _spatial.Update(Doors[i]);
            Doors[i].OnDoorStateChanged += HandleDoorStateChanged;
            if (Doors[i].DoorState == EDoorState.Locked) _startedLocked.Add(Doors[i].GetInstanceID());
#if SPT5
            if (ShootableDoorLeaf.Find(Doors[i]) is { } duplicate)
            {
                _staticLeaves[Doors[i].GetInstanceID()] = duplicate;
                duplicate.Sync(Doors[i].DoorState == EDoorState.Open);
            }
#endif
        }
    }

    // A closed leaf (Locked / Shut) blocks the bot; an open or mid-swing (Interacting) one is passable and must
    // not shove it.
    private static bool IsPassable(EDoorState state) => state == EDoorState.Open || state == EDoorState.Interacting;

    /// <summary>Registers a bot and syncs its door collision to every door's current state.</summary>
    public void RegisterBot(Collider botCollider, Collider pomCollider)
    {
        UnregisterBot(botCollider);
        ResyncBot(botCollider, pomCollider);
        _bots.Add((botCollider, pomCollider));
    }

    // Native interaction cleanup may restore a pair after our door-state callback.
    // Reconcile only the affected colliders of a registered bot, never scan the map.
    internal void ReconcileInteraction(Collider botCollider, Collider[] colliders, string source)
    {
        if (botCollider == null || colliders == null || colliders.Length == 0) return;
        for (var i = 0; i < _bots.Count; i++)
        {
            var pair = _bots[i];
            if (pair.bot != botCollider) continue;
            foreach (var collider in colliders)
            {
                if (collider == null || !_doorsByCollider.TryGetValue(collider, out var door) || door == null) continue;
                var passable = IsPassable(door.DoorState);
                var changed = Physics.GetIgnoreCollision(pair.bot, collider) != passable
                    || PhysicsExtensions.GetIgnoreCollision(pair.bot, collider) != passable
                    || (pair.pom != null && Physics.GetIgnoreCollision(pair.pom, collider) != passable);
                SetIgnored(pair.bot, pair.pom, collider, passable);
                if (changed)
                    Log.Debug($"DOOR COLLISION: door={door.Id} action=reconciled source={source} state={door.DoorState} ignored={passable}");
            }
            return;
        }
    }

    internal void Dispose()
    {
        foreach (var door in Doors)
            if (door != null) door.OnDoorStateChanged -= HandleDoorStateChanged;
#if SPT5
        foreach (var leaf in _staticLeaves.Values) leaf.Sync(false);
        _staticLeaves.Clear();
#endif
        _bots.Clear();
        _doorsByCollider.Clear();
        _refusedOpens.Clear();
    }

    /// <summary>
    /// Re-applies every door's current collision verdict for an already-registered bot. Needed after a
    /// dormancy wake: Unity forgets Physics.IgnoreCollision pairs while the bot's colliders were disabled.
    /// </summary>
    public void ResyncBot(Collider botCollider, Collider pomCollider)
    {
        using var timing = TransitionPerformance.Measure(TransitionPhase.DoorSync);
        for (var i = 0; i < Doors.Length; i++)
            SetIgnored(botCollider, pomCollider, Doors[i].Collider, IsPassable(Doors[i].DoorState));
    }

    /// <summary>Drops a dead/removed bot so we stop toggling collision for it.</summary>
    public void UnregisterBot(Collider botCollider)
    {
        for (var i = _bots.Count - 1; i >= 0; i--)
            if (_bots[i].bot == botCollider) _bots.RemoveAt(i);
    }

    private void HandleDoorStateChanged(WorldInteractiveObject obj, EDoorState prevState, EDoorState nextState)
    {
        if (obj is not Door door || door.Collider == null) return;
#if SPT5
        // Interacting and Open share the same bot collision policy, but the
        // stationary copy must follow the actual Open transition before the early return.
        if (_staticLeaves.TryGetValue(door.GetInstanceID(), out var leaf))
            leaf.Sync(nextState == EDoorState.Open);
#endif
        if (prevState != nextState) _refusedOpens.Remove(door.GetInstanceID());
        _spatial.Update(door);
        if ((prevState != EDoorState.Open && nextState == EDoorState.Open) ||
            (prevState == EDoorState.Locked && nextState == EDoorState.Shut))
            AccessOpened?.Invoke(door.transform.position);
        if (IsPassable(prevState) == IsPassable(nextState)) return; // collision verdict unchanged
        var passable = IsPassable(nextState);

        // Verification aid: a door that STARTED the raid Locked just went visually open. This is the reliable
        // "a bot physically opened a locked door" marker (a locked door looks identical to a normal one and a
        // bot open never reaches the real Open state). Note whether ORBIT had carved its navmesh so a bot could
        // reach it.
        if (passable && _startedLocked.Contains(door.GetInstanceID()))
            Log.Info($"LOCKED-DOOR OPENED: door {door.Id} went {prevState}→{nextState} (ORBIT carver was {(DoorNavMesh.IsCarverOpened(door.GetInstanceID()) ? "OPEN" : "closed")})");

        for (var i = 0; i < _bots.Count; i++)
            SetIgnored(_bots[i].bot, _bots[i].pom, door.Collider, passable);
    }

    private static void SetIgnored(Collider botCollider, Collider pomCollider, Collider doorCollider, bool ignore)
    {
        if (doorCollider == null) return;
        if (pomCollider != null && Physics.GetIgnoreCollision(pomCollider, doorCollider) != ignore)
            Physics.IgnoreCollision(pomCollider, doorCollider, ignore);
        if (botCollider == null) return;
        // Native bookkeeping survives disabled colliders, unlike the physics pair. Check both:
        // a wake must restore an open door even when the native cache already says "ignored".
        // Avoid the native helper for unchanged pairs: even a redundant false can allocate sets.
        if (PhysicsExtensions.GetIgnoreCollision(botCollider, doorCollider) != ignore)
            PhysicsExtensions.IgnoreCollision(botCollider, doorCollider, ignore);
        else if (Physics.GetIgnoreCollision(botCollider, doorCollider) != ignore)
            Physics.IgnoreCollision(botCollider, doorCollider, ignore);
    }
}
