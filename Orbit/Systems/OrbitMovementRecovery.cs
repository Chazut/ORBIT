using EFT;
using UnityEngine;
using UnityEngine.AI;

namespace Orbit.Systems;

// Per Agent, so neither recycled bot IDs nor subsequent raids inherit a recovery anchor.
internal sealed class OrbitMovementRecovery
{
    internal readonly RescueProgress Progress = new();
    internal Vector3 Anchor { get; private set; }
    internal bool HasAnchor { get; private set; }
    internal bool OnMesh { get; private set; }
    internal float OffMeshSince { get; private set; } = -1f;
    private float _anchorAt, _nextCheck;
    private float _supportedSince = -1f;
    private Vector3 _probeOrigin;
    private int _failedProbes;
    private float _nextProbe;
    private float _nextTeleportCheck;
    internal bool TeleportCheckDeferred => Time.time < _nextTeleportCheck;
    internal void DeferUnsafeTeleport() => _nextTeleportCheck = Time.time + 0.5f;
    private readonly Vector3[] _rescuePoints = new Vector3[16];
    private readonly float[] _rescueTimes = new float[16];
    private int _rescueCount, _rescueIndex;
    // Animation can run between registration and the first layer selection.
    // Constrain the very first native fallback just like a later handoff.
    internal bool HandoffPending { get; private set; } = true;
    private float _nextHandoffProbe, _nextHandoffReport;

    // Support-loss tracking; the trigger names are what the recovery log lines print.
    internal const string TriggerUnsupportedFall = "unsupported-fall";
    internal const string TriggerFreefall = "freefall";
    internal const string TriggerBelowAnchor = "below-anchor";
    internal const string TriggerOffMesh = "off-mesh";
    private const float AirborneSeconds = 0.3f;
    private const float FreefallSeconds = 0.65f;
    internal const float FloorBelowRange = 2.2f;
    private const float BelowAnchorMetres = 0.75f;
    private const float FallAttemptSeconds = 0.5f;
    private const float FallSuppressSeconds = 1f;
    private float _airborneSince = -1f, _suppressFallUntil, _nextFallAttempt;
    private Vector3 _lastGrounded, _airborneFrom, _offMeshFrom;
    private bool _hasGrounded, _airborneFromGrounded;
    private float _lastGroundedAt, _airborneFromAt;
    private string _bailReason;
    private int _bailCount;
    private float _onMeshSince = -1f;

    // The last NavMesh point the body stood on with physical support (the anchor's conditions without its
    // 0.5 s wait). Unlike the anchor it survives Recovered() and Suspend(), so a hand-off to another layer or a
    // teleport never leaves a fall with nowhere to return to; TryFallbackPoint bounds how far and old it may be.
    private Vector3 _supported;
    private float _supportedAt;
    private bool _hasSupported;
    private const float FallbackMetres = 40f;
    private const float FallbackHeight = 15f;
    private const float FallbackSeconds = 300f;
    private const float OffMeshFallbackMetres = 8f;
    private const float OffMeshFallbackSeconds = 10f;
    internal const string FallbackNone = "no-fallback";

    /// <summary>Places this bot must not route over again (rescued edges, refused ledge corners).</summary>
    internal readonly AvoidPoints Avoid = new();

    private Vector3 _failedEdge, _detourOrigin, _refusedDestination;
    private float _detourRetryAt, _destinationUntil;
    private float _localEdgeUntil, _previousLocalRetry;

    internal bool HasFailedDetour(Vector3 origin) => Time.time < _detourRetryAt && (origin - _detourOrigin).sqrMagnitude < 4f;

    internal bool DetourBlocked(Vector3 origin, Vector3 edge)
        => HasFailedDetour(origin)
            && (edge - _failedEdge).sqrMagnitude < 1f;

    internal void DetourFailed(Vector3 origin, Vector3 edge, float retryAt)
    {
        // The detour backoff itself lasts as long as ordinary route failure history.
        // Count fresh searches at the same physical ledge, even across a new objective.
        var local = Time.time - _ledgeAt <= 2f && (_ledgePoint - edge).sqrMagnitude <= 1f
            && (origin - edge).sqrMagnitude <= 1f;
        var repeated = local && _previousLocalRetry > 0f && Time.time >= _previousLocalRetry
            && Time.time - _previousLocalRetry <= 5f && (_detourOrigin - origin).sqrMagnitude <= 1f
            && (_failedEdge - edge).sqrMagnitude <= 1f;
        _previousLocalRetry = local ? retryAt : 0f;
        _localEdgeUntil = repeated ? Time.time + 3f : 0f;
        _detourOrigin = origin;
        _failedEdge = edge;
        _detourRetryAt = retryAt;
    }

    internal bool TryBlockedStart(Vector3 position, out Vector3 target)
    {
        target = _refusedDestination;
        if (_previousLocalRetry <= 0f) return false;
        if ((position - _detourOrigin).sqrMagnitude > 1f || Time.time > _previousLocalRetry + 5f)
            _localEdgeUntil = _previousLocalRetry = 0f;
        return Time.time < _localEdgeUntil;
    }

    internal bool CrossesFailedDetour(Vector3 origin, Vector3[] corners)
        => Time.time < _detourRetryAt && (origin - _detourOrigin).sqrMagnitude < 4f
            && Avoid.Touches(corners, out var edge) && DetourBlocked(origin, edge);

    internal void RefusedDestination(Vector3 target)
    {
        _refusedDestination = target;
        _destinationUntil = _detourRetryAt;
    }

    internal void ClearRefusedDestination() => _destinationUntil = 0f;

    internal bool WasRefusedAtEdge(Vector3 origin, Vector3 target)
        => Time.time < _destinationUntil && (origin - _detourOrigin).sqrMagnitude < 4f
            && (target - _refusedDestination).sqrMagnitude < 0.01f;

    private float _nextLedgeReport;

    /// <summary>One ledge-gate line per five seconds and bot.</summary>
    internal bool ShouldReportLedge()
    {
        if (Time.time < _nextLedgeReport) return false;
        _nextLedgeReport = Time.time + 5f;
        return true;
    }

    private float _nextReplanReport;

    /// <summary>One re-plan line per five seconds and bot.</summary>
    internal bool ShouldReportReplan()
    {
        if (Time.time < _nextReplanReport) return false;
        _nextReplanReport = Time.time + 5f;
        return true;
    }

    private bool _supportLossReported;

    /// <summary>True once per airborne episode (re-armed when the body is grounded again): the log gets one support-loss line per fall.</summary>
    internal bool ShouldReportSupportLoss()
    {
        if (_supportLossReported) return false;
        _supportLossReported = true;
        return true;
    }

    /// <summary>
    /// Per-tick body-support watch. Returns the trigger that says the body lost support and must go back to the
    /// last supported anchor now, or null. Triggers: continuously airborne for <see cref="AirborneSeconds"/>
    /// with no floor within <see cref="FloorBelowRange"/> below the feet (<see cref="TriggerUnsupportedFall"/>),
    /// or <c>MovementContext.FreefallTime</c> past <see cref="FreefallSeconds"/>
    /// (<see cref="TriggerFreefall"/>, a drop deeper than a survivable hop). Reads two context fields per tick;
    /// the floor ray only runs once the body has been airborne for <see cref="AirborneSeconds"/>.
    /// </summary>
    /// <param name="airborneAllowed">False while a native jump, vault or climb owns the body.</param>
    internal string ObserveSupport(Player player, Vector3 position, bool airborneAllowed)
    {
        var context = player?.MovementContext;
        if (context == null || !BotGroundPlacement.Finite(position)) return null;
        if (context.IsGrounded)
        {
            _airborneSince = -1f;
            _supportLossReported = false;
            _lastGrounded = position;
            _lastGroundedAt = Time.time;
            _hasGrounded = true;
            return null;
        }
        var now = Time.time;
        if (_airborneSince < 0f)
        {
            _airborneSince = now;
            _airborneFromGrounded = _hasGrounded;
            _airborneFrom = _hasGrounded ? _lastGrounded : position;
            _airborneFromAt = _hasGrounded ? _lastGroundedAt : now;
        }
        if (!airborneAllowed || now < _suppressFallUntil || now - _airborneSince < AirborneSeconds) return null;
        if (context.FreefallTime >= FreefallSeconds) return TriggerFreefall;
        return BotGroundPlacement.HasFloorBelow(player, FloorBelowRange) ? null : TriggerUnsupportedFall;
    }

    /// <summary>The anchor lies within <paramref name="metres"/> (horizontally) of the point and is at most <paramref name="seconds"/> old.</summary>
    internal bool AnchorWithin(Vector3 point, float metres, float seconds)
        => HasAnchor && Within(Anchor, _anchorAt, point, metres, seconds);

    /// <summary>The recorded <paramref name="at"/> is at most <paramref name="seconds"/> old and <paramref name="recorded"/> lies within <paramref name="metres"/> (horizontally) of <paramref name="point"/>.</summary>
    internal static bool Within(Vector3 recorded, float at, Vector3 point, float metres, float seconds)
    {
        if (Time.time - at > seconds) return false;
        var dx = recorded.x - point.x;
        var dz = recorded.z - point.z;
        return dx * dx + dz * dz <= metres * metres;
    }

    /// <summary>
    /// The return point when there is no usable anchor (<see cref="TryReturnPoint"/> said no): where the body
    /// last stood grounded before this fall, else the last physically supported NavMesh point it stood on.
    /// Null when one is usable, else why none is. Both must be recent, within <see cref="FallbackMetres"/> (fall
    /// triggers) or <see cref="OffMeshFallbackMetres"/> (every other trigger) of the body, not more than <see cref="FallbackHeight"/> below it (a point above a body that fell is fine) and on the NavMesh, and the grounded point must also pass the
    /// physical-floor check (<see cref="BotGroundPlacement.TryResolve"/>), because a body can stand "grounded" on a
    /// NavMesh triangle that has no floor. Only a fall trigger has a grounded point; the supported point serves
    /// every trigger. <paramref name="at"/> is when the point was recorded.
    /// </summary>
    internal string TryFallbackPoint(BotOwner bot, string trigger, Vector3 position, out Vector3 point, out float at)
    {
        point = default;
        at = 0f;
        var reason = FallbackNone;
        var fall = trigger is TriggerUnsupportedFall or TriggerFreefall;
        // A body that merely stands off the mesh (the 2 s rule, e.g. just released by a combat layer) may only go back to a
        // point it left a moment ago; a fall may go farther back.
        var metres = fall ? FallbackMetres : OffMeshFallbackMetres;
        var seconds = fall ? FallbackSeconds : OffMeshFallbackSeconds;
        if (_airborneFromGrounded && fall)
        {
            reason = CheckFallback(bot, _airborneFrom, _airborneFromAt, position, true, metres, seconds, out point);
            if (reason == null) { at = _airborneFromAt; return null; }
        }
        if (_hasSupported)
        {
            var supported = CheckFallback(bot, _supported, _supportedAt, position, false, metres, seconds, out point);
            if (supported == null) { at = _supportedAt; return null; }
            reason = supported;
        }
        point = default;
        return reason;
    }

    private static string CheckFallback(BotOwner bot, Vector3 candidate, float at, Vector3 position, bool verifyFloor,
        float maxMetres, float maxSeconds, out Vector3 point)
    {
        point = default;
        if (Time.time - at > maxSeconds) return "fallback-stale";
        var dx = candidate.x - position.x;
        var dz = candidate.z - position.z;
        if (dx * dx + dz * dz > maxMetres * maxMetres || candidate.y - position.y < -FallbackHeight)
            return "fallback-far";
        if (!TrySample(candidate, out var sampled)) return "fallback-off-mesh";
        if (BotLandingGuard.IsRejected(bot, sampled)) return "fallback-rejected";
        if (verifyFloor && !BotGroundPlacement.TryResolve(bot.GetPlayer, sampled, out _, out _)) return "fallback-unsupported";
        point = sampled;
        return null;
    }

    /// <summary>True when the body is off the NavMesh and more than <see cref="BelowAnchorMetres"/> below the anchor.</summary>
    internal bool BelowAnchor(Vector3 position)
        => !OnMesh && HasAnchor && Anchor.y - position.y > BelowAnchorMetres;

    /// <summary>The 2 s rule: standing (or lying) off the NavMesh for <c>2 s</c>.</summary>
    internal bool StandingOffMesh
        => !OnMesh && OffMeshSince >= 0f && Time.time - OffMeshSince >= 2f;

    /// <summary>Spaces the placement attempts of airborne triggers; they skip the shared probe budget.</summary>
    internal bool FallAttemptDue()
    {
        if (Time.time < _nextFallAttempt) return false;
        _nextFallAttempt = Time.time + FallAttemptSeconds;
        return true;
    }

    /// <summary>
    /// Where the body left support for <paramref name="trigger"/>: the last grounded position before the
    /// airborne episode, or the first off-mesh observation (at most a quarter second after leaving the mesh).
    /// </summary>
    internal Vector3 AbandonedPoint(string trigger)
        => trigger is TriggerUnsupportedFall or TriggerFreefall ? _airborneFrom : _offMeshFrom;

    /// <summary>True for the first few distinct bail reasons of one episode, so the log gets one line per episode.</summary>
    internal bool ShouldReportBail(string reason)
    {
        if (_bailCount >= 3 || reason == _bailReason) return false;
        _bailReason = reason;
        _bailCount++;
        return true;
    }

    /// <summary>Anchors the freshly returned body: the return point is a validated, supported NavMesh point.</summary>
    internal void SeedAnchor(Vector3 point)
    {
        HasAnchor = true;
        Anchor = point;
        _anchorAt = Time.time;
    }

    internal void CancelHandoff() => HandoffPending = false;

    internal static void InvalidateNativePosition(BotMover mover, Vector3 position)
    {
        // These coordinates are a current reference, not a certified NavMesh anchor. Invalidate
        // both link flags and timestamps so the first native tick cannot reuse the old spawn.
        mover._linkedToNavmeshInitially = false;
        mover._lastGoodCastPointTime = float.NegativeInfinity;
        mover._prevPosLinkedTime = float.NegativeInfinity;
        mover._lastGoodCastPoint = mover._prevSuccessLinkedFrom = mover._prevLinkPos = position;
        mover.PositionOnWayInner = mover._positionOnWayCasted = position;
        mover._prevOffsetGoodCasted = Vector3.zero;
        mover._prevOffsetGoodCastedTime = float.NegativeInfinity;
    }

    internal void ConfirmNativeLink(BotMover mover, EBotLinkResult result)
    {
        if (!HandoffPending || result is not (EBotLinkResult.complete or EBotLinkResult.extraConnect)) return;
        var position = mover._owner.GetPlayer.Position;
        if (!TrySample(position, out _) || !BotGroundPlacement.HasSupport(mover._owner.GetPlayer)) return;
        HandoffPending = false;
    }

    internal Vector3 HandoffFallback(BotMover mover)
    {
        var position = mover._owner.GetPlayer.Position;
        // FindBetterPosition normally searches 100m around historical anchors. Until the native
        // mover confirms a fresh link, only a supported local landing may replace the body position.
        if (Time.time >= _nextHandoffProbe)
        {
            _nextHandoffProbe = Time.time + 2f;
            if (BotLandingGuard.TryHandoffLanding(mover._owner, out var landing))
            {
                InvalidateNativePosition(mover, landing);
                Log.Debug($"MOVEMENT HANDOFF: {mover._owner.Profile.Nickname} local recovery from={position} to={landing}");
                return landing;
            }
            if (Time.time >= _nextHandoffReport)
            {
                _nextHandoffReport = Time.time + 10f;
                Log.Debug($"MOVEMENT HANDOFF: {mover._owner.Profile.Nickname} awaiting local support at={position}; distant fallback suppressed");
            }
        }
        if (Finite(position)) InvalidateNativePosition(mover, position);
        return position;
    }

    // The last pair records a departure followed by its landing. Only another
    // stall at that landing is a repeat, even if the squad has retargeted.
    internal bool StalledAtLastLanding(Vector3 point, float window)
    {
        if (_rescueCount == 0) return false;
        int i = (_rescueIndex + _rescuePoints.Length - 1) % _rescuePoints.Length;
        return Time.time - _rescueTimes[i] < window
            && (point - _rescuePoints[i]).sqrMagnitude <= 2f * 2f;
    }

    internal bool RecentlyRescuedAt(Vector3 point)
    {
        for (var i = 0; i < _rescueCount; i++)
            if (Time.time - _rescueTimes[i] < 120f && (point - _rescuePoints[i]).sqrMagnitude < 6f * 6f)
                return true;
        return false;
    }

    internal void RecordLocalRescue(Vector3 from, Vector3 to)
    {
        RememberRescuePoint(from);
        RememberRescuePoint(to);
        Recovered(to);
    }

    private void RememberRescuePoint(Vector3 point)
    {
        _rescuePoints[_rescueIndex] = point;
        _rescueTimes[_rescueIndex] = Time.time;
        _rescueIndex = (_rescueIndex + 1) % _rescuePoints.Length;
        if (_rescueCount < _rescuePoints.Length) _rescueCount++;
    }

    internal bool Observe(Vector3 position, BotMover mover, bool force = false)
    {
        if (mover == null || !force && Time.time < _nextCheck) return false;
        _nextCheck = Time.time + 0.25f;
        OnMesh = TrySample(position, out var point);
        if (!OnMesh)
        {
            _supportedSince = -1f;
            _onMeshSince = -1f;
            if (OffMeshSince < 0f)
            {
                OffMeshSince = Time.time;
                _offMeshFrom = position;
            }
            return true;
        }
        OffMeshSince = -1f;
        // A body that flickers across the mesh edge is still one episode: re-arm the bail log only after
        // three steady seconds on the mesh.
        if (_onMeshSince < 0f) _onMeshSince = Time.time;
        if (Time.time - _onMeshSince >= 3f)
        {
            _bailReason = null;
            _bailCount = 0;
        }
        // Grounded state and a physical support check must agree before this can become a return point.
        // A supported interval prevents the teleport frame from certifying its own destination.
        if (!BotGroundPlacement.HasSupport(mover._owner?.GetPlayer)
            || BotLandingGuard.IsRejected(mover._owner, point))
        { _supportedSince = -1f; return true; }
        RememberSupported(point);
        if (_supportedSince < 0f) _supportedSince = Time.time;
        if (Time.time - _supportedSince < 0.5f) return true;
        HasAnchor = true;
        Anchor = point;
        _anchorAt = Time.time;
        SeedNativePosition(mover, point);
        return true;
    }

    private void RememberSupported(Vector3 point)
    {
        _supported = point;
        _supportedAt = Time.time;
        _hasSupported = true;
    }

    internal bool TryPrepareHandoff(Vector3 position, BotMover mover)
    {
        // A current navigation point and a stable rescue anchor have different lifetimes.
        // Invalidate the rescue history as native movement takes control. Never teleport here:
        // SetPlayerToNavMesh can fall back to old anchors and a 100m search even with a local input.
        Suspend();
        HandoffPending = mover != null;
        _nextHandoffProbe = Time.time + 0.5f;
        _nextHandoffReport = 0f;
        if (mover != null && Finite(position)) InvalidateNativePosition(mover, position);
        if (mover == null || !TrySample(position, out var point)
            || !BotGroundPlacement.HasSupport(mover._owner?.GetPlayer)
            || BotLandingGuard.IsRejected(mover._owner, point)) return false;
        RememberSupported(point);
        SeedNativePosition(mover, point);
        return true;
    }

    private static void SeedNativePosition(BotMover mover, Vector3 point)
    {
        // Only a successful, local NavMesh sample may advance the native recovery anchors.
        mover._lastGoodCastPoint = point;
        mover._prevSuccessLinkedFrom = point;
        mover._prevLinkPos = point;
        mover.PositionOnWayInner = point;
        mover._lastGoodCastPointTime = Time.time;
        mover._prevPosLinkedTime = Time.time;
    }

    /// <summary>
    /// Null when the anchor can be returned to, else why not: <c>no-anchor</c>, <c>anchor-stale</c> (older than
    /// 30 s, never send a bot back to a distant historical spawn) or <c>anchor-off-mesh</c>.
    /// </summary>
    internal string TryReturnPoint(out Vector3 point)
    {
        point = default;
        if (!HasAnchor) return "no-anchor";
        if (Time.time - _anchorAt > 30f) return "anchor-stale";
        return TrySample(Anchor, out point) ? null : "anchor-off-mesh";
    }

    internal static bool TrySample(Vector3 position, out Vector3 point)
    {
        point = default;
        if (!Finite(position) || !NavMesh.SamplePosition(position, out var hit, 0.75f, NavMesh.AllAreas)
            || !Finite(hit.position) || (hit.position - position).sqrMagnitude > 0.75f * 0.75f
            || Mathf.Abs(hit.position.y - position.y) > 0.5f) return false;
        point = hit.position;
        return true;
    }

    /// <summary>
    /// True when the NavMesh itself covers <paramref name="position"/>: a mesh point within 0.1 m horizontally
    /// (up to 0.5 m in height, since the mesh can sit off the physical floor). Unlike <see cref="TrySample"/> it
    /// does not snap to a nearby mesh, so it separates a mesh that over-promises from a probe point that merely
    /// lies near walkable ground.
    /// </summary>
    internal static bool OnMeshAt(Vector3 position)
    {
        if (!Finite(position) || !NavMesh.SamplePosition(position, out var hit, 0.5f, NavMesh.AllAreas))
            return false;
        float dx = hit.position.x - position.x;
        float dz = hit.position.z - position.z;
        return dx * dx + dz * dz <= 0.01f;
    }

    private float _ledgeAt = -100f;
    private Vector3 _ledgePoint;
    private int _ledgeRepeats;

    /// <summary>
    /// Registers a ledge refusal. True from the second refusal at the same spot (within 1 m, 15 s), when
    /// asking for the same route again cannot help.
    /// </summary>
    internal bool LedgeRepeated(Vector3 point)
    {
        var dx = point.x - _ledgePoint.x;
        var dz = point.z - _ledgePoint.z;
        _ledgeRepeats = Time.time - _ledgeAt < 15f && dx * dx + dz * dz < 1f ? _ledgeRepeats + 1 : 1;
        _ledgeAt = Time.time;
        _ledgePoint = point;
        if (_ledgeRepeats < 2) return false;
        _ledgeRepeats = 0;
        return true;
    }

    private static bool Finite(Vector3 point)
        => !float.IsNaN(point.x) && !float.IsInfinity(point.x)
            && !float.IsNaN(point.y) && !float.IsInfinity(point.y)
            && !float.IsNaN(point.z) && !float.IsInfinity(point.z);

    internal bool ProbeDue(Vector3 position)
        => (position - _probeOrigin).sqrMagnitude > 3f * 3f || Time.time >= _nextProbe;

    internal bool BeginProbe(Vector3 position)
    {
        if ((position - _probeOrigin).sqrMagnitude > 3f * 3f)
        {
            _probeOrigin = position;
            _failedProbes = 0;
            _nextProbe = 0f;
        }
        if (Time.time < _nextProbe) return false;
        // Reserve the slot before navigation runs, including callers sharing this frame.
        _nextProbe = Time.time + 5f;
        return true;
    }

    internal void ProbeFailed()
    {
        _failedProbes++;
        _nextProbe = Time.time + (_failedProbes == 1 ? 5f : _failedProbes == 2 ? 15f : 60f);
    }

    /// <summary>
    /// A taken return: the next probe waits, the anchor is spent and the airborne clock restarts.
    /// <paramref name="position"/> is where the body was observed after the teleport. This deliberately does
    /// not zero the observation cadence: the next observation stays 0.25 s away, so a body that is moved
    /// back by something else can never produce one return per frame.
    /// </summary>
    internal void Recovered(Vector3 position)
    {
        _localEdgeUntil = _previousLocalRetry = 0f;
        _probeOrigin = position;
        _failedProbes = 0;
        _nextProbe = Time.time + 5f;
        _supportedSince = -1f;
        HasAnchor = false;
        _bailReason = null;
        _bailCount = 0;
        // The teleport lands a quarter metre above the floor; that hop is not a new fall.
        _airborneSince = -1f;
        _suppressFallUntil = Time.time + FallSuppressSeconds;
    }

    /// <summary>
    /// A return whose body is not where it was put: the probe backs off (5/15/60 s) from where the body was
    /// <paramref name="observed"/>, the abandoned <paramref name="intended"/> landing becomes an avoided place and
    /// the anchor is kept but not re-seeded from the landing.
    /// </summary>
    internal void ReturnFailed(Vector3 observed, Vector3 intended)
    {
        _probeOrigin = observed;
        ProbeFailed();
        Avoid.Add(intended);
        _supportedSince = -1f;
    }

    private const float ReturnWindowSeconds = 30f;
    private const float ReturnRestSeconds = 60f;
    private const int ReturnWindowMax = 3;
    private float _returnWindowStart = float.NegativeInfinity, _returnRestUntil;
    private int _returnWindowCount;

    /// <summary>False while the bot rests from anchor returns after a loop (see <see cref="CountReturn"/>).</summary>
    internal bool ReturnsAllowed => Time.time >= _returnRestUntil;

    /// <summary>
    /// Counts one executed anchor return (verified or not). The <see cref="ReturnWindowMax"/>th within
    /// <see cref="ReturnWindowSeconds"/> ends the episode: no further return for <see cref="ReturnRestSeconds"/>.
    /// True when this return hit the cap.
    /// </summary>
    internal bool CountReturn()
    {
        if (Time.time - _returnWindowStart > ReturnWindowSeconds)
        {
            _returnWindowStart = Time.time;
            _returnWindowCount = 0;
        }
        if (++_returnWindowCount < ReturnWindowMax) return false;
        _returnWindowCount = 0;
        _returnRestUntil = Time.time + ReturnRestSeconds;
        return true;
    }

    internal const int FallWindowMax = 3;
    internal const float FallWindowSeconds = 60f;
    private float _fallWindowStart = float.NegativeInfinity;
    private int _fallWindowCount;
    private bool _fallSuspendReported;

    /// <summary>
    /// False once <see cref="FallWindowMax"/> fall returns (a fall ignores the anchor-return rest) happened within
    /// <see cref="FallWindowSeconds"/>; the body is then left to the landing guard's local recovery until the window ends.
    /// </summary>
    internal bool FallReturnsAllowed
        => Time.time - _fallWindowStart > FallWindowSeconds || _fallWindowCount < FallWindowMax;

    /// <summary>Counts one executed fall return (verified or not).</summary>
    internal void CountFallReturn()
    {
        if (Time.time - _fallWindowStart > FallWindowSeconds)
        {
            _fallWindowStart = Time.time;
            _fallWindowCount = 0;
            _fallSuspendReported = false;
        }
        _fallWindowCount++;
    }

    /// <summary>True once per fall window: the log gets one line when fall returns are suspended.</summary>
    internal bool ShouldReportFallSuspended()
    {
        if (_fallSuspendReported) return false;
        _fallSuspendReported = true;
        return true;
    }

    private const float RaiseSpacingSeconds = 5f;
    private const float RaiseWindowSeconds = 30f;
    private const float RaiseRestSeconds = 60f;
    private const int RaiseWindowMax = 3;
    private float _nextRaise, _raiseWindowStart = float.NegativeInfinity, _raiseRestUntil;
    private int _raiseWindowCount;

    /// <summary>
    /// One local floor raise per <see cref="RaiseSpacingSeconds"/> (it shares the probe budget's spacing, but a
    /// raise that finds no floor does not delay an anchor return). Reserves the slot.
    /// </summary>
    internal bool RaiseDue()
    {
        if (Time.time < _raiseRestUntil || Time.time < _nextRaise) return false;
        _nextRaise = Time.time + RaiseSpacingSeconds;
        return true;
    }

    /// <summary>
    /// A raise moved the body. <see cref="RaiseWindowMax"/> of them within <see cref="RaiseWindowSeconds"/> mean
    /// the floor cannot be stood on (the body went down again each time): the rule rests for
    /// <see cref="RaiseRestSeconds"/> and the anchor return takes over.
    /// </summary>
    internal void Raised()
    {
        var now = Time.time;
        if (now - _raiseWindowStart > RaiseWindowSeconds)
        {
            _raiseWindowStart = now;
            _raiseWindowCount = 0;
        }
        if (++_raiseWindowCount >= RaiseWindowMax)
        {
            _raiseRestUntil = now + RaiseRestSeconds;
            _raiseWindowCount = 0;
        }
        // The teleport frame must not certify its own destination, and the hop is not a fall. The off-mesh
        // clock restarts, so the 2 s rule judges the new height afresh.
        _supportedSince = -1f;
        OffMeshSince = -1f;
        _airborneSince = -1f;
        _suppressFallUntil = now + FallSuppressSeconds;
        _nextProbe = Mathf.Max(_nextProbe, now + RaiseSpacingSeconds);
    }

    /// <summary>
    /// The NavMesh height at the body's own horizontal position: a mesh point within 0.5 m horizontally and
    /// <paramref name="vertical"/> metres vertically. The body may stand below or above the mesh by more than
    /// <see cref="TrySample"/> allows, which is what a local raise corrects.
    /// </summary>
    internal static bool TryMeshHeight(Vector3 position, float vertical, out float height)
    {
        height = 0f;
        if (!Finite(position) || !NavMesh.SamplePosition(position, out var hit, vertical, NavMesh.AllAreas)
            || !Finite(hit.position) || Mathf.Abs(hit.position.y - position.y) > vertical) return false;
        var dx = hit.position.x - position.x;
        var dz = hit.position.z - position.z;
        if (dx * dx + dz * dz > 0.25f) return false;
        height = hit.position.y;
        return true;
    }

    internal void Suspend()
    {
        _localEdgeUntil = _previousLocalRetry = 0f;
        // Native combat or Ghost movement can relocate the body. Do not reuse the old anchor. The last supported
        // point (_supported) is kept: TryFallbackPoint only uses it while it is still near and recent.
        HasAnchor = false;
        _supportedSince = -1f;
        OnMesh = false;
        OffMeshSince = -1f;
        _nextCheck = 0f;
        _airborneSince = -1f;
        _hasGrounded = false;
    }
}
