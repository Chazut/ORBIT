using EFT;
using Orbit.Brain;
using Orbit.Entities;
using Orbit.Systems;
using UnityEngine;

internal static class GhostTypeTests
{
    private static BotOwner Bot(WildSpawnType role, float x)
    {
        var bot = new BotOwner { GetPlayer = new() { Position = new(x, 0, 0) } };
        bot.Profile.Info.Settings.Role = role;
        return bot;
    }

    internal static void Run(Action<bool, string> check)
    {
        Time.time = 1000;
        var defaults = new DormancySystem()._cfg.AllowGhostByType;
        check(defaults.Values.All(allow => allow), "existing presets allow all types by default");

        void Type(string key, WildSpawnType role, string spawn = null)
        {
            check(defaults.ContainsKey(key), "permission exists for " + key);
            foreach (var allowed in new[] { true, false })
            {
                var sys = new DormancySystem();
                // Invert every other permission to catch overlapping role families.
                foreach (var type in defaults.Keys) sys._cfg.AllowGhostByType[type] = (type == key) == allowed;
                var bot = Bot(role, 400);
                if (key == "PlayerScav") bot.Profile.Info.MainProfileNickname = "player";
                if (spawn != null) bot.SpawnProfileData = new() { SpawnParams = new() { Id_spawn = spawn } };
                var squad = new Squad { Members = new() { new Agent { Bot = bot } } };
                var scenario = $"{key} {role} {spawn} enabled={allowed}";
                check(sys.Eligible(squad) == allowed, "managed admission: " + scenario);
                check(sys.NativeEligible(bot) == allowed, "native admission: " + scenario);
            }
        }

#if SPT5
        foreach (var role in new[] { WildSpawnType.vsRF, WildSpawnType.vsRFFight, WildSpawnType.vsRFSniper })
            Type("RUAF", role);
        foreach (var role in new[] { WildSpawnType.blackDivision, WildSpawnType.pmcBotBlackDiv, WildSpawnType.pmcBotBlackDivSeason,
                 WildSpawnType.bossBullyBlackDiv, WildSpawnType.followerBullyBlackDiv })
            Type("BlackDivision", role);
#endif
        Type("PMC", WildSpawnType.pmcBEAR);
        Type("PMC", WildSpawnType.pmcUSEC);
        Type("PlayerScav", WildSpawnType.assault);
        Type("Scav", WildSpawnType.assault);
        Type("SniperScav", WildSpawnType.marksman);
        Type("Goons", WildSpawnType.bossKnight);
        Type("Goons", WildSpawnType.followerBigPipe);
        Type("Goons", WildSpawnType.followerBirdEye);
        Type("Boss", WildSpawnType.bossKilla);
        Type("Boss", WildSpawnType.bossKillaAgro);
        Type("Follower", WildSpawnType.followerBully);
        Type("Follower", WildSpawnType.bossBoarSniper);
        Type("Cultist", WildSpawnType.sectantPriest);
        Type("Cultist", WildSpawnType.sectantOni);
        Type("Raider", WildSpawnType.pmcBot);
        Type("Rogue", WildSpawnType.exUsec);
        Type("Bloodhound", WildSpawnType.arenaFighter);
        Type("UNTAR", WildSpawnType.untarSoldier);
        Type("UNTAR", WildSpawnType.pmcBot, "untar-hunt");
        Type("RUAF", WildSpawnType.ruafSoldier);
        Type("RUAF", WildSpawnType.remnantSoldier);
        Type("BlackDivision", WildSpawnType.blackDivSoldier);
        Type("ISB", WildSpawnType.ISBSpecialForces);
        Type("Combine", WildSpawnType.CombineSoldier);
        Type("ArmyOfTwo", WildSpawnType.bossRook);
        Type("ArmyOfTwo", WildSpawnType.followerTombstone);
        Type("Other", WildSpawnType.customFaction);

        // Some modded roles have no enum name when the bot is registered.
        Type("UNTAR", (WildSpawnType)1170);
        Type("RUAF", (WildSpawnType)848406);
        Type("BlackDivision", (WildSpawnType)848426);
        Type("ISB", (WildSpawnType)13700);
        Type("ArmyOfTwo", (WildSpawnType)658400);
        SharedRoles(check);

        var observers = new DormancySystem();
        observers._cfg.GhostAwakeBehavior = "wake_ghost";
        observers._cfg.DormantScavs = false;
        observers._fightsMode = DormancySystem.GhostFightsMode.Real;
        var lookout = Bot(WildSpawnType.assault, 400);
        observers.AddNative(lookout);
        observers.Collect();
        check(observers._nativeObservers.SequenceEqual([lookout]) && observers._vanillaGroups.Count == 0,
            "always-awake native bots participate in detection outside the sleep roster");
        observers._fightsMode = DormancySystem.GhostFightsMode.Simulated;
        observers.Collect();
        check(observers._nativeObservers.Count == 0, "simulated encounters do not collect awake observers");

        foreach (var wakeFirst in new[] { false, true })
        {
            foreach (var allowed in new[] { false, true })
            {
                var sys = new DormancySystem();
                sys._cfg.DormantGoons = false;
                sys._cfg.AllowGhostByType["Goons"] = allowed;
                var squad = new Squad();
                var knight = new Agent { Bot = Bot(WildSpawnType.bossKnight, 240), Squad = squad };
                squad.Members.Add(knight);
                sys.Add(knight);
                var native = Bot(WildSpawnType.followerBirdEye, 700);
                sys.AddNative(native);
                sys.Run(squad.Members, new() { squad }, wakeFirst);
                check(!knight.IsDormant, "disabling default dormancy keeps the standard managed ring");
                knight.Player.Position = new(400, 0, 0);
                sys.Run(squad.Members, new() { squad }, wakeFirst);
                check(knight.IsDormant == allowed && sys._botRoster.GetAgent(knight.Bot) == knight,
                    "the permission controls sleep beyond the standard ring without changing ownership");
                check(!sys._vanillaDormant.Contains(native), "permission alone cannot enable legacy-disabled native Goons");
            }

            foreach (var nativeMovement in new[] { false, true })
            foreach (var lateJoin in new[] { false, true })
                MixedSquads(check, wakeFirst, nativeMovement, lateJoin);

            var encounter = new DormancySystem();
            encounter._cfg.AllowGhostByType["Scav"] = false;
            var sleeper = new Agent { Bot = Bot(WildSpawnType.pmcUSEC, 400), IsDormant = true };
            sleeper.Squad = new Squad { Members = new() { sleeper } };
            var scav = Bot(WildSpawnType.assault, 415);
            encounter.Add(sleeper);
            encounter.AddNative(scav);
            encounter.Run(new() { sleeper }, new() { sleeper.Squad }, wakeFirst);
            check(!sleeper.IsDormant && scav.gameObject.activeSelf && !encounter._vanillaDormant.Contains(scav),
                "an opted-out neighbour wakes an existing Ghost in either encounter mode");
        }
    }

    private static void SharedRoles(Action<bool, string> check)
    {
        var sys = new DormancySystem();
        sys._cfg.AllowGhostByType = new() { ["Scav"] = false, ["UNTAR"] = false };
        var scav = Bot(WildSpawnType.assault, 400);
        var playerScav = Bot(WildSpawnType.assault, 400);
        playerScav.Profile.Info.MainProfileNickname = "player";
        check(!sys.NativeEligible(scav) && sys.NativeEligible(playerScav),
            "same assault role keeps separate Scav and PlayerScav permissions in one raid");

        var raider = Bot(WildSpawnType.pmcBot, 400);
        var hunter = Bot(WildSpawnType.pmcBot, 400);
        hunter.SpawnProfileData = new() { SpawnParams = new() { Id_spawn = "untar-hunt" } };
        check(sys.NativeEligible(raider) && !sys.NativeEligible(hunter) && sys.NativeEligible(raider),
            "caching an ordinary Raider cannot override the hunt faction or vice versa");
        hunter.SpawnProfileData.SpawnParams.Id_spawn = "hunt";
        check(sys.NativeEligible(hunter), "an unowned hunt retains the Raider permission");
        OrbitBrainLayer.LegacyUntarHunts = true;
        try
        {
            var legacy = new DormancySystem();
            legacy._cfg.AllowGhostByType["UNTAR"] = false;
            check(!legacy.NativeEligible(hunter), "legacy UNTAR hunt is recognized when enabled");
        }
        finally { OrbitBrainLayer.LegacyUntarHunts = false; }
    }

    private static void MixedSquads(Action<bool, string> check, bool wakeFirst, bool nativeMovement, bool lateJoin)
    {
        var sys = new DormancySystem();
        sys._cfg.AllowGhostByType["Goons"] = false;
        sys._cfg.NativeGhostMovement = nativeMovement;
        var squad = new Squad();
        var leader = new Agent { Bot = Bot(WildSpawnType.pmcBEAR, 400), Squad = squad };
        var native = Bot(WildSpawnType.pmcUSEC, 800);
        var group = new Group();
        native.BotsGroup = group;
        group.Members.Add(native);
        squad.Members.Add(leader);
        sys.Add(leader);
        sys.AddNative(native);
        void Poll() => sys.Run(squad.Members, new() { squad }, wakeFirst);
        if (lateJoin)
        {
            Poll();
            check(leader.IsDormant && sys._vanillaDormant.Contains(native), "both leaders sleep before recruitment");
        }

        // Outside proximity range so only membership can protect the leaders.
        var knight = new Agent { Bot = Bot(WildSpawnType.bossKnight, 500), Squad = squad };
        var pipe = Bot(WildSpawnType.followerBigPipe, 900);
        pipe.BotsGroup = group;
        group.Members.Add(pipe);
        squad.Members.Add(knight);
        sys.Add(knight);
        sys.AddNative(pipe);
        Poll();
        check(!leader.IsDormant && !knight.IsDormant && !sys.SleepCalls.ContainsKey(knight),
            "opted-out Goon keeps its managed squad awake");
        check(sys._vanillaGroups[group].Contains(pipe) && sys._vanillaDormant.Count == 0 && !sys._nativeGhosts.Adds.ContainsKey(pipe),
            "opted-out group member stays visible to native grouping and prevents sleep");
        check(leader.Bot.Activations == (lateJoin ? 1 : 0) && native.Activations == (lateJoin ? 1 : 0)
            && pipe.Activations == 0 && knight.Bot.Activations == 0, "only previously sleeping members wake");
        sys.TrySleep(squad);
        sys.TrySleepNative(group, group.Members);
        check(sys.DormantProfileIds.Count == 0 && squad.Members.All(a => a.Bot.gameObject.activeSelf)
            && group.Members.All(b => b.gameObject.activeSelf), "final preflight protects both mixed groups atomically");
    }
}
