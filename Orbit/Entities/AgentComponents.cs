using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Orbit.Helpers;
using Orbit.Navigation;
using UnityEngine;
#if !SPT5
using Unity.Collections;
using Unity.Jobs;
#endif

namespace Orbit.Entities;

// ╔══════════════════════════════════════════════════════════════════╗
// ║ Per-agent component blocks. Each piece is small and they're       ║
// ║ always read together as the agent's "current state", so they      ║
// ║ live in one file. Enums sit next to the classes that consume them.║
// ╚══════════════════════════════════════════════════════════════════╝

// ── Guard ─────────────────────────────────────────────────────────────

#if SPT5
// SPT 5.0: Unity's job system can't run jobs scheduled from a CoreCLR plugin reliably (unproven), so the sweep's
// raycasts run synchronously at submit time (at most 4 x 25 per frame) and the handle is always complete.
public struct AreaSweepHandle
{
    public bool IsCompleted => true;
    public void Complete() { }
}

#endif
public sealed class AreaSweepJob
{
#if SPT5
    public AreaSweepHandle Handle;
    public RaycastHit[] Hits;
    public Vector3[] Directions;
    public bool[] Hit;
#else
    public JobHandle Handle;
    public NativeArray<RaycastCommand> Commands;
    public NativeArray<RaycastHit> Hits;
#endif
    internal int Count;
    internal bool InUse, Retired;
}

public enum GuardStatus
{
    None,
    Moving,
    Sweep,
    Watch,
}

public class Guard
{
    public GuardStatus Status;
    public CoverPoint? CoverPoint;
    public AreaSweepJob AreaSweepJob;
    public float WatchTimeout;
    internal int ExtractWatchProbe, ExtractWatchMisses;
    internal AirdropAmbushWatch AirdropWatch;
    public readonly List<Vector3> WatchDirections = [];

    public override string ToString()
        => $"{nameof(Guard)}({CoverPoint}, status: {Status} directions: {WatchDirections.Count})";
}

// ── Look ──────────────────────────────────────────────────────────────

public enum LookType
{
    Position,
    Direction
}

public class Look
{
    public Vector3? Target = null;
    public LookType Type = LookType.Position;
}

// ── Movement ──────────────────────────────────────────────────────────

public enum MovementStatus
{
    Stopped,
    Moving,
    Failed
}

public enum MovementUrgency
{
    High,
    Medium,
    Low
}

public class Movement
{
    // Resolve only when diagnostics are enabled. Re-reading Profile.Id through
    // IL2CPP would marshal the same string for every phase of every movement tick.
    internal string DiagnosticProfileId;
    internal readonly Orbit.Systems.BodySpacing Spacing = new();
    internal readonly Orbit.Systems.SquadTravelMotion SquadTravel = new();
    internal readonly Orbit.Systems.MovementFailureHistory Failures = new();
    internal readonly Orbit.Systems.SprintControl SprintControl = new();
    internal readonly Orbit.Systems.AwakeMotion AwakeMotion = new();
    internal Orbit.Systems.TravelMotion Travel;
    public static readonly Vector3 Infinity = new(float.MaxValue, float.MaxValue, float.MaxValue);

    /// <summary>Sentinel "no target" — far enough from anywhere that distance
    /// checks against valid positions all read as way out of range.</summary>
    public Vector3 Target = Infinity;
    public Vector3[] Path;
#if SPT5
    /// <summary>One bit per path corner the follower must reach before turning to the next one (doorway centring).</summary>
    public ulong HeldCorners;
    internal bool RailGateRealigned;
    public bool IsHeldCorner(int corner) => corner is >= 0 and < 64 && (HeldCorners & (1UL << corner)) != 0;
#endif
    public MovementStatus Status = MovementStatus.Stopped;

    public int CurrentCorner;
    public int Retry;
    public int PathRevision;

    public float Speed = 1f;
    public float Pose = 1f;
    public bool Sprint = false;
    public bool Prone = false;
    public MovementUrgency Urgency = MovementUrgency.Medium;

    /// <summary>Until this time, path-following backs off instead of advancing — a door
    /// interaction is in flight and the open animation is cancelled if the bot keeps
    /// pushing forward through the doorway.</summary>
    public float DoorInteractHoldUntil = -1f;
    internal readonly Orbit.Systems.DoorRecoveryWindow DoorRecovery = new();
#if SPT5
    internal readonly Orbit.Systems.JumpWatchState JumpWatch = new();
#endif
    internal float NextDoorCloseGuardLog;
    internal readonly Orbit.Systems.NearbyDoorCache GhostDoors = new();

    /// <summary>Next local route check. Door candidates are cached for two seconds separately.</summary>
    public float NextGhostDoorCheck;

    // Ghost gait stand-ins for what an inactive body cannot report (see MovementSystem.GhostCanSprint):
    // seconds of sprint left, the exhausted latch, and a throttled roof check replacing the environment id.
    public float GhostStamina = 14f;
    public bool GhostExhausted;
    public bool GhostIndoors;
    public float NextGhostIndoorCheck;
    public float NextGhostHeightCheck, NextGhostHeightLog;

    public bool HasPath
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => Path is { Length: > 0 };
    }

    public readonly TimePacing VoxelUpdatePacing = new(0.25f);

    public override string ToString()
        => $"Movement(Path: {CurrentCorner}/{Path?.Length}, Status: {Status} Retry: {Retry} Speed: {Speed}, Pose: {Pose} Sprint {Sprint}, Prone: {Prone})";
}

// ── Stuck (soft + hard) ───────────────────────────────────────────────

public enum SoftStuckStatus
{
    None,
    Vaulting,
    Jumping,
    Failed
}

public enum HardStuckStatus
{
    None,
    Retrying,
    Teleport,
    Failed
}

public class HardStuck
{
    public readonly PositionHistory PositionHistory = new(50);
    public readonly RollingAverage AverageSpeed = new(50);

    public HardStuckStatus Status = HardStuckStatus.None;
    public float LastUpdate;
    public float Timer;

    // Repeated teleports from near the last spot escalate to a farther rescue ring, so a bot wedged on tight
    // geometry escapes instead of landing nearby and re-wedging.
    public int TeleportCount;
    public Vector3 LastTeleportPos;
    // Consecutive hard-stuck rescues with no destination reached in between (see MovementSystem.ReportRescueLoop).
    public int RescueStreak;

    public override string ToString()
    {
        var moveDist = Mathf.Sqrt(PositionHistory.GetDistanceSqr());
        return $"HardStuck(status: {Status}, timer: {Timer}, avgSpeed: {AverageSpeed.Value} moveDist: {moveDist})";
    }
}

public class SoftStuck
{
    public Vector3 LastPosition;
    public float LastSpeed;

    public SoftStuckStatus Status = SoftStuckStatus.None;
    public float LastUpdate;
    public float Timer;
    /// <summary>
    /// Leaky accumulator of "pressed against something" seconds (0..2): grows while the agent wants to move and does not,
    /// drains at half speed while it moves, cleared when it wants no movement. Unlike <see cref="Timer"/> it survives the
    /// single moving frame of a bot jittering against a door leaf; the stuck-door fallback reads it.
    /// </summary>
    public float DoorWindow;

    /// <summary>When the body began to stand still (inside <c>StuckEscape.StillMetres</c> of <see cref="StillOrigin"/>) while soft-stuck, or -1. Restarted by the jump attempt.</summary>
    public float StillSince = -1f;

    /// <summary>Where the still window began.</summary>
    public Vector3 StillOrigin;

    /// <summary>Earliest time the verified escape may be tried again for this bot.</summary>
    public float NextEscapeAt;

    /// <summary>When the last stuck-escape write is checked again (it is undone later than the write frame), or -1.</summary>
    public float EscapeCheckAt = -1f;

    /// <summary>Where the body was before the escape write awaiting its check, and where it was put.</summary>
    public Vector3 EscapeFrom, EscapeLanding;

    /// <summary>Writes made in the current escape episode (at most <c>StuckEscape.MaxTries</c>).</summary>
    public int EscapeTries;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Reset()
    {
        Status = SoftStuckStatus.None;
        Timer = 0f;
        StillSince = -1f;
        // DoorWindow is deliberately not reset here: it drains and clears in SoftStuckRemediation.Update.
    }

    public override string ToString()
        => $"SoftStuck(status: {Status}, timer: {Timer}, lastSpeed: {LastSpeed}";
}

public class Stuck
{
    internal readonly Orbit.Systems.OrbitMovementRecovery Recovery = new();
    internal readonly Orbit.Systems.TravelProgressWatch TravelProgress = new();
    public readonly TimePacing Pacing = new(0.1f);

    public HardStuck Hard = new();
    public SoftStuck Soft = new();

    // Idle-island rescue: a bot on a navmesh chunk disconnected from the map can never path anywhere, and the
    // per-agent stuck remediation never sees it (no path means UpdateMovement early-returns), so this is a
    // separate watchdog tracked on the bot's real position, independent of move-speed and short retries.
    public Vector3 IdleRescueAnchor;
    public float IdleRescueSince = -1f; // -1 = not tracking
    public float IdleRescueLastObservedAt = -1f;
    public bool IdleRescueIntent;
#if SPT5
    public bool IdleRescueNotStranded;
    // SPT 5.0 [2026-12-17]: last time the bot was boxed in at its own avoided place (AVOID PINNED); -1 = never
    public float AvoidPinnedAt = -1f;
#endif
    internal readonly Orbit.Systems.LocalEscapeSearch LocalEscape = new();

    // Spawn-island rescue: keys off being parked near spawn while unable to path to any other agent, since such a
    // bot still "arrives" at its few on-island waypoints (so the idle-island watchdog above can't catch it).
    // SpawnIslandRescued doubles as "resolved": set once rescued or once it proves it can reach the map.
    public Vector3 SpawnIslandPos;
    public float SpawnIslandSeenAt;
    public bool SpawnIslandRescued;
    public int SpawnIslandAttempts;
    public float SpawnIslandNextProbeAt;
    public int SpawnIslandWaypointCursor;
    internal readonly Orbit.Systems.SpawnRescueProgress SpawnProgress = new();
    public float SpawnIslandDisconnectedSince = -1f;

    // Ghost rescue: consecutive PathInvalid results while dormant (see MovementSystem.TrackGhostPathInvalid).
    public int GhostInvalidPathStreak;

    public override string ToString() => $"Stuck(soft: {Soft} hard: {Hard})";
}
