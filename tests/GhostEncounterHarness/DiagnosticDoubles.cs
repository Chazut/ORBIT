namespace Orbit.Helpers;
internal static class PerformanceJournal
{
    internal static void Event(string kind, string id) { }
}
internal static class DiagnosticCapture
{
    internal static void WakeDecision(string mode, string cause, string detail, string id, int count, float waited) { }
}
internal static class GhostWakeActivationDiagnostics
{
    internal static void Reset() { }
    internal static void Track(EFT.BotOwner bot) { }
    internal static void Forget(EFT.BotOwner bot) { }
}

internal static class SpawnDeathDiagnostics { internal static void Register(EFT.BotOwner bot,bool active=false){} }
