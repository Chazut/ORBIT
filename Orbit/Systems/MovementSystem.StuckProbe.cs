#if SPT5
using System.Collections.Generic;
using System.Text;
using EFT.Interactive;
using Orbit.Entities;
using UnityEngine;
using UnityEngine.AI;

namespace Orbit.Systems;

public partial class MovementSystem
{
    private readonly List<Door> _probeDoors = new();

    /// <summary>
    /// SPT 5.0 [2026-12-08] diagnostic: one Info line when a bot first stalls on a live path (MOVEMENT PROGRESS
    /// repath), so a stuck spot can be explained from the log: the next path corners, what a body-sized capsule
    /// hits walking to the next corner (collider, its root object, layer, door id if it is a door leaf), and every
    /// door within 4 m with its state and angle. Raycasts only, run once per stall.
    /// </summary>
    // Returns true so a caller can chain it before a rescue. source: which detector fired.
    internal bool LogStuckProbe(Agent agent, string source = "repath")
    {
        try
        {
            var position = agent.Position;
            var movement = agent.Movement;
            var line = new StringBuilder(256);
            line.Append("STUCK PROBE: ").Append(agent).Append(" source=").Append(source).Append(agent.IsDormant ? " ghost" : " awake").Append(" pos=").Append(position);
            var next = movement.Target;
            var path = movement.Path;
            if (path != null && path.Length > 0)
            {
                var from = Mathf.Clamp(movement.CurrentCorner, 0, path.Length - 1);
                next = path[from];
                line.Append(" corner=").Append(from).Append('/').Append(path.Length).Append(" next=");
                for (var i = from; i < path.Length && i < from + 3; i++) line.Append(path[i]).Append(' ');
            }
            var delta = next - position;
            delta.y = 0f;
            var flat = Mathf.Sqrt(delta.x * delta.x + delta.z * delta.z);
            if (flat > .05f)
            {
                // Plain float maths: interop struct methods such as Normalize may act on a copy.
                var direction = new Vector3(delta.x / flat, 0f, delta.z / flat);
                var mask = LayersMaskController.LowPolyColliderLayerMask | LayersMaskController.HighPolyWithTerrainMask
                    | (1 << LayersMaskController.DoorLayer);
                if (Physics.CapsuleCast(position + Vector3.up * .5f, position + Vector3.up * 1.5f, .3f, direction,
                        out var hit, Mathf.Min(flat, 3f), mask, QueryTriggerInteraction.Ignore))
                {
                    var collider = hit.collider;
                    var door = collider != null ? collider.GetComponentInParent<Door>() : null;
                    line.Append(" blocked=").Append(collider != null ? collider.name : "?")
                        .Append(" root=").Append(collider != null ? collider.transform.root.name : "?")
                        .Append(" layer=").Append(collider != null ? LayerMask.LayerToName(collider.gameObject.layer) : "?")
                        .Append(" at=").Append(hit.distance.ToString("F2")).Append("m");
                    if (door != null) line.Append(" doorLeaf=").Append(door.Id);
                }
                else
                {
                    line.Append(" blocked=none(").Append(Mathf.Min(flat, 3f).ToString("F1")).Append("m clear)");
                    if (Physics.CapsuleCast(position + Vector3.up * .5f, position + Vector3.up * 1.5f, .45f, direction,
                            out var wide, Mathf.Min(flat, 3f), mask, QueryTriggerInteraction.Ignore) && wide.collider != null)
                        line.Append(" wide=").Append(wide.collider.name).Append(" at=").Append(wide.distance.ToString("F2")).Append("m");
                }
            }
            _probeDoors.Clear();
            _doorSystem?.Nearby(position, 4f, _probeDoors);
            foreach (var door in _probeDoors)
            {
                if (door == null) continue;
                var p = door.transform.position;
                line.Append(" | door ").Append(door.Id).Append(' ').Append(door.DoorState)
                    .Append(" angle=").Append(door.CurrentAngle.ToString("F0"))
                    .Append(" at=").Append(p)
                    .Append(" dist=").Append(XzDistance(position, p).ToString("F1"))
                    .Append(agent.RecentOpenedDoors.Contains(door) ? " opened-by-bot" : "");
            }
            Log.Info(line.ToString());
        }
        catch (System.Exception e)
        {
            Log.Warning($"STUCK PROBE: {agent} threw {e.Message}");
        }
        return true;
    }

    /// <summary>
    /// SPT 5.0 [2026-12-08]: a bot stalled against a shut door's leaf opens it. Seen on Customs Abandoned Plant
    /// (`door_custom_Abandoned_Plant_00005`): the path ran through the doorway, the door stayed shut and the bot
    /// pushed into the leaf until the stuck rescue moved it 6 m away. Same open as an objective door.
    /// </summary>
    private bool TryOpenBlockingDoor(Agent agent)
    {
        try
        {
            var path = agent.Movement.Path;
            if (path == null || path.Length == 0) return false;
            var position = agent.Position;
            var next = path[Mathf.Clamp(agent.Movement.CurrentCorner, 0, path.Length - 1)];
            var flat = FlatDistance(position, next);
            if (flat < .2f) return false;
            var direction = new Vector3((next.x - position.x) / flat, 0f, (next.z - position.z) / flat);
            if (!LeafHit(position, direction, Mathf.Min(flat, 1f), .3f, out var hit)) return false;
            var door = hit.collider.GetComponentInParent<Door>();
            if (door == null || door.DoorState != EDoorState.Shut || !OpenObjectiveDoor(agent, door)) return false;
            Log.Info($"STUCK DOOR OPEN: {agent} opened {door.Id} it was pressed against");
            return true;
        }
        catch (System.Exception e)
        {
            Log.Warning($"STUCK DOOR OPEN: {agent} threw {e.Message}");
            return false;
        }
    }

    /// <summary>
    /// SPT 5.0 [2026-12-08]: a path that goes straight up (next corner 1.5 m+ above, under 1 m across) is a
    /// ladder or link a bot body cannot climb. Seen on Customs Abandoned Plant: the path took the power-station
    /// ladder (`Abandoned_power_ladder_COLLIDER`, 1.3 m to 4.9 m) and the bot stood at its foot until the
    /// idle-island rescue moved it. Only the upward leg is excluded, so the bot can still walk away from the foot, and
    /// the route is asked again: the router goes round it, or the walk fails and the objective picks another
    /// destination if the climb was the only way.
    /// </summary>
    private bool TryAvoidClimb(Agent agent)
    {
        var movement = agent.Movement;
        var path = movement.Path;
        if (path == null || path.Length == 0) return false;
        var position = agent.Position;
        var next = path[Mathf.Clamp(movement.CurrentCorner, 0, path.Length - 1)];
        if (next.y - position.y < 1.5f || FlatDistance(position, next) > 1f) return false;
        var recovery = agent.Stuck.Recovery;
        recovery.Avoid.AddClimb(position);
        Log.Info($"CLIMB AVOIDED: {agent} path climbs {next.y - position.y:F1} m at {position} (ladder or link); asking for a route round it");
        StopAwakeInput(agent, "climb");
        var target = movement.Target;
        if (recovery.LedgeRepeated(position))
        {
            movement.Target = target;
            ResetPath(agent, MovementStatus.Failed);
            return true;
        }
        MoveRetry(agent, target);
        return true;
    }

    /// <summary>
    /// SPT 5.0 [2026-12-08]: a stall against something solid that is not a door (Customs: the path ran through a
    /// `Fence_concrete_01` the navmesh treats as open) makes the blocked spot an avoided place and asks for the
    /// route again, the ledge gate's remedy: the router detours round it, or the walk fails and the objective
    /// picks another destination. A plain repath returned the same path into the same fence. Only for a
    /// near-vertical contact above step height, on the navmesh, with no door within 2 m.
    /// </summary>
    private bool TryAvoidBlocker(Agent agent)
    {
        var movement = agent.Movement;
        var path = movement.Path;
        if (path == null || path.Length == 0) return false;
        var position = agent.Position;
        var next = path[Mathf.Clamp(movement.CurrentCorner, 0, path.Length - 1)];
        var flat = FlatDistance(position, next);
        if (flat < .2f) return false;
        var direction = new Vector3((next.x - position.x) / flat, 0f, (next.z - position.z) / flat);
        if (!Physics.CapsuleCast(position + Vector3.up * .5f, position + Vector3.up * 1.5f, .3f, direction,
                out var hit, Mathf.Min(flat, 1f), LeafMask, QueryTriggerInteraction.Ignore)
            || hit.collider == null || hit.distance > .4f || hit.collider.GetComponentInParent<Door>() != null) return false;
        // Only a wall-like contact well above step height: stairs, ramps and thresholds are walkable, and a
        // stall on them must not mark them avoided.
        // A capsule's contact point on a flat wall can sit at any height, so check with a chest-high ray: a
        // stair at 45 degrees is 1.2 m high only 1.2 m ahead, out of this ray's reach.
        if (!Physics.Raycast(position + Vector3.up * 1.2f, direction, out var wall, hit.distance + .6f, LeafMask, QueryTriggerInteraction.Ignore)
            || Mathf.Abs(wall.normal.y) > .3f) return false;
        // Not at a doorway: frame and leaf colliders without a Door parent (Customs `Tamozhnya` metalthin) would
        // make the doorway itself an avoided place.
        _probeDoors.Clear();
        _doorSystem?.Nearby(position, 2f, _probeDoors);
        if (_probeDoors.Count > 0) return false;
        var spot = position + direction * Mathf.Min(flat, hit.distance + .5f);
        if (!OrbitMovementRecovery.OnMeshAt(spot)) return false;
        var recovery = agent.Stuck.Recovery;
        recovery.Avoid.Add(spot);
        Log.Info($"BLOCKER AVOIDED: {agent} path runs into {hit.collider.name} at {spot}; asking for a route round it");
        StopAwakeInput(agent, "blocker");
        var target = movement.Target;
        if (recovery.LedgeRepeated(spot))
        {
            movement.Target = target;
            ResetPath(agent, MovementStatus.Failed);
            return true;
        }
        MoveRetry(agent, target);
        return true;
    }

    private static readonly Vector3[] LeafCandidates = new Vector3[8];

    /// <summary>
    /// SPT 5.0 [2026-12-08]: a bot that stalls with an open door's leaf in its way walks round the leaf. Many doors
    /// swing open across the walkway next to the doorway (Customs `Tamozhnya_00004`, mazuto rooms): the navmesh path
    /// hugs the hinge side, the leaf blocks it, and the stuck rescue's 2-6 m move led the bot straight back into the
    /// leaf. Candidates are the corners and edge midpoints of the blocker's bounds, pushed out by body width; each
    /// must be on the navmesh with a body-sized capsule clear from the bot to it and from it to the next corner.
    /// The shortest goes in front of the remaining path. Runs once per stall, raycasts only. Not a navmesh change.
    /// </summary>
    private bool TryLeafDetour(Agent agent)
    {
        try
        {
            var movement = agent.Movement;
            var path = movement.Path;
            if (path == null || path.Length == 0) return false;
            var from = Mathf.Clamp(movement.CurrentCorner, 0, path.Length - 1);
            var position = agent.Position;
            var next = path[from];
            var delta = next - position;
            delta.y = 0f;
            var flat = Mathf.Sqrt(delta.x * delta.x + delta.z * delta.z);
            if (flat < .2f) return false;
            var direction = new Vector3(delta.x / flat, 0f, delta.z / flat);
            // A thin cast first; then one as wide as a body plus margin, for a leaf or frame the path passes
            // half a metre from (Dorms `Obshezhitie_00010`: path 0.5 m from the hinge, thin cast clear).
            if (!LeafHit(position, direction, Mathf.Min(flat, 1f), .3f, out var hit)
                && !LeafHit(position, direction, Mathf.Min(flat, 1f), .45f, out hit)) return false;
            // Only an open door's leaf: some open door within 2 m of the bot.
            _probeDoors.Clear();
            _doorSystem?.Nearby(position, 2f, _probeDoors);
            var openDoor = false;
            foreach (var door in _probeDoors)
                if (door != null && door.DoorState == EDoorState.Open) { openDoor = true; break; }
            if (!openDoor) return false;

            var bounds = hit.collider.bounds;
            var center = bounds.center;
            var extents = bounds.extents;
            // A wall or building shell is not a leaf: walking round it is the router's job.
            if (extents.x > 1.5f || extents.z > 1.5f) return false;
            const float Clearance = .45f;
            float ex = extents.x + Clearance, ez = extents.z + Clearance;
            var count = 0;
            for (var sx = -1; sx <= 1; sx++)
            for (var sz = -1; sz <= 1; sz++)
            {
                if (sx == 0 && sz == 0) continue;
                LeafCandidates[count++] = new Vector3(center.x + sx * ex, position.y, center.z + sz * ez);
            }
            var best = Vector3.zero;
            var bestCost = float.MaxValue;
            for (var i = 0; i < count; i++)
            {
                if (!NavMesh.SamplePosition(LeafCandidates[i], out var onMesh, .6f, NavMesh.AllAreas)) continue;
                var stop = onMesh.position;
                if (Mathf.Abs(stop.y - position.y) > .6f) continue;
                var cost = FlatDistance(position, stop) + FlatDistance(stop, next);
                if (cost >= bestCost || !BodyClear(position, stop) || !BodyClear(stop, next)) continue;
                best = stop;
                bestCost = cost;
            }
            if (bestCost == float.MaxValue) return false;
            var corners = new Vector3[path.Length - from + 2];
            corners[0] = position;
            corners[1] = best;
            System.Array.Copy(path, from, corners, 2, path.Length - from);
            if (!TryFollowPreparedPath(agent, corners[corners.Length - 1], corners, false)) return false;
            Log.Info($"LEAF DETOUR: {agent} round {hit.collider.name} via {best} to {next}");
            return true;
        }
        catch (System.Exception e)
        {
            Log.Warning($"LEAF DETOUR: {agent} threw {e.Message}");
            return false;
        }
    }

    private static bool LeafHit(Vector3 position, Vector3 direction, float distance, float radius, out RaycastHit hit)
        => Physics.CapsuleCast(position + Vector3.up * .5f, position + Vector3.up * 1.5f, radius, direction,
               out hit, distance, LeafMask, QueryTriggerInteraction.Ignore)
           && hit.collider != null && hit.distance <= .8f;

    private static int LeafMask => LayersMaskController.LowPolyColliderLayerMask
        | LayersMaskController.HighPolyWithTerrainMask | (1 << LayersMaskController.DoorLayer);

    private static float FlatDistance(Vector3 a, Vector3 b)
    {
        var x = a.x - b.x;
        var z = a.z - b.z;
        return Mathf.Sqrt(x * x + z * z);
    }

    private static bool BodyClear(Vector3 a, Vector3 b)
    {
        var distance = FlatDistance(a, b);
        if (distance < .05f) return true;
        var direction = new Vector3((b.x - a.x) / distance, 0f, (b.z - a.z) / distance);
        return !Physics.CapsuleCast(a + Vector3.up * .5f, a + Vector3.up * 1.5f, .35f, direction, distance,
            LeafMask, QueryTriggerInteraction.Ignore);
    }
}
#endif
