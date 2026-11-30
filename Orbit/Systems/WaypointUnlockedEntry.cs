using Orbit.Entities;
using Orbit.Helpers;
using EFT.Interactive;
using UnityEngine;

namespace Orbit.Systems;

public partial class WaypointSystem
{
    internal bool WaitForUnlockedDoorEntry(Agent agent, MovementSystem movement)
    {
        if (agent.UnlockedRooms is not { Count: > 0 } jobs) return false;
        var job = jobs.Peek();
        var order = agent.Objective;
        if (job.Current != order.Location || order.Status is not (ObjectiveStatus.None or ObjectiveStatus.Moving)) return false;
        if ((!agent.IsActive && !agent.IsDormant) || MovementSystem.IsTravelPaused(agent)) return true;
        if (job.Entry.AlternateRoute) return false;
        // A combat handoff resets the navigation order. If it displaced the
        // looter outside the room, verify the doorway again before resuming.
        if (job.Entry.Entered && (order.Status != ObjectiveStatus.None || StillInside(job, agent.Position))) return false;
        if (Time.time < job.Entry.PollAt) return true;
        job.Entry.PollAt = Time.time + .25f;
        return ApproachUnlockedEntrance(agent, movement, job);
    }

    private bool StillInside(UnlockedRoomSearch job, Vector3 feet)
    {
        if (_voronLootDoor != null && job.Door == _voronLootDoor) return VoronEntranceRoute.InLootRoom(feet);
        if (job.Area != null && !job.Area.Contains(feet + Vector3.up * .35f)) return false;
        var offset = feet - job.Center;
        return offset.x * offset.x + offset.z * offset.z >= 9f || Vector3.Dot(offset, job.Toward) >= .4f;
    }

    private bool ApproachUnlockedEntrance(Agent agent, MovementSystem movement, UnlockedRoomSearch job)
    {
        bool open = job.Door != null && job.Door.DoorState == EDoorState.Open;
        bool voron = _voronLootDoor != null && job.Door == _voronLootDoor;
        var inward = job.Toward;
        if (voron && Vector3.Dot(VoronEntranceRoute.RoomStand - job.Center, inward) < 0f) inward = -inward;
        var result = job.Entry.Tick(agent.Position, job.Center, inward,
                voron ? VoronEntranceRoute.InLootRoom :
                    job.Area == null ? null : feet => job.Area.Contains(feet + Vector3.up * .35f),
                Time.time, agent.Movement.Status == MovementStatus.Moving,
                goal => movement.MoveToByPath(agent, goal, sprint: false),
                goal => CrossOpenDoor?.Invoke(agent, job.Door, goal) == true,
                voron ? VoronEntranceRoute.RoomStand : null, open);
        if (result == UnlockedDoorEntry.Result.Working) return true;
        if (result == UnlockedDoorEntry.Result.Unavailable)
        {
            if (job.Door != null && job.Door.DoorState is EDoorState.Shut or EDoorState.Interacting
                && (agent.Position - job.Center).sqrMagnitude <= 6.25f)
            {
                if (job.Entry.ClosedSince < 0f) job.Entry.ClosedSince = Time.time;
                if (Time.time - job.Entry.ClosedSince < 5f)
                {
                    if (job.Door.DoorState == EDoorState.Shut
                        && new OperationStep { Kind = OperationStepKind.Access, Object = job.Door }.CanInteract(agent.Position))
                        movement.OpenObjectiveDoor(agent, job.Door);
                    return true;
                }
            }
            Log.Info($"UNLOCK LOOT: {agent} door={job.Door?.Id} entry unavailable feet={agent.Position} remaining={job.Remaining.Count}");
            // Another entrance can still give access. The ordinary room search
            // checks the actual feet against the indoor volume before each interaction.
            if (agent.Objective.RoomLootStand != null)
            { job.Entry.AlternateRoute = true; return false; }
            DropUnlockedRoom(agent, job);
            return true;
        }
        Log.Info($"UNLOCK LOOT: {agent} door={job.Door.Id} entered feet={agent.Position} remaining={job.Remaining.Count}");
        return false;
    }
}
