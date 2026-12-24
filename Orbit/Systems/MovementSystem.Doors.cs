using System.Collections.Generic;
using EFT;
using EFT.Interactive;
using Orbit.Entities;
using Orbit.Helpers;
using UnityEngine;

namespace Orbit.Systems;

/// <summary>
/// Door approach / stuck tests, the finaliser for leaves left <c>Interacting</c>, and the rate-limited
/// "why was this nearby door skipped" log. Split out of <c>MovementSystem.cs</c>; the door flow itself
/// (<c>HandleDoors</c>, <c>OpenDoor</c>, <c>DoorWatch</c>) stays there.
/// </summary>
public partial class MovementSystem
{
    #region Pass-the-door test (vanilla BotDoorOpener.WantPassTheDoor)

    // Vanilla's door opener asks whether the segment bot -> path corner (stretched 0.25 m behind the bot and 0.5 m past
    // the corner) crosses the door's segment, with the chest within 0.6 m of the door link's height and the door's
    // MidOpen point within 2 m. That test tolerates any approach angle; the forward ray of IsBotApproachingDoor clips the
    // leaf tip on a diagonal approach and misses (Customs: two bots camped 300 s at door_Custom_Natalia_Volkova_
    // TEMP_00007 with the gate below declining every frame).
    private const float PassDoorHeightTolerance = 0.6f;
    private const float PassDoorMidOpenReachSqr = 2f * 2f;
    private const float PassDoorBehindMeters = 0.25f;
    private const float PassDoorBeyondMeters = 0.5f;
    private const float PassDoorLookaheadMeters = 4f;

    /// <summary>
    /// True when the path ahead of the bot crosses this door link, whatever the angle: chest height within
    /// <see cref="PassDoorHeightTolerance"/> of the link, the door's MidOpen point within 2 m, and the polyline from the
    /// bot through the next corners (<see cref="PathCrossLookaheadSegments"/> segments, about
    /// <see cref="PassDoorLookaheadMeters"/> m) crossing the link's open segment (Open1-Open2: the doorway with the leaf
    /// shut, where vanilla's BotDoorOpener tests a shut door) in XZ. Close1-Close2_Normal is the swung-open leaf and is not
    /// tested here: HandleDoors only reaches this code for doors that are not Open or Interacting.
    /// </summary>
    private static bool WantsPassDoor(Agent agent, NavMeshDoorLink doorLink)
    {
        var movement = agent.Movement;
        if (!movement.HasPath || movement.Path == null) return false;

        var position = agent.Position;
        var chest = position + Vector3.up;
        if (Mathf.Abs(chest.y - doorLink.Open1.y) >= PassDoorHeightTolerance) return false;
        if ((doorLink.MidOpen - chest).sqrMagnitude > PassDoorMidOpenReachSqr) return false;

        var path = movement.Path;
        var start = position;
        var remaining = PassDoorLookaheadMeters;
        var last = Mathf.Min(path.Length, movement.CurrentCorner + PathCrossLookaheadSegments);
        for (var c = movement.CurrentCorner; c < last && remaining > 0f; c++)
        {
            var end = path[c];
            var dx = end.x - start.x;
            var dz = end.z - start.z;
            var length = Mathf.Sqrt(dx * dx + dz * dz);
            if (length < 0.05f) continue; // corner at the bot (a fresh path starts with corner 0 = the bot's position)

            var dirX = dx / length;
            var dirZ = dz / length;
            var from = new Vector3(start.x - dirX * PassDoorBehindMeters, start.y, start.z - dirZ * PassDoorBehindMeters);
            var to = new Vector3(end.x + dirX * PassDoorBeyondMeters, end.y, end.z + dirZ * PassDoorBeyondMeters);
            if (PathHelper.Segments2dIntersectXZ(from, to, doorLink.Open1, doorLink.Open2))
                return true;

            remaining -= length;
            start = end;
        }

        return false;
    }

    #endregion

    #region Stuck-against-door fallback

    private bool NearOpenDoor(Agent agent)
    {
        foreach (var door in agent.Movement.GhostDoors.Get(_doorSystem, agent.Position))
            if (door != null && door.DoorState == EDoorState.Open && OccupiesDoor(door, agent.Position))
                return true;
        return false;
    }

    // The soft-stuck timer is reset by any frame that moves (a wedged bot jitters against a leaf and the timer never
    // reached 0.5 s). The door window is a leaky accumulator over the last 1-2 s: it grows while stuck, drains at half
    // speed while moving and is cleared when the bot wants no movement or the soft-stuck updates went stale.
    private const float StuckDoorWindowSeconds = 0.75f;
    private const float StuckDoorBlindSeconds = 1.5f;
    private const float StuckDoorHeadingMinCos = 0.2f; // within ~78° of the path heading
    private const float StuckDoorBoundsPadding = 0.4f;
    private const float StuckDoorBoundsRayMeters = 1.5f;
    internal const float StuckDoorWindowCap = 2f;
    internal const float StuckDoorWindowDecay = 0.5f;

    /// <summary>
    /// Soft-stuck (<see cref="SoftStuck.DoorWindow"/> ≥ <see cref="StuckDoorWindowSeconds"/>) with the door panel within
    /// arm's reach (1.25 m) AND ahead: the path polyline crosses the door link, the panel is touching, within ~78° of the
    /// heading to the next corner, or the heading ray enters the panel's bounds grown by
    /// <see cref="StuckDoorBoundsPadding"/> m. Past <see cref="StuckDoorBlindSeconds"/> of window the heading is not
    /// asked at all: a bot that has been pressed against a shut leaf for that long gets the door opened.
    /// </summary>
    private bool IsStuckAgainstDoor(Agent agent, NavMeshDoorLink doorLink)
    {
        var soft = agent.Stuck.Soft;
        // SoftStuckRemediation only runs after HandleDoors in the tick and clears the window on its next update; a
        // window left over from before the agent went inactive (e.g. a combat layer) must not count.
        if (soft.DoorWindow < StuckDoorWindowSeconds || Time.time - soft.LastUpdate > StuckTimerStaleSeconds) return false;
        var door = doorLink.Door;
        var collider = door.Collider;
        if (collider == null) return false;

        var agentPos = agent.Position;
        var chest = agentPos + Vector3.up;
        var bounds = collider.bounds;
        var closest = bounds.ClosestPoint(chest);
        if ((closest - chest).sqrMagnitude > StuckDoorReachSqr) return false;

        var heading = PathHeading(agent, agentPos);
        var hasHeading = heading.sqrMagnitude >= 0.04f;
        var blind = soft.DoorWindow >= StuckDoorBlindSeconds;
        var crosses = false;
        var touching = false;
        var hitsBounds = false;
        var dot = 0f;
        if (hasHeading)
        {
            crosses = PathHelper.Segments2dIntersectXZ(agentPos, agentPos + heading, doorLink.Open1, doorLink.Open2)
                      || WantsPassDoor(agent, doorLink);
            var toDoor = closest - agentPos;
            toDoor.y = 0f;
            // Panel right at/around the bot's centre: pressed against it, count as ahead.
            touching = toDoor.sqrMagnitude < 0.01f;
            dot = !touching ? Vector3.Dot(heading.normalized, toDoor.normalized) : 0f;
            bounds.Expand(StuckDoorBoundsPadding * 2f);
            hitsBounds = bounds.IntersectRay(new Ray(chest, heading.normalized), out var enterDistance) && enterDistance <= StuckDoorBoundsRayMeters;
        }

        var open = blind || (hasHeading && (crosses || touching || dot >= StuckDoorHeadingMinCos || hitsBounds));
        if (ShouldLogDoorSkip(agent, door))
        {
            Log.Warning($"STUCK DOOR GATE: {agent} door={door.Id} window={soft.DoorWindow:F2}s corner={(hasHeading ? (agentPos + heading).ToString("F2") : "none")} dot={dot:F2} crosses={(crosses ? "yes" : "no")} touching={(touching ? "yes" : "no")} bounds={(hitsBounds ? "yes" : "no")} blind={(blind ? "yes" : "no")} opened={(open ? "yes" : "no")}");
        }

        return open;
    }

    #endregion

    #region Leaves left Interacting

    // Bot-driven interactions never get the game's completion callback, and an interaction another layer or vanilla
    // cancels by walking away leaves the leaf Interacting with nobody to finish it. HandleDoors refuses an Interacting
    // door, so every later bot stands in front of it. A leaf that has not moved for LeftLeafStillSeconds is settled to
    // the pose it is nearer to (DoorWatch only covers interactions ORBIT started itself).
    private const float LeftLeafStillSeconds = 1f;
    private const float LeftLeafHeldStillSeconds = 4f; // a live InteractingPlayer on the Interacting leaf, or the leaf still at its start angle: the game may be mid-animation
    private const float LeftLeafRestDegrees = 1f; // the leaf is "at its start angle" within this of the Open or Shut pose
    private const float LeftLeafHumanMeters = 6f; // a player this close to the door may be operating it (remote interactions set no InteractingPlayer)
    private const float LeftLeafMovedDegrees = 0.25f;
    private const float LeftLeafSeenGapSeconds = 0.5f; // a gap longer than this restarts the still clock
    private const int LeftLeafMaxTracked = 64;

    private struct LeafTrack
    {
        public float Angle;
        public float StillSince;
        public float LastSeen;
        public ulong Revision;
    }

    private readonly Dictionary<int, LeafTrack> _leafTracks = new();

    /// <summary>
    /// Called for a nearby <c>Interacting</c> door: tracks its angle and settles it (state, angle, interaction-result
    /// event) to the nearer of Open/Shut once it has stood still for <see cref="LeftLeafStillSeconds"/> with no
    /// interacting player (or <see cref="LeftLeafHeldStillSeconds"/> with one). Doors an ORBIT interaction touched within
    /// <see cref="DoorWatchTimeoutSeconds"/> are left to DoorWatch.
    /// </summary>
    private void TrackInteractingLeaf(Agent agent, Door door)
    {
        if (!door.enabled || !door.Operatable || OperationInteraction.IsOwned(door) || HumanNearDoor(door)) return;

        var id = door.GetInstanceID();
        var now = Time.time;
        if (_doorInteractCooldown.TryGetValue(id, out var last) && now - last < DoorWatchTimeoutSeconds) return;

        var angle = door.CurrentAngle;
        var revision = Orbit.Api.OrbitDoorEvents.Revision(door);
        if (!_leafTracks.TryGetValue(id, out var track)
            || now - track.LastSeen > LeftLeafSeenGapSeconds
            || track.Revision != revision || Mathf.Abs(Mathf.DeltaAngle(angle, track.Angle)) > LeftLeafMovedDegrees)
        {
            if (_leafTracks.Count >= LeftLeafMaxTracked && !_leafTracks.ContainsKey(id)) _leafTracks.Clear();
            _leafTracks[id] = new LeafTrack { Angle = angle, StillSince = now, LastSeen = now, Revision = revision };
            return;
        }

        track.LastSeen = now;
        _leafTracks[id] = track;
        var held = IsHeldByPlayer(door);
        var shutAngle = door.GetAngle(EDoorState.Shut);
        var openAngle = Orbit.Api.OrbitDoorPose.TargetAngle(door);
        var toOpen = Mathf.Abs(Mathf.DeltaAngle(angle, openAngle));
        var toShut = Mathf.Abs(Mathf.DeltaAngle(angle, shutAngle));
        // A leaf still at its start pose has not begun to move: the game waits 0.5 s plus the handle animation first, and a key unlock stands longer.
        var atRest = toShut <= LeftLeafRestDegrees || toOpen <= LeftLeafRestDegrees;
        if (now - track.StillSince < (held || atRest ? LeftLeafHeldStillSeconds : LeftLeafStillSeconds)) return;

        var target = toOpen <= toShut
            ? EDoorState.Open
            : EDoorState.Shut;
        _leafTracks.Remove(id);
        try
        {
            SnapDoorState(door, target, Orbit.Api.OrbitDoorEvents.Operation.Repair);
            Log.Warning($"DoorWatch: {agent} finalised door Id={door.Id} left Interacting (leaf still {now - track.StillSince:F1}s at {angle:F1}°, holder={(held ? "yes" : "none")}) → {target}");
        }
        catch (System.Exception e)
        {
            Log.Warning($"DoorWatch: {agent} failed to finalise left-Interacting door Id={door.Id}: {e.Message}");
        }
    }

    /// <summary>True when a human player (local or remote) stands within <see cref="LeftLeafHumanMeters"/> of the door.</summary>
    private bool HumanNearDoor(Door door)
    {
        var doorPos = door.transform.position;
        for (var i = 0; i < _humanPlayers.Count; i++)
        {
            var human = _humanPlayers[i];
            if (human != null && (human.Position - doorPos).sqrMagnitude <= LeftLeafHumanMeters * LeftLeafHumanMeters) return true;
        }

        return false;
    }

    /// <summary>
    /// Completes an interaction the way BSG's breach completion does: the state, the physical leaf pose and the
    /// interaction-result event (the headless build never plays the open animation for bot interactions).
    /// </summary>
    private static void SnapDoorState(Door door, EDoorState state,
        Orbit.Api.OrbitDoorEvents.Operation operation = Orbit.Api.OrbitDoorEvents.Operation.Finalize)
    {
        // The open pose is the swing's result angle when the interaction set one (OrbitDoorPose), else the door's open angle.
        var angle = state == EDoorState.Open ? Orbit.Api.OrbitDoorPose.TargetAngle(door) : door.GetAngle(state);
        door.DoorState = state;
        door.CurrentAngle = angle;
        EFT.GlobalEvents.GlobalEventsController.CreateEvent<EFT.GlobalEvents.InteractiveObjectInteractionResultEvent>()
            .Invoke(door, state);
        Orbit.Api.OrbitDoorEvents.Raise(door, operation);
    }

    #endregion

    #region Skipped-door log

    private const float DoorSkipLogIntervalSeconds = 10f; // per (agent, door)
    private const float DoorSkipWindowSeconds = 10f;
    private const int DoorSkipWindowMax = 20; // lines per window, all agents
    private const float DoorSkipNearMeters = 1.5f; // a door this close that was not opened is worth a line
    private const float DoorSkipStuckSeconds = 0.4f;

    private readonly Dictionary<long, float> _doorSkipLast = new();
    private float _doorSkipWindowStart;
    private int _doorSkipWindowCount;
    private int _doorSkipSuppressed;

    /// <summary>
    /// Rate limiter of the skipped-door lines: at most one per (agent, door) every
    /// <see cref="DoorSkipLogIntervalSeconds"/> and <see cref="DoorSkipWindowMax"/> per <see cref="DoorSkipWindowSeconds"/>
    /// overall (the dropped ones are counted and reported when the window rolls). Checked before the line is built.
    /// </summary>
    private bool ShouldLogDoorSkip(Agent agent, Door door)
    {
        var now = Time.time;
        if (now - _doorSkipWindowStart >= DoorSkipWindowSeconds)
        {
            if (_doorSkipSuppressed > 0)
                Log.Warning($"DOOR SKIP: {_doorSkipSuppressed} more skipped-door lines suppressed in the last {DoorSkipWindowSeconds:F0}s");
            _doorSkipWindowStart = now;
            _doorSkipWindowCount = 0;
            _doorSkipSuppressed = 0;
        }

        var key = DoorWatchKey(agent.Id, door.GetInstanceID());
        if (_doorSkipLast.TryGetValue(key, out var last) && now - last < DoorSkipLogIntervalSeconds) return false;
        if (_doorSkipWindowCount >= DoorSkipWindowMax)
        {
            // Count once per (agent, door) interval, not once per frame: the number means lines that would have been written.
            _doorSkipLast[key] = now;
            _doorSkipSuppressed++;
            return false;
        }

        if (_doorSkipLast.Count > 512) _doorSkipLast.Clear();
        _doorSkipLast[key] = now;
        _doorSkipWindowCount++;
        return true;
    }

    /// <summary>
    /// Warning line for a nearby door (≤ 3 m) HandleDoors did not open, with the reason. A plain Open door is not a skip
    /// (null reason) unless the bot is soft-stuck next to it; a door the bot is only passing (not approaching, farther
    /// than <see cref="DoorSkipNearMeters"/>, not stuck) is not logged either.
    /// </summary>
    private void LogDoorSkip(Agent agent, Door door, string reason)
    {
        if (reason == null || !ShouldLogDoorSkip(agent, door)) return;

        var position = agent.Position;
        var doorPos = door.transform.position;
        var dx = doorPos.x - position.x;
        var dz = doorPos.z - position.z;
        Log.Warning($"DOOR SKIP: {agent} door={door.Id} reason={reason} state={door.DoorState} operatable={door.Operatable} enabled={door.enabled} held={(IsHeldByPlayer(door) ? "yes" : "no")} angle={door.CurrentAngle:F1} dist={Mathf.Sqrt(dx * dx + dz * dz):F2}m dy={doorPos.y - position.y:F2}m stuck={agent.Stuck.Soft.DoorWindow:F2}s");
    }

    /// <summary>
    /// True while a player is operating the interactive object: its state is Interacting AND <c>InteractingPlayer</c> is set and
    /// alive. The game never clears <c>InteractingPlayer</c> (it stays the last user after the interaction ends), so a Shut or
    /// Open door with a user is NOT held; vanilla's BotDoorOpener does not read it at all, it goes by the state and
    /// <c>Operatable</c> only (one raid: 94 DOOR SKIPs "held-by-player state=Shut", 69 of them with the stuck
    /// window at 0.75 s or more, so bots stood against shut doors for the rest of the raid).
    /// </summary>
    internal static bool IsHeldByPlayer(WorldInteractiveObject door)
    {
        if (door.DoorState != EDoorState.Interacting) return false;
        var user = door.InteractingPlayer;
        if (user == null) return false;
        return user is not Player player || player.HealthController is { IsAlive: true };
    }

    /// <summary>Why the state guard of HandleDoors refused <paramref name="door"/>; null for a plain Open door.</summary>
    private static string DoorStateSkipReason(Agent agent, Door door)
    {
        if (!door.enabled) return "disabled";
        if (!door.Operatable) return "not-operatable";
        if (OperationInteraction.IsOwned(door)) return "owned-by-operation";
        if (door.DoorState == EDoorState.Interacting) return IsHeldByPlayer(door) ? "held-by-player" : "interacting-no-user";
        if (door.DoorState == EDoorState.Open)
            return agent.Stuck.Soft.DoorWindow >= DoorSkipStuckSeconds ? "open-while-stuck" : null;
        return "state-guard";
    }

    /// <summary>True when a door not approached is worth a "not-approaching" line: the bot is at the leaf or soft-stuck.</summary>
    private static bool IsNearOrStuckAtDoor(Agent agent, Door door)
    {
        if (agent.Stuck.Soft.DoorWindow >= DoorSkipStuckSeconds) return true;
        var position = agent.Position;
        var doorPos = door.transform.position;
        var dx = doorPos.x - position.x;
        var dz = doorPos.z - position.z;
        return dx * dx + dz * dz <= DoorSkipNearMeters * DoorSkipNearMeters;
    }

    #endregion
}
