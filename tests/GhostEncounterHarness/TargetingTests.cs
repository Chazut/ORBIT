using EFT;
using Orbit.Entities;
using Orbit.Systems;
using UnityEngine;

internal static class TargetingTests
{
    public static void Run(Action<bool, string> check)
    {
        // A native Ghost keeps an enemy reference during a simulated fight.
        // Neither its target nor the nearby native group should wake from that memory.
        foreach (var wakePreferred in new[] { false, true })
        {
            Time.time = 1000;
            var system = new DormancySystem();
            var target = new Agent { IsDormant = true };
            target.Player.Position = new(752, 0, 0);
            var squad = new Squad { Members = new() { target } };
            target.Squad = squad;
            system.Add(target);
            var untar = new BotOwner();
            untar.GetPlayer.Position = new(742, 0, 0);
            untar.Profile.Info.Settings.Role = WildSpawnType.bossBully;
            untar.Memory.GoalEnemy = new() { Person = target.Player, IsVisible=true, CanShoot=true };
            system.AddNative(untar, dormant: true);
            system.Scan();
            check(system.Reason(squad) == null, "native Ghost enemy memory cannot target-wake an Agent");
            system.Run(new() { target }, new() { squad }, wakePreferred);
            check(target.IsDormant && system._vanillaDormant.Contains(untar),
                "simulated opponents remain Ghost without a proximity cascade: " + wakePreferred);
        }

        foreach (var nativeTarget in new[] { false, true })
        foreach (var nativeSource in new[] { false, true })
        foreach (var state in new[] { "ghost", "nonactive", "preactive", "missing-owner", "body-disabled",
            "parent-disabled", "dead", "no-enemy", "no-person", "awake" })
        {
            var system = new DormancySystem();
            var target = new Agent { IsDormant = true };
            target.Player.Position = new(742, 0, 0);
            var squad = new Squad { Members = new() { target } };
            if (nativeTarget) system.AddNative(target.Bot, dormant: true);
            else system.Add(target);
            var source = new Agent { IsDormant = state == "ghost" };
            source.Player.Position = new(1200, 0, 0); // Outside the proximity wake ring.
            source.Player.Profile.Nickname = "CPL Campbell";
            source.Player.ProfileId = "source-profile";
            source.Bot.Memory.GoalEnemy = new() { Person = target.Player, IsVisible=true, CanShoot=true };
            if (nativeSource) system.AddNative(source.Bot, source.IsDormant);
            else system.Add(source);
            switch (state)
            {
                case "nonactive": source.Bot.BotState = EBotState.NonActive; break;
                case "preactive": source.Bot.BotState = EBotState.PreActive; break;
                case "missing-owner": source.Player.AIData.BotOwner = null; break;
                case "body-disabled": source.Bot.gameObject.activeSelf = false; break;
                case "parent-disabled": source.Bot.gameObject.parentActive = false; break;
                case "dead": source.Player.HealthController.IsAlive = false; break;
                case "no-enemy": source.Bot.Memory.GoalEnemy = null; break;
                case "no-person": source.Bot.Memory.GoalEnemy.Person = null; break;
            }
            var memory = source.Bot.Memory.GoalEnemy;
            system.Scan();
            var reason = nativeTarget ? system.NativeReason(target.Bot) : system.Reason(squad);
            var label = $"target native={nativeTarget}, source native={nativeSource}, state={state}";
            check((reason?.Cause == GhostWakeCause.Targeted) == (state == "awake"), "targeting gate: " + label);
            check(ReferenceEquals(memory, source.Bot.Memory.GoalEnemy), "scan never edits enemy memory: " + label);
            if (state == "awake")
            {
                check(reason.Value.CooldownSeconds == 30, "real targeting keeps protected delay: " + label);
                check(reason.Value.Message.Contains("targeted by CPL Campbell [source-profile]"),
                    "wake reason identifies the active source: " + label);
                var beforeLogs = Log.Messages.Count;
                if (nativeTarget) system.WakeNative(target.Bot, reason.Value);
                else system.Wake(squad, reason.Value);
                check(Log.Messages.Count == beforeLogs + 1 && Log.Messages[^1].Contains("targeted by CPL Campbell [source-profile]")
                    && Log.Messages[^1].Contains("wakeCause=Targeted retryAfter=30s"), "source included in the existing wake log only: " + label);
                source.Bot.Memory.GoalEnemy = null;
                system.Scan();
                check(system._targetedBy.Count == 0, "source expires at the next poll: " + label);
            }
        }

        // Preserve the existing native retained-enemy exception and its configuration gates.
        foreach (var nativeMovement in new[] { false, true })
        foreach (var ghostMovement in new[] { false, true })
        {
            var system = new DormancySystem();
            system._cfg.NativeGhostMovement = nativeMovement;
            system.GhostMovementEnabled = ghostMovement;
            var source = new BotOwner { RetainsEnemy = true };
            source.Memory.GoalEnemy = new() { Person = new(), IsVisible=true, CanShoot=true };
            system.AddNative(source);
            system.Scan();
            check((system._targetedBy.Count == 0) == (nativeMovement && ghostMovement),
                "retained native enemy exception unchanged with both movement gates");
        }

        {
            var system = new DormancySystem();
            var human = new Player { AIData = new() { IsAI = false }, Position = new(10, 0, 0) };
            var target = new Player();
            var ghost = new BotOwner { Memory = new() { GoalEnemy = new() { Person = target, IsVisible=true, CanShoot=true } } };
            var active = new BotOwner { Memory = new() { GoalEnemy = new() { Person = target, IsVisible=true, CanShoot=true } } };
            system._gameWorld.AllAlivePlayersList.Add(null);
            system._gameWorld.AllAlivePlayersList.Add(human);
            system.AddNative(ghost, dormant: true);
            system.AddNative(active);
            var second = new BotOwner { Memory = new() { GoalEnemy = new() { Person = target, IsVisible=true, CanShoot=true } } };
            system.AddNative(second);
            system.Scan();
            check(system._humanPositions.Count == 1 && system._humanPositions[0].x == 10,
                "human distance tracking survives the AI source filter");
            check(system._targetedBy.Count == 1 && ReferenceEquals(system._targetedBy[target.ProfileId], active.GetPlayer),
                "first valid active source retained; Ghost cannot shadow an awake threat");
            var logCount = Log.Messages.Count;
            for (var i = 0; i < 10000; i++) system.Scan();
            var allocated = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < 10000; i++) system.Scan();
            allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
            check(allocated == 0, $"target source scan reuses buffers without allocations after warmup: {allocated} bytes");
            check(Log.Messages.Count == logCount, "10000 scans emit no additional log lines");
            system._gameWorld.AllAlivePlayersList.Clear();
            system.Scan();
            check(system._targetedBy.Count == 0 && system._humanPositions.Count == 0,
                "empty world removes cached source references and human positions");
            Console.WriteLine($"Target source scan: {allocated} bytes over 10000 warm scans (engine doubles)");
        }
    }
}
