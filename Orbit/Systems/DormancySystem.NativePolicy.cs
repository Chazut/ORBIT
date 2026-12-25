using System;
using System.Collections.Generic;
using EFT;
using Orbit.Brain;
using Orbit.Helpers;

namespace Orbit.Systems;

public partial class DormancySystem
{
    // Both the config and role names are stable for a raid. Skip classification
    // entirely with the default settings and resolve custom role names only once.
    private bool? _allTypesAllowed;
    private bool AllTypesAllowed => _allTypesAllowed ??= _cfg.AllowGhostByType?.ContainsValue(false) != true;
    private readonly Dictionary<WildSpawnType, bool> _rolePermissions = new();

    private bool AllowsGhost(BotOwner bot)
    {
        if (AllTypesAllowed) return true;
        var settings = bot?.Profile?.Info?.Settings;
        if (settings == null) return false;
        var role = settings.Role;
        // These roles can represent more than one type in the same raid.
        if (role.IsScav())
            return TypeAllowed(bot.Profile.WillBeAPlayerScav() ? "PlayerScav" : "Scav");
        if (role == WildSpawnType.pmcBot)
        {
            var spawn = bot.SpawnProfileData?.SpawnParams?.Id_spawn;
            if (spawn?.IndexOf("hunt", StringComparison.OrdinalIgnoreCase) >= 0
                && HuntFactionPolicy.Owner(spawn, OrbitBrainLayer.LegacyUntarHunts) is { } owner)
                return TypeAllowed(FactionKey(owner));
        }
        if (!_rolePermissions.TryGetValue(role, out var allowed))
            _rolePermissions[role] = allowed = TypeAllowed(GhostType(role));
        return allowed;
    }

    private bool TypeAllowed(string type) => !_cfg.AllowGhostByType.TryGetValue(type, out var allowed) || allowed;

    private static string FactionKey(string owner) => owner switch
    {
        "untar" => "UNTAR",
        "ruaf" or "remnant" => "RUAF",
        "blackDiv" => "BlackDivision",
        _ => owner,
    };

    private static string GhostType(WildSpawnType role)
    {
#if SPT5
        // The native squad leaders on SPT 5 can also match boss or follower rules.
        if (role.IsBlackDivision()) return "BlackDivision";
        if (role.IsRuaf()) return "RUAF";
#endif
        if (role.IsPMC()) return "PMC";
        if (role == WildSpawnType.marksman) return "SniperScav";
        if (role.IsGoon()) return "Goons";
        if (role.IsCultist() || role is WildSpawnType.sectactPriestEvent or WildSpawnType.sectantPredvestnik
            or WildSpawnType.sectantPrizrak or WildSpawnType.sectantOni) return "Cultist";
        if (role == WildSpawnType.pmcBot) return "Raider";
        if (role == WildSpawnType.exUsec) return "Rogue";
        if (role.IsBloodhound()) return "Bloodhound";
        if (role is WildSpawnType.bossBoarSniper or WildSpawnType.tagillaHelperAgro) return "Follower";
        if (BotTypeUtils.IsBoss(role) || role is WildSpawnType.bossTagillaAgro or WildSpawnType.bossKillaAgro
            or WildSpawnType.infectedTagilla or WildSpawnType.peacefullZryachiyEvent
            or WildSpawnType.ravangeZryachiyEvent) return "Boss";

        // A modded role can be a numeric value with no registered enum name.
        var name = role.ToString();
        if ((int)role is >= 1170 and <= 1173) return "UNTAR";
        if ((int)role is >= 848400 and <= 848406) return "RUAF";
        if ((int)role is >= 848420 and <= 848424 or 848426) return "BlackDivision";
        if ((int)role is >= 13700 and <= 13716) return "ISB";
        if ((int)role is 658400 or 658401 || name.Equals("bossRook", StringComparison.OrdinalIgnoreCase)
            || name.Equals("followerTombstone", StringComparison.OrdinalIgnoreCase)) return "ArmyOfTwo";
        if (HuntFactionPolicy.Owner(name, false) is { } owner) return FactionKey(owner);
        return name.StartsWith("follower", StringComparison.Ordinal) ? "Follower" : "Other";
    }

    private bool NativeGroupAllowed(List<BotOwner> group)
    {
        if (AllTypesAllowed) return true;
        foreach (var bot in group)
            if (!AllowsGhost(bot)) return false;
        return true;
    }

    // Policy and driver are independent: an AI using a non-ORBIT brain still participates.
    // Ordinary toggled-off native types remain untouched; standard types use the normal ring/floor.
    private static bool IsStandardDormantType(BotOwner bot)
    {
        var role = bot?.Profile?.Info?.Settings?.Role;
        return role.HasValue && (role.Value.IsPMC()
            || role.Value.IsScav() && bot.Profile.WillBeAPlayerScav());
    }

    private bool UsesNativeSleepPolicy(BotOwner bot) => IsStandardDormantType(bot) || IsDefaultDormant(bot);

    private bool IsNativeGhostEligible(BotOwner bot)
        => !Orbit.Api.OrbitBotControl.IsBotSleepBlocked(bot) && AllowsGhost(bot) && UsesNativeSleepPolicy(bot);

    private int NativeStandardCount(List<BotOwner> group)
    {
        var count = 0;
        foreach (var bot in group)
            if (!IsDefaultDormant(bot)) count++;
        return count;
    }

    private void CountNativeStandard(ref int total, ref int awake)
    {
        foreach (var group in _vanillaGroups.Values)
            foreach (var bot in group)
            {
                if (IsDefaultDormant(bot)) continue;
                total++;
                if (!_vanillaDormant.Contains(bot)) awake++;
            }
    }
}
