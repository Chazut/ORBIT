using System;
using EFT;

namespace Orbit.Helpers;

// ╔══════════════════════════════════════════════════════════════════╗
// ║ Bot-type classification used by the inventory/loot subsystem and  ║
// ║ by the waypoint dispatch to gate features per faction. Three      ║
// ║ flag enums share the same bit layout so a plain cast is enough    ║
// ║ to route a restricted-UI enum back through the full BotType       ║
// ║ resolver.                                                         ║
// ╚══════════════════════════════════════════════════════════════════╝

/// <summary>
/// Full bot-type bitmask used internally by the gating predicates. Not directly surfaced in F12; the
/// user-facing toggles use the restricted
/// <see cref="LootingFaction"/> and <see cref="ExtractFaction"/> subsets.
/// </summary>
[Flags]
public enum BotType
{
    Scav = 1,
    Pmc = 2,
    PlayerScav = 4,
    Raider = 8,
    Cultist = 16,
    Boss = 32,
    Follower = 64,
    Bloodhound = 128,
    // Goons (Knight + Big Pipe + Bird Eye) as a unit — all three brains go through the same inventory
    // pipeline, splitting across Boss + Follower in the F12 mask would be confusing.
    Goon = 256,
#if SPT5
    // SPT 5.0 (game 1.3.5): the game's own Black Division (blackDivision, pmcBotBlackDiv) and RUAF (vsRF, vsRFFight).
    BlackDivision = 512,
    Ruaf = 1024,
#endif

    None = 0,
#if SPT5
    All = Scav | Pmc | PlayerScav | Raider | Cultist | Boss | Follower | Bloodhound | Goon | BlackDivision | Ruaf,
#else
    All = Scav | Pmc | PlayerScav | Raider | Cultist | Boss | Follower | Bloodhound | Goon,
#endif
}

/// <summary>
/// Restricted subset surfaced in "Enable corpse / container / loose item looting" F12 toggles. Same bit
/// positions as <see cref="BotType"/> so a plain cast forwards into the full resolver, but the dropdown only
/// shows the factions actually modified AND likely to loot.
/// </summary>
[Flags]
public enum LootingFaction
{
    None = 0,
    Scav = 1,
    Pmc = 2,
    PlayerScav = 4,
    Goon = 256,
#if SPT5
    BlackDivision = 512,
    Ruaf = 1024,
    All = Scav | Pmc | PlayerScav | Goon | BlackDivision | Ruaf,
#else
    All = Scav | Pmc | PlayerScav | Goon,
#endif
}

/// <summary>
/// Restricted subset surfaced in the "Extract allowed for" F12 toggle. Only PMC and PlayerScav can route to
/// an exfil.
/// </summary>
[Flags]
public enum ExtractFaction
{
    None = 0,
    Pmc = 2,
    PlayerScav = 4,
    All = Pmc | PlayerScav,
}

public static class BotTypeUtils
{
    // ── BotType flag accessors ──────────────────────────────────────
    public static bool HasScav(this BotType botType) => (botType & BotType.Scav) != 0;
    public static bool HasPmc(this BotType botType) => (botType & BotType.Pmc) != 0;
    public static bool HasPlayerScav(this BotType botType) => (botType & BotType.PlayerScav) != 0;
    public static bool HasRaider(this BotType botType) => (botType & BotType.Raider) != 0;
    public static bool HasCultist(this BotType botType) => (botType & BotType.Cultist) != 0;
    public static bool HasBoss(this BotType botType) => (botType & BotType.Boss) != 0;
    public static bool HasFollower(this BotType botType) => (botType & BotType.Follower) != 0;
    public static bool HasBloodhound(this BotType botType) => (botType & BotType.Bloodhound) != 0;
    public static bool HasGoon(this BotType botType) => (botType & BotType.Goon) != 0;
#if SPT5
    public static bool HasBlackDivision(this BotType botType) => (botType & BotType.BlackDivision) != 0;
    public static bool HasRuaf(this BotType botType) => (botType & BotType.Ruaf) != 0;
#endif

    // ── Restricted-enum dispatch ────────────────────────────────────
    // Same bit layout as BotType, so a plain cast forwards to the per-WildSpawnType resolver.
    public static bool IsBotEnabled(this LootingFaction enabledTypes, WildSpawnType botType)
        => ((BotType)enabledTypes).IsBotEnabled(botType);

    public static bool IsBotEnabled(this ExtractFaction enabledTypes, WildSpawnType botType)
        => ((BotType)enabledTypes).IsBotEnabled(botType);

    public static bool IsBotEnabled(this BotType enabledTypes, WildSpawnType botType)
    {
        if (botType.IsPMC())
            return enabledTypes.HasPmc();

        // Goons route to their own flag (Knight is also a Boss in BSG's taxonomy but we treat the trio as a
        // single faction).
        if (botType.IsGoon())
            return enabledTypes.HasGoon();
#if SPT5

        if (botType.IsBlackDivision())
            return enabledTypes.HasBlackDivision();

        if (botType.IsRuaf())
            return enabledTypes.HasRuaf();
#endif

        if (IsBoss(botType))
            return enabledTypes.HasBoss();

        switch (botType)
        {
            case WildSpawnType.assault:
            case WildSpawnType.assaultGroup:
                return enabledTypes.HasScav();
            case WildSpawnType.followerBully:
            case WildSpawnType.followerGluharAssault:
            case WildSpawnType.followerGluharScout:
            case WildSpawnType.followerGluharSecurity:
            case WildSpawnType.followerGluharSnipe:
            case WildSpawnType.followerKojaniy:
            case WildSpawnType.followerSanitar:
            case WildSpawnType.followerTagilla:
            case WildSpawnType.followerTest:
            case WildSpawnType.followerZryachiy:
            case WildSpawnType.followerKolontayAssault:
            case WildSpawnType.followerKolontaySecurity:
            case WildSpawnType.bossBoarSniper:
            case WildSpawnType.followerBoarClose1:
            case WildSpawnType.followerBoarClose2:
            case WildSpawnType.followerBoar:
                return enabledTypes.HasFollower();
            case WildSpawnType.exUsec:
            case WildSpawnType.pmcBot:
                return enabledTypes.HasRaider();
            case WildSpawnType.sectantPriest:
            case WildSpawnType.sectantWarrior:
            case WildSpawnType.cursedAssault:
                return enabledTypes.HasCultist();
            case WildSpawnType.arenaFighter:
            case WildSpawnType.arenaFighterEvent:
            case WildSpawnType.crazyAssaultEvent:
                return enabledTypes.HasBloodhound();
            default:
                return false;
        }
    }

    public static bool IsPMC(this WildSpawnType wildSpawnType)
        => wildSpawnType is WildSpawnType.pmcBEAR or WildSpawnType.pmcUSEC;

#if SPT5
    /// <summary>
    /// SPT 5.0 [2026-12-08]: on the scav side. PMC bots report Side Savage on 5.0 (porting guide), so a Savage
    /// profile whose role is pmcUSEC/pmcBEAR is a PMC. Every 4.1 Side check needs this.
    /// </summary>
    public static bool IsScavSide(Profile profile)
    {
        if (profile == null || profile.Side != EPlayerSide.Savage) return false;
        var role = profile.Info?.Settings?.Role;
        return !(role.HasValue && role.Value.IsPMC());
    }

    /// <summary>SPT 5.0 [2026-12-08]: an AI scav: scav side, not a PMC (see <see cref="IsScavSide"/>), not a player scav.</summary>
    public static bool IsBotScav(Profile profile) => IsScavSide(profile) && !profile.WillBeAPlayerScav();

#endif
    public static bool IsScav(this WildSpawnType wildSpawnType)
        => wildSpawnType is WildSpawnType.assault or WildSpawnType.assaultGroup;

    /// <summary>
    /// The Goons trio: Knight (boss) + Big Pipe + Bird Eye (followers). Treated as a unit by dispatcher rules
    /// — same roaming behaviour, same local-pin opt-in.
    /// </summary>
#if SPT5
    /// <summary>SPT 5.0: the game's own Black Division (stock spawns on Terminal, Icebreaker and
    /// the Labs variant, spawn mods put them anywhere). Same grouping as SAIN: bossBullyBlackDiv is not Reshala but a
    /// Black Division squad leader (BD callsigns and voices) with 2-4 followerBullyBlackDiv. Wedge is a boss of his own
    /// and stays with the bosses.</summary>
    public static bool IsBlackDivision(this WildSpawnType wildSpawnType)
        => wildSpawnType is WildSpawnType.blackDivision
            or WildSpawnType.pmcBotBlackDiv
            or WildSpawnType.pmcBotBlackDivSeason
            or WildSpawnType.bossBullyBlackDiv
            or WildSpawnType.followerBullyBlackDiv;

    /// <summary>SPT 5.0: the game's own RUAF soldiers. Their sniper (vsRFSniper) runs the sniper brain ORBIT never
    /// joins, so it keeps its post like a scav sniper; it is listed here for its Ghost settings.</summary>
    public static bool IsRuaf(this WildSpawnType wildSpawnType)
        => wildSpawnType is WildSpawnType.vsRF
            or WildSpawnType.vsRFFight
            or WildSpawnType.vsRFSniper;

#endif
    public static bool IsGoon(this WildSpawnType wildSpawnType)
        => wildSpawnType is WildSpawnType.bossKnight
            or WildSpawnType.followerBigPipe
            or WildSpawnType.followerBirdEye;

    /// <summary>
    /// Cultists: the night-only sectant trio (Priest + Warriors) plus the "cursed" scav variant that follows
    /// their behaviour.
    /// </summary>
    public static bool IsCultist(this WildSpawnType wildSpawnType)
        => wildSpawnType is WildSpawnType.sectantPriest
            or WildSpawnType.sectantWarrior
            or WildSpawnType.cursedAssault;

    /// <summary>
    /// Raiders (pmcBot — Reserve / Labs) and Rogues (exUsec — Lighthouse). Grouped together, mirroring
    /// the HasRaider flag mapping above.
    /// </summary>
    public static bool IsRaider(this WildSpawnType wildSpawnType)
        => wildSpawnType is WildSpawnType.pmcBot or WildSpawnType.exUsec;

    /// <summary>Bloodhounds (arena-event spawns), driven like the Goons with the same Roaming / Vanilla toggles.</summary>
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

    /// <summary>
    /// True when this profile will be controlled by a human player as a PlayerScav. Shares
    /// WildSpawnType.assault with bot scavs but needs distinct dispatch — PlayerScavs follow main objectives
    /// like PMCs, not the home-pinning bot-scav pattern.
    /// </summary>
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
