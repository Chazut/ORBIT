using System;
using EFT.Interactive;
using Orbit.Navigation;
using UnityEngine;
using UnityEngine.AI;

internal static class OldGasRailGateTests
{
    internal static void Run(Action<bool,string> check)
    {
        var door = new Door { Id = "door_custom_AZS_old_00003", DoorState = EDoorState.Shut };
        var otherDoor = new Door { Id = "door_custom_AZS_old_00002", DoorState = EDoorState.Shut };
        var frame = new Transform();
        door.transform.parent = frame;
        var leaf = new Collider();
        leaf.transform.parent = door.transform;
        var jamb = new Collider();
        jamb.transform.parent = frame;
        var gate = new OldGasRailGate(new[]{otherDoor, door});
        var centre = new Vector3(285.435f, 3.846f, -172.05f);
        var normal = new Vector3(.9893f, 0, -.146f);
        Vector3 Side(float d) => centre + normal * d - Vector3.up * .39f;
        void Tick(float now) { Time.frameCount++; gate.Update(now); }
        RailGateAction Action(float d, float to, float now)
        {
            float step = 1;
            return gate.Approach(Side(d), new[]{Side(to)}, 0, now, ref step);
        }
        // The extracted Waypoints mesh terminates on the two banks of the gate.
        NavMesh.Connected = false;
        NavMesh.Sampler = (point, _) => point;
        bool rejectLink = false;
        NavMesh.Route = (a,b,path) =>
        {
            path.status = NavMeshPathStatus.PathComplete;
            path.corners = NavMesh.RailLinks == 1 && !rejectLink
                ? new[]{a,b} : new[]{a,new Vector3(314,3.8f,-47),b};
            return true;
        };
        Func<Vector3,Vector3,RaycastHit?> ground = (a,b) => new RaycastHit
        {
            point = new(a.x, 3.445f - (a.x - centre.x)*.065f, a.z), normal = Vector3.up
        };
        Physics.SegmentHit = ground;
        Physics.RailHits = new[]{door.Collider, leaf};
        try
        {
            new OldGasRailGate(new[]{otherDoor}).Update(0);
            check(NavMesh.RailLinks == 0, "nearby door ID does not substitute for the Old Gas gate");
            Tick(0);
            var link = NavMesh.LastLink;
            check(NavMesh.RailLinks == 1 && link.bidirectional && gate.Door == door
                && Vector3.Distance(link.startPosition, new(283.46f,3.57f,-171.76f)) < .07f
                && Vector3.Distance(link.endPosition, new(287.41f,3.30f,-172.34f)) < .07f,
                "shut Old Gas gate links both recorded polygons at the actual pedestrian threshold");
            float step = 8;
            check(gate.Approach(Side(-4), new[]{Side(-2),Side(2)}, 0, 0, ref step) == RailGateAction.Walk
                && Math.Abs(step - 2.7f) < .02f, "a long ghost step ends on the near side before opening");
            check(Action(-1, -3, 0) == RailGateAction.Walk, "no interaction on a same-side route");
            check(gate.Approach(Side(-1) + new Vector3(0,0,-2.4f),
                new[]{Side(2) + new Vector3(0,0,-2.4f)}, 0, 0, ref step) == RailGateAction.Walk,
                "old fence coordinates cannot open this door");
            check(Action(-1.3f, 3, 1) == RailGateAction.Open, "west walker requests ordinary open at the door");
            gate.OpeningStarted();
            check(Action(1.3f, -3, 1.1f) == RailGateAction.Wait, "second bot waits for the same interaction");
            door.DoorState = EDoorState.Interacting;
            Physics.RailHits = Array.Empty<Collider>();
            Tick(2);
            check(Action(1.3f, -3, 2) == RailGateAction.Wait, "no crossing mid-interaction even with no collider hit");
            door.DoorState = EDoorState.Open;
            Physics.RailHits = new[]{leaf};
            Tick(3);
            check(Action(-1.3f, 3, 3) == RailGateAction.Wait && NavMesh.RailLinks == 1,
                "waits for the swinging leaf if the state changes before its collider clears");
            Physics.RailHits = Array.Empty<Collider>();
            Time.frameCount++;
#if SPT5
            float Flat(Vector3 a, Vector3 b) => (float)Math.Sqrt((a.x - b.x) * (a.x - b.x) + (a.z - b.z) * (a.z - b.z));
            bool Middle(Vector3[] c) => c != null && c.Length == 4
                && Flat(c[1], centre + normal * Math.Sign(Vector3.Dot(c[0] - centre, normal)) * .8f) < .1f
                && Flat(c[2], centre - normal * Math.Sign(Vector3.Dot(c[0] - centre, normal)) * .8f) < .1f;
            check(Action(-1.3f, 3, 3.1f) != RailGateAction.Steer,
                "a refused steer (leaf still in the middle at t=3) is not retried within a second");
            check(Action(-1.3f, 3, 4.1f) == RailGateAction.Steer && Middle(gate.SteerCorners)
                && Action(1.3f,-3,4.1f) == RailGateAction.Steer && Middle(gate.SteerCorners),
                "both bots cross only after the open leaf clears, through the middle of the gateway");
            float walkStep = 1;
            check(gate.Approach(Side(-.6f), new[]{Side(.8f), Side(3)}, 0, 3.1f, ref walkStep) == RailGateAction.Walk,
                "a route already through the middle is walked as it is");
            // Inside the opening, the back-out point lies within the normal one-metre shortcut.
            // A clear navmesh ray cannot establish that the body will miss the jamb.
            NavMesh.Connected = true;
            foreach (var side in new[] { -1f, 1f })
            {
                var steer = new Orbit.Systems.MovementSystem { RailGate = gate };
                var feet = Side(side * .35f) + new Vector3(-normal.z, 0, normal.x) * .17f;
                var target = Side(-side * 3);
                var walker = new Orbit.Entities.Agent { Position = feet };
                walker.Movement.OrdersOwner = steer;
                walker.Movement.Path = new[] { feet, target };
                walker.Movement.Target = target;
                Time.time = 4.2f;
                check(steer.GateStep(walker, ref walkStep) && Middle(walker.Movement.Path)
                    && Vector3.Distance(feet, walker.Movement.Path[1]) < 1f,
                    "the gate prepares an alignment step before crossing from either side");
                check(walker.Movement.HeldCorners == 0b110UL && walker.Movement.Target.Equals(target),
                    "both gate anchors must survive the follower shortcut without holding the destination");
                var anchors = walker.Movement.Path;
                check(gate.HeldSteerCorners(new[] { feet, anchors[1], centre, anchors[2], target }) == 0b1110UL,
                    "an extra measured doorway centre shifts the exit index");
                check(gate.HeldSteerCorners(new[] { feet, target }) == 0,
                    "a replacement path without the surveyed exit is left alone");
            }
            NavMesh.Connected = false;
#else
            check(Action(-1.3f, 3, 3.1f) == RailGateAction.Walk && Action(1.3f,-3,3.1f) == RailGateAction.Walk,
                "both bots cross only after the open leaf clears");
#endif
            door.DoorState = EDoorState.Shut;
            Physics.RailHits = new[]{leaf};
            check(Action(1.3f, -3, 3.2f) == RailGateAction.Open, "east approach opens after gate is shut again");
            gate.OpeningStarted();
            check(Action(1.3f, -3, 7) == RailGateAction.Wait, "accepted native request is not repeated");
            check(Action(1.3f, -3, 11) == RailGateAction.Detour && NavMesh.RailLinks == 0,
                "unconfirmed opening withdraws the crossing before replanning");
            Tick(12);
            check(NavMesh.RailLinks == 0, "failed door is not immediately selected again");
            door.DoorState = EDoorState.Open;
            Physics.RailHits = Array.Empty<Collider>();
            Tick(13);
            check(NavMesh.RailLinks == 1, "external opening restores a clear crossing during cooldown");
            Physics.RailHits = new[]{jamb};
            Time.frameCount++;
            check(Action(-1, 3, 13.1f) == RailGateAction.Detour && NavMesh.RailLinks == 0,
                "real obstruction after opening invalidates even a cached crossing");
            door.DoorState = EDoorState.Shut;
            Physics.RailHits = new[]{leaf, jamb};
            Tick(14);
            check(NavMesh.RailLinks == 0, "a frame collider alongside the shut leaf still blocks");
            Physics.RailHits = new[]{otherDoor.Collider};
            Tick(15);
            check(NavMesh.RailLinks == 0, "an unrelated door is never discounted");
            Physics.RailHits = new Collider[12];
            Array.Fill(Physics.RailHits, leaf);
            Tick(16);
            check(NavMesh.RailLinks == 0, "inconclusive collision samples are not accepted");
            Physics.RailHits = new[]{leaf};
            door.DoorState = EDoorState.Locked;
            Tick(17);
            check(NavMesh.RailLinks == 0 && Action(1,-2,17) == RailGateAction.Detour, "locked gate keeps the detour");
#if SPT5
            // Pathing Fixes removes the lock first, then opens the still-shut leaf after three seconds.
            // ORBIT's own crossing is unavailable throughout that interval.
            var pending = new OldGasRailGate(new[] { door });
            float budget = 1;
            var through = new[] { Side(-.8f), Side(-3) };
            RailGateAction Step(float now) => pending.Approach(Side(1), through, 0, now, ref budget);
            try
            {
                Orbit.Helpers.PadlockBridge.Linked = true;
                door.DoorState = EDoorState.Shut;
                check(Step(1) == RailGateAction.Detour, "a through link alone cannot start a padlock wait");
                door.DoorState = EDoorState.Locked;
                Orbit.Helpers.PadlockBridge.Locked = true;
                check(Step(2) == RailGateAction.Walk, "the owner of the padlock still receives the approach");
                Orbit.Helpers.PadlockBridge.Locked = false;
                door.DoorState = EDoorState.Shut;
                bool waited = true;
                for (int tick = 1; tick <= 180; tick++) waited &= Step(2 + tick / 60f) == RailGateAction.Wait;
                check(waited, "three seconds of shut-door updates consume no movement retries");
                door.DoorState = EDoorState.Interacting;
                check(Step(5.2f) == RailGateAction.Wait, "no crossing while the opening animation runs");
                door.DoorState = EDoorState.Open;
                check(Step(5.4f) == RailGateAction.Walk, "a clear linked crossing resumes immediately");
                door.DoorState = EDoorState.Shut;
                check(Step(5.5f) == RailGateAction.Detour, "a reclosed gate cannot reuse the previous wait");
                door.DoorState = EDoorState.Locked;
                Orbit.Helpers.PadlockBridge.Locked = true;
                Step(6);
                door.DoorState = EDoorState.Shut;
                Orbit.Helpers.PadlockBridge.Locked = false;
                float travel = 6;
                check(pending.Approach(Side(3), through, 0, 6.1f, ref travel) == RailGateAction.Walk && travel < 2,
                    "a distant walker approaches while a long dormant step stops short of the gate");
                check(Step(10.49f) == RailGateAction.Wait && Step(10.51f) == RailGateAction.Detour,
                    "the padlock grace expires even when the owner never opens the door");
                door.DoorState = EDoorState.Locked;
                Orbit.Helpers.PadlockBridge.Locked = true;
                Step(11);
                door.DoorState = EDoorState.Shut;
                Orbit.Helpers.PadlockBridge.Locked = false;
                Orbit.Helpers.PadlockBridge.Linked = false;
                check(Step(11.1f) == RailGateAction.Detour, "a missing link immediately restores ordinary routing");
            }
            finally
            {
                Orbit.Helpers.PadlockBridge.Locked = Orbit.Helpers.PadlockBridge.Linked = false;
            }
#endif
            door.DoorState = EDoorState.Shut;
            door.Operatable = false;
            Tick(18);
            check(NavMesh.RailLinks == 0, "non-operable shut gate keeps the detour");
            door.Operatable = true;
            Physics.SegmentHit = null;
            Tick(19);
            check(NavMesh.RailLinks == 0, "missing ground is never bridged");
            Physics.SegmentHit = ground;
            rejectLink = true;
            Tick(20);
            check(NavMesh.RailLinks == 0, "a registered edge that still routes north is discarded");
            rejectLink = false;
            NavMesh.Connected = true;
            Tick(21);
            check(NavMesh.RailLinks == 0 && Action(1,-3,21) == RailGateAction.Open,
                "native connectivity still requires opening the shut door");
            NavMesh.Connected = false;
            Tick(22);
            check(NavMesh.RailLinks == 1, "carving a previously connected crossing adds the link");
            door.DoorState = EDoorState.Locked;
            check(Action(-1,3,22.1f) == RailGateAction.Detour && NavMesh.RailLinks == 0,
                "new lock invalidates a prepared route before the next refresh");
            var movement = new Orbit.Systems.MovementSystem { RailGate = gate };
            foreach (bool ghost in new[]{false,true})
            {
                var side = ghost ? 1f : -1f;
                var bot = new Orbit.Entities.Agent { IsDormant = ghost, Position = Side(side * 1.3f) };
                var destination = Side(-side * 5);
                bot.Movement.Path = new[]{destination};
                bot.Movement.Target = destination;
                door.DoorState = EDoorState.Shut;
                Time.time = ghost ? 40 : 30;
                Physics.RailHits = new[]{leaf};
                Tick(Time.time);
                int opens = door.Opens;
                check(movement.GateStep(bot, ref step) && door.Opens == opens + 1
                    && Vector3.Distance(bot.Position, Side(side * 1.3f)) < .01f,
                    "movement requests one door interaction and stops on approach, dormant=" + ghost);
                Physics.RailHits = Array.Empty<Collider>();
                Time.frameCount++;
                check(!movement.GateStep(bot, ref step) && bot.Movement.Target.Equals(destination),
                    "movement continues to the original objective once clear, dormant=" + ghost);
                door.DoorState = EDoorState.Locked;
                int previousOrders = movement.Orders;
                check(movement.GateStep(bot, ref step) && movement.Orders == previousOrders + 1
                    && movement.Destination.Equals(destination),
                    "cached path replans the same destination when locked, dormant=" + ghost);
            }
            check(movement.AwakeOpens == 1 && movement.DoorWatches == 1 && movement.GhostOpens == 1,
                "awake and ghost travel use their respective native door interaction paths");
            door.DoorState = EDoorState.Shut;
            Physics.RailHits = new[]{leaf};
            Physics.SegmentHit = (a,b) => new RaycastHit { point = a, normal = Vector3.up, collider = leaf };
            Tick(50);
            check(NavMesh.RailLinks == 0, "door trim alone is not a walkable floor");
            var floor = new Collider();
            bool multiHitQuery = false;
            Physics.SegmentHit = (a,b) =>
            {
                multiHitQuery = !multiHitQuery;
                if (multiHitQuery) return new RaycastHit { point = a, normal = Vector3.up, collider = leaf };
                var hit = ground(a,b).Value;
                hit.collider = floor;
                hit.distance = a.y - hit.point.y;
                return hit;
            };
            Tick(51);
            check(NavMesh.RailLinks == 1, "floor beneath moving door trim supports the planned crossing");
            gate.Remove(); gate.Remove();
            check(NavMesh.RailLinks == 0, "raid cleanup is idempotent");
        }
        finally
        {
            gate.Remove();
            NavMesh.Connected = true;
            NavMesh.Sampler = null;
            NavMesh.Route = null;
            Physics.SegmentHit = null;
            Physics.RailHits = Array.Empty<Collider>();
            Physics.SightQueries = 0;
            NavMesh.Queries = 0;
        }
    }
}

namespace UnityEngine
{
    public static partial class Physics
    {
        internal static Collider[] RailHits = Array.Empty<Collider>();
        private static bool CrossesLeaf(Vector3 start, Vector3 dir, float distance, float radius) =>
            start.x <= 285.435f + radius && start.x + dir.x * distance >= 285.435f - radius;
        public static bool CheckCapsule(Vector3 a, Vector3 b, float radius, int mask,
            QueryTriggerInteraction triggers) => CrossesLeaf(a, default, 0, radius) && RailHits.Length > 0;
        public static bool CapsuleCast(Vector3 a, Vector3 b, float radius, Vector3 dir, float distance, int mask,
            QueryTriggerInteraction triggers) => CrossesLeaf(a, dir, distance, radius) && RailHits.Length > 0;
        public static bool CapsuleCast(Vector3 a, Vector3 b, float radius, Vector3 dir, out RaycastHit hit, float distance,
            int mask, QueryTriggerInteraction triggers)
        {
            bool blocked = CapsuleCast(a, b, radius, dir, distance, mask, triggers);
            hit = blocked ? new RaycastHit { collider = RailHits[0] } : default;
            return blocked;
        }
        public static int OverlapCapsuleNonAlloc(Vector3 a, Vector3 b, float radius, Collider[] results, int mask,
            QueryTriggerInteraction triggers)
        {
            int count = CheckCapsule(a,b,radius,mask,triggers) ? Math.Min(RailHits.Length,results.Length) : 0;
            Array.Copy(RailHits, results, count);
            return count;
        }
        public static int CapsuleCastNonAlloc(Vector3 a, Vector3 b, float radius, Vector3 dir, RaycastHit[] results,
            float distance, int mask, QueryTriggerInteraction triggers)
        {
            int count = CapsuleCast(a,b,radius,dir,distance,mask,triggers) ? Math.Min(RailHits.Length,results.Length) : 0;
            for (int i = 0; i < count; i++) results[i] = new RaycastHit { collider = RailHits[i] };
            return count;
        }
    }
}

namespace UnityEngine.AI
{
    public struct NavMeshLinkData
    {
        public Vector3 startPosition, endPosition;
        public bool bidirectional;
        public int area, agentTypeID;
        public float width, costModifier;
    }
    public struct NavMeshLinkInstance
    {
        public bool valid;
        public void Remove() { NavMesh.RailLinks--; valid = false; }
    }
    public static partial class NavMesh
    {
        public static int RailLinks;
        public static NavMeshLinkData LastLink;
        public static NavMeshLinkInstance AddLink(NavMeshLinkData link)
        { LastLink = link; RailLinks++; return new() { valid = true }; }
    }
}
