using System;
using Comfort.Common;
using Orbit.Navigation;
using System.Collections.Generic;
using EFT;
using UnityEngine;
using UnityEngine.AI;
#if SPT5
using Orbit.Helpers;
#endif

namespace Orbit.Systems;

// Only BotOwners on the simulation authority enter this service. Observed clients never teleport.
// Keep a bounded watch after ORBIT placement, plus short-lived rejected destinations per bot.
internal static class BotLandingGuard
{
    private sealed class Watch
    {
        internal BotOwner Bot;
        internal Vector3 Surface, Landing, From;
        internal string Source;
        internal float Started, StableSince = -1f, NextRetry;
        internal int Attempts;
        internal Action Repath;
        internal bool FallConfirmed;
        internal string DeferredReason;
    }

    private struct Rejected
    {
        internal BotOwner Bot;
        internal Vector3 Point;
        internal float Until;
    }

    private static readonly List<Watch> Watches = new();
    private static readonly List<Rejected> Rejections = new();
    private static readonly Dictionary<BotOwner, float> CorrectedUntil = new();
    private sealed class WakeSearch
    {
        internal Vector3 Origin;
        internal Vector3 LastChecked;
        internal int Candidate, Attempts, Probes, LateralProbes;
        internal float RetryAt, LogAt, Started;
    }
    private static readonly Dictionary<BotOwner, WakeSearch> WakeSearches = new();
    private const float WakeHeightLimit = 0.65f;
    private const float WakeRadius = 3f;
    private static NavMeshPath _localPath;
    private static NavMeshPath LocalPath => _localPath ??= new NavMeshPath();
    private static readonly Vector3[] WakeCorners = new Vector3[64];
    private static float _nextTick;
    private static float _probeWindow;
    private static int _nearbyProbes;
    private static readonly List<Player> Humans = new();

    internal static void Clear()
    {
        Watches.Clear();
        Humans.Clear();
        Rejections.Clear();
        CorrectedUntil.Clear();
        WakeSearches.Clear();
        _localPath = null;
        _nextTick = 0f;
        _probeWindow = 0f;
        _nearbyProbes = 0;
    }

    internal static bool IsRejected(BotOwner bot, Vector3 point)
    {
        for (var i = Rejections.Count - 1; i >= 0; i--)
        {
            var rejected = Rejections[i];
            if (Time.time >= rejected.Until || rejected.Bot == null || rejected.Bot.IsDead)
            { Rejections.RemoveAt(i); continue; }
            var delta = point - rejected.Point;
#if SPT5
            if (Orbit.Helpers.Same.Ref(bot, rejected.Bot) && delta.x * delta.x + delta.z * delta.z < 0.75f * 0.75f
#else
            if (ReferenceEquals(bot, rejected.Bot) && delta.x * delta.x + delta.z * delta.z < 0.75f * 0.75f
#endif
                && Mathf.Abs(delta.y) < 1f) return true;
        }
        return false;
    }

    internal static void Reject(BotOwner bot, Vector3 point)
    {
        if (IsRejected(bot, point)) return;
        if (Rejections.Count >= 256) Rejections.RemoveAt(0);
        Rejections.Add(new Rejected { Bot = bot, Point = point, Until = Time.time + 120f });
    }

    private static bool Corrected(BotOwner bot)
    {
        if (bot == null || !CorrectedUntil.TryGetValue(bot, out var until)) return false;
        if (Time.time < until) return true;
        CorrectedUntil.Remove(bot);
        return false;
    }

    internal static bool Accepts(BotOwner bot, Vector3 surface)
        => !IsRejected(bot, surface) && (!Corrected(bot)
            || BotGroundPlacement.TryResolve(bot.GetPlayer, surface, out _, out _));

    private static bool BelowFloor(BotOwner bot, Vector3 surface)
    {
        var player = bot?.GetPlayer;
        if (player == null || BotGroundPlacement.HasSupport(player)) return false;
        var delta = player.Position - surface;
        if (delta.y > -0.6f || delta.x * delta.x + delta.z * delta.z > 9f) return false;
        return BotGroundPlacement.IsBelowFloor(player, surface);
    }

    private static void ConfirmFall(BotOwner bot)
    {
        // Bounded, short-lived state. Normal solo placements keep their original NavMesh offset.
        if (CorrectedUntil.Count >= 256 && !CorrectedUntil.ContainsKey(bot))
        {
            BotOwner oldest = null;
            var expires = float.MaxValue;
            foreach (var entry in CorrectedUntil)
                if (entry.Value < expires) { oldest = entry.Key; expires = entry.Value; }
            if (oldest != null) CorrectedUntil.Remove(oldest);
        }
        CorrectedUntil[bot] = Time.time + 120f;
    }

    internal static bool TryPlace(BotOwner bot, Vector3 surface, string source, Action repath = null, bool validateGround = false)
        => TryPlace(bot, surface, source, repath, validateGround, out _);

    /// <summary>
    /// Teleports the body onto <paramref name="surface"/>. With <paramref name="validateGround"/> (or after a confirmed
    /// fall) the landing is the one <see cref="BotGroundPlacement.TryResolve"/> certifies, else the NavMesh point
    /// plus a quarter metre. <paramref name="landing"/> is where the body was put.
    /// </summary>
    internal static bool TryPlace(BotOwner bot, Vector3 surface, string source, Action repath, bool validateGround, out Vector3 landing)
    {
        landing = default;
        if (bot == null || bot.IsDead || bot.GetPlayer == null || IsRejected(bot, surface)) return false;
        var player = bot.GetPlayer;
        if (!BotGroundPlacement.Finite(surface)) return false;
        var corrected = Corrected(bot);
        landing = surface + Vector3.up * (source == "wake" ? 0f : 0.25f);
        if ((corrected || validateGround) && !BotGroundPlacement.TryResolve(player, surface, out landing, out var reason))
        {
            Log.Debug($"GROUND PLACEMENT: {bot.Profile.Nickname} rejected source={source} surface={surface} reason={reason}");
            return false;
        }
        Place(bot, surface, landing, source, repath, corrected);
        return true;
    }

    /// <summary>
    /// Moves a body that stands slightly below (or above) its floor onto the floor certified at its own
    /// horizontal position: <paramref name="surface"/> is the NavMesh point there. Refused when the certified
    /// landing is more than <paramref name="maxShift"/> metres from the body's height or lies on a rejected spot.
    /// </summary>
    internal static bool TryRaise(BotOwner bot, Vector3 surface, float maxShift, string source, out Vector3 landing)
    {
        landing = default;
        if (bot == null || bot.IsDead || bot.GetPlayer == null || IsRejected(bot, surface)) return false;
        var player = bot.GetPlayer;
        if (!BotGroundPlacement.TryResolve(player, surface, out landing, out var reason))
        {
            Log.Debug($"GROUND PLACEMENT: {bot.Profile.Nickname} rejected source={source} surface={surface} reason={reason}");
            return false;
        }
        if (Mathf.Abs(landing.y - player.Position.y) > maxShift || !ClearOfOtherBodies(bot, landing)) return false;
        Place(bot, surface, landing, source, null, Corrected(bot));
        return true;
    }

    // Certify a physical landing while the body is still inactive. An off-mesh Ghost can be
    // below a slope even when its path corners are valid. Do not resume gravity in that state.
    internal static bool PrepareWake(BotOwner bot)
    {
        var player = bot?.GetPlayer;
        if (player == null || bot.IsDead) return true;
        var origin = player.Position;
        if (!BotGroundPlacement.Finite(origin)) return false;
        if (!WakeSearches.TryGetValue(bot, out var search))
        {
            if (WakeSearches.Count >= 256) WakeSearches.Clear();
            WakeSearches[bot] = search = new WakeSearch { Origin = origin, Started = Time.time };
        }
        // Recenter on the moving Ghost without restarting the ring cursor or the retry budget.
        // Otherwise even a 10 cm step prevents us from ever testing the outer rings.
        search.Origin = origin;
        // Moving Ghosts can cross a narrow supported area between two lateral batches.
        // Recheck their current floor after meaningful motion, while keeping expensive
        // NavMesh searches on the original shared budget and retry cadence.
        bool lateralDue = Time.time >= search.RetryAt;
        if (!lateralDue && (origin-search.LastChecked).sqrMagnitude < .16f) return false;
        search.LastChecked = origin;
        search.Attempts++;
        var reason = "rejected-position";
        if (!IsRejected(bot, origin) && BotGroundPlacement.TryResolve(player, origin, out var current, out reason))
        {
            if(!SameWakeFloor(origin,current)) reason="different-floor";
            else if(!ClearOfOtherBodies(bot,current)) reason="another-body";
            else
            {
                if ((current - origin).sqrMagnitude > .0001f) player.Teleport(current);
                WakeSearches.Remove(bot);
                if(search.Attempts>1) Log.Info($"GHOST WAKE GROUND: {bot.Profile.Nickname} supported before activation from={origin} to={current} sameFloor=True attempts={search.Attempts} probes={search.Probes} elapsedMs={(Time.time-search.Started)*1000f:F1} source=current");
                return true;
            }
        }
        var initialReason = reason;
        if (!lateralDue) return false;
        // Resume a bounded lateral search across retries. Never probe another height band:
        // a mesh point above or below the sleeper is not proof of its intended floor.
        for (var probe = 0; probe < 8; probe++)
        {
            if (!TakeProbe()) { reason = "query-budget"; break; }
            search.Probes++;
            // A narrow supported strip may exist only under the moving body. Probe
            // its mesh height first on every batch, then resume the lateral cursor.
            var index = probe == 0 ? 32 : search.Candidate;
            if (probe != 0) search.Candidate = (index + 1) % 32;
            // Interleave radii: an overlapping squad must reach free space outside
            // its own bodies on the first batch, not wait through three inner rings.
            var ring=index%4;
            var radius = ring==0 ? .5f : ring==1 ? 1f : ring==2 ? 2f : WakeRadius;
            // A stationary sleeper used to retry the same 32 samples indefinitely.
            // Offset later sweeps to find narrow strips between the original spokes.
            var sweep = search.LateralProbes / 32;
            if (probe != 0) search.LateralProbes++;
            var angle = index / 4 * Mathf.PI / 4f + (sweep % 4) * Mathf.PI / 16f;
            var candidate = index==32 ? origin : origin + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * radius;
            // Ghost bodies can be above the mesh within the permitted floor band.
            // A .35 m sample discarded those meshes before the .65 m floor check.
            // Larger sample radius does NOT relax landing height, wall or route checks.
            if (!NavMesh.SamplePosition(candidate, out var hit, .75f, NavMesh.AllAreas))
            { reason = "no-local-mesh"; continue; }
            if (!SameWakeFloor(origin, hit.position)) { reason = "different-floor"; continue; }
            if (DangerZones.IsInside(hit.position) || IsRejected(bot, hit.position))
            { reason = "unsafe-destination"; continue; }
            if (!BotGroundPlacement.TryResolve(player, hit.position, out var landing, out reason)) continue;
            if (!SameWakeFloor(origin, landing)) { reason = "different-floor"; continue; }
            if (!ClearOfOtherBodies(bot, landing)) { reason = "another-body"; continue; }
            if (!ConnectedWakeFloor(bot, origin, hit.position, landing))
            { reason = "blocked-segment"; continue; }
            player.Teleport(landing);
            WakeSearches.Remove(bot);
            Log.Info($"GHOST WAKE GROUND: {bot.Profile.Nickname} supported before activation from={origin} to={landing} sameFloor=True attempts={search.Attempts} probes={search.Probes} elapsedMs={(Time.time-search.Started)*1000f:F1} source=lateral");
            return true;
        }
        if (Time.time >= search.LogAt)
        {
            Log.Warning($"GHOST WAKE GROUND: {bot.Profile.Nickname} activation deferred at={origin} reason={reason} initialReason={initialReason} nextProbe={search.Candidate} "
                + $"attempts={search.Attempts} probes={search.Probes} elapsedMs={(Time.time-search.Started)*1000f:F1} " + BotGroundPlacement.DescribeBody(player));
            search.LogAt = Time.time + 10f;
        }
        search.RetryAt = Time.time + .25f;
        return false;
    }

    private static bool SameWakeFloor(Vector3 origin, Vector3 target)
    {
        var delta = target - origin;
        return BotGroundPlacement.Finite(target) && Mathf.Abs(delta.y) <= WakeHeightLimit
            && delta.x * delta.x + delta.z * delta.z <= WakeRadius * WakeRadius + .001f;
    }

    private static bool ConnectedWakeFloor(BotOwner bot, Vector3 origin, Vector3 mesh, Vector3 landing)
    {
        // A complete route alone can connect two floors by taking a distant staircase.
        // Require a short route whose entire height stays within the starting floor band.
        if (!NavMesh.CalculatePath(origin, mesh, NavMesh.AllAreas, LocalPath)
            || LocalPath.status != NavMeshPathStatus.PathComplete) return false;
#if SPT5
        var count = NavMeshCompat.GetCornersNonAlloc(LocalPath, WakeCorners);
#else
        var count = LocalPath.GetCornersNonAlloc(WakeCorners);
#endif
        if (count == 0 || count >= WakeCorners.Length) return false;
        var length = 0f;
        var previous = origin;
        for (var i = 0; i < count; i++)
        {
            var corner = WakeCorners[i];
            if (!SameWakeFloor(origin, corner)) return false;
            length += Vector3.Distance(previous, corner);
            previous = corner;
        }
        length += Vector3.Distance(previous, mesh);
        if (length > Vector3.Distance(origin, mesh) * 1.5f + .5f) return false;
        var mask = bot.GetPlayer.MovementContext.GroundMask;
        foreach (var height in WakeClearanceHeights)
            if (Physics.Linecast(origin + Vector3.up * height, landing + Vector3.up * height,
                    mask, QueryTriggerInteraction.Ignore)) return false;
        return true;
    }
    private static readonly float[] WakeClearanceHeights = { .35f, 1f, 1.5f };

    private static void Place(BotOwner bot, Vector3 surface, Vector3 landing, string source, Action repath, bool corrected)
    {
        var player = bot.GetPlayer;
        var from = player.Position;
        player.Teleport(landing);
        // Player.Teleport only writes the transform. The native mover must not snap the body back to the
        // position it linked to before the move.
        if (bot.Mover != null) OrbitMovementRecovery.InvalidateNativePosition(bot.Mover, landing);
        // Sleeping rescue placements are checked again at wake, when physics resumes.
        if (bot.gameObject.activeSelf)
        {
#if SPT5
            Watches.RemoveAll(w => Orbit.Helpers.Same.Ref(w.Bot, bot));
#else
            Watches.RemoveAll(w => ReferenceEquals(w.Bot, bot));
#endif
            Watches.Add(new Watch { Bot = bot, Surface = surface, Landing = landing, From = from, Source = source,
                Started = Time.time, NextRetry = Time.time + 0.5f, Repath = repath });
        }
        Log.Debug($"GROUND PLACEMENT: {bot.Profile.Nickname} placed source={source} from={from} surface={surface} to={landing} controller={player.CharacterController.GetType().Name} mask={player.MovementContext.GroundMask} corrected={corrected}");
    }

    internal static void Wake(BotOwner bot, Vector3 surface, Action repath = null)
    {
        if (bot == null || bot.IsDead || bot.GetPlayer == null) return;
        // Activation and native path corners must obey the same floor guard as PrepareWake.
        // Certify the actual pose again instead of snapping to a stale corner on another floor.
        if (!PrepareWake(bot)) return;
        var landing = bot.GetPlayer.Position;
#if SPT5
        Watches.RemoveAll(w => Orbit.Helpers.Same.Ref(w.Bot, bot));
#else
        Watches.RemoveAll(w => ReferenceEquals(w.Bot, bot));
#endif
        Watches.Add(new Watch { Bot = bot, Surface = landing, Landing = landing, From = landing, Source = "wake",
            Started = Time.time, NextRetry = Time.time + .5f, Repath = repath });
    }

    private static bool TakeProbe()
    {
        if (Time.time >= _probeWindow) { _probeWindow = Time.time + 0.2f; _nearbyProbes = 0; }
        return _nearbyProbes++ < 32;
    }

    /// <summary>
    /// Puts the body back on a NavMesh point (a recovery return). Every landing is certified by
    /// <see cref="BotGroundPlacement.TryResolve"/>; after a confirmed fall a nearby certified point may stand in.
    /// <paramref name="landing"/> is where the body was put.
    /// </summary>
    internal static bool TryRecover(BotOwner bot, Vector3 surface, string source, Action repath, out Vector3 landing)
    {
        landing = default;
        if (bot == null || bot.IsDead || bot.GetPlayer == null) return false;
        if (BelowFloor(bot, surface)) ConfirmFall(bot);
        if (TryPlace(bot, surface, source, repath, true, out landing)) return true;
        if (!Corrected(bot)) return false;
        RefreshHumans();
        var seed = new Watch { Bot = bot, Surface = surface, Landing = surface };
        if (TryNearby(seed, Humans, out var nearby, out _, out _))
            return TryPlace(bot, nearby, source + "-nearby", repath, true, out landing);
        // No unverified fallback teleport. The normal mover keeps control when no safe point exists.
        return false;
    }

    private static void RefreshHumans()
    {
        Humans.Clear();
        var players = Singleton<GameWorld>.Instance?.AllAlivePlayersList;
        if (players == null) return;
        foreach (var player in players)
            if (player != null && player.AIData?.IsAI == false) Humans.Add(player);
    }

    internal static bool TryHandoffLanding(BotOwner bot, out Vector3 landing)
    {
        landing = default;
        var player = bot?.GetPlayer;
        if (player == null || bot.IsDead || !bot.gameObject.activeSelf
            || GhostBodyTransition.Busy(player) || !BotGroundPlacement.Finite(player.Position)) return false;
        RefreshHumans();
        var origin = player.Position;
        // Native handoff can start off-mesh, so no complete path from that invalid start is required.
        // Keep the floor, physical clearance and direct segment checks, with a strict 3m limit.
        for (var probe = 0; probe < 17; probe++)
        {
            if (!TakeProbe()) return false;
            var angle = (probe - 1) % 8 * Mathf.PI / 4f;
            var candidate = probe == 0 ? origin
                : origin + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * (probe <= 8 ? 1.25f : 2.5f);
            if (!NavMesh.SamplePosition(candidate, out var hit, 0.75f, NavMesh.AllAreas)
                || (hit.position - origin).sqrMagnitude > 9f || Mathf.Abs(hit.position.y - origin.y) > 0.65f
                || IsRejected(bot, hit.position) || DangerZones.IsInside(hit.position)
                || !BotGroundPlacement.TryResolve(player, hit.position, out var target, out _)
                || (target - origin).sqrMagnitude > 9f || !ClearOfOtherBodies(bot, target)
                || !Hidden(origin, target, Humans)
                || Physics.Linecast(origin + Vector3.up, target + Vector3.up, player.MovementContext.GroundMask,
                    QueryTriggerInteraction.Ignore)) continue;
            landing = target;
            return true;
        }
        return false;
    }

    internal static void Tick()
    {
        if (Watches.Count == 0 || Time.time < _nextTick) return;
        _nextTick = Time.time + 0.2f;
        RefreshHumans();
        for (var i = Watches.Count - 1; i >= 0; i--)
        {
            var watch = Watches[i];
            try
            {
                if (!Tick(watch, Humans)) Watches.RemoveAt(i);
            }
            catch (Exception e)
            {
                Watches.RemoveAt(i);
                Log.Warning($"GROUND PLACEMENT: watch cancelled reason={e.GetType().Name}");
            }
        }
    }

    private static bool Tick(Watch watch, List<Player> humans)
    {
        var bot = watch.Bot;
        if (bot == null || bot.IsDead || !bot.gameObject.activeSelf) return false;
        var player = bot.GetPlayer;
        if (player == null) return false;
        var age = Time.time - watch.Started;
        if (GhostBodyTransition.Busy(player)) return age < 8f;
        var delta = player.Position - watch.Landing;
        var drift = delta.x * delta.x + delta.z * delta.z;
        // A body that is back where it came from, far from where it was put, never got there: something undid
        // the teleport (a landing inside geometry, another actor restoring the transform). The landing is
        // rejected, so no later return picks the same spot.
        if (age < PlacementVerifySeconds && NeverArrived(watch, player.Position))
        {
            ConfirmFall(bot);
            Reject(bot, watch.Landing);
            Log.Warning($"GROUND PLACEMENT: {bot.Profile.Nickname} did not take source={watch.Source} landing={watch.Landing} now={player.Position} from={watch.From} grounded={player.MovementContext.IsGrounded}");
            return false;
        }
        // Normal navigation is free to leave the landing. Do not pull a walker back to an old point.
        if (drift > 3f * 3f || delta.y > 1f) return false;
        if (BotGroundPlacement.HasSupport(player))
        {
            if (watch.StableSince < 0f) watch.StableSince = Time.time;
            if (Time.time - watch.StableSince >= 0.6f)
            {
                Log.Debug($"GROUND PLACEMENT: {bot.Profile.Nickname} stable source={watch.Source} at={player.Position}");
                return false;
            }
            return age < 8f;
        }
        watch.StableSince = -1f;
        // A column with no floor cannot be seen by BelowFloor (its ray starts in the body's own floorless
        // column), so a body that is unsupported, 2 m below its landing and has no floor within reach below is a
        // confirmed fall by itself. A stair or NavMesh descent has a floor below and is judged by BelowFloor.
        if (!watch.FallConfirmed && player.Position.y < watch.Landing.y - ConfirmedFallMetres
            && !BotGroundPlacement.HasFloorBelow(player, OrbitMovementRecovery.FloorBelowRange))
        {
            watch.FallConfirmed = true;
            ConfirmFall(bot);
            Reject(bot, watch.Landing);
            Log.Warning($"GROUND PLACEMENT: {bot.Profile.Nickname} fell after source={watch.Source} landing={watch.Landing} now={player.Position} grounded={player.MovementContext.IsGrounded} controller={player.CharacterController.GetType().Name}");
        }
        // A confirmed fall keeps its watch up to 30 s so the local recovery below gets its attempts.
        if (age >= 8f && (!watch.FallConfirmed || age >= 30f))
        {
            // An unsupported landing is never certified just because the watch expired.
            if (Corrected(bot)) Reject(bot, watch.Surface);
            Log.Warning($"GROUND PLACEMENT: {bot.Profile.Nickname} unconfirmed source={watch.Source} at={player.Position}");
            return false;
        }
        if (Time.time < watch.NextRetry || delta.y > -0.6f) return true;
        // Distinguish a body below a nearby solid floor from a legitimate descent off a ledge.
        if (!watch.FallConfirmed && !BelowFloor(bot, watch.Surface)) return true;
        if (!watch.FallConfirmed)
        {
            watch.FallConfirmed = true;
            ConfirmFall(bot);
            Reject(bot, watch.Landing);
            Log.Warning($"GROUND PLACEMENT: {bot.Profile.Nickname} fell after source={watch.Source} landing={watch.Landing} now={player.Position} grounded={player.MovementContext.IsGrounded} controller={player.CharacterController.GetType().Name}");
        }
        watch.NextRetry = Time.time + 1f;
        if (watch.Attempts >= 2) return false;
        if (!TryNearby(watch, humans, out var surface, out var landing, out var reason))
        {
            if (watch.DeferredReason != reason)
                Log.Warning($"GROUND PLACEMENT: {bot.Profile.Nickname} recovery deferred source={watch.Source} reason={reason}");
            watch.DeferredReason = reason;
            return true;
        }
        watch.Attempts++;
        player.Teleport(landing);
        // Combat's native mover must not pull the rescued body back to an old below-floor anchor.
        if (bot.Mover != null) OrbitMovementRecovery.InvalidateNativePosition(bot.Mover, landing);
        watch.Surface = surface;
        watch.Landing = landing;
        watch.FallConfirmed = false;
        watch.DeferredReason = null;
        // The rescue restores the body, but combat keeps its own movement order.
        if (!bot.Memory.IsUnderFire && bot.Memory.GoalEnemy == null) watch.Repath?.Invoke();
        Log.Info($"GROUND PLACEMENT: {bot.Profile.Nickname} local recovery source={watch.Source} to={landing} attempt={watch.Attempts}");
        return true;
    }

    private const float PlacementVerifySeconds = 1f;
    private const float ConfirmedFallMetres = 2f;
    private const float MinUndoneMove = 0.5f;

    /// <summary>
    /// True when the body is back near where it came from after a placement of at least <see cref="MinUndoneMove"/>:
    /// within half the move of the origin and more than half the move from the landing. A short move cannot tell
    /// "undone" from "walked on"; the support checks in the watch tick judge it.
    /// </summary>
    private static bool NeverArrived(Watch watch, Vector3 position)
    {
        var moved = watch.Landing - watch.From;
        var movedSqr = moved.x * moved.x + moved.z * moved.z;
        if (movedSqr < MinUndoneMove * MinUndoneMove) return false;
        var half = movedSqr * 0.25f;
        var back = position - watch.From;
        var drift = position - watch.Landing;
        return back.x * back.x + back.z * back.z <= half && drift.x * drift.x + drift.z * drift.z > half;
    }

    private static bool TryNearby(Watch watch, List<Player> humans, out Vector3 surface, out Vector3 landing, out string reason)
    {
        surface = landing = default;
        reason = "no-local-navmesh";
        for (var ring = 1; ring <= 2; ring++)
        for (var direction = 0; direction < 8; direction++)
        {
            // Mass spectator wakes share a query budget, instead of each bot doing a full
            // synchronous search in the same frame. Existing movement/recovery keeps retrying.
            if (!TakeProbe()) { reason = "query-budget"; return false; }
            var angle = direction * Mathf.PI / 4f;
            var candidate = watch.Surface + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * (ring * 1.25f);
            if (!NavMesh.SamplePosition(candidate, out var hit, 0.75f, NavMesh.AllAreas)
                || Mathf.Abs(hit.position.y - watch.Surface.y) > 0.65f
                || (hit.position - watch.Surface).sqrMagnitude > 3f * 3f
                || IsRejected(watch.Bot, hit.position)
                || DangerZones.IsInside(hit.position)) continue;
            if (!NavMesh.CalculatePath(watch.Surface, hit.position, NavMesh.AllAreas, LocalPath)
                || LocalPath.status != NavMeshPathStatus.PathComplete) { reason = "disconnected-navmesh"; continue; }
            if (!BotGroundPlacement.TryResolve(watch.Bot.GetPlayer, hit.position, out landing, out reason)) continue;
            if (!SameWakeFloor(watch.Surface, landing)
                || (landing - watch.Landing).sqrMagnitude > 9f) { reason = "local-floor-limit"; continue; }
            if (!ClearOfOtherBodies(watch.Bot, landing)) { reason = "another-body"; continue; }
            if (!Hidden(watch.Bot.GetPlayer.Position, landing, humans)) { reason = "human-visible"; continue; }
            // A short complete route can still go around a wall. Never teleport through that wall.
            var start = watch.Surface + Vector3.up;
            if (Physics.Linecast(start, landing + Vector3.up, watch.Bot.GetPlayer.MovementContext.GroundMask,
                    QueryTriggerInteraction.Ignore)) { reason = "blocked-segment"; continue; }
            surface = hit.position;
            return true;
        }
        return false;
    }

    internal static bool ClearOfOtherBodies(BotOwner bot, Vector3 point)
    {
        var players = Singleton<GameWorld>.Instance?.AllAlivePlayersList;
        if (players == null) return false;
        foreach (var player in players)
            if (player != null && player != bot.GetPlayer && player.HealthController is { IsAlive: true }
                && (player.Position - point).sqrMagnitude < 1f) return false;
        return true;
    }

    private static bool Hidden(Vector3 from, Vector3 to, List<Player> humans)
    {
        foreach (var human in humans)
        {
            if (human?.HealthController is not { IsAlive: true }) continue;
            if ((human.Position - from).sqrMagnitude < 100f || (human.Position - to).sqrMagnitude < 100f) return false;
            var head = human.PlayerBones?.Head?.Original;
            if (head == null) return false;
            for (var h = 0.3f; h < 1.9f; h += 0.6f)
                if (!Physics.Linecast(head.position, from + Vector3.up * h, LayersMaskController.HighPolyWithTerrainMask)
                    || !Physics.Linecast(head.position, to + Vector3.up * h, LayersMaskController.HighPolyWithTerrainMask)) return false;
        }
        return true;
    }
}
