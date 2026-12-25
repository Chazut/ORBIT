using EFT;
using UnityEngine;
using UnityEngine.AI;
#if SPT5
using Il2CppInterop.Runtime.InteropTypes.Arrays;
#endif

namespace Orbit.Systems;

// Placement is occasional (wake/rescue), never part of Ghost path following. A NavMesh point alone
// does not describe the physical floor or the clearance needed by a capsule on a slope.
internal static class BotGroundPlacement
{
#if SPT5
    // SPT 5.0: a managed array passed to a Physics NonAlloc call is copied, and the copy is what gets filled.
    private static readonly Il2CppReferenceArray<Collider> Overlaps = new(32);
#else
    private static readonly Collider[] Overlaps = new Collider[32];
#endif
    private const float FloorRange = 0.65f;

    private struct Body
    {
        internal Collider Collider;
        internal Vector3 Center;
        internal float Radius, HalfSegment, SlopeCos;
        internal int Mask;
    }

    private static bool TryBody(Player player, out Body body, out string reason)
    {
        body = default;
        reason = "controller-unavailable";
        var controller = player?.CharacterController;
        if (controller == null) return false;
        var collider = controller.GetCollider();
        if (collider == null) { reason = "controller-collider-unavailable"; return false; }
        if (player.MovementContext == null) { reason = "movement-context-unavailable"; return false; }
        var transform = collider.transform;
        var scale = transform.lossyScale;
        var radius = controller.radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.z));
        var height = controller.height * Mathf.Abs(scale.y);
        if (!Finite(radius) || !Finite(height) || radius < 0.05f || height <= 0f)
        { reason = "controller-dimensions-invalid"; return false; }
        if (!Finite(transform.up) || Vector3.Dot(transform.up, Vector3.up) < 0.99f)
        { reason = "controller-axis-unsupported"; return false; }
        // Some impostor controllers have not copied their slope limit yet. Match the movement
        // context's standing/prone limits in that case, instead of treating every slope as a wall.
        var slope = controller.slopeLimit;
        if (!Finite(slope) || slope <= 0f) slope = player.MovementContext.IsInPronePose ? 45f : 60f;
        body = new Body
        {
            Collider = collider,
            Center = transform.TransformPoint(controller.center) - player.Position,
            Radius = radius,
            // EFT requests height .3 while prone without reducing the radius. Like the game's
            // ground check (max(height / 2, radius)), the capsule then has no cylindrical segment.
            HalfSegment = Mathf.Max(0f, height * 0.5f - radius),
            SlopeCos = Mathf.Cos(Mathf.Clamp(slope, 1f, 60f) * Mathf.Deg2Rad),
            Mask = player.MovementContext.GroundMask
        };
        if (!Finite(body.Center)) { reason = "controller-center-invalid"; return false; }
        if (body.Mask == 0) { reason = "ground-mask-unavailable"; return false; }
        reason = null;
        return true;
    }

    internal static bool TryResolve(Player player, Vector3 surface, out Vector3 landing, out string reason)
    {
        landing = default;
        reason = "invalid-surface";
        if (!Finite(surface) || !TryBody(player, out var body, out reason)) return false;
        // Short casts stay on the intended floor. Never search from the roof down through a building.
        var origin = new Vector3(surface.x + body.Center.x, surface.y + FloorRange, surface.z + body.Center.z);
        if (!Physics.Raycast(origin, Vector3.down, out var floor, FloorRange * 2f, body.Mask, QueryTriggerInteraction.Ignore))
        { reason = "no-physical-floor"; return false; }
        if (floor.normal.y < body.SlopeCos)
        { reason = "steep-floor"; return false; }
        var radius = body.Radius + 0.02f;
        var sphereStart = new Vector3(origin.x, floor.point.y + radius + FloorRange, origin.z);
        if (Occupied(body, sphereStart, sphereStart, radius))
        { reason = "blocked-probe"; return false; }
        if (!Physics.SphereCast(sphereStart, radius, Vector3.down, out var support, FloorRange * 2f,
                body.Mask, QueryTriggerInteraction.Ignore) || support.normal.y < body.SlopeCos)
        { reason = "unsupported-footprint"; return false; }
        var bottom = sphereStart - Vector3.up * support.distance + Vector3.up * 0.03f;
        landing = bottom - body.Center + Vector3.up * body.HalfSegment;
        if (!Finite(landing) || Mathf.Abs(support.point.y - surface.y) > FloorRange
            || Mathf.Abs(landing.y - surface.y) > FloorRange)
        { reason = "floor-height-mismatch"; return false; }
        if (Occupied(body, bottom, bottom + Vector3.up * (2f * body.HalfSegment), radius))
        { reason = "occupied-capsule"; return false; }
        reason = "supported";
        return true;
    }

    private static bool Occupied(Body body, Vector3 bottom, Vector3 top, float radius)
    {
        var count = Physics.OverlapCapsuleNonAlloc(bottom, top, radius, Overlaps, body.Mask, QueryTriggerInteraction.Ignore);
        if (count == Overlaps.Length)
        {
#if SPT5
            for (int c = 0; c < Overlaps.Length; c++) Overlaps[c] = null;
#else
            System.Array.Clear(Overlaps, 0, Overlaps.Length);
#endif
            return true; // An incomplete query cannot certify clearance.
        }
        var blocked = false;
        for (var i = 0; i < count; i++)
        {
            var hit = Overlaps[i];
            Overlaps[i] = null;
            if (hit != null && hit != body.Collider && !hit.transform.IsChildOf(body.Collider.transform)) blocked = true;
        }
        return blocked;
    }

    // One short ray, only for awake recovery observations or the brief post-placement watch.
    internal static bool IsBelowFloor(Player player, Vector3 surface)
    {
        if (player?.MovementContext == null || !Finite(surface) || !Finite(player.Position)) return false;
        var mask = player.MovementContext.GroundMask;
        // Detect a crossed floor independently of capsule clearance at the old landing. A blocked
        // or steep landing still proves the fall, but cannot itself be used as a rescue destination.
        var origin = new Vector3(player.Position.x, surface.y + FloorRange, player.Position.z);
        return mask != 0 && Physics.Raycast(origin, Vector3.down, out var floor, FloorRange * 2f,
            mask, QueryTriggerInteraction.Ignore) && player.Position.y < floor.point.y - 0.6f;
    }

    internal static bool HasSupport(Player player)
    {
        if (player?.MovementContext?.IsGrounded != true || !TryBody(player, out var body, out _)) return false;
        var bottom = player.Position + body.Center - Vector3.up * body.HalfSegment;
        if (!Physics.Raycast(bottom + Vector3.up * 0.15f, Vector3.down, out var hit,
                body.Radius / body.SlopeCos + 0.3f, body.Mask, QueryTriggerInteraction.Ignore)
            || hit.normal.y < body.SlopeCos) return false;
        var gap = bottom.y - hit.point.y - body.Radius / hit.normal.y;
        return gap >= -0.08f && gap <= 0.18f;
    }

    private const float LedgeProbeHeight = 0.9f;
    private const float LedgeStepDown = 0.45f;
    private const float LedgeSafeDrop = 1f;
    private const float LedgeMaxDrop = 1.2f;
    private const float LedgeKneeHeight = 0.35f;
#if SPT5
    private const float LedgeBridgeRadius = 0.2f;
#endif

    /// <summary>
    /// Support gate for one path-following step: is there walkable floor under the whole span walked
    /// <paramref name="lookahead"/> metres ahead along <paramref name="heading"/>? The span is sampled at its
    /// end and at two thirds and one third of it, so a hole narrower than the lookahead cannot be stepped over
    /// between two probes. At each sample, a floor up to
    /// <see cref="LedgeStepDown"/> below the feet (stairs, ramps, kerbs) is fine. A deeper floor is accepted
    /// only when it lies on the NavMesh and either drops no more than <see cref="LedgeSafeDrop"/> onto a floor
    /// of at most 45 degrees or a verified stair descent, or <see cref="TryResolve"/> certifies the
    /// landing (up to <see cref="LedgeMaxDrop"/>, kept below the 0.75 m below-anchor margin plus the
    /// 0.5 m NavMesh sample and the drop 0.65 s of free fall covers). No floor, or a deeper one, is a
    /// ledge unless a knee-high obstacle blocks the step or physical support spans a narrow collider seam.
    /// The ordinary path still uses one ray per sample and no allocations.
    /// </summary>
    /// <param name="point">The probed point that failed (the edge to avoid when this returns true).</param>
    /// <param name="reason"><c>no-floor</c> or <c>unsafe-drop</c> when this returns true.</param>
    /// <param name="pathCorner">Only route following may validate a steep descent against its next corner.</param>
    internal static bool IsLedgeAhead(Player player, Vector3 heading, float lookahead, out Vector3 point, out string reason,
        Vector3? pathCorner = null)
    {
        point = default;
        reason = null;
        var context = player?.MovementContext;
#if SPT5
        var mask = context != null ? context.GroundMask | StandableExtraMask(player) : 0;
#else
        var mask = context != null ? context.GroundMask : 0;
#endif
        heading.y = 0f;
        var length = heading.magnitude;
        if (mask == 0 || !Finite(heading) || length < 0.01f || !Finite(player.Position)) return false;
        var feet = player.Position;
        var step = heading * (lookahead / length);
        for (var sample = LedgeSpanSamples; sample >= 1; sample--)
        {
            point = feet + step * ((float)sample / LedgeSpanSamples);
            if (IsLedgeAt(player, mask, feet, point, pathCorner, out reason)) return true;
        }
        point = feet + step;
        return false;
    }

    private const int LedgeSpanSamples = 3;

#if SPT5
    // SPT 5.0 [2026-12-17, Ground Zero stair top (124, 33, 262)]: BSG filled the top of a stair with a LevelBorder box
    // (blocker_01) whose top is the floor. Bodies collide with that layer and walk on it (a GoToPoint walk test went
    // up and down in 3-5 s), but GroundMask leaves it out, so the ledge gate saw "no floor" there and boxed bots in.
    // Count LevelBorder as floor only when this body actually collides with it.
    private static int _levelBorderLayer = -2;
    private static int StandableExtraMask(Player player)
    {
        if (_levelBorderLayer == -2) _levelBorderLayer = LayerMask.NameToLayer("LevelBorder");
        if (_levelBorderLayer < 0 || player == null) return 0;
        return Physics.GetIgnoreLayerCollision(player.gameObject.layer, _levelBorderLayer) ? 0 : 1 << _levelBorderLayer;
    }

    private static bool NavMeshLiesOn(Vector3 probe, Vector3 floor)
    {
        if (!NavMesh.SamplePosition(probe, out var nav, LedgeSafeDrop + 0.2f, NavMesh.AllAreas)) return false;
        var dx = nav.position.x - probe.x;
        var dz = nav.position.z - probe.z;
        return dx * dx + dz * dz <= 0.5f * 0.5f && Mathf.Abs(nav.position.y - floor.y) <= LedgeStepDown;
    }

    internal static string LastLedgeDetail;

#endif
    private static bool IsLedgeAt(Player player, int mask, Vector3 feet, Vector3 point, Vector3? pathCorner,
        out string reason)
    {
        reason = null;
        // Start above the step height so a kerb in front of the body is not an origin inside its collider.
        var origin = point + Vector3.up * LedgeProbeHeight;
        if (Physics.Raycast(origin, Vector3.down, out var floor, LedgeProbeHeight + LedgeMaxDrop,
                mask, QueryTriggerInteraction.Ignore))
        {
            var drop = feet.y - floor.point.y;
            if (drop <= LedgeStepDown) return false;
            if (OrbitMovementRecovery.TrySample(floor.point, out _)
                && (drop <= LedgeSafeDrop && floor.normal.y >= 0.7f || TryResolve(player, floor.point, out _, out _)))
                return false;
#if SPT5
            // SPT 5.0 [2026-12-17, overnight raids]: rough rock slopes. Their collider normals pass 45 deg on ground the
            // navmesh walks (its slope limit is 48 deg), so a short drop there read as unsafe: after the 3.6.0 merge
            // removed our 2026-12-07 sphere seam test (which had hidden this), Woods went from 0 to 28 refusals a raid,
            // a PMC squad stood ~2 min on a slope re-planning its exfil, Reserve 0 to 8. The ground counts as walkable
            // when the navmesh itself lies on the floor the ray found, right under the probe. At a sill or planter edge
            // the nearest navmesh is the top behind the drop, not the floor below, so those stay ledges.
            if (drop <= LedgeSafeDrop && NavMeshLiesOn(point, floor.point)) return false;
#endif
            if (drop <= LedgeSafeDrop && pathCorner.HasValue
                && player.MovementContext.IsGrounded && !player.MovementContext.IsInPronePose
                && HasSupportedDescent(feet, pathCorner.Value, floor, mask)) return false;
            reason = "unsafe-drop";
#if SPT5
            // SPT 5.0 [2026-12-17]: diagnostics for the LEDGE GATE warning (what the floor ray hit, where the mesh is)
            var navY = NavMesh.SamplePosition(point, out var navHit, 2f, NavMesh.AllAreas) ? navHit.position.y.ToString("F2") : "none";
            LastLedgeDetail = $"drop={drop:F2} floor={floor.collider?.name} y={floor.point.y:F2} ny={floor.normal.y:F2} navY={navY}";
#endif
        }
        else if (Physics.CheckSphere(origin, 0.1f, mask, QueryTriggerInteraction.Ignore)) return false;
#if SPT5
        else { reason = "no-floor"; LastLedgeDetail = "no floor hit"; }
#else
        else reason = "no-floor";
#endif
        // A knee-high obstacle between the feet and the probe means the body collides before it steps
        // (a probe inside a mesh wall or pillar has no floor under it, and CheckSphere cannot see it).
        var knee = Vector3.up * LedgeKneeHeight;
        if (Physics.Linecast(feet + knee, point + knee, mask, QueryTriggerInteraction.Ignore)
            || HasLandingSeamSupport(feet, point, mask, reason == "no-floor")
            || reason == "unsafe-drop" && HasSupportedSill(feet, point, mask))
        {
            reason = null;
            return false;
        }
        return true;
    }

    // On the Customs factory stairs the cumulative drop along a short walk exceeds
    // one step, even with continuous support. Check the actual run to the next
    // descending corner before treating that slope as a cliff and refusing the route.
    private static bool HasSupportedDescent(Vector3 feet, Vector3 corner, RaycastHit end, int mask)
    {
        const float minimumNormalY = .57f; // About 55 degrees. Steeper hits may be vertical risers.
        if (!Finite(corner) || !Finite(end.point) || !Finite(end.normal.y) || end.normal.y < minimumNormalY) return false;
        var route = corner - feet;
        var drop = -route.y;
        route.y = 0f;
        var run = route.magnitude;
        var step = end.point - feet;
        step.y = 0f;
        var span = step.magnitude;
        // The middle 30 cm probe is computed from a world-space ray hit.
        // Allow sub-millimetre rounding without accepting the inner 15 cm probe.
        if (span < .299f || span > .76f || run < span - .06f || run > 3f
            || drop < .8f * run || drop > 1.35f * run
            || Vector3.Dot(step, route) < .96f * span * run) return false;

        var expected = feet + step - Vector3.up * (drop * span / run);
        if (Mathf.Abs(expected.y - end.point.y) > .25f
            || !NavMesh.SamplePosition(expected, out var mesh, .2f, NavMesh.AllAreas)
            || !Finite(mesh.position) || (mesh.position - expected).sqrMagnitude > .2f * .2f) return false;

        // Require successive treads in the direction the body will actually move.
        // Never bridge a missing surface, an abrupt step or a different storey.
        var count = span > .46f ? 5 : 3;
        var previous = end.point.y;
        for (var i = count - 1; i >= 0; --i)
        {
            var sample = Vector3.Lerp(feet, expected, (float)i / count);
            if (!Physics.Raycast(sample + Vector3.up * .32f, Vector3.down, out var hit, .64f,
                    mask, QueryTriggerInteraction.Ignore)
                || !Finite(hit.normal.y) || hit.normal.y < minimumNormalY
                || !Finite(hit.point.y) || Mathf.Abs(hit.point.y - sample.y) > .25f
                || hit.point.y - previous > .32f || hit.point.y - previous < -.04f) return false;
            previous = hit.point.y;
        }
        return true;
    }

    // A thin threshold may expose a lower collider between two supported steps.
    // Require a top contact at the joint and floor beyond it, not just a mesh
    // polygon that extends over the edge or a sphere clipping the near side.
    private static bool HasSupportedSill(Vector3 feet, Vector3 point, int mask)
    {
        var direction = (point - feet).normalized;
        var origin = point + Vector3.up * .5f;
        const float span = .07f;
        if (!Physics.Raycast(origin - direction * span, Vector3.down, out var near, .82f, mask, QueryTriggerInteraction.Ignore)
            || !Physics.Raycast(origin + direction * span, Vector3.down, out var far, .82f, mask, QueryTriggerInteraction.Ignore)
            || near.normal.y < .7f || far.normal.y < .7f
            || Mathf.Abs(near.point.y - feet.y) > .32f || Mathf.Abs(far.point.y - feet.y) > .32f
            || Mathf.Abs(far.point.y - near.point.y) > .32f) return false;

        float top = Mathf.Max(near.point.y, far.point.y);
        if (!Physics.SphereCast(origin, .08f, Vector3.down, out var joint, .82f, mask, QueryTriggerInteraction.Ignore)
            || joint.normal.y < .7f || Mathf.Abs(joint.point.y - top) > .055f
            || !Physics.Raycast(origin + direction * .24f, Vector3.down, out var beyond, .82f, mask, QueryTriggerInteraction.Ignore)
            || beyond.normal.y < .7f || Mathf.Abs(beyond.point.y - far.point.y) > .09f) return false;

        var middle = new Vector3(point.x, (near.point.y + far.point.y) * .5f, point.z);
        return NavMesh.SamplePosition(middle, out var mesh, .16f, NavMesh.AllAreas)
            && (mesh.position - middle).sqrMagnitude <= .16f * .16f
            && OrbitMovementRecovery.OnMeshAt(beyond.point);
    }

    // The Customs lab stairs and the landing are separate colliders. A thin ray can reach the
    // storey below through their joint. Require support on BOTH sides along the actual step,
    // a contact at the joint and a mesh point between the treads. A sphere alone can catch a cliff lip.
    private static bool HasLandingSeamSupport(Vector3 feet, Vector3 point, int mask, bool missedFloor)
    {
        var direction = (point - feet).normalized;
        var origin = point + Vector3.up * 0.5f;
        // A very narrow joint can span one stair riser (Resort). If either tread is farther
        // away, require a nearly flush landing on both sides (Customs).
        // A ray hitting structure below the joint looks like a drop. Only flush surfaces
        // with a matching contact directly over that hit can disprove a measured drop.
        float middle = 0f;
        bool stair = missedFloor && HasTreads(origin, direction * 0.045f, mask, 0.32f, 0.32f, out middle);
        if (!stair && !HasTreads(origin, direction * 0.12f, mask, 0.08f, 0.12f, out middle)) return false;

        // The mesh slopes between treads. The feet can still be on the lower one.
        var centre = new Vector3(point.x, middle, point.z);
        const float meshRadius = 0.15f;
        return Physics.SphereCast(origin, 0.08f, Vector3.down, out var joint, 0.82f, mask, QueryTriggerInteraction.Ignore)
            && joint.normal.y >= 0.7f && Mathf.Abs(joint.point.y - middle) <= (stair ? 0.18f : 0.08f)
            && NavMesh.SamplePosition(centre, out var mesh, meshRadius, NavMesh.AllAreas)
            && (mesh.position - centre).sqrMagnitude <= meshRadius * meshRadius;
    }

    private static bool HasTreads(Vector3 origin, Vector3 offset, int mask, float maxRise, float tolerance, out float middle)
    {
        middle = 0f;
        float height = origin.y - 0.5f;
        if (!Physics.Raycast(origin + offset, Vector3.down, out var far, 0.5f + tolerance, mask, QueryTriggerInteraction.Ignore)
            || !Physics.Raycast(origin - offset, Vector3.down, out var near, 0.5f + tolerance, mask, QueryTriggerInteraction.Ignore))
            return false;
        middle = (near.point.y + far.point.y) * 0.5f;
        return far.normal.y >= 0.7f && near.normal.y >= 0.7f
            && Mathf.Abs(far.point.y - height) <= tolerance && Mathf.Abs(near.point.y - height) <= tolerance
            && Mathf.Abs(far.point.y - near.point.y) <= maxRise;
    }

    /// <summary>One ray: is there any floor within <paramref name="range"/> metres below the feet?</summary>
    internal static bool HasFloorBelow(Player player, float range)
    {
        var context = player?.MovementContext;
        var mask = context != null ? context.GroundMask : 0;
        // Without a mask nothing can be judged, and "no floor" would then rescue every airborne bot.
        if (mask == 0 || !Finite(player.Position)) return true;
        return Physics.Raycast(player.Position + Vector3.up * 0.2f, Vector3.down, range + 0.2f, mask, QueryTriggerInteraction.Ignore);
    }

    internal static bool Finite(Vector3 p) => Finite(p.x) && Finite(p.y) && Finite(p.z);
    private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

    // Only format this at the existing throttled warning, never for each candidate probe.
    internal static string DescribeBody(Player player)
    {
        var controller = player?.CharacterController;
        var collider = controller?.GetCollider();
        var transform = collider != null ? collider.transform : null;
        return $"controller={controller?.GetType().Name ?? "none"} prone={player?.MovementContext?.IsInPronePose}"
            + $" height={controller?.height:F3} radius={controller?.radius:F3} center={controller?.center}"
            + $" scale={transform?.lossyScale} up={transform?.up} mask={player?.MovementContext?.GroundMask}";
    }
}
