using Orbit.Systems;
using UnityEngine;

namespace UnityEngine
{
    public struct Vector2(float x, float y)
    {
        public float x = x, y = y;
    }
    public struct Vector3(float x, float y, float z)
    {
        public float x = x, y = y, z = z;
        public float sqrMagnitude => x * x + y * y + z * z;
        public float magnitude => MathF.Sqrt(sqrMagnitude);
        public Vector3 normalized => magnitude > .00001f ? this * (1 / magnitude) : default;
        public void Normalize() { this = normalized; }
        public static Vector3 zero => default;
        public static Vector3 up => new(0, 1, 0);
        public static Vector3 forward => new(0, 0, 1);
        public static Vector3 operator +(Vector3 a, Vector3 b) => new(a.x + b.x, a.y + b.y, a.z + b.z);
        public static Vector3 operator -(Vector3 a, Vector3 b) => new(a.x - b.x, a.y - b.y, a.z - b.z);
        public static Vector3 operator *(Vector3 a, float b) => new(a.x * b, a.y * b, a.z * b);
        public static float Dot(Vector3 a, Vector3 b) => a.x * b.x + a.y * b.y + a.z * b.z;
        public static Vector3 Lerp(Vector3 a, Vector3 b, float t) => a + (b - a) * t;
    }
    public readonly struct Quaternion(System.Numerics.Quaternion raw)
    {
        public static Quaternion Euler(float x, float y, float z)
            => new(System.Numerics.Quaternion.CreateFromYawPitchRoll(y * MathF.PI / 180, x * MathF.PI / 180, z * MathF.PI / 180));
        public static Quaternion LookRotation(Vector3 direction) => Euler(0, MathF.Atan2(direction.x, direction.z) * 180 / MathF.PI, 0);
        public static Quaternion operator *(Quaternion a, Quaternion b) => new(a.value * b.value);
        private System.Numerics.Quaternion value => valueField;
        private readonly System.Numerics.Quaternion valueField = raw;
        public static Vector3 operator *(Quaternion q, Vector3 v)
        {
            var r = System.Numerics.Vector3.Transform(new(v.x, v.y, v.z), q.value);
            return new(r.X, r.Y, r.Z);
        }
        public static Vector2 operator *(Quaternion q, Vector2 v)
        {
            var r = System.Numerics.Vector3.Transform(new(v.x, v.y, 0), q.value);
            return new(r.X, r.Y);
        }
    }
    public static class Mathf
    {
        public static float Abs(float v) => MathF.Abs(v);
        public static float Sin(float v) => MathF.Sin(v);
        public static float Sqrt(float v) => MathF.Sqrt(v);
        public static float Min(float a, float b) => MathF.Min(a, b);
        public static int CeilToInt(float v) => (int)MathF.Ceiling(v);
        public static int Clamp(int value, int min, int max) => Math.Clamp(value, min, max);
        public static float Clamp01(float v) => Math.Clamp(v, 0, 1);
    }
    public static class Random { public static float Range(float a, float b) => (a + b) * .5f; }
    public static class Time { public static float time; public static int frameCount; }
    public enum QueryTriggerInteraction { Ignore }
    public struct RaycastHit { }
    public static class Physics
    {
        public static bool Obstacle;
        public static int Calls;
        public static bool SphereCast(Vector3 p, float r, Vector3 d, out RaycastHit hit, float distance, int mask, QueryTriggerInteraction q)
        { Calls++; hit = default; return Obstacle; }
    }
}
namespace UnityEngine.AI
{
    public struct NavMeshHit { public Vector3 position; public float distance; public bool hit; }
    public class NavMeshPath { public Vector3[] corners; }
    public static class NavMesh
    {
        public const int AllAreas = -1;
        public static int Samples, Rays;
        public static float Width = 99, Floor;
        public static bool Disconnected, Missing;
#if !SPT5
        public static bool Raycast(Vector3 from, Vector3 to, out NavMeshHit hit, int area)
        {
            Rays++;
            bool blocked = Missing || Disconnected || MathF.Abs(to.x) > Width;
            hit = new() { position = blocked ? from : to, hit = blocked };
            return blocked;
        }
#endif
        public static bool SamplePosition(Vector3 p, out NavMeshHit hit, float distance, int area)
        {
            // Count lane candidates separately from the port's bounded ray march.
            bool rayStep = distance == 1f;
            if (rayStep) Rays++; else Samples++;
            hit = new() { position = p + Vector3.up * Floor };
            return !Missing && (!rayStep || (!Disconnected && MathF.Abs(p.x) <= Width));
        }
    }
}
public static class LayersMaskController { public const int HighPolyWithTerrainMask = 1, DoorLayer = 4; }
namespace Orbit.Tasks.Actions { public class GotoObjectiveAction { } public class GuardAction { } }
namespace Orbit.Entities
{
    public enum ObjectiveStatus { Moving, Looting, Extracting }
    public class Objective { public ObjectiveStatus Status; }
    public enum MovementStatus { Moving, Stopped, Failed }
    public enum LookType { Position, Direction }
    public class Look { public Vector3? Target; public LookType Type; }
    public class Travel { public bool Paused; }
    public class Movement
    {
        internal readonly BodySpacing Spacing = new();
        internal readonly SquadTravelMotion SquadTravel = new();
        public Vector3[] Path = [new(0, 0, 0), new(0, 0, 100)];
        public Vector3 Target = new(0, 0, 100);
        public bool HasPath => Path?.Length > 0;
        public MovementStatus Status;
        public int CurrentCorner = 1, PathRevision;
        public bool Prone;
        public Travel Travel;
        public float DoorInteractHoldUntil = -1;
    }
    public class Squad { public int Id = 4; public List<Agent> Members = new(); public int Size => Members.Count; }
    public class Memory { public bool IsUnderFire; public object GoalEnemy; }
    public class Medicine { public bool Using; }
    public class DoorOpener { public bool Interacting; }
    public class AiData { public int EnvironmentId; }
    public class Profile { public string Id = "test-profile"; }
    public class Steering
    {
        public int Calls;
        public Vector3 Direction;
        public void LookToDirection(Vector3 direction, float speed) { Direction = direction; Calls++; }
        public void LookToPoint(Vector3 point, float speed) { Direction = point; Calls++; }
    }
    public class Bot
    {
        public Memory Memory = new(); public Medicine Medecine = new(); public DoorOpener DoorOpener = new();
        public AiData AIData = new(); public Profile Profile = new(); public Steering Steering = new();
    }
    public class Physical { public bool Sprinting; }
    public class Player { public Vector3 Velocity; public Physical Physical = new(); }
    public class Assignment { public object Task = new Orbit.Tasks.Actions.GotoObjectiveAction(); }
    public class Agent
    {
        public int Id; public bool IsActive = true, IsDormant, SoloExtractRequested, SoloExtractIsEmergency;
        public float PostCombatHoldUntil;
        public Movement Movement = new(); public Look Look = new(); public Squad Squad;
        public Vector3 Position = new(0, 0, 20); public Bot Bot = new(); public Player Player = new();
        public Assignment TaskAssignment = new();
        public Objective Objective = new();
    }
}
namespace Orbit.Helpers
{
    public static class PathHelper
    {
        public static Vector3 CalcForwardPoint(Vector3[] path, Vector3 position, int corner, float distance) => path[corner];
    }
    public static class PerformanceJournal
    {
        public static bool Enabled; public static int Events;
        public static void Event(string kind, string profile, string detail, int squad) { Events++; }
    }
}
namespace Orbit
{
    public static class Log { public static bool InfoEnabled; public static int Lines; public static void Info(string line) { Lines++; } }
}

namespace Orbit.Helpers
{
    internal enum TransitionPhase { LookSteering }
    internal static class TransitionPerformance
    {
        internal static IDisposable Measure(TransitionPhase phase) => null;
    }
}
