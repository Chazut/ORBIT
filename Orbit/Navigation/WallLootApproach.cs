using EFT.Interactive;
using Orbit.Entities;
using Orbit.Systems;
using UnityEngine;
using UnityEngine.AI;

namespace Orbit.Navigation;

// A physical wall can separate the projected waypoint or the actor from the target.
// Sample around the actual object and recheck access at the actor on arrival.
internal static class WallLootApproach
{
    private const int Directions = 8;
    private const int Samples = 1 + 3 * Directions;
    internal const float ContainerReach = LootProximity.NavSnapRadius;
    private const float AdjacentContainerReach = 2f;
    internal enum Result { Moving, Arrived, Exhausted }

    internal static WallLootApproachState CreateDetour(Agent agent)
    {
        var objective = agent.Objective;
        var state = new WallLootApproachState(objective.Location);
        if (objective.Location == objective.RoomLootTarget)
        {
            state.AllowedStand = objective.RoomLootStand;
            state.AcrossFloors = objective.RoomLootStand != null;
        }
        else if (objective.Location.VoronLootDoor != null && VoronEntranceRoute.InLootRoom(agent.Position))
            state.AllowedStand = VoronEntranceRoute.InLootRoom;
        return state;
    }

    internal static void ResumeAfterBlockedSession(Agent agent)
    {
        var objective = agent.Objective;
        if (objective.WallApproach?.Location != objective.Location)
            objective.WallApproach = CreateDetour(agent);
        var state = objective.WallApproach;
        state.RejectedStand = state.Stand ?? agent.Position;
        if ((state.RejectedStand.Value - agent.Position).sqrMagnitude <= 1f)
            objective.RejectStand(state.Location, state.RejectedStand.Value, Time.time);
        state.Stand = null;
        state.RequireNewStand = true;
        state.DispatchSprint = null;
        objective.Status = ObjectiveStatus.Moving;
    }

    internal static Result Tick(this WallLootApproachState state, Agent agent, MovementSystem movement, WaypointSystem waypoints)
    {
        if ((!agent.IsActive && !agent.IsDormant) || MovementSystem.IsTravelPaused(agent)) return Result.Moving;
        var target = state.Location.Target as InteractableObject;
        if (target == null) return Result.Exhausted;
        bool roomLoot = state.Location == agent.Objective.RoomLootTarget || state.Location.VoronLootDoor != null;
        var centre = roomLoot ? LootVisibility.ItemPosition(target)
            : target is Corpse ? LootVisibility.BodyPosition(target) : LootVisibility.Target(target);
        bool stopped = agent.Movement.Status == MovementStatus.Stopped && Time.time - agent.Objective.DispatchTime > 2f;
        bool near = state.Stand.HasValue ? (agent.Position - state.Stand.Value).sqrMagnitude <= (roomLoot ? state.Location.RadiusSqr : .25f)
            : !state.RequireNewStand && (roomLoot || (agent.Position - state.Location.Position).sqrMagnitude <= state.Location.RadiusSqr
                || state.DispatchSprint.HasValue && (agent.Position - centre).sqrMagnitude <= AdjacentContainerReach * AdjacentContainerReach);
        if (near || stopped && (state.Stand.HasValue || !state.RequireNewStand))
        {
            var head = !agent.IsDormant && agent.Bot?.LookSensor != null
                ? agent.Bot.LookSensor.HeadPoint : agent.Position + Vector3.up;
            // A room search can begin with a stale Stopped status from the previous
            // pickup. Only a dispatched stand can benefit from nav-snap recovery.
            if (!agent.Objective.StandBlocked(state.Location, agent.Position, Time.time)
                && InReach(target, agent.Position, centre, state.NextSample, roomLoot && !state.Stand.HasValue) && IsLootStand(agent.Position)
                && LootVisibility.Check(head, target, out _)) return Result.Arrived;
        }

        if (state.Stand.HasValue)
        {
            if (!stopped && agent.Movement.Status != MovementStatus.Failed) return Result.Moving;
            agent.Objective.RejectStand(state.Location, state.Stand.Value, Time.time);
            state.RejectedStand = state.Stand;
            state.Stand = null;
            state.DispatchSprint = null;
        }
        if (state.NextSample >= Samples)
        {
            // Exhaust close stands first. Permit a short reach over furniture
            // only from the correct floor and side with a clear two-way ray.
            if (target is not Corpse && LootProximity.IsFallbackStand(agent.Position, centre)
                && !agent.Objective.StandBlocked(state.Location, agent.Position, Time.time)
                && IsLootStand(agent.Position) && LootVisibility.Check(
                    !agent.IsDormant && agent.Bot?.LookSensor != null
                        ? agent.Bot.LookSensor.HeadPoint : agent.Position + Vector3.up, target, out _))
                return Result.Arrived;
            return Result.Exhausted;
        }
        int index = state.NextSample++;
        int ring = index == 0 ? 0 : (index - 1) / Directions;
        float radius = index == 0 ? 0f : ring == 0 ? .65f : ring == 1 ? 1.45f : 2.5f;
        double angle = (index - 1) * (System.Math.PI / 4);
        var seed = new Vector3(centre.x + (float)System.Math.Cos(angle) * radius,
            state.AcrossFloors ? centre.y : state.AllowedStand != null ? agent.Position.y : index == 0 || target is Corpse ? centre.y : state.Location.Position.y,
            centre.z + (float)System.Math.Sin(angle) * radius);
        // From farther away the regular mover owns staged travel and door access. Once
        // nearby, or after that first route failed, accept only a complete local path.
        bool travel = state.DispatchSprint.HasValue && (centre - agent.Position).sqrMagnitude > ContainerReach * ContainerReach;
        if (NavMesh.SamplePosition(seed, out var hit, 1.5f, NavMesh.AllAreas)
            && (hit.position - agent.Position).sqrMagnitude >= .04f
            && (!state.RejectedStand.HasValue || (hit.position - state.RejectedStand.Value).sqrMagnitude >= .04f)
            && !agent.Objective.StandBlocked(state.Location, hit.position, Time.time)
            && InReach(target, hit.position, centre, state.NextSample, roomLoot)
            && IsLootStand(hit.position)
            && LootVisibility.Check(hit.position + Vector3.up, target, out _)
            && (travel || CorpseApproach.HasCompletePath(agent.Position, hit.position, state.AcrossFloors ? null : state.AllowedStand)))
        {
            state.Stand = hit.position;
            movement.MoveToByPath(agent, hit.position, sprint: travel && state.DispatchSprint == true, styledTravel: travel);
            agent.Objective.DispatchTime = Time.time;
            Log.Debug($"LOOT WALL DETOUR: {agent} point={state.Location.Id} stand={hit.position}");
        }
        return Result.Moving;

        // An explicit 3D room boundary includes its floor. The projected waypoint
        // can be in a different room or even on another floor.
        bool IsLootStand(Vector3 feet) => state.AllowedStand?.Invoke(feet)
            ?? waypoints.HasReachedObjectiveFloor(agent, state.Location, feet);
    }

    private static bool InReach(InteractableObject target, Vector3 feet, Vector3 centre, int checkedSamples, bool requireNearbyStand)
    {
        if (requireNearbyStand) return checkedSamples > 1 + Directions
            ? LootProximity.IsFallbackStand(feet, centre) : LootProximity.IsNearbyStand(feet, centre);
        float limit = target is Corpse
            ? (checkedSamples <= 1 + Directions ? CorpseApproach.PreferredSqr : CorpseApproach.LimitSqr)
            : ContainerReach * ContainerReach;
        return (feet - centre).sqrMagnitude <= limit;
    }
}
