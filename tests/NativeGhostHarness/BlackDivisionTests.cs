using EFT;
using UnityEngine;
using UnityEngine.AI;

internal static class BlackDivisionTests
{
    // Installed BlackDiv 1.3.1 registers these six roles, including bossWedge and blackDivIb.
    private static readonly int[] Roles = [848420, 848421, 848422, 848423, 848424, 848426];

    internal static void Run(Action<bool, string> check, Func<NativeGhostSystem> reset)
    {
        BotOwner Bot(int role = 848421, object layer = null, BotLogicDecision action = BotLogicDecision.simplePatrol)
        {
            var bot = new BotOwner();
            bot.Profile.Nickname = "Oblivion";
            bot.Profile.Info.Settings.Role = (WildSpawnType)role;
            bot.Brain.LastDecision = action;
            bot.Brain.Agent._strategy = new BaseBrain { _owner = bot, CurLayerInfo = layer ?? new PatrolAssaultLayer() };
            return bot;
        }
        void Tick(NativeGhostSystem system, BotOwner bot, int count)
        {
            for (var i = 0; i < count; i++) { Time.time += .1f; Time.frameCount++; system.Move(bot); }
        }
        void Guard(BotOwner bot, BotLogicDecision action, bool allowed, NativeGhostSystem system)
        {
            AICoreActionResult<BotLogicDecision, CoreActionResultParams>? result = new() { Action = action };
            NativeGhostSystem.GuardDecision(bot.Brain.Agent._strategy, ref result);
            check(result.HasValue == allowed && (system.WakeReason(bot) == null) == allowed,
                "BD decision guard: " + action + " allowed=" + allowed);
            if (allowed) bot.Brain.LastDecision = action;
        }

        foreach (var role in Roles)
        foreach (var layer in new object[] { new PatrolAssaultLayer(), new FullMapPatrolLayer(), new FollowerPatrolLayer() })
        foreach (var action in new[] { BotLogicDecision.simplePatrol, BotLogicDecision.followerPatrol,
                     BotLogicDecision.alternativePatrol, BotLogicDecision.holdPosition,
                     BotLogicDecision.goToCoverPoint, BotLogicDecision.runToCover })
        {
            var system = reset(); var bot = Bot(role, layer, action);
            check(system.CanSleep(bot), $"BD peaceful patrol enters Ghost: role={role} layer={layer.GetType().Name} action={action}");
            system.Add(bot); bot.gameObject.activeSelf = false;
            check(Log.Messages.Any(x => x.Contains("Black Division native patrol admitted;")), "BD patrol admission diagnostic");
            Guard(bot, action, true, system);
            Time.time = 1f;
            check(NativeGhostSystem.ScheduleBrain(bot.Brain.Agent, out var skip) && !skip,
                "BD original brain continues without hunt manager");
            bot.Mover.ActualPathController.SetPath(bot, bot.Position, new(2, 0, 0));
            Tick(system, bot, 40);
            check(Vector3.Distance(bot.Position, new(2, 0, 0)) < .11f && system.WakeReason(bot) == null,
                "BD follows original route while asleep");
            check(bot.Mover.ActualPathController.Completions == 1, "BD arrival returned to original behaviour");
            Guard(bot, BotLogicDecision.holdPosition, true, system);
            var position = bot.Position; Tick(system, bot, 10);
            check(bot.Position == position, "BD original wait retained");
            Guard(bot, BotLogicDecision.simplePatrol, true, system);
            bot.Mover.ActualPathController.SetPath(bot, bot.Position, new(4, 0, 0));
            Tick(system, bot, 40);
            check(Vector3.Distance(bot.Position, new(4, 0, 0)) < .11f, "BD next native destination followed");
            check(system.Remove(bot) && bot.StandBy.CanDoStandBy, "BD wake restores normal standby");
            check(!NativeGhostSystem.ScheduleBrain(bot.Brain.Agent, out _), "BD awake brain no longer intercepted");
        }

        foreach (var role in new[] { 1170, 848419, 848425, 848427, 13700 })
        {
            var system = reset();
            check(!system.CanSleep(Bot(role)), "BD exception excludes other custom role " + role);
        }
        foreach (var mode in new[] { "enemy", "under-fire", "combat-layer", "missing-layer", "reload", "medicine",
                     "grenade", "door", "inventory", "shoot", "custom", "lay", "standby", "navmesh", "cover-without-voxel" })
        {
            var system = reset(); var bot = Bot();
            void Apply()
            {
                switch (mode)
                {
                    case "enemy": bot.Memory.GoalEnemy = new(); break;
                    case "under-fire": bot.Memory.IsUnderFire = true; break;
                    case "combat-layer": bot.Brain.BaseBrain.CurLayerInfo = new CombatCoverLayer(); break;
                    case "missing-layer": bot.Brain.BaseBrain.CurLayerInfo = null; break;
                    case "reload": bot.WeaponManager.Reload.Reloading = true; break;
                    case "medicine": bot.Medecine.Using = true; break;
                    case "grenade": bot.WeaponManager.Grenades.ThrowindNow = true; break;
                    case "door": bot.DoorOpener.Interacting = true; break;
                    case "inventory": bot.Inventory.Events.Add(new EFT.InventoryLogic.ItemEventArgs()); break;
                    case "shoot": bot.Brain.LastDecision = BotLogicDecision.shootFromPlace; break;
                    case "custom": bot.Brain.LastDecision = (BotLogicDecision)9004; break;
                    case "lay": bot.Brain.LastDecision = BotLogicDecision.lay; break;
                    case "standby": bot.Brain.LastDecision = BotLogicDecision.standBy; break;
                    case "navmesh": NavMesh.Passable = false; break;
                    case "cover-without-voxel": bot.Brain.LastDecision = BotLogicDecision.goToCoverPoint; bot.VoxelesPersonalData.CurVoxel = null; break;
                }
            }
            Apply(); check(!system.CanSleep(bot), "BD sleep protection: " + mode);
            if (mode == "navmesh") continue;
            system = reset(); bot = Bot();
            system.Add(bot); bot.gameObject.activeSelf = false;
            Apply(); Guard(bot, bot.Brain.LastDecision.Value, false, system);
        }

        // The native patrol exception does not replace existing MoreBots hunt eligibility.
        foreach (var action in new[] { 9001, 9002, 9003 })
        {
            var system = reset(); var bot = Bot(action: (BotLogicDecision)action);
            check(!system.CanSleep(bot), "BD custom hunt still requires its manager");
            bot.Hunt = new MoreBotsAPI.Components.BotHuntManager { active = true };
            check(system.CanSleep(bot), "BD existing hunt adapter preserved");
            system.Add(bot); bot.gameObject.activeSelf = false;
            Guard(bot, (BotLogicDecision)action, true, system);
            Guard(bot, (BotLogicDecision)9004, false, system);
        }
    }
}
