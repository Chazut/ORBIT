using Comfort.Common;
using EFT;
using UnityEngine;

// BSG boundary double: Complete sets WarnedTime and removes the pending entry;
// StopWarn disposes the request/trigger subscription without changing enemies.
public enum StateWarnPlayer { goTo, say1, wait, shoot, stay }
public class BotGroupWarnData
{
    public HashSet<Player> Pending = new();
    public float WarnedAt = -1;
}
public class WarnPlayerRequest
{
    public BotOwner Executor;
    public Player playerToWarn;
    public StateWarnPlayer StateWarnPlayer;
    public float EndTime = 35, StartedAt = -1;
    public int Completions, Disposals;
    public bool TriggerSubscribed = true;
    public void SetWarnStarted() { if (StartedAt < 0) StartedAt = Time.time; }
    public void Complete()
    {
        Completions++;
        Executor.BotsGroup.BotGroupWarnData.Pending.Remove(playerToWarn);
        Executor.BotsGroup.BotGroupWarnData.WarnedAt = Time.time;
    }
    public void Dispose()
    {
        Disposals++; TriggerSubscribed = false;
        Executor.BotsGroup.BotGroupWarnData.Pending.Remove(playerToWarn);
    }
}
public class BotWarnData
{
    public WarnPlayerRequest WarnPlayerRequest;
    public void StopWarn() { WarnPlayerRequest?.Dispose(); WarnPlayerRequest = null; }
}
public class WarnPlayerLayer { }

internal static class WarningTests
{
    internal static void Run(Action<bool, string> check, Func<NativeGhostSystem> reset)
    {
        var humans = new List<Vector3>();
        var distanceCalls = 0;
        float Distance(Vector3 point)
        {
            distanceCalls++;
            var min = float.MaxValue;
            foreach (var human in humans) min = MathF.Min(min, (point - human).sqrMagnitude);
            return min;
        }
        NativeGhostSystem System()
        {
            reset(); Time.time = 10;
            humans.Clear(); humans.Add(new(756, 0, 0)); distanceCalls = 0;
            return new(new DoorSystem(), Distance, 100);
        }
        BotOwner Bot(int role = 5)
        {
            // Real 4.1 enum values: bossBully=3, followerBully=5.
            var bot = new BotOwner { BotsGroup = new(), Profile = new() { Nickname = "Reshala guard" } };
            bot.Profile.Info.Settings.Role = (WildSpawnType)role;
            bot.GetPlayer.AIData.IsAI = true;
            bot.Brain.LastDecision = BotLogicDecision.warnPlayer;
            bot.Brain.Agent._strategy = new BaseBrain { _owner = bot, CurLayerInfo = new WarnPlayerLayer() };
            Singleton<GameWorld>.Instance.AllAlivePlayersList.Add(bot.GetPlayer);
            return bot;
        }
        WarnPlayerRequest Warn(BotOwner bot, BotOwner target, StateWarnPlayer phase = StateWarnPlayer.goTo)
        {
            var request = new WarnPlayerRequest { Executor = bot, playerToWarn = target.GetPlayer, StateWarnPlayer = phase };
            bot.WarnData.WarnPlayerRequest = request;
            bot.BotsGroup.BotGroupWarnData.Pending.Add(target.GetPlayer);
            return request;
        }
        bool Guard(BotOwner bot, BotLogicDecision decision = BotLogicDecision.warnPlayer)
        {
            AICoreActionResult<BotLogicDecision, CoreActionResultParams>? result = new(decision, "test");
            NativeGhostSystem.GuardDecision(bot.Brain.Agent._strategy, ref result);
            return result.HasValue;
        }

        // Both the admission failure and the later Ghost warning which woke all five in raid167.
        foreach (var role in new[] { 3, 5 })
        foreach (var phase in new[] { StateWarnPlayer.goTo, StateWarnPlayer.say1, StateWarnPlayer.wait, StateWarnPlayer.stay })
        foreach (var afterSleep in new[] { false, true })
        {
            var system = System(); var bot = Bot(role); var target = Bot(1);
            target.GetPlayer.Transform.position = new(15, 0, 0);
            WarnPlayerRequest request;
            if (afterSleep)
            {
                bot.Brain.LastDecision = BotLogicDecision.simplePatrol;
                check(system.CanSleep(bot), "patrol admission precedes late warning");
                system.Add(bot); bot.gameObject.activeSelf = false;
                request = Warn(bot, target, phase);
            }
            else
            {
                request = Warn(bot, target, phase);
                check(system.CanSleep(bot, 756, 5), "raid167 boss/guard warning permits sleep");
                check(request.Disposals == 0 && request.Completions == 0 && request.StartedAt < 0,
                    "eligibility does not consume warning if another group member blocks sleep");
                system.Add(bot); bot.gameObject.activeSelf = false;
            }
            bot.Mover.ActualPathController.SetPath(bot, bot.Position, target.Position);
            check(!Guard(bot), "physical warning node is suppressed");
            check(system.WakeReason(bot) == null && !bot.gameObject.activeSelf, "warning never queues a group wake");
            check(request.StartedAt == 10 && request.Completions == 1 && request.Disposals == 1 && !request.TriggerSubscribed,
                "native start/complete/dispose called once");
            check(bot.WarnData.WarnPlayerRequest == null && !bot.BotsGroup.BotGroupWarnData.Pending.Contains(target.GetPlayer)
                && bot.BotsGroup.BotGroupWarnData.WarnedAt == 10, "pending warning released with native history retained");
            check(bot.BotsGroup.Enemies.Count == 0 && target.BotsGroup.Enemies.Count == 0, "completion changes no hostility");
            check(!bot.Mover.ActualPathController.HavePath && !bot.Mover.IsMoving, "old warning approach stopped");
            check(Guard(bot, BotLogicDecision.followerPatrol) && system.WakeReason(bot) == null, "native patrol resumes in Ghost");
            bot.Brain.LastDecision = BotLogicDecision.followerPatrol;
            bot.Mover.GoToPoint(new(3, 0, 0), false, .1f);
            for (var i = 0; i < 30; i++) { Time.time += .1f; system.Move(bot); }
            check(bot.Position.x > 2.8f, "patrol can move after warning completion");
            check(Log.Messages.Any(x => x.Contains("AI warning resolved in Ghost") && x.Contains("target=" + target.GetPlayer.ProfileId)
                && x.Contains("phase=" + phase)), "bounded diagnostic identifies target and phase");
        }

        var protections = new[] { "human", "second-human-near-bot", "human-near-target", "at-boundary", "shoot", "invalid-phase",
            "enemy", "under-fire", "target-enemy", "target-under-fire", "hostile-target", "hostile-owner", "reload", "grenade", "medicine",
            "door", "inventory", "unknown-role", "missing-request", "missing-target", "missing-owner", "missing-memory", "dead-target",
            "missing-group", "missing-warning-data", "same-group", "missing-bridge", "missing-human-distance", "off-navmesh" };
        foreach (var mode in protections)
        {
            var system = System(); var bot = Bot(); var target = Bot(1);
            target.GetPlayer.Transform.position = new(200, 0, 0);
            var request = Warn(bot, target);
            void Apply()
            {
                switch (mode)
                {
                    case "human": target.GetPlayer.AIData.IsAI = false; break;
                    case "second-human-near-bot": humans.Add(new(50, 0, 0)); break;
                    case "human-near-target": humans.Add(new(250, 0, 0)); break;
                    case "at-boundary": humans.Add(new(-100, 0, 0)); break;
                    case "shoot": request.StateWarnPlayer = StateWarnPlayer.shoot; break;
                    case "invalid-phase": request.StateWarnPlayer = (StateWarnPlayer)99; break;
                    case "enemy": bot.Memory.GoalEnemy = new(); break;
                    case "under-fire": bot.Memory.IsUnderFire = true; break;
                    case "target-enemy": target.Memory.GoalEnemy = new(); break;
                    case "target-under-fire": target.Memory.IsUnderFire = true; break;
                    case "hostile-target": bot.BotsGroup.Enemies.Add(target.GetPlayer); break;
                    case "hostile-owner": target.BotsGroup.Enemies.Add(bot.GetPlayer); break;
                    case "reload": bot.WeaponManager.Reload.Reloading = true; break;
                    case "grenade": bot.WeaponManager.Grenades.ThrowindNow = true; break;
                    case "medicine": bot.Medecine.Using = true; break;
                    case "door": bot.DoorOpener.Interacting = true; break;
                    case "inventory": bot.Inventory.Events.Add(new()); break;
                    case "unknown-role": bot.Profile.Info.Settings.Role = (WildSpawnType)999999; break;
                    case "missing-request": bot.WarnData.WarnPlayerRequest = null; break;
                    case "missing-target": request.playerToWarn = null; break;
                    case "missing-owner": target.GetPlayer.AIData.BotOwner = null; break;
                    case "missing-memory": target.Memory = null; break;
                    case "dead-target": target.GetPlayer.HealthController.IsAlive = false; break;
                    case "missing-group": bot.BotsGroup = null; break;
                    case "missing-warning-data": bot.BotsGroup.BotGroupWarnData = null; break;
                    case "same-group": target.BotsGroup = bot.BotsGroup; break;
                    case "missing-bridge": Singleton<GameWorld>.Instance.MissingBridge = true; break;
                    case "missing-human-distance": system = new(new DoorSystem()); break;
                    case "off-navmesh": UnityEngine.AI.NavMesh.Passable = false; break;
                }
            }
            Apply();
            check(!system.CanSleep(bot), "admission protects " + mode);
            check(request.Disposals == 0 && request.Completions == 0, "refusal preserves request: " + mode);
            // Off-navmesh is an admission/navigation check, not a decision eligibility check.
            if (mode == "off-navmesh") continue;
            system.Add(bot); bot.gameObject.activeSelf = false;
            check(!Guard(bot) && system.WakeReason(bot) != null, "Ghost guard keeps native awake fallback: " + mode);
            check(request.Disposals == 0 && request.Completions == 0, "wake leaves request for physical bot: " + mode);
        }

        {
            var system = System(); var bot = Bot(); var target = Bot(1); var request = Warn(bot, target);
            check(Guard(bot), "awake decision remains untouched");
            check(request.Completions == 0 && request.Disposals == 0, "awake warning not consumed");
            system.Add(bot); // Lifecycle changed before the body deactivated.
            check(!Guard(bot) && system.WakeReason(bot) != null && request.Completions == 0, "active body never uses Ghost warning completion");
        }
        {
            var system = System(); var bot = Bot(); var target = Bot(1); var request = Warn(bot, target);
            system.Add(bot); bot.gameObject.activeSelf = false;
            NativeGhostSystem.DeferBodyOperation(bot, "test");
            check(!Guard(bot) && request.Completions == 0, "pending wake cannot consume warning");
        }
        {
            var system = System(); var bot = Bot(); var target = Bot(1); var request = Warn(bot, target);
            request.EndTime = 9;
            check(system.CanSleep(bot), "expired AI warning can be cleaned up in Ghost");
            system.Add(bot); bot.gameObject.activeSelf = false;
            check(!Guard(bot) && system.WakeReason(bot) == null && request.Completions == 0 && request.Disposals == 1,
                "expired warning disposed without falsely recording completion");
        }
        {
            var system = System(); var bot = Bot(); var target = Bot(1); Warn(bot, target);
            system.Add(bot); bot.gameObject.activeSelf = false;
            for (var i = 0; i < 100; i++) { Warn(bot, target); Guard(bot); }
            check(Log.Messages.Count(x => x.StartsWith("NATIVE GHOST WARNING:")) == 1, "repeated requests cannot flood warning logs");
            Time.time += 31; Warn(bot, target); Guard(bot);
            check(Log.Messages.Count(x => x.StartsWith("NATIVE GHOST WARNING:")) == 2, "warning diagnostics resume after cooldown");
            NativeGhostDiagnostics.Forget(bot); Warn(bot, target); Guard(bot);
            check(Log.Messages.Count(x => x.StartsWith("NATIVE GHOST WARNING:")) == 3, "forget clears diagnostic state");
        }
        {
            var system = System(); var bot = Bot(); bot.Brain.LastDecision = BotLogicDecision.simplePatrol;
            distanceCalls = 0; check(system.CanSleep(bot), "ordinary patrol unchanged");
            check(distanceCalls == 0, "no human query on ordinary decisions");
            var target = Bot(1); Warn(bot, target); bot.Brain.LastDecision = BotLogicDecision.warnPlayer;
            check(system.CanSleep(bot) && distanceCalls == 2, "warning admission queries two cached positions only");
            system.Add(bot); bot.gameObject.activeSelf = false;
            humans.Add(new(20, 0, 0));
            check(!Guard(bot) && bot.WarnData.WarnPlayerRequest != null && system.WakeReason(bot) != null,
                "a player approaching after admission preserves the physical warning");
        }
        check(!NativeGhostPolicy.Supports("warnPlayer", null, false, false), "no unconditional warning whitelist");
    }
}
