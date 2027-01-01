using EFT.Interactive;
using Orbit.Entities;
using Orbit.Helpers;
using Orbit.Navigation;
using Orbit.Tasks.Actions;
using UnityEngine;

namespace Orbit.Systems;

internal sealed partial class OperationPlan
{
    private bool _roomStarted, _roomLeaving;
    private Door _roomDoor;
#if SPT5
    private Vector3 _roomGoal;
    private System.Collections.Generic.HashSet<Agent> _roomWalkers;

    // Keep ownership across the few frames between loot, regroup and the switch.
    // The squad may also have members still following ordinary paths outside.
    internal bool OwnsRoomWalk(Agent member) => Active && _roomStarted && !_paused
        && _roomWalkers?.Contains(member) == true && !member.SoloExtractRequested
        && (InterchangeExitWalk.Entered(member.Position)
            || member.Objective.Location?.InterchangeWalk == true && InterchangeExitWalk.AtEntrance(member.Position));

    // The parking mesh stops outside the door. Walk the recorded threshold on
    // verified floor and keep the normal loot and extraction actions in charge.
    private bool TickSaferoom(Squad squad, WaypointSystem waypoints)
    {
        var step = Current;
        if (step.Kind == OperationStepKind.Extract)
        {
            if (step.Exit.Target is ExfiltrationPoint exit && exit.Status == EExfiltrationStatus.NotPresent)
                foreach (var member in squad.Members)
                    if (ExfilArrival.CompletingRoom(member, exit)) return true;
            if (Status != "extracting" && _stepActiveElapsed > 15f)
                return End(squad, waypoints, "11SR activation timeout");
            return TickExtract(squad, waypoints);
        }
        if (step.BestEffort)
        {
            // Routing to a projected switch can put the operator back outside.
            if (ExfilArrival.IsInside(_actor, _regroup) && TryNearbyInteraction(squad, waypoints, "inside 11SR")) return true;
            return Advance(squad, waypoints);
        }
        if (!_roomStarted)
        {
            if (!waypoints.TryOperationWork(this)) return true;
            _roomDoor = step.Object as Door;
            _roomGoal = InterchangeExitWalk.Inside;
            if (Definition.Extraction)
            {
                var target = _steps[Count - 1].Exit;
                var trigger = ExfilArrival.BunkerVolume((ExfiltrationPoint)target.Target);
                if (!InterchangeExitWalk.TryRoomGoal(trigger, out _roomGoal))
                    return End(squad, waypoints, "no physical stand in 11SR trigger");
                target.ExfilInteriorPosition = _roomGoal;
            }
            _roomStarted = true;
            ReleaseOrders(squad, waypoints);
            _stepActiveElapsed = _elapsed = 0;
            Log.Info($"MULTISTEP 11SR: {squad} entry={_actor.Position} stand={_roomGoal} items={waypoints.SaferoomLoot?.Count}");
        }
        if (_roomDoor == null || _roomDoor.DoorState != EDoorState.Open)
            return End(squad, waypoints, "11SR door unavailable");
        if (_stepActiveElapsed > ServerConfig.MultiStep.RegroupTimeout + ServerConfig.MultiStep.LootDuration + 25f)
            return End(squad, waypoints, "11SR approach timeout");
        if (step.Kind == OperationStepKind.Regroup)
        {
            _regroup = step.Exit;
            if (_regroupAt < 0 && ExfilArrival.IsInside(_actor, step.Exit)) _regroupAt = Time.time;
            if (_regroupAt >= 0 && Time.time - _regroupAt > ServerConfig.MultiStep.RegroupTimeout)
                return End(squad, waypoints, "11SR regroup timeout");
            foreach (var member in squad.Members)
            {
                if (!member.IsActive || member.SoloExtractRequested || ReadyInside(member, step.Exit)) continue;
                if (RoomMoving(member)) continue;
                if (!waypoints.TryOperationWork(this)) return true;
                if (!InterchangeExitWalk.AtEntrance(member.Position) && !InterchangeExitWalk.Entered(member.Position))
                    SetOrder(member, Point(waypoints, InterchangeExitWalk.Outside, "Approach 11SR"), waypoints);
                else if (!WalkRoom(member, _roomGoal, waypoints))
                    return End(squad, waypoints, "11SR regroup blocked");
                return true;
            }
            foreach (var member in squad.Members)
                if (member.IsActive && !member.SoloExtractRequested && !ReadyInside(member, step.Exit)) return true;
            return Advance(squad, waypoints);
        }
        if (_loot != null)
        {
            if (_actor.Objective.Location == _loot && _actor.Objective.Status is not (ObjectiveStatus.Failed or ObjectiveStatus.Finished))
                return true;
            waypoints.ReleaseClaim(_loot.Id, _actor.Id);
            _attemptedLoot.Add(_loot.Id);
            _loot = null;
        }
        if (RoomMoving(_actor)) return true;
        if (!waypoints.TryOperationWork(this)) return true;
        if (_roomLeaving)
        {
            if ((_actor.Position - InterchangeExitWalk.Outside).sqrMagnitude <= .64f)
                return Advance(squad, waypoints);
            return End(squad, waypoints, "11SR return interrupted");
        }
        if (!InterchangeExitWalk.Entered(_actor.Position))
        {
            if (!WalkRoom(_actor, InterchangeExitWalk.Inside, waypoints))
                return End(squad, waypoints, "11SR entrance blocked");
            return true;
        }
        if (Status != "looting") { Status = "looting"; _elapsed = 0; LogStep(squad); }
        if (_elapsed < ServerConfig.MultiStep.LootDuration && FindRoomLoot(waypoints)) return true;
        if (Definition.Extraction) return Advance(squad, waypoints);
        _roomLeaving = true;
        return WalkRoom(_actor, InterchangeExitWalk.Outside, waypoints)
            || End(squad, waypoints, "11SR return blocked");
    }

    private bool ReadyInside(Agent member, Waypoint exit) =>
        ExfilArrival.IsInside(member, exit) && (member.Position - _roomGoal).sqrMagnitude <= 12.25f;

#endif

    private void ResetLeverWalk()
    {
        _roomStarted = _roomLeaving = false;
#if SPT5
        _roomWalkers?.Clear();
#endif
    }

    // Object 14 uses the card door for access only. The operator must come back
    // to the parking mesh before routing to the container on the far side of the map.
    private bool TickSaferoomLever(Squad squad, WaypointSystem waypoints)
    {
        if (!OperationInteraction.OpenPoseSettled(_roomDoor))
            return End(squad, waypoints, "Object 14 lost 11SR access");
        if (!_roomStarted)
        {
            _roomStarted = true;
            _elapsed = 0;
            _route.Reset();
            ReleaseOrders(squad, waypoints);
        }
        if (_elapsed >= 25f) return End(squad, waypoints, "Object 14 lever timeout");
        if (RoomMoving(_actor)) return true;
        if (!waypoints.TryOperationWork(this)) return true;

        var feet = _actor.Position;
        var inside = InterchangeExitWalk.Entered(feet);
        var activated = Satisfied(Current);
        if (activated || _roomLeaving)
        {
            var outside = InterchangeExitWalk.Outside;
            if (!inside && (!InterchangeExitWalk.AtEntrance(feet) || feet.z >= outside.z || (feet - outside).sqrMagnitude <= .64f))
                return activated ? Advance(squad, waypoints) : End(squad, waypoints, "Object 14 lever blocked");
            _roomLeaving = true;
            return WalkRoom(_actor, outside, waypoints)
                || End(squad, waypoints, "Object 14 return blocked");
        }
        if (!inside && !InterchangeExitWalk.AtEntrance(feet))
        {
            // Resume on the ordinary mesh if combat displaced the operator.
            ResetLeverWalk();
            RetryNavigation(squad, waypoints);
            return true;
        }
        if (inside && Current.CanInteract(feet))
        {
            var gap = Current.InteractionPoint - feet;
            gap.y = 0;
            if (gap.sqrMagnitude <= 4f)
                return Interact(squad, waypoints, "inside 11SR");
        }

        // Try the aisle in front of the lever, then either side. Each segment
        // is floor- and capsule-checked and reach is rechecked at the actual feet.
        var target = Current.Position;
        for (int i = 0; i < 3; i++)
        {
            var stand = new Vector3(target.x + (i == 0 ? 0f : i == 1 ? .65f : -.65f),
                InterchangeExitWalk.Inside.y, target.z + 1.15f);
            if (InterchangeExitWalk.Entered(stand) && Current.CanInteract(stand)
                && WalkRoom(_actor, stand, waypoints)) return true;
        }
        if (!inside) return End(squad, waypoints, "Object 14 entrance blocked");
        _roomLeaving = true;
        return WalkRoom(_actor, InterchangeExitWalk.Outside, waypoints)
            || End(squad, waypoints, "Object 14 return blocked");
    }

    private bool RoomMoving(Agent agent) => _orders.TryGetValue(agent, out var order)
        && agent.Objective.Location == order && agent.Objective.Status is ObjectiveStatus.None or ObjectiveStatus.Moving;

    private bool WalkRoom(Agent member, Vector3 goal, WaypointSystem waypoints)
    {
        if (!InterchangeExitWalk.TryRoomWalk(member.Position, goal, _roomDoor, out var path)) return false;
#if SPT5
        if (waypoints.WalkSaferoom?.Invoke(member, path) != true) return false;
#else
        if (waypoints.WalkPhysical?.Invoke(member, path) != true) return false;
#endif
        var order = Point(waypoints, path[path.Length - 1], "Walk 11SR", .25f);
        order.InterchangeWalk = true;
#if SPT5
        (_roomWalkers ??= new()).Add(member);
#endif
        SetOrder(member, order, waypoints);
        member.Objective.Status = ObjectiveStatus.Moving;
        if (member == _actor) _squad.Objective.Location = order;
        return true;
    }

#if SPT5
    private bool FindRoomLoot(WaypointSystem waypoints)
    {
        if (waypoints.SaferoomLoot == null) return false;
        foreach (var item in waypoints.SaferoomLoot)
        {
            if (!_attemptedLoot.Add(item.Id) || !GotoObjectiveAction.IsLootableForAgent(_actor, item)
                || item.Target is not InteractableObject target || target == null || !waypoints.TryClaim(item.Id, _actor.Id))
                continue;
            var actual = LootVisibility.ItemPosition(target);
            if (InterchangeExitWalk.InRoom(actual))
            {
                for (var i = 0; i < 8; i++)
                {
                    var seed = actual + new Vector3(Mathf.Cos(i * Mathf.PI / 4f), 0, Mathf.Sin(i * Mathf.PI / 4f)) * .8f;
                    seed.y = InterchangeExitWalk.Inside.y;
                    if (!InterchangeExitWalk.Entered(seed) || !LootVisibility.Check(seed + Vector3.up, target, out _)
                        || !InterchangeExitWalk.TryRoomWalk(_actor.Position, seed, _roomDoor, out var path)
                        || !LootProximity.IsNearbyStand(path[path.Length - 1], actual)
                        || waypoints.WalkSaferoom?.Invoke(_actor, path) != true) continue;
                    _loot = new Waypoint(item.Id, item.Category, item.Name, path[path.Length - 1], .25f,
                        item.Doors, item.CoverPoints, item.Target) { InterchangeWalk = true };
                    SetOrder(_actor, _loot, waypoints);
                    _actor.Objective.Status = ObjectiveStatus.Moving;
                    _squad.Objective.Location = _loot;
                    Log.Info($"MULTISTEP 11SR: {_squad} loot={item} item={actual} stand={_loot.Position}");
                    return true;
                }
            }
            waypoints.ReleaseClaim(item.Id, _actor.Id);
            return true; // one item search per work slice
        }
        return false;
    }
#endif
}
