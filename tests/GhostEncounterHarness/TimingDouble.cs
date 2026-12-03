namespace Orbit.Helpers;
internal enum TransitionPhase { GhostScan, WakeQueue, SleepGroup, WakeGroup, SleepBody, WakeBody }
internal static class TransitionPerformance { internal readonly struct Scope:System.IDisposable { public void Dispose() {} } internal static Scope Measure(TransitionPhase phase)=>default; }
