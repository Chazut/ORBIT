using Orbit.Helpers;
using UnityEngine;
using UnityEngine.AI;

namespace Orbit.Navigation;

// The Customs bake has separate walkable edges across the west railway gate.
// Add one walking edge only while a standing character can cross on solid ground.
internal sealed class OldGasRailGate
{
    private const float GateX = 285f, GateZ = -174.4f, Height = 3.65f;
    private static readonly float[] Lanes = { GateZ, GateZ + 1.15f, GateZ - 1.15f };
    private static int Mask => LayersMaskController.HighPolyWithTerrainMask
        | LayersMaskController.LowPolyColliderLayerMask | LayersMaskController.PlayerStaticDoorMask
        | (1 << LayersMaskController.DoorLayer);
    private NavMeshLinkInstance _link;
    private readonly NavMeshPath _testPath = new();
    private Vector3 _west, _east;
    private float _next;
    private int _checkedFrame = -1;
    private bool _used, _native;

    internal void Update(float now)
    {
        if (now < _next) return;
        _next = now + 1f;
        if (_link.valid && Clear(_west, _east)) { _checkedFrame = Time.frameCount; return; }
        Remove();
        _native = false;
        foreach (var z in Lanes)
        {
            if (!Anchor(GateX - 2f, z, out var west) || !Anchor(GateX + 2f, z, out var east)
                || !Clear(west, east)) continue;
            // A map/navmesh update may already connect this lane normally.
            if (!NavMesh.Raycast(west, east, out _, NavMesh.AllAreas)) { _native = true; return; }
            _link = NavMesh.AddLink(new NavMeshLinkData
            {
                startPosition = west, endPosition = east, bidirectional = true,
                width = 0f, area = 0, agentTypeID = 0, costModifier = -1f
            });
            if (!_link.valid) continue;
            if (!NavMesh.CalculatePath(west, east, NavMesh.AllAreas, _testPath)
                || _testPath.status != NavMeshPathStatus.PathComplete || !LocalPath(_testPath.corners, west, east))
            {
                Remove();
                continue;
            }
            _west = west; _east = east;
            _checkedFrame = Time.frameCount;
            _used = true;
            Log.Debug($"Old Gas rail gate connected: west={west} east={east}");
            return;
        }
    }

    private static bool LocalPath(Vector3[] corners, Vector3 west, Vector3 east)
    {
        if (corners.Length < 2 || (west - corners[0]).sqrMagnitude > .25f
            || (east - corners[corners.Length - 1]).sqrMagnitude > .25f) return false;
        float distance = Vector3.Distance(west, corners[0]) + Vector3.Distance(east, corners[corners.Length - 1]);
        for (var i = 1; i < corners.Length; i++) distance += Vector3.Distance(corners[i-1], corners[i]);
        return distance <= 6f;
    }

    private static bool Anchor(float x, float z, out Vector3 feet)
    {
        var seed = new Vector3(x, Height, z);
        bool found = NavMesh.SamplePosition(seed, out var hit, .65f, NavMesh.AllAreas);
        feet = hit.position;
        return found && (feet - seed).sqrMagnitude <= .65f * .65f;
    }

    private static bool Clear(Vector3 west, Vector3 east)
    {
        Vector3 previous = default;
        for (int i = 0; i <= 8; i++)
        {
            var sample = Vector3.Lerp(west, east, i / 8f);
            if (!Physics.Raycast(sample + Vector3.up * .55f, Vector3.down, out var ground, .95f,
                    Mask, QueryTriggerInteraction.Ignore) || ground.normal.y < .70f
                || Mathf.Abs(ground.point.y - sample.y) > .35f) return false;
            var feet = ground.point;
            var low = feet + Vector3.up * .42f;
            var high = feet + Vector3.up * 1.5f;
            if (i == 0 && Physics.CheckCapsule(low, high, .30f, Mask, QueryTriggerInteraction.Ignore)) return false;
            if (i > 0)
            {
                var delta = feet - previous;
                if (Mathf.Abs(delta.y) > .26f || Physics.CapsuleCast(previous + Vector3.up * .42f,
                        previous + Vector3.up * 1.5f, .30f, delta.normalized, delta.magnitude,
                        Mask, QueryTriggerInteraction.Ignore)) return false;
            }
            previous = feet;
        }
        return true;
    }

    private bool CheckCurrent()
    {
        if (_checkedFrame == Time.frameCount) return true;
        // The fixed rail bed was surveyed by Update. Only a moving obstruction
        // needs a frame-accurate recheck as a bot approaches its cached edge.
        var delta = _east - _west;
        var low = _west + Vector3.up * .45f;
        var high = _west + Vector3.up * 1.5f;
        if ((Physics.CheckCapsule(low, high, .30f, Mask, QueryTriggerInteraction.Ignore)
            || Physics.CapsuleCast(low, high, .30f, delta.normalized, delta.magnitude, Mask,
                QueryTriggerInteraction.Ignore)) && !Clear(_west, _east)) return false;
        _checkedFrame = Time.frameCount;
        return true;
    }

    // A route may already have been delivered when the gate closes. Check the
    // upcoming crossing before either the awake or the ghost mover advances.
    internal bool NeedsDetour(Vector3 feet, Vector3[] path, int corner)
    {
        if (!_used || path == null || (feet - new Vector3(GateX, Height, GateZ)).sqrMagnitude > 64f) return false;
        var from = feet;
        for (var i = corner; i >= 0 && i < path.Length; i++)
        {
            var to = path[i];
            if ((from.x < GateX) != (to.x < GateX))
            {
                var cross = Vector3.Lerp(from, to, (GateX - from.x) / (to.x - from.x));
                if (Mathf.Abs(cross.z - GateZ) <= 1.9f && Mathf.Abs(cross.y - Height) <= 1f)
                {
                    if (!_link.valid)
                        return !_native || !Clear(new Vector3(GateX - 2f, Height, cross.z),
                            new Vector3(GateX + 2f, Height, cross.z));
                    if (Mathf.Abs(cross.z - (_west.z + _east.z) * .5f) > .7f)
                        return true;
                    if (CheckCurrent()) return false;
                    Remove();
                    return true;
                }
            }
            if ((to - feet).sqrMagnitude > 64f) break;
            from = to;
        }
        return false;
    }

    internal void Remove()
    {
        if (!_link.valid) return;
        _link.Remove();
        _link = default;
        Log.Debug("Old Gas rail gate link removed");
    }
}
