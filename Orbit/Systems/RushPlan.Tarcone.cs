using EFT.Interactive;
using Orbit.Entities;
using Orbit.Navigation;
using UnityEngine;

namespace Orbit.Systems;

internal sealed partial class RushPlan
{
    private TarconeWalk _tarcone;

    internal bool OwnsRoomWalk(Agent agent) => _tarcone != null && agent == _actor && !_paused
        && !Main.Completed && !agent.SoloExtractRequested && TarconeWalk.Local(agent.Position)
        && _orders.TryGetValue(agent, out var order) && agent.Objective.Location == order;

    private bool TryStartTarcone(Squad squad, WaypointSystem w, Door door)
    {
        if (door == null || door.Id != TarconeWalk.DoorId || door.DoorState != EDoorState.Open
            || w.TarconeLoot == null || w.WalkPhysical == null || _room?.HasNativeVolume != true
            || !TarconeWalk.Landing(_actor.Position, out var landing)) return false;
        // Use the fixed portal, never the rotating leaf, to line up with the opening.
        var axis = w.TarconePortal(door, out var frame) && Mathf.Abs(frame.x + 206.03f) < .22f ? frame.x : -206.03f;
        var hallZ = -106.41f;
        Door office = null;
        foreach (var id in TarconeWalk.Offices)
        {
            var candidate = w.RushDoor(id);
            if (candidate == null || candidate.DoorState is not (EDoorState.Open or EDoorState.Shut)
                || !w.TarconePortal(candidate, out var officeFrame)) continue;
            hallZ = officeFrame.z;
            office = candidate;
            break;
        }
        var walk = new TarconeWalk(landing, axis, office, hallZ);
        if (!_room.Contains(walk.Hall) || !walk.TryPath(_actor.Position, walk.Hall, door, out var path)
            || !walk.TryPath(path[path.Length - 1], walk.Return, door, out _)) return false;
        _tarcone = walk;
        _route.Reset();
        Log.Info($"RUSH TARCONE: {squad} missing floor, landing={landing} hall={walk.Hall} office={office?.Id}");
        WalkTarcone(squad, w, path);
        return true;
    }

    private bool WalkTarcone(Squad squad, WaypointSystem w, Vector3[] path)
    {
        if (w.WalkPhysical?.Invoke(_actor, path) != true) return Skip(squad, w, "room walk unavailable");
        var order = Point(w, path[path.Length - 1], "Tarcone office", .35f);
        SetOrder(_actor, order, w);
        _actor.Objective.Status = ObjectiveStatus.Moving;
        squad.Objective.Location = order;
        squad.Objective.Status = SquadObjectiveState.Active;
        _tarcone.MoveUntil = Time.time + 10f;
        return true;
    }

    private bool TickTarcone(Squad squad, WaypointSystem w, Door door)
    {
        var walk = _tarcone;
        var feet = _actor.Position;
        var now = Time.time;
        if (!TarconeWalk.Local(feet)) return Skip(squad, w, "room walk interrupted");
        if (OwnsRoomWalk(_actor) && _actor.Objective.Status == ObjectiveStatus.Moving && now < walk.MoveUntil
            && (_actor.Objective.Location.Position - feet).sqrMagnitude > .12f) return true;
        if (!w.TryOperationWork(this)) return true;
        _nextWork = now + .2f;
        if (!walk.Entered)
        {
            if ((walk.Hall - feet).sqrMagnitude > .64f || !_room.Contains(feet))
            {
                if (++walk.Attempts <= 2 && walk.TryPath(feet, walk.Hall, door, out var retry))
                    return WalkTarcone(squad, w, retry);
                walk.Leaving = true;
            }
            else
            {
                walk.Entered = true;
                walk.Attempts = 0;
                SetStatus(squad, "looting");
                Log.Info($"RUSH TARCONE: {squad} entered feet={feet} candidates={w.TarconeLoot.Count}");
            }
        }
        if (!walk.Leaving)
        {
            var office = walk.Office;
            if (office != null && office.DoorState is EDoorState.Shut or EDoorState.Interacting)
            {
                if (walk.DoorWait == 0f && office.DoorState == EDoorState.Shut
                    && DoorStep(office).InteractionCheck(feet)) w.OpenRushDoor?.Invoke(_actor, office);
                if (walk.DoorWait == 0f) walk.DoorWait = now + 5f;
                if (now < walk.DoorWait) return true;
            }
            if (SearchTarcone(squad, w, door)) return !Main.Completed;
            walk.Leaving = true;
            SetStatus(squad, "leaving room");
        }
        if ((feet - walk.Return).sqrMagnitude <= .64f && TarconeWalk.Landing(feet, out _))
        {
            if (!walk.Entered) return Skip(squad, w, "room entrance blocked");
            w.CompleteRushEntry(_actor, door);
            Log.Info($"RUSH TARCONE: {squad} back on landing feet={feet} searches={walk.Searches}");
            return Visit(squad, w);
        }
        if (++walk.Attempts <= 3 && walk.TryPath(feet, walk.Return, door, out var exit))
            return WalkTarcone(squad, w, exit);
        return Skip(squad, w, "room return blocked");
    }

    private bool SearchTarcone(Squad squad, WaypointSystem w, Door door)
    {
        var walk = _tarcone;
        if (walk.Candidate != null)
        {
            var item = walk.Candidate;
            walk.Candidate = null;
            if (!w.TarconeAvailable(_actor, item) || item.Target is not InteractableObject target) return true;
            var actual = LootVisibility.ItemPosition(target);
            bool CanReach(Vector3 feet) => _room.Contains(feet) && LootProximity.IsNearbyStand(feet, actual)
                && target != null && LootVisibility.Check(feet + Vector3.up, target, out _);
            if (!CanReach(_actor.Position) || !w.TryClaim(item.Id, _actor.Id)) return true;
            _loot = new Waypoint(item.Id, item.Category, item.Name, _actor.Position, .25f,
                item.Doors, item.CoverPoints, target);
            SetOrder(_actor, _loot, w);
            _actor.Objective.RoomLootTarget = _loot;
            _actor.Objective.RoomLootStand = CanReach;
            _actor.Objective.Status = ObjectiveStatus.Looting;
            squad.Objective.Location = _loot;
            walk.Searches++;
            Log.Info($"RUSH TARCONE: {squad} search={item.Id} feet={_actor.Position} item={actual}");
            return true;
        }
        // Probe at most one item per work slot. A shelf or an adjacent locked office
        // does not become lootable just because its original NavMesh point was dropped.
        foreach (var item in w.TarconeLoot)
        {
            if (!_attempted.Add(item.Id) || !w.TarconeAvailable(_actor, item)
                || item.Target is not InteractableObject target) continue;
            var actual = LootVisibility.ItemPosition(target);
            if (!TarconeWalk.InRoom(actual) || !_room.Contains(new Vector3(actual.x, walk.Hall.y, actual.z))) continue;
            for (int i = 0; i < 8; i++)
            {
                float angle = Mathf.PI + i * Mathf.PI / 4f;
                var goal = new Vector3(actual.x + .75f * Mathf.Cos(angle), walk.Hall.y, actual.z + .75f * Mathf.Sin(angle));
                if (!_room.Contains(goal) || !LootVisibility.Check(goal + Vector3.up, target, out _)
                    || !walk.TryPath(_actor.Position, goal, door, out var path)
                    || !walk.TryPath(path[path.Length - 1], walk.Return, door, out _)) continue;
                walk.Candidate = item;
                WalkTarcone(squad, w, path);
                return true;
            }
            return true;
        }
        return false;
    }
}
