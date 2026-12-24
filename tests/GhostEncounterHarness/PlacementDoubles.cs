namespace Orbit.Systems;
internal static class BotLandingGuard { internal static readonly System.Collections.Generic.HashSet<EFT.BotOwner> Unsafe = new(); internal static bool PrepareWake(EFT.BotOwner bot)=>!Unsafe.Contains(bot); }
internal readonly struct GhostWakePose { internal GhostWakePose(EFT.Player player) { } internal void SyncSteering(EFT.BotOwner bot) { } internal void RestoreIfMoved(string stage) { } }
