using System;
using UnityEngine;

namespace EFT
{
    // IL2CPP exposes Nullable<TimeSpan> as a wrapper with explicit HasValue and Value.
    public sealed class RaidDuration(TimeSpan value)
    {
        public bool HasValue => true;
        public TimeSpan Value => value;
#if !SPT5
        public double TotalSeconds => value.TotalSeconds;
#endif
        public static implicit operator RaidDuration(TimeSpan value) => new(value);
    }

    public sealed class GuardBones
    {
        public readonly Transform Head = new();
    }
}
