using EFT.Interactive;
using Orbit.Helpers;
using UnityEngine;
using UnityEngine.AI;

namespace Orbit.Navigation;

internal enum RailGateAction { Walk, Open, Wait, Detour }

internal sealed class OldGasRailGate
{
    internal const string DoorId = "door_custom_AZS_old_00003";
    // Fixed frame in custom_AZS_old. The hinge and handle rotate with the leaf.
    private static readonly Vector3 Threshold = new(285.435f, 3.846f, -172.05f);
    private static readonly Vector3 Normal = new(.9893f, 0f, -.146f);
    private static int Mask => LayersMaskController.HighPolyWithTerrainMask
        | LayersMaskController.LowPolyColliderLayerMask | LayersMaskController.PlayerStaticDoorMask
        | (1 << LayersMaskController.DoorLayer);
    private readonly NavMeshPath _testPath = new();
    private readonly Collider[] _overlaps = new Collider[12];
    private readonly RaycastHit[] _hits = new RaycastHit[12];
    internal readonly Door Door;
    private NavMeshLinkInstance _link;
    private Vector3 _west, _east;
    private bool _available;
    private bool _leafInPassage;
    private float _nextSurvey, _deadline, _nextRequest, _retryAfter;
    private int _checkedFrame = -1;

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
        if (!Open && !Operable) { Remove(); ClearOpening(); return; }
        bool coolingDown = now < _retryAfter;
        if (coolingDown && !Open) return;
        if (_deadline > 0 && now >= _deadline && !Open) { Refused(now); return; }
        if (_available && (_link.valid || !NavMesh.Raycast(_west, _east, out _, NavMesh.AllAreas))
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
            if (NavMesh.Raycast(west, east, out _, NavMesh.AllAreas))
            {
                _link = NavMesh.AddLink(new NavMeshLinkData
                {
                    startPosition = west, endPosition = east, bidirectional = true,
                    width = 0f, area = 0, agentTypeID = 0, costModifier = -1f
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
                if (Mathf.Abs(delta.y) > .28f) return false;
                int n = Physics.CapsuleCastNonAlloc(previous + Vector3.up * .42f, previous + Vector3.up * 1.5f,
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

    private bool Crossing(Vector3 feet, Vector3[] path, int corner, out float distance)
    {
        distance = 0;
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
        if (!Crossing(feet, path, corner, out float distance)) return RailGateAction.Walk;
        if (!_available) return RailGateAction.Detour;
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
            if (!_leafInPassage) { ClearOpening(); return RailGateAction.Walk; }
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
