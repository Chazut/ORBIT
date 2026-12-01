using System;
using Orbit.Navigation;
using UnityEngine;
using UnityEngine.AI;

internal static class OldGasRailGateTests
{
    internal static void Run(Action<bool,string> check)
    {
        var gate = new OldGasRailGate();
        NavMesh.Connected = false;
        NavMesh.Sampler = (point, _) => point;
        NavMesh.Route = (a,b,path) =>
        {
            path.status = NavMeshPathStatus.PathComplete;
            path.corners = NavMesh.RailLinks == 1 ? new[]{a,b} : new[]{a,new Vector3(314,3.8f,-47),b};
            return true;
        };
        Physics.SegmentHit = (a, b) => new RaycastHit { point = new(a.x, 3.65f, a.z), normal = Vector3.up };
        void Tick(int time) { Time.frameCount++; gate.Update(time); }
        Tick(0);
        var link = NavMesh.LastLink;
        var west = link.startPosition;
        var east = link.endPosition;
        check(NavMesh.RailLinks == 1 && link.bidirectional && west.x == 283 && east.x == 287, "point A links both banks of the rail gate");
        check(!gate.NeedsDetour(west, new[]{east}, 0) && !gate.NeedsDetour(east, new[]{west}, 0), "open passage in both directions");
        Physics.RailObstructed = true;
        Time.frameCount++;
        check(gate.NeedsDetour(west, new[]{east}, 0) && NavMesh.RailLinks == 0, "closure cancels a cached crossing before the next refresh");
        check(gate.NeedsDetour(east, new[]{west}, 0), "reverse cached path also abandoned");
        check(!gate.NeedsDetour(west, new[]{west + Vector3.up}, 0), "same-side objective unaffected");
        Tick(2);
        check(NavMesh.RailLinks == 0, "closed gate keeps original route");
        Physics.RailObstructed = false;
        Physics.SegmentHit = null;
        Tick(3);
        check(NavMesh.RailLinks == 0, "missing ground never bridged");
        Physics.SegmentHit = (a,b) => new RaycastHit { point = new(a.x, 3.65f, a.z), normal = Vector3.up };
        Tick(4);
        check(NavMesh.RailLinks == 1, "reopened gate reconnects");
        Tick(5);
        check(NavMesh.RailLinks == 1, "one active link");
        gate.Remove(); gate.Remove();
        check(NavMesh.RailLinks == 0, "raid cleanup is idempotent");
        NavMesh.Route = (a,b,path) =>
        {
            path.status = NavMeshPathStatus.PathComplete;
            path.corners = new[]{a,new Vector3(314,3.8f,-47),b};
            return true;
        };
        Tick(6);
        check(NavMesh.RailLinks == 0, "a registered edge that still routes north is discarded");
        NavMesh.Connected = true;
        Tick(7);
        check(NavMesh.RailLinks == 0, "no link for an already joined native mesh");
        NavMesh.Sampler = null;
        NavMesh.Route = null;
        Physics.SegmentHit = null;
        Physics.SightQueries = 0;
        NavMesh.Queries = 0;
    }
}

namespace UnityEngine
{
    public static partial class Physics
    {
        public static bool RailObstructed;
        public static bool CheckCapsule(Vector3 a, Vector3 b, float radius, int mask, QueryTriggerInteraction triggers) => false;
        public static bool CapsuleCast(Vector3 a, Vector3 b, float radius, Vector3 dir, float distance, int mask,
            QueryTriggerInteraction triggers) => RailObstructed && a.x < 285f && a.x + dir.x * distance >= 285f;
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
