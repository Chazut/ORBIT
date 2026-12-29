using System.Collections.Generic;
using Audio.SpatialSystem;
using EFT.Interactive;
using Orbit.Entities;
using Orbit.Helpers;
using Orbit.Looting;
using Orbit.Navigation;
using Orbit.Tasks.Actions;
using UnityEngine;

namespace Orbit.Systems;

internal sealed class UnlockedRoomSearch(Door door, Vector3 center, Vector3 toward)
{
    internal readonly Door Door = door;
    internal readonly Vector3 Center = center;
    internal readonly Vector3 Toward = toward;
    internal bool Outdoors;
    internal readonly UnlockedDoorEntry Entry = new();
    internal readonly float Requested = Time.time;
    internal List<Waypoint> Remaining;
    internal IEnumerator<object> Inventory;
    internal float NextClaimCheck;
    internal UnlockedLootArea Area;
    internal Waypoint Current;
    internal int Finished, Failed;
    internal bool ProtectLootDeparture => Remaining != null || Door != null && Door.DoorState == EDoorState.Open;
}

public partial class WaypointSystem
{
    private readonly HashSet<SpatialAudioRoom> _mappedLootRooms = new();

    internal void RegisterUnlockedRoom(Agent agent, Door door)
    {
        if (agent?.Squad == null || door == null || agent.SoloExtractRequested || agent.Squad.ExtractRequested
            || !ServerConfig.Loot.LootingEnabled.IsBotEnabled(agent.Bot.Profile.Info.Settings.Role)) return;
        var searches = agent.UnlockedRooms ??= new();
        foreach (var pending in searches)
            if (pending.Door == door) return;
        // The physical leaf can have swung 90 degrees by the time we enumerate loot.
        // Preserve the doorway and the approach side at the actual unlock.
        _rushPortals.TryGetValue(door.Id, out var portal);
        var frame = portal?.portalCollider ?? door.Collider as BoxCollider;
        var center = frame != null ? frame.transform.TransformPoint(frame.center) : door.transform.position + Vector3.up;
        var horizontal = center - agent.Position;
        var axis = frame != null ? UnlockedLootArea.DoorNormal(frame) : new Vector3(horizontal.x, 0f, horizontal.z).normalized;
        var side = Vector3.Dot(agent.Position - center, axis);
        // A ghost can cross the plane before its unlock callback. At Shoreline the
        // recorded feet were already 23 cm inside while its target was still ahead.
        if (Mathf.Abs(side) <= .8f && agent.Objective.Location is { } order)
        {
            var goal = order.Target is InteractableObject target ? LootVisibility.ItemPosition(target) : order.Position;
            var goalSide = Vector3.Dot(goal - center, axis);
            if (Mathf.Abs(goalSide) > .25f) side = -goalSide;
        }
        searches.Enqueue(new(door, center, side >= 0f ? -axis : axis));
    }

    // Native unlocks animate asynchronously. Keep the original approach order until the
    // physical leaf opens. A failed interaction never creates an inventory assignment.
    internal bool ReadyUnlockedRoom(Agent agent)
    {
        var jobs = agent.UnlockedRooms;
        while (jobs is { Count: > 0 })
        {
            var job = jobs.Peek();
            if (agent.SoloExtractRequested || agent.Squad.ExtractRequested || job.Door == null)
            {
                DropUnlockedRoom(agent, job);
                continue;
            }
            if (job.Remaining != null || job.Door.DoorState == EDoorState.Open) return true;
            if (Time.time - job.Requested < 30f) return false;
            Log.Debug($"UNLOCK LOOT: {agent} door={job.Door.Id} never opened");
            DropUnlockedRoom(agent, job);
        }
        return false;
    }

    internal void CancelUnlockedRooms(Agent agent)
    {
        while (agent.UnlockedRooms is { Count: > 0 }) DropUnlockedRoom(agent, agent.UnlockedRooms.Peek());
    }

    // A physical Rush visit already surveyed the room and returned to the landing.
    // Do not immediately send the same bot back via the missing floor.
    internal void CompleteRushEntry(Agent agent, Door door)
    {
        if (agent.UnlockedRooms is { Count: > 0 } jobs && jobs.Peek() is { Current: null } job && job.Door == door)
            DropUnlockedRoom(agent, job);
    }

    private void DropUnlockedRoom(Agent agent, UnlockedRoomSearch job)
    {
        job.Inventory?.Dispose();
        agent.Objective.RoomLootTarget = null;
        agent.Objective.RoomLootStand = null;
        if (job.Current != null)
        {
            ReleaseClaim(job.Current.Id, agent.Id);
            if (agent.Objective.Location == job.Current)
            {
                agent.Objective.Location = null;
                agent.Objective.SplinterParent = null;
                agent.Objective.Status = ObjectiveStatus.None;
                agent.Objective.WallApproach = null;
            }
        }
        agent.UnlockedRooms.Dequeue();
        if (agent.UnlockedRooms.Count == 0) agent.UnlockedRooms = null;
    }

    private UnlockedLootArea FindUnlockedArea(UnlockedRoomSearch job)
    {
        _rushPortals.TryGetValue(job.Door.Id, out var portal);
        var center = job.Center;
        var toward = job.Toward;
        SpatialAudioRoom source = null, destination = null;
        if (portal != null)
        {
            var a = portal.FrontRoom;
            var b = portal.BackRoom;
            // Probe at torso height on each side: acoustic outdoor bounds can enclose
            // the whole house. Only a positive match with an indoor collider is evidence.
            for (var step = 1; step <= 3; step++)
            {
                var probe = center + toward * (step * .6f);
                if (UnlockedLootArea.Contains(a, probe)) { destination = a; source = b; break; }
                if (UnlockedLootArea.Contains(b, probe)) { destination = b; source = a; break; }
                var behind = center - toward * (step * .6f);
                if (UnlockedLootArea.Contains(a, behind)) { destination = b; source = a; break; }
                if (UnlockedLootArea.Contains(b, behind)) { destination = a; source = b; break; }
            }
            if (destination != null && destination.IsOutdoor)
            {
                job.Outdoors = true;
                return null;
            }
        }
        if (destination == null)
        {
            // Some map doors have no DoorID link. Resolve both sides from the scene's
            // actual room boxes. Never treat the whole outdoor audio volume as a room.
            for (var step = 1; step <= 3 && destination == null; step++)
            {
                destination = RoomAt(center + toward * (step * .65f));
                source = RoomAt(center - toward * (step * .65f));
            }
        }
        return UnlockedLootArea.From(destination, source, job.Door, RushDoor);
    }

    private SpatialAudioRoom RoomAt(Vector3 position)
    {
        SpatialAudioRoom selected = null;
        foreach (var room in _mappedLootRooms)
            if (UnlockedLootArea.Contains(room, position) && (selected == null || room.RoomSize < selected.RoomSize))
                selected = room;
        return selected;
    }

    private bool VisibleBeyondDoor(UnlockedRoomSearch job, InteractableObject item, Vector3 position)
    {
        if (!LootProximity.BeyondDoor(job.Center, job.Toward, position)) return false;
        // A missing audio portal does not imply an empty room. Probe from the
        // threshold on the destination side, never through an adjacent wall.
        return LootVisibility.Check(job.Center + job.Toward * .15f, item, out _);
    }

    private IEnumerator<object> UnlockedRoomPoints(Agent agent, UnlockedRoomSearch job)
    {
        var voron = _voronLootDoor != null && job.Door == _voronLootDoor;
        // Voron's acoustic portal leads to a building-wide room. Its surveyed physical
        // bounds are more precise. On unannotated maps only use established door access.
        if (!voron) job.Area = FindUnlockedArea(job);
        if (job.Outdoors) yield break;
        var bounds = voron ? new Bounds(VoronEntranceRoute.RoomStand, Vector3.one * 20f)
            : job.Area?.Bounds ?? new Bounds(job.Door.transform.position, Vector3.one * (2f * LockedDoorDetectionRadius));
        bounds.Expand(8f); // points are indexed by their projected stands
        var min = WorldToCell(bounds.min);
        var max = WorldToCell(bounds.max);

        for (var x = Mathf.Max(0, min.x); x <= Mathf.Min(_gridSize.x - 1, max.x); x++)
        for (var y = Mathf.Max(0, min.y); y <= Mathf.Min(_gridSize.y - 1, max.y); y++)
        {
            // Snapshot one cell before yielding. The live waypoint list can change
            // between strategy ticks when another bot picks up a loose item.
            if (!_cells[x, y].HasWaypoints) continue;
            var cell = _cells[x, y].Waypoints.ToArray();
            foreach (var p in cell)
            {
                yield return null;
                if (p.Category is not (WaypointCategory.LooseLoot or WaypointCategory.ContainerLoot)
                    || p.Target is not InteractableObject item || item == null || p.IsAirdrop) continue;
                var position = LootVisibility.ItemPosition(item);
                var belongs = voron ? VoronEntranceRoute.InLootRoom(position)
                    : job.Area?.Contains(position) ?? (p.LockedDoorsOnPath?.Contains(job.Door) == true
                            || VisibleBeyondDoor(job, item, position));
                if (belongs && EligibleUnlockedLoot(agent, job, p)) job.Remaining.Add(p);
            }
        }
        Log.Info($"UNLOCK LOOT: {agent} door={job.Door.Id} rooms={job.Area?.RoomCount ?? 0} source={(voron ? "Voron interior" : job.Area != null ? "native rooms" : "door access and threshold visibility")} eligible={job.Remaining.Count}");
    }

    private bool EligibleUnlockedLoot(Agent agent, UnlockedRoomSearch job, Waypoint point)
    {
        if (point.Target == null || agent.ValueSkippedPoiIds.Contains(point.Id)
            || !GotoObjectiveAction.IsLootableForAgent(agent, point)) return false;
        if (point.Target is LootableContainer box)
        {
            if (CottageSafeAccess.Matches(job.Door, box)) return true;
            if (box.DoorState == EDoorState.Locked) return false;
        }
        return MarkedLootRemains(point);
    }

    internal bool TickUnlockedRoom(Agent agent)
    {
        if (agent.UnlockedRooms == null || !ReadyUnlockedRoom(agent)) return false;
        var job = agent.UnlockedRooms.Peek();
        var obj = agent.Objective;
        if (job.Remaining == null)
        {
            job.Remaining = new();
            job.Inventory = UnlockedRoomPoints(agent, job);
        }
        if (job.Inventory != null)
        {
            for (var i = 0; i < 64; i++)
            {
                if (job.Inventory.MoveNext()) continue;
                job.Inventory?.Dispose();
                job.Inventory = null;
                break;
            }
            if (job.Inventory != null) return true;
        }
        if (job.Current != null)
        {
            if (obj.Location == job.Current && obj.Status is not (ObjectiveStatus.Finished or ObjectiveStatus.Failed)) return true;
            ReleaseClaim(job.Current.Id, agent.Id);
            if (obj.Location == job.Current)
            {
                if (obj.Status == ObjectiveStatus.Failed) job.Failed++;
                else job.Finished++;
                job.Remaining.Remove(job.Current);
                obj.Location = null;
                obj.RoomLootTarget = null;
                obj.RoomLootStand = null;
                obj.Status = ObjectiveStatus.None;
            }
            job.Current = null; // A preemption is not a visit.
        }
        if (obj.Status == ObjectiveStatus.Looting && obj.Location != null)
        {
            if (job.Remaining.Contains(obj.Location)) job.Current = obj.Location;
            return true;
        }
        if (Time.time < job.NextClaimCheck) return true;
        Waypoint next = null;
        float nearest = float.PositiveInfinity;
        for (int i = job.Remaining.Count - 1; i >= 0; i--)
        {
            var p = job.Remaining[i];
            if (!EligibleUnlockedLoot(agent, job, p)) { job.Remaining.RemoveAt(i); continue; }
            if (IsClaimedByOther(p.Id, agent.Id)) continue;
            var distance = (p.Position - agent.Position).sqrMagnitude;
            if (distance < nearest) { next = p; nearest = distance; }
        }
        if (next == null)
        {
            if (job.Remaining.Count != 0)
            {
                // Leave the existing claim with its owner, without dispatching another
                // trip or retrying the last completed order while it is being looted.
                job.NextClaimCheck = Time.time + .5f;
                return true;
            }
            Log.Info($"UNLOCK LOOT: {agent} door={job.Door.Id} finished={job.Finished} inaccessible={job.Failed}");
            DropUnlockedRoom(agent, job);
            var squad = agent.Squad;
            // A solo looter can finish its anchor inside the detour. The
            // original travel timeout must not become an idle guard timer.
            if (squad.Size == 1 && agent.UnlockedRooms == null && !squad.ExtractRequested
                && squad.Objective.Location?.Category is WaypointCategory.LooseLoot or WaypointCategory.ContainerLoot
                && obj.Location == null && squad.CombatCallerMemberIdx < 0)
                squad.Objective.RepickRequested = true;
            LootContainerAction.ReevaluateLootDeparture(agent.Squad);
            return false;
        }
        if (!TryClaim(next.Id, agent.Id)) return true;
        if (obj.Location != null && obj.Location != next) ReleaseClaim(obj.Location.Id, agent.Id);
        job.Current = next;
        obj.RoomLootTarget = next;
        var physical = LootVisibility.ItemPosition((InteractableObject)next.Target);
        obj.RoomLootStand = job.Area != null ? feet => Mathf.Abs(feet.y - physical.y) <= LootProximity.MaxHeight
            && job.Area.Contains(feet + Vector3.up * .35f)
            : job.Door == _voronLootDoor ? VoronEntranceRoute.InLootRoom
            : LootProximity.BeyondDoor(job.Center, job.Toward, physical)
                ? feet => Mathf.Abs(feet.y - physical.y) <= LootProximity.MaxHeight
                    && Vector3.Dot(feet - job.Center, job.Toward) > 0f
                : null;
        obj.Location = next;
        obj.SplinterParent = null;
        obj.ArrivalPath = null;
        obj.Status = ObjectiveStatus.None;
        obj.DispatchTime = Time.time;
        agent.Guard.CoverPoint = null;
        Log.Debug($"UNLOCK LOOT: {agent} door={job.Door.Id} checking point={next.Id} remaining={job.Remaining.Count}");
        return true;
    }
}
