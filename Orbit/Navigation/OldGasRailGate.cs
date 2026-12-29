using EFT.Interactive;
using Orbit.Helpers;
using UnityEngine;
using UnityEngine.AI;
#if SPT5
using Il2CppInterop.Runtime.InteropTypes.Arrays;
#endif

namespace Orbit.Navigation;

internal enum RailGateAction { Walk, Open, Wait, Detour, Steer }

#if SPT5
internal sealed partial class OldGasRailGate
#else
internal sealed class OldGasRailGate
#endif
{
    internal const string DoorId = "door_custom_AZS_old_00003";
    // Fixed frame in custom_AZS_old. The hinge and handle rotate with the leaf.
    private static readonly Vector3 Threshold = new(285.435f, 3.846f, -172.05f);
    private static readonly Vector3 Normal = new(.9893f, 0f, -.146f);
    private static int Mask => LayersMaskController.HighPolyWithTerrainMask
        | LayersMaskController.LowPolyColliderLayerMask | LayersMaskController.PlayerStaticDoorMask
        | (1 << LayersMaskController.DoorLayer);
    private readonly NavMeshPath _testPath = new();
#if SPT5
    // SPT 5.0: a managed array passed to a Physics NonAlloc call is copied, and the copy is what gets filled.
    private readonly Il2CppReferenceArray<Collider> _overlaps = new(12);
    private readonly Il2CppStructArray<RaycastHit> _hits = new(12);
#else
    private readonly Collider[] _overlaps = new Collider[12];
    private readonly RaycastHit[] _hits = new RaycastHit[12];
#endif
    internal readonly Door Door;
    private NavMeshLinkInstance _link;
    private Vector3 _west, _east;
    private bool _available;
    private bool _leafInPassage;
    private float _nextSurvey, _deadline, _nextRequest, _retryAfter;
    private int _checkedFrame = -1;
    // Set when Approach returns Steer: the route re-laid down the middle of the gateway.
    internal Vector3[] SteerCorners;
    private Vector3 _steerExit;
#if SPT5
    private float _padlockWaitUntil;
#endif

    // DoorwayCentring can insert more corners between the two surveyed anchors.
    // Protect the back-out step and the crossing, leaving the rest of the route unchanged.
    internal ulong HeldSteerCorners(Vector3[] path)
    {
        ulong held = 0;
        for (int i = 1; i < path.Length && i < 64; i++)
        {
            held |= 1UL << i;
            if ((path[i] - _steerExit).sqrMagnitude < .000001f) return held;
        }
        return 0;
    }

    internal OldGasRailGate(Door[] doors)
    {
        foreach (var door in doors)
            if (door != null && door.Id == DoorId) { Door = door; break; }
    }

    private bool Open => Door != null && Door.DoorState == EDoorState.Open;
    private bool Operable => Door != null && Door.enabled && Door.Operatable
        && Door.DoorState is EDoorState.Shut or EDoorState.Interacting;

    internal void Update(float now)
    {
        if (now < _nextSurvey || Door == null) return;
        _nextSurvey = now + 1f;
#if SPT5
        if (Open)
        {
            _padlockWaitUntil = 0f;
            if (!_probed) ProbeDoorway();
        }
#endif
        if (!Open && !Operable) { Remove(); ClearOpening(); return; }
        bool coolingDown = now < _retryAfter;
        if (coolingDown && !Open) return;
        if (_deadline > 0 && now >= _deadline && !Open) { Refused(now); return; }
#if SPT5
        if (_available && (_link.valid || !NavMeshCompat.Raycast(_west, _east, out _, NavMesh.AllAreas))
#else
        if (_available && (_link.valid || !NavMesh.Raycast(_west, _east, out _, NavMesh.AllAreas))
#endif
            && Survey(_west, _east, out _leafInPassage))
        {
            if (Open && !_leafInPassage) ClearOpening();
            else if (_deadline > 0 && now >= _deadline) Refused(now);
            _checkedFrame = -1;
            return;
        }
        Remove();
        // A closed door carver can cut back the polygons on both sides.
        for (int reach = 2; reach <= 3; reach++)
        {
            if (!Anchor(-reach, out var west) || !Anchor(reach, out var east)
                || !Survey(west, east, out _leafInPassage) || (coolingDown && _leafInPassage)) continue;
#if SPT5
            if (NavMeshCompat.Raycast(west, east, out _, NavMesh.AllAreas))
#else
            if (NavMesh.Raycast(west, east, out _, NavMesh.AllAreas))
#endif
            {
                _link = NavMesh.AddLink(new NavMeshLinkData
                {
                    startPosition = west, endPosition = east, bidirectional = true,
#if SPT5
                    width = 0f, area = 0, agentTypeID = NavAgent.Type, costModifier = -1f // SPT 5.0 port: the map's agent type, not 0
#else
                    width = 0f, area = 0, agentTypeID = 0, costModifier = -1f
#endif
                });
                if (!_link.valid) continue;
                if (!NavMesh.CalculatePath(west, east, NavMesh.AllAreas, _testPath)
                    || _testPath.status != NavMeshPathStatus.PathComplete || !LocalPath(_testPath.corners, west, east))
                { Remove(); continue; }
                Log.Debug($"Old Gas rail gate connected: west={west} east={east}");
            }
            _west = west; _east = east;
            _available = true;
            if (Open && !_leafInPassage) ClearOpening();
            return;
        }
    }

    private static bool LocalPath(Vector3[] corners, Vector3 west, Vector3 east)
    {
        if (corners.Length < 2 || (west - corners[0]).sqrMagnitude > .25f
            || (east - corners[corners.Length - 1]).sqrMagnitude > .25f) return false;
        float distance = 0;
        for (var i = 1; i < corners.Length; i++) distance += Vector3.Distance(corners[i-1], corners[i]);
        return distance <= Vector3.Distance(west, east) + 2f;
    }

    private static bool Anchor(float offset, out Vector3 feet)
    {
        var seed = Threshold + Normal * offset;
        seed.y = offset < 0 ? 3.55f : 3.30f;
        bool found = NavMesh.SamplePosition(seed, out var hit, .65f, NavMesh.AllAreas);
        feet = hit.position;
        return found && (feet - seed).sqrMagnitude <= .65f * .65f;
    }
#if SPT5

    // Set once ProbeDoorway (OldGasRailGate.Probe.cs) has run this raid.
    private bool _probed;
#endif

    private bool Leaf(Collider collider) => collider != null && Door != null
        && (collider == Door.Collider || collider.transform.IsChildOf(Door.transform));

    private bool GroundAt(Vector3 sample, out RaycastHit ground)
    {
        var origin = sample + Vector3.up * .75f;
        if (!Physics.Raycast(origin, Vector3.down, out ground, 1.25f, Mask, QueryTriggerInteraction.Ignore))
            return false;
        if (Leaf(ground.collider))
        {
            // A protruding part of the gate can mask the threshold in a downward ray.
            int count = Physics.RaycastNonAlloc(origin, Vector3.down, _hits, 1.25f, Mask, QueryTriggerInteraction.Ignore);
            if (count == _hits.Length) return false;
            float nearest = float.PositiveInfinity;
            for (int i = 0; i < count; i++)
            {
                var hit = _hits[i];
                if (Leaf(hit.collider) || hit.distance >= nearest) continue;
                ground = hit;
                nearest = hit.distance;
            }
            if (float.IsPositiveInfinity(nearest)) return false;
        }
        return ground.normal.y >= .70f && Mathf.Abs(ground.point.y - sample.y) <= .50f;
    }

    // Planning may discount this door's moving colliders. Its frame, other doors,
    // and every other obstruction still count. A full buffer is inconclusive.
    private bool Survey(Vector3 west, Vector3 east, out bool leafInPassage)
    {
        leafInPassage = false;
        Vector3 previous = default;
        for (int i = 0; i <= 8; i++)
        {
            var sample = Vector3.Lerp(west, east, i / 8f);
            if (!GroundAt(sample, out var ground)) return false;
            var feet = ground.point;
            if (i == 0)
            {
                int n = Physics.OverlapCapsuleNonAlloc(feet + Vector3.up * .42f, feet + Vector3.up * 1.5f,
                    .30f, _overlaps, Mask, QueryTriggerInteraction.Ignore);
                if (n == _overlaps.Length) return false;
                for (int j = 0; j < n; j++)
                {
                    if (!Leaf(_overlaps[j])) return false;
                    leafInPassage = true;
                }
            }
            else
            {
                var delta = feet - previous;
                // Sweep above the bottom bar of the frame. The floor is sampled separately.
                if (Mathf.Abs(delta.y) > .28f) return false;
                int n = Physics.CapsuleCastNonAlloc(previous + Vector3.up * .65f, previous + Vector3.up * 1.5f,
                    .30f, delta.normalized, _hits, delta.magnitude, Mask, QueryTriggerInteraction.Ignore);
                if (n == _hits.Length) return false;
                for (int j = 0; j < n; j++)
                {
                    if (!Leaf(_hits[j].collider)) return false;
                    leafInPassage = true;
                }
            }
            previous = feet;
        }
        return true;
    }

    private bool Crossing(Vector3 feet, Vector3[] path, int corner, out float distance, out int index)
    {
        distance = 0;
        index = -1;
        if (path == null || (feet - Threshold).sqrMagnitude > 64f || Door == null) return false;
        var from = feet;
        float approachLength = 0;
        for (var i = corner; i >= 0 && i < path.Length; i++)
        {
            var to = path[i];
            var a = Vector3.Dot(from - Threshold, Normal);
            var b = Vector3.Dot(to - Threshold, Normal);
            if ((a < 0) != (b < 0))
            {
                var cross = Vector3.Lerp(from, to, a / (a-b));
                var lateral = cross - Threshold;
                if (Mathf.Abs(lateral.y) < 1f && lateral.x*lateral.x + lateral.z*lateral.z <= .8f*.8f)
                {
                    distance = approachLength + Vector3.Distance(from, cross);
                    index = i;
                    return true;
                }
            }
            if ((to - feet).sqrMagnitude > 64f) break;
            approachLength += Vector3.Distance(from, to);
            from = to;
        }
        return false;
    }

    internal RailGateAction Approach(Vector3 feet, Vector3[] path, int corner, float now, ref float step)
    {
        if (!Crossing(feet, path, corner, out float distance, out int index)) return RailGateAction.Walk;
#if SPT5
        if (Open)
        {
            _padlockWaitUntil = 0f;
            if (distance <= 3f && TrySteer(feet, path, corner, index, now, out SteerCorners))
            { ClearOpening(); return RailGateAction.Steer; }
            if (PadlockBridge.HasThroughLink(Door))
            { ClearOpening(); return RailGateAction.Walk; }
        }
        else if (Door.DoorState == EDoorState.Locked && PadlockBridge.IsPadlocked(Door))
        {
            // Pathing Fixes removes the padlock as the bot approaches on its one-way link.
            if (distance <= 3f) _padlockWaitUntil = now + 9f;
            return RailGateAction.Walk;
        }
        else if (now < _padlockWaitUntil && Operable && PadlockBridge.HasThroughLink(Door))
        {
            // The link can become two-way over six simulation seconds before the leaf opens.
            // Keep the route during that delay. Only a locked approach can extend the wait.
            if (distance > 1.65f)
            { step = Mathf.Min(step, distance - 1.3f); return RailGateAction.Walk; }
            if (Mathf.Abs(feet.y - Threshold.y) <= 1.1f) return RailGateAction.Wait;
        }
        // Once the padlock has been shot, another bot can shut the gate again.
        // Its static leaf blocks our survey, but the existing two-way link still
        // leads here. Request an ordinary opening instead of repathing every frame.
        if (!_available && !(Operable && now >= _retryAfter && PadlockBridge.HasTwoWayLink(Door)))
            return RailGateAction.Detour;
#else
        if (!_available) return RailGateAction.Detour;
#endif
        if (!Open && !Operable) { Remove(); ClearOpening(); return RailGateAction.Detour; }
        if (Open)
        {
            if (_checkedFrame != Time.frameCount)
            {
                var dir = _east - _west;
                var low = _west + Vector3.up * .42f;
                var high = _west + Vector3.up * 1.5f;
                _leafInPassage = false;
                if (Physics.CheckCapsule(low, high, .30f, Mask, QueryTriggerInteraction.Ignore)
                    || Physics.CapsuleCast(low, high, .30f, dir.normalized, dir.magnitude, Mask, QueryTriggerInteraction.Ignore))
                {
                    if (!Survey(_west, _east, out _leafInPassage)) { Remove(); return RailGateAction.Detour; }
                }
                _checkedFrame = Time.frameCount;
            }
            if (!_leafInPassage)
            {
                ClearOpening();
#if !SPT5
                if (distance <= 3f && TrySteer(feet, path, corner, index, now, out SteerCorners))
                    return RailGateAction.Steer;
#endif
                return RailGateAction.Walk;
            }
        }
        // A dormant mover can consume several corners in one frame. It must end
        // that step on its own side, within reach for the next update.
        if (distance > 1.65f)
        { step = Mathf.Min(step, distance - 1.3f); return RailGateAction.Walk; }
        if (Mathf.Abs(feet.y - Threshold.y) > 1.1f) return RailGateAction.Detour;
        if (_deadline == 0) _deadline = now + 7f;
        if (now >= _deadline) { Refused(now); return RailGateAction.Detour; }
        if (Door.DoorState == EDoorState.Shut && now >= _nextRequest)
        {
            _nextRequest = now + 1.5f;
            return RailGateAction.Open;
        }
        return RailGateAction.Wait;
    }

    // SPT 5.0 [2026-12-08]: the gateway is 1 m wide and the open leaf sits on the hinge side. The navmesh
    // route hugs the hinge (corner 0.25 m off the middle), so the bot that shot the padlock jammed on the
    // leaf and frame for 10 s, was hopped back 2 m by the idle rescue, and only got through on its second
    // try. Re-lay the last metres through the middle: 0.8 m out on each side, along the gate's normal. A bot
    // already jammed in the gateway (the one that shot the padlock waits there while the gate opens) backs out
    // to the near point first: the diagonal from the jam spot runs into the frame.
    private bool TrySteer(Vector3 feet, Vector3[] path, int corner, int index, float now, out Vector3[] corners)
    {
        corners = null;
        float along = Vector3.Dot(feet - Threshold, Normal);
        float side = along >= 0 ? 1f : -1f;
        var farSeed = Threshold - Normal * (side * .8f);
        for (int i = Mathf.Max(corner, 0); i < path.Length && i < corner + 4; i++)
        {
            var d = path[i] - farSeed;
            if (d.x * d.x + d.z * d.z < .09f) return false; // already steered
        }
        // A refusal holds for a second: the checks below cost two navmesh samples and a capsule cast per bot per frame.
        if (now < _steerRetryAt) return false;
        if (!Anchor(-side * .8f, out var far) || !Anchor(side * .8f, out var near)) return SteerRefused(now, "no navmesh at the middle");
        var lateral = feet - (Threshold + Normal * along);
        bool viaNear = along * side > .9f || lateral.x * lateral.x + lateral.z * lateral.z > .01f;
        if (!viaNear) near = feet;
        else if (Blocked(feet, near, out var backHit)) return SteerRefused(now, "back-out blocked", feet, near, backHit);
        if (Blocked(near, far, out var middleHit)) return SteerRefused(now, "middle blocked", near, far, middleHit);
        corners = LayCrossing(feet, path, index, side, near, far, viaNear);
        return true;
    }

    // A quarter-speed shuffle can fail to clear the concrete lip even on the gap axis.
    // Keep a walking gait on the held crossing only. Sprint remains disabled near doors.
    internal bool WalkThroughOpening(Vector3 feet)
        => (feet - Threshold).sqrMagnitude <= 1.65f * 1.65f && Open;

#if SPT5
    // The navmesh ends on either side of the concrete sill. SetPosition can snap a body
    // back to the bank it just left every few frames, even on a fully aligned crossing.
    internal static bool NearThreshold(Vector3 point) => (point - Threshold).sqrMagnitude <= 1f;

    internal bool IsBackwardSnap(Vector3 feet, Vector3 corner, Vector3 correction)
    {
        if (!NearThreshold(feet) || !WalkThroughOpening(feet)) return false;
        var delta = correction - feet;
        if (delta.sqrMagnitude > .75f * .75f || Mathf.Abs(delta.y) > .3f) return false;
        float along = Vector3.Dot(delta, Normal);
        float forward = Vector3.Dot(corner - feet, Normal);
        return (along > .04f && forward < -.04f) || (along < -.04f && forward > .04f);
    }

    internal bool LeftApproach(Vector3 feet) => (feet - Threshold).sqrMagnitude > 9f;

    // A bot can stall even on a held route, centimetres off the centre of the clear gap.
    // On a confirmed stall back out first, even when the path already contains the exit.
    internal bool TryRealign(Vector3 feet, Vector3[] path, int corner)
    {
        if (!Open || !Crossing(feet, path, corner, out float distance, out int index) || distance > 1.65f
            || Mathf.Abs(feet.y - Threshold.y) > 1.1f
            || !Systems.DoorwayCentring.TryOpenCentre(Door, out var centre)) return false;
        var along = Vector3.Dot(feet - Threshold, Normal);
        var side = along >= 0f ? 1f : -1f;
        // The link's height can be well above the floor. Keep only the measured horizontal
        // offset and sample both feet positions independently on this sloping threshold.
        var shift = centre - Threshold;
        shift.y = 0f;
        if (shift.sqrMagnitude > .04f || Mathf.Abs(along) > .75f
            || !RecoveryAnchor(side, shift, out var near) || !RecoveryAnchor(-side, shift, out var far)
            || Blocked(feet, near) || Blocked(near, far)) return false;
        // Drop the old exit if present. Keeping it would steer back off the measured line.
        while (index < path.Length - 1)
        {
            var delta = path[index] - far;
            if (Vector3.Dot(delta, Normal) * side < 0f && delta.x * delta.x + delta.z * delta.z >= .09f) break;
            index++;
        }
        SteerCorners = LayCrossing(feet, path, index, side, near, far, true);
        return true;
    }

    private static bool RecoveryAnchor(float side, Vector3 shift, out Vector3 feet)
    {
        var seed = Threshold + Normal * (side * .8f) + shift;
        seed.y = side < 0f ? 3.55f : 3.30f;
        bool found = NavMesh.SamplePosition(seed, out var hit, .65f, NavMesh.AllAreas);
        feet = hit.position;
        var delta = feet - seed;
        return found && delta.sqrMagnitude <= .65f * .65f && delta.x * delta.x + delta.z * delta.z <= .05f * .05f;
    }

#endif

    private Vector3[] LayCrossing(Vector3 feet, Vector3[] path, int index, float side, Vector3 near, Vector3 far, bool viaNear)
    {
        int rest = index;
        while (rest < path.Length - 1 && Vector3.Dot(path[rest] - Threshold, Normal) * side > -.8f) rest++;
        var list = new Vector3[(viaNear ? 3 : 2) + path.Length - rest];
        int n = 0;
        list[n++] = feet;
        if (viaNear) list[n++] = near;
        list[n++] = far;
        _steerExit = far;
        System.Array.Copy(path, rest, list, n, path.Length - rest);
        return list;
    }

    private float _nextSteerLog, _steerRetryAt;

    private bool SteerRefused(float now, string why, Vector3 from = default, Vector3 to = default, RaycastHit hit = default)
    {
        _steerRetryAt = now + 1f;
        if (now >= _nextSteerLog)
        {
            _nextSteerLog = now + 5f;
            var collider = hit.collider;
            Log.Info($"RAIL GATE STEER refused: {why} from={from} to={to}"
                + (collider == null ? "" : $" hit={collider.name} root={collider.transform.root.name} leaf={Leaf(collider)}"
                    + $" point={hit.point} at={hit.distance:F2}m bounds={collider.bounds.center}/{collider.bounds.size}"));
        }
        return false;
    }

    private static bool Blocked(Vector3 a, Vector3 b) => Blocked(a, b, out _);

    private static bool Blocked(Vector3 a, Vector3 b, out RaycastHit hit)
    {
        hit = default;
        var delta = b - a;
        delta.y = 0;
        float length = delta.magnitude;
        // The bottom bar ends at y=3.98. The east walk starts at y=3.50.
        // Raise the horizontal sweep only for the verified sill, not the approach.
        var low = Vector3.Dot(a - Threshold, Normal) * Vector3.Dot(b - Threshold, Normal) <= 0f
            ? .8f : .5f;
        return length > .05f && Physics.CapsuleCast(a + Vector3.up * low, a + Vector3.up * 1.5f, .25f,
            delta / length, out hit, length, Mask, QueryTriggerInteraction.Ignore);
    }

    internal void OpeningStarted() => _nextRequest = _deadline;

    private void ClearOpening() => _deadline = _nextRequest = _retryAfter = 0;

    private void Refused(float now)
    {
        Remove();
        _deadline = _nextRequest = 0;
        _retryAfter = now + 20f;
    }

    internal void Remove()
    {
        _available = false;
        _checkedFrame = -1;
        if (!_link.valid) return;
        _link.Remove();
        _link = default;
        Log.Debug("Old Gas rail gate link removed");
    }
}
