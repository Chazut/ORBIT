using System.Collections.Generic;
using Orbit.Navigation;
using UnityEngine;

namespace Orbit.Entities;

// ── Per-agent objective ──────────────────────────────────────────────

public enum ObjectiveStatus
{
    None,
    Moving,
    Looting,
    Extracting,
    Finished,
    Failed
}

public class Objective
{
    public ObjectiveStatus Status;
    public Waypoint Location;
    internal Waypoint RoomLootTarget;
    internal System.Func<Vector3, bool> RoomLootStand;
    public Vector3[] ArrivalPath;

    /// <summary>
    /// When this agent was dispatched as a follower to a loot splinter instead of the squad's main objective,
    /// this points to the squad's main objective the splinter was picked around. Lets UpdateAgents recognise
    /// that the follower is still "aligned" with the squad even though Location != squad.Objective.Location,
    /// and avoid re-dispatching them every tick.
    /// </summary>
    public Waypoint SplinterParent;

    /// <summary>
    /// Time.time when this objective was assigned. The arrival-failure check needs a grace window after
    /// dispatch — without it, an agent transitioning from Guard (Movement.Status == Stopped) directly into
    /// Goto fails arrival on the FIRST tick because BSG's BotMover hasn't begun the new move yet, the
    /// Stopped state lingers from Guard, and our check fires "stopped outside arrival radius" before the
    /// bot has moved a single metre — a Guard→Goto transition can otherwise register a failure within a
    /// few frames of dispatch, before the bot has left its Guard spot. Goto's stuck-at-destination branch
    /// reads this and skips the failure trigger until the bot has had time to actually start moving.
    /// </summary>
    public float DispatchTime;

    internal WallLootApproachState WallApproach;
    // The approach is recreated on redispatch. Remember only physical
    // interaction failures, per member, for a bounded time.
    private (Waypoint Point, Vector3 Stand, float Time)[] _blockedStands;
    private int _nextBlocked;
    internal void RejectStand(Waypoint point, Vector3 stand, float now)
    {
        if (StandBlocked(point, stand, now)) return;
        _blockedStands ??= new (Waypoint, Vector3, float)[25];
        _blockedStands[_nextBlocked] = (point, stand, now);
        _nextBlocked = (_nextBlocked + 1) % _blockedStands.Length;
    }

    // Redispatch may skip travel only when arrival would accept this same stand.
    internal bool CanSkipTravel(Waypoint point, Vector3 position, float now)
        => (point.Position - position).sqrMagnitude <= point.RadiusSqr && !StandBlocked(point, position, now);

    internal bool StandBlocked(Waypoint point, Vector3 stand, float now)
    {
        if (_blockedStands == null) return false;
        foreach (var old in _blockedStands)
            if (old.Point == point && now >= old.Time && now - old.Time < 60f &&
                (stand - old.Stand).sqrMagnitude < .35f * .35f) return true;
        return false;
    }
    internal Vector3? CorpseApproachPosition;
    internal Vector3? CorpseLastStand;
    internal int CorpseProbeIndex;
    internal bool CorpseProbing;
    internal float CorpseLootReachSqr;

    /// <summary>
    /// Time.time when the agent last made meaningful progress inside the loose exfil radius
    /// but outside its trigger. The local fallback can despawn a stuck bot from its current
    /// position. Reset on movement, leaving the radius, entering the trigger or a new dispatch.
    /// -1 means the outside-trigger timer is not armed.
    /// </summary>
    public float ExfilOutsideTriggerSince = -1f;
    public Vector3 ExfilOutsideTriggerLastPosition;

    public override string ToString() => $"Objective({Location}, status: {Status})";
}

internal sealed class WallLootApproachState(Waypoint location)
{
    internal readonly Waypoint Location = location;
    internal Vector3? Stand;
    internal Vector3? RejectedStand;
    internal int NextSample;
    internal bool? DispatchSprint; // Original travel gait. Null during local recovery.
    internal bool RequireNewStand;
    internal System.Func<Vector3, bool> AllowedStand;
    internal bool AcrossFloors;
}

// ── Per-squad objective ──────────────────────────────────────────────

public enum SquadObjectiveState
{
    Active,
    Wait
}

public class SquadObjective
{
    public Waypoint Location;
    public Waypoint LocationPrevious;
    public readonly List<CoverPoint> CoverPoints = [];

    public SquadObjectiveState Status = SquadObjectiveState.Wait;

    public float StartTime;
    public float Duration;
    public bool DurationAdjusted;

    // A change of main priority is not proof that the current POI was visited.
    public bool RepickRequested;

    // Bound full waypoint re-selection when every member has exhausted nearby loot.
    // Kept across anchor changes so repeated empty picks cannot spin each strategy tick.
    public float NextLootExhaustionRecheckAt;

    public override string ToString()
        => $"SquadObjective({Location}, {Status}, timeout: {Time.time - StartTime} / {Duration})";
}
