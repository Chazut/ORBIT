using EFT;
using Orbit.Server.Config;
namespace Orbit.Systems;
internal class SniperTypePolicy {
 public GhostModeConfig _cfg=new();
 public bool Eligible(BotOwner b)=>IsDefaultDormant(b);
    private bool IsDefaultDormant(BotOwner bot)
    {
        var role = bot?.Profile?.Info?.Settings?.Role;
        if (!role.HasValue) return false;
        var r = role.Value;
        if (r.IsPMC()) return false;
        if (r == WildSpawnType.marksman) return _cfg.DormantScavs;
        if (r.IsScav())
            return bot.Profile != null && !bot.Profile.WillBeAPlayerScav() && _cfg.DormantScavs;
        if (r.IsGoon()) return _cfg.DormantGoons;
        if (r.IsCultist()) return _cfg.DormantCultists;
        if (r.IsRaider()) return _cfg.DormantRaiders;
        if (r.IsBloodhound()) return _cfg.DormantBloodhounds;
        if (BotTypeUtils.IsBoss(r) || r.ToString().StartsWith("follower")) return _cfg.DormantBosses;
        return _cfg.DormantOthers; // modded factions and anything unrecognised
    }
}
internal static class BotTypeUtils {
    public static bool IsPMC(this WildSpawnType wildSpawnType)
        => wildSpawnType is WildSpawnType.pmcBEAR or WildSpawnType.pmcUSEC;
    public static bool IsScav(this WildSpawnType wildSpawnType)
        => wildSpawnType is WildSpawnType.assault or WildSpawnType.assaultGroup;
    public static bool IsGoon(this WildSpawnType wildSpawnType)
        => wildSpawnType is WildSpawnType.bossKnight
            or WildSpawnType.followerBigPipe
            or WildSpawnType.followerBirdEye;
    public static bool IsCultist(this WildSpawnType wildSpawnType)
        => wildSpawnType is WildSpawnType.sectantPriest
            or WildSpawnType.sectantWarrior
            or WildSpawnType.cursedAssault;
    public static bool IsRaider(this WildSpawnType wildSpawnType)
        => wildSpawnType is WildSpawnType.pmcBot or WildSpawnType.exUsec;
    public static bool IsBloodhound(this WildSpawnType wildSpawnType)
        => wildSpawnType is WildSpawnType.arenaFighter
            or WildSpawnType.arenaFighterEvent
            or WildSpawnType.crazyAssaultEvent;
    public static bool IsBoss(WildSpawnType wildSpawnType)
    {
        switch (wildSpawnType)
        {
            case WildSpawnType.bossBully:
            case WildSpawnType.bossGluhar:
            case WildSpawnType.bossKilla:
            case WildSpawnType.bossKnight:
            case WildSpawnType.bossKojaniy:
            case WildSpawnType.bossSanitar:
            case WildSpawnType.bossTagilla:
            case WildSpawnType.bossTest:
            case WildSpawnType.bossZryachiy:
            case WildSpawnType.bossBoar:
            case WildSpawnType.bossKolontay:
            case WildSpawnType.bossPartisan:
                return true;
            default:
                return false;
        }
    }
    public static bool WillBeAPlayerScav(this Profile profile)
    {
        // Legacy player-scav creation path: nickname contains " (".
        if (profile.Info.Nickname.Contains(" ("))
            return true;

        // SPT player-scav: assault role + non-empty main-profile nickname.
        return profile.Info.Settings.Role == WildSpawnType.assault
            && !string.IsNullOrEmpty(profile.Info.MainProfileNickname);
    }
}
