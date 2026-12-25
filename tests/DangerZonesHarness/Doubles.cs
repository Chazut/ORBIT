using System;
using UnityEngine;

namespace UnityEngine
{
    public readonly record struct Vector3(float x, float y, float z);
    public readonly record struct Bounds(Vector3 min, Vector3 size);
    public class Object
    {
        public static EFT.Interactive.BorderZone[] Zones;
        public static T[] FindObjectsOfType<T>() => (T[])(object)Zones;
    }

    public class GameObject { public bool activeInHierarchy = true; }
    public class BoxCollider
    {
        public readonly GameObject gameObject = new();
        public bool enabled = true;
        public bool FailRead;
        public Bounds bounds
        {
            get => FailRead ? throw new InvalidOperationException("Collider unavailable") : field;
            init;
        }
    }
}

namespace EFT.Interactive
{
    public class BorderZone
    {
        public string name => GetType().Name;
        public BoxCollider Collider;
        public bool Triggered = true;
        public bool IsInTriggerZone(Vector3 point) => Triggered;
    }
    public class SniperFiringZone : BorderZone { }
    public class Minefield : BorderZone { }
}

namespace Orbit.Navigation
{
    internal static class DirectionalMineSafety
    {
        internal static bool Blocked;
        internal static bool IsInside(Vector3 point) => Blocked;
        internal static void Refresh() { }
        internal static void Clear() => Blocked = false;
    }

    internal static class Log
    {
        internal static void Info(string message) { }
        internal static void Debug(string message) { }
    }
}
