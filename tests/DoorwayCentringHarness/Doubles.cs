using EFT.Interactive;
using UnityEngine;

namespace EFT.Interactive
{
    internal enum EDoorState { Shut, Open }
    internal class Door
    {
        public EDoorState DoorState = EDoorState.Open;
        public string Id = "Customs";
    }
}

namespace Orbit.Helpers
{
    internal static class PadlockBridge
    {
        public static bool TwoWay;
        public static bool HasTwoWayLink(Door door) => TwoWay;
    }
}

namespace Orbit.Navigation
{
    internal static class PhysicalWalk
    {
        public static bool Void;
        public static bool Ground(Vector3 seed, out Vector3 feet)
        {
            feet = new(seed.x, seed.z > -120.55f ? 1.14f : 1.44f, seed.z);
            return !Void;
        }
    }
}

namespace Orbit.Systems
{
    internal static class Log { public static void Info(string text) { } }
    internal sealed class NavMeshDoorLink
    {
        public Door Door = new();
        public Vector3 Open1 = new(227.01f, 3.91f, 128.35f), Open2 = new(227.01f, 3.91f, 129.43f);
        public Vector3 MidOpen => (Open1 + Open2) * .5f;
        public float BottomY;
        public int GetInstanceID() => 1;
    }

    internal static class DoorNavMesh
    {
        public static readonly List<NavMeshDoorLink> AllLinks = [new()];
        public static NavMeshDoorLink GetLink(Door door) => AllLinks.Find(link => link.Door == door);
    }
}

namespace UnityEngine
{
    public readonly record struct Vector2(float x, float y)
    {
        public static implicit operator Vector3(Vector2 a) => new(a.x, a.y, 0);
        public Vector2 normalized => throw new NotSupportedException();
        public static Vector2 operator +(Vector2 a, Vector2 b) => new(a.x+b.x, a.y+b.y);
        public static Vector2 operator -(Vector2 a, Vector2 b) => new(a.x-b.x, a.y-b.y);
        public static Vector2 operator *(Vector2 a, float n) => new(a.x*n, a.y*n);
    }

    public readonly record struct Vector3(float x, float y, float z)
    {
        public override string ToString() => $"({x}, {y}, {z})";
        public static Vector3 up => new(0, 1, 0);
        public float sqrMagnitude => Dot(this, this);
        public float magnitude => MathF.Sqrt(sqrMagnitude);
        public Vector3 normalized => magnitude < 1e-6f ? default : this / magnitude;
        public static Vector3 operator +(Vector3 a, Vector3 b) => new(a.x+b.x, a.y+b.y, a.z+b.z);
        public static Vector3 operator -(Vector3 a, Vector3 b) => new(a.x-b.x, a.y-b.y, a.z-b.z);
        public static Vector3 operator *(Vector3 a, float n) => new(a.x*n, a.y*n, a.z*n);
        public static Vector3 operator /(Vector3 a, float n) => a * (1f/n);
        public static Vector3 Lerp(Vector3 a, Vector3 b, float t) => a + (b-a) * Mathf.Clamp01(t);
        public static float Dot(Vector3 a, Vector3 b) => a.x*b.x + a.y*b.y + a.z*b.z;
        public static float Distance(Vector3 a, Vector3 b) => (a-b).magnitude;
        public static float Angle(Vector3 a, Vector3 b) => throw new NotSupportedException();
    }

    internal static class Mathf
    {
        public static float Min(float a, float b) => MathF.Min(a, b);
        public static float Max(float a, float b) => MathF.Max(a, b);
        public static float Abs(float x) => MathF.Abs(x);
        public static float Sqrt(float x) => MathF.Sqrt(x);
        public static float Clamp01(float x) => Math.Clamp(x, 0, 1);
        public static int Clamp(int x, int min, int max) => Math.Clamp(x, min, max);
        public static int CeilToInt(float x) => (int)MathF.Ceiling(x);
        public static float Lerp(float a, float b, float t) => a + (b-a) * Clamp01(t);
    }

    internal static class Time { public static float time => 1; }
    internal static class LayerMask { public static int NameToLayer(string name) => 1; }
    internal enum QueryTriggerInteraction { Ignore }
    internal static class Physics
    {
        public static bool Blocked, Leaf;
        public static bool CheckCapsule(Vector3 a, Vector3 b, float radius, int mask, QueryTriggerInteraction q)
        {
            if (a.x > 600f)
                return MathF.Abs(a.z + 120.94f) < .3f && (Blocked || MathF.Abs(a.x - 604.71f) + radius > .45f);
            // The lintel is clear at floor height but blocks probes based on the chest-height link.
            if (b.y + radius > 5.05f || a.y - radius < 2.85f) return true;
            if (Leaf && new Vector3(a.x - 227.92f, 0, a.z - 129.63f).magnitude < radius) return true;
            var link = Orbit.Systems.DoorNavMesh.AllLinks.Single();
            return MathF.Abs(a.x - link.Open1.x) < radius &&
                (Blocked || a.z - radius < link.Open1.z || a.z + radius > link.Open2.z);
        }

        public static bool CapsuleCast(Vector3 a, Vector3 b, float radius, Vector3 dir, float distance, int mask, QueryTriggerInteraction q)
        {
            for (float d = 0; d <= distance; d += .02f)
                if (CheckCapsule(a + dir*d, b + dir*d, radius, mask, q)) return true;
            return false;
        }
    }
}

namespace UnityEngine.AI
{
    internal struct NavMeshHit { public Vector3 position; public float distance; public bool hit; }
    internal class NavMeshPath { public Vector3[] corners { get; set; } }
    internal static class NavMesh
    {
        public const int AllAreas = -1;
        public static bool MissingStrip;
        public static bool SamplePosition(Vector3 p, out NavMeshHit hit, float radius, int areas)
        {
            hit = new() { position = new(p.x, 2.91f, p.z) };
            return MathF.Abs(p.y - 2.91f) <= radius && !(MissingStrip && p.z is > 129.7f and < 130.4f);
        }
    }
}
