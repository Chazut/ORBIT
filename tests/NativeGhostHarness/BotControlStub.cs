namespace Orbit.Api;
public static class OrbitBotControl
{
    public static readonly HashSet<EFT.BotOwner> Excluded = new(ReferenceEqualityComparer.Instance);
    public static bool IsBotExcluded(EFT.BotOwner bot) => bot != null && Excluded.Contains(bot);
    public static readonly HashSet<EFT.BotOwner> SleepBlocked = new(ReferenceEqualityComparer.Instance);
    public static bool IsBotSleepBlocked(EFT.BotOwner bot) => IsBotExcluded(bot) || bot != null && SleepBlocked.Contains(bot);
}
