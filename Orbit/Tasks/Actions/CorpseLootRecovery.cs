using EFT.Interactive;
using Orbit.Entities;
using Orbit.Navigation;
using Orbit.Systems;
using UnityEngine;

namespace Orbit.Tasks.Actions;

// One local step per claimed search. No new reach approval, wall detour or
// inventory transaction while the normal movement queue is bringing us back.
internal sealed class CorpseLootRecovery(Agent agent, Waypoint location, WaypointSystem waypoints, MovementSystem movement)
{
    internal enum Result { Waiting, Ready, Failed }

    private readonly float _deadline = Time.time + 6f;
    private int _sample;
    private int? _revision;
    private bool _resumed;

    internal Result Tick(Corpse corpse, Vector3 body, bool near)
    {
        var feet = agent.Position;
        if ((feet - body).sqrMagnitude > CorpseApproach.LimitSqr
            || agent.Movement.Status == MovementStatus.Moving && _revision != agent.Movement.PathRevision
            || !_resumed && Time.time >= _deadline) return Result.Failed;
        // The movement system applies the requested crouch even without a path.
        // Wait for the native transition before choosing a stand or transferring.
        if (agent.Player.MovementContext.IsInPronePose) return _resumed ? Result.Failed : Result.Waiting;
        if (near)
        {
            if (agent.Objective.StandBlocked(location, feet, Time.time)
                || !LootVisibility.Check(agent.Bot.LookSensor?.HeadPoint ?? feet + Vector3.up, corpse, out _))
                return Result.Failed;
            Stop();
            _resumed = true;
            return Result.Ready;
        }
        if (_resumed || movement == null) return Result.Failed;
        if (_revision.HasValue)
            return _revision == agent.Movement.PathRevision && agent.Movement.Status == MovementStatus.Moving
                ? Result.Waiting : Result.Failed;

        if (_sample >= CorpseApproach.Samples || _sample == 0
            && !LootVisibility.Check(agent.Bot.LookSensor?.HeadPoint ?? feet + Vector3.up, corpse, out _)) return Result.Failed;
        if (!CorpseApproach.TryStand(_sample++, feet, body, corpse, null, out var stand, CanWalk)
            || (stand - body).sqrMagnitude > CorpseApproach.PreferredSqr
            || !CanWalk(stand) || agent.Objective.StandBlocked(location, stand, Time.time)) return Result.Waiting;
        movement.MoveToByPath(agent, stand, pose: agent.Movement.Pose, sprint: false);
        _revision = agent.Movement.PathRevision;
        return Result.Waiting;

        bool CanWalk(Vector3 corner) => (corner - body).sqrMagnitude <= CorpseApproach.LimitSqr
            && Allowed(agent, location, waypoints, corner);
    }

    internal static bool Allowed(Agent agent, Waypoint location, WaypointSystem waypoints, Vector3 feet)
    {
        var objective = agent.Objective;
        if (location.VoronLootDoor != null && !VoronEntranceRoute.InLootRoom(feet)) return false;
        return location == objective.RoomLootTarget && objective.RoomLootStand != null
            ? objective.RoomLootStand(feet)
            : waypoints.HasReachedObjectiveFloor(agent, location, feet);
    }

    internal void Stop()
    {
        if (_revision == agent.Movement.PathRevision) MovementSystem.StopAtCorpse(agent);
    }
}
