using Comfort.Common;
using EFT;
using Orbit.Api;
using Orbit.Brain;
using Orbit.Core;
using UnityEngine;

static class SleepTests
{
    internal static void Run(Action<bool, string> check)
    {
        void Tick(OrbitManager m) { Time.time += .3f; m.BotExclusions.Tick(); }
        Singleton<OrbitManager>.Instance = null;
        check(!OrbitBotControl.SetBotSleepAllowed(new(), false), "sleep policy requires authority runtime");
        var m = Singleton<OrbitManager>.Instance = new OrbitManager();
        Time.time = 100;
        Orbit.Log.Messages.Clear();
        foreach (var invalid in new BotOwner[] { null, new() { IsDead = true }, new() { BotState = EBotState.Disposed },
            new() { GetPlayer = new() { IsYourPlayer = true } }, new() { GetPlayer = new() { AIData = new() { IsAI = false } } } })
            foreach (var allowed in new[] { false, true })
                check(!OrbitBotControl.SetBotSleepAllowed(invalid, allowed), "invalid/dead/human rejected");

        var bot = new BotOwner(); var peer = new BotOwner { Group = bot.Group };
        var layer = new OrbitBrainLayer(bot, 19); var peerLayer = new OrbitBrainLayer(peer, 19);
        bot.Brain.BaseBrain.Select("OrbitBrainLayer");
        var agent = m.Roster.GetAgent(bot); var squad = agent.Squad; var loot = agent.LootHandler;
        var priorDoorRemovals = m.DoorSystem.Removed; var priorActivations = bot.StandBy.Activations;
        Orbit.Log.Messages.Clear();
        check(OrbitBotControl.SetBotSleepAllowed(bot, false, "Deep"), "drive without sleep accepted");
        check(OrbitBotControl.IsBotSleepBlocked(bot) && !OrbitBotControl.IsBotExcluded(bot), "sleep and control policies independent");
        check(!Orbit.Tests.SleepGuards.CanSleep(squad), "managed squad admission refuses a kept-awake member");
        Orbit.Tests.SleepGuards.Sleeps = 0;
        Orbit.Tests.SleepGuards.SleepSquad(squad);
        check(Orbit.Tests.SleepGuards.Sleeps == 0, "final sleep mutation rechecks policy");
        foreach (var member in squad.Members) member.IsDormant = true;
        check(!Orbit.Tests.SleepGuards.IsSquadDormant(squad), "pending wake excludes squad from simulated fights");
        check(Orbit.Tests.SleepGuards.WakeReason(squad, false)?.Cause == Orbit.Systems.GhostWakeCause.GroupChanged, "sleep-preferred policy also wakes sleeping peers");
        foreach (var member in squad.Members) member.IsDormant = false;
        check(layer.IsActive() && agent.IsActive, "brain remains active immediately");
        check(OrbitBotControl.SetBotSleepAllowed(bot, false, "Deep"), "duplicate accepted");
        check(Orbit.Log.Messages.Count == 1, "duplicate does not log or reset wake");
        Tick(m);
        check(ReferenceEquals(agent, m.Roster.GetAgent(bot)) && ReferenceEquals(squad, agent.Squad), "same agent and squad retained");
        check(ReferenceEquals(loot, agent.LootHandler) && !loot.Retired, "loot ownership retained");
        check(agent.IsActive && layer.IsActive() && m.DetachedAlive == 0, "ORBIT still drives bot after update");
        check(squad.Members.Count == 2 && !OrbitBotControl.IsBotSleepBlocked(peer) && peerLayer.IsActive(), "peers not assigned per-bot restriction");
        check(m.DoorSystem.Removed == priorDoorRemovals && bot.StandBy.Activations == priorActivations, "no external-controller teardown");
        for (int i = 0; i < 100; i++) Tick(m);
        var allocated = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 10000; i++) m.BotExclusions.Tick();
        check(GC.GetAllocatedBytesForCurrentThread() == allocated, "settled sleep restrictions allocate nothing per frame");
        check(Orbit.Log.Messages.Count == 2, "no repeated wake or log spam after completion");
        check(!Task.Run(() => OrbitBotControl.SetBotSleepAllowed(bot, true)).Result, "background caller rejected");
        check(!Task.Run(() => OrbitBotControl.IsBotSleepBlocked(bot)).Result, "background query rejected");
        check(OrbitBotControl.IsBotSleepBlocked(bot), "rejected request leaves policy intact");

        bot.Brain.BaseBrain.Select("SAIN : Combat Layer");
        check(!layer.IsActive(), "sleep-only policy never overrides combat controller");
        check(OrbitBotControl.SetBotSleepAllowed(bot, true), "release sleep restriction accepted");
        check(!OrbitBotControl.IsBotSleepBlocked(bot) && !agent.IsDormant, "release permits normal sleep without forcing it");
        check(Orbit.Tests.SleepGuards.CanSleep(squad), "group API admission restored when sleep restriction lifted");
        Orbit.Tests.SleepGuards._sleepChecks[squad] = false;
        check(Orbit.Tests.SleepGuards.CanSleep(squad), "no awake limit ignores a cached refusal");
        Orbit.Tests.SleepGuards._cfg.MaxAwakeBots = 4;
        check(!Orbit.Tests.SleepGuards.CanSleep(squad), "awake limit reuses a cached refusal");
        check(Orbit.Tests.SleepGuards.CanSleep(squad, joining: true), "joining a group rechecks admission");
        check(Orbit.Tests.SleepGuards.CanSleep(squad, ignoreDistance: true), "distance override rechecks admission");
        Orbit.Tests.SleepGuards._sleepChecks.Clear();
        Orbit.Tests.SleepGuards._cfg.MaxAwakeBots = 0;
        Orbit.Tests.SleepGuards.SleepSquad(squad);
        check(Orbit.Tests.SleepGuards.Sleeps == 1, "normal sleep mutation remains available");
        check(OrbitBotControl.SetBotSleepAllowed(bot, true), "repeat release accepted");

        // Already sleeping: preserve identity, tasks and mover. Retry safe landing instead of forcing activation.
        agent.IsDormant = true; bot.gameObject.activeSelf = false; m.DormancySystem.Safe = false;
        OrbitBotControl.SetBotSleepAllowed(bot, false); Tick(m);
        check(agent.IsDormant && !bot.gameObject.activeSelf && !loot.Retired, "unsafe wake stays pending without losing tasks");
        int attempts = m.DormancySystem.AgentWakes;
        m.BotExclusions.Tick();
        check(m.DormancySystem.AgentWakes == attempts, "wake retry cadence bounded");
        m.DormancySystem.Safe = true; Tick(m);
        check(!agent.IsDormant && bot.gameObject.activeSelf && ReferenceEquals(agent, m.Roster.GetAgent(bot)), "safe wake preserves managed agent");
        check(m.DormancySystem.LastWakeDetail == "external sleep restriction", "sleep-only wake cause explicit");

        // Cancelling an uncompleted request does not leave a scheduled force-wake behind.
        OrbitBotControl.SetBotSleepAllowed(bot, true);
        agent.IsDormant = true; bot.gameObject.activeSelf = false;
        OrbitBotControl.SetBotSleepAllowed(bot, false); OrbitBotControl.SetBotSleepAllowed(bot, true);
        Tick(m); check(agent.IsDormant && !OrbitBotControl.IsBotSleepBlocked(bot), "last sleep request wins before update");
        OrbitBotControl.SetBotSleepAllowed(bot, false); Tick(m);

        // Full control exclusion always dominates; each API only removes its own policy.
        OrbitBotControl.ExcludeBot(bot, "PBT"); Tick(m);
        check(!layer.IsActive() && m.Roster.GetAgent(bot) == null && OrbitBotControl.IsBotSleepBlocked(bot), "full exclusion still detaches");
        OrbitBotControl.EnableBot(bot, "PBT"); Tick(m);
        check(!OrbitBotControl.IsBotExcluded(bot) && OrbitBotControl.IsBotSleepBlocked(bot), "enable retains independent sleep restriction");
        OrbitBotControl.ExcludeBot(bot); OrbitBotControl.SetBotSleepAllowed(bot, true); Tick(m);
        check(OrbitBotControl.IsBotExcluded(bot) && OrbitBotControl.IsBotSleepBlocked(bot), "allow sleep cannot undo full exclusion");
        OrbitBotControl.EnableBot(bot); Tick(m);
        check(!OrbitBotControl.IsBotSleepBlocked(bot), "normal policy restored after both restrictions removed");

        var native = new BotOwner { ExcludedRole = true }; var nativeLayer = new OrbitBrainLayer(native, 19);
        m.DormancySystem._vanillaDormant.Add(native); native.gameObject.activeSelf = false;
        OrbitBotControl.SetBotSleepAllowed(native, false); Tick(m);
        check(native.gameObject.activeSelf && !m.DormancySystem._vanillaDormant.Contains(native), "native sleeper wakes safely");
        check(m.Roster.GetAgent(native) == null && !nativeLayer.IsActive(), "native role remains unmanaged");
        var spawn = new BotOwner { BotState = EBotState.PreActive };
        OrbitBotControl.SetBotSleepAllowed(spawn, false); Tick(m);
        check(spawn.BotState == EBotState.PreActive && spawn.StandBy.Activations == 0, "spawn initialization not forced");
        var spawnLayer = new OrbitBrainLayer(spawn, 19);
        check(m.Roster.GetAgent(spawn) != null, "sleep restriction before constructor does not prevent agent registration");
        spawn.BotState = EBotState.Active; Tick(m);
        check(OrbitBotControl.IsBotSleepBlocked(spawn) && spawnLayer.IsActive(), "pre-spawn restriction continues after initialization");

        // Exception isolation, identity reuse, log sanitization and lifecycle cleanup.
        var retry = new BotOwner(); var retryLayer = new OrbitBrainLayer(retry, 19);
        var retryAgent = m.Roster.GetAgent(retry); retryAgent.IsDormant = true;
        OrbitBotControl.SetBotSleepAllowed(retry, false, "Deep\r\nforged");
        check(!Orbit.Log.Messages.Last().Contains('\n'), "source sanitized");
        m.DormancySystem.ThrowWake = true; Tick(m);
        check(retryAgent.IsDormant && OrbitBotControl.IsBotSleepBlocked(retry), "wake exception retains pending policy");
        m.DormancySystem.ThrowWake = false; Tick(m);
        check(!retryAgent.IsDormant, "failed wake retried successfully");
        check(!OrbitBotControl.IsBotSleepBlocked(new BotOwner()), "matching profile does not inherit policy");
        var unrelated = new Orbit.Entities.Agent { Bot = new BotOwner(), IsDormant = true };
        m.Roster.RecycledIdLookup = unrelated;
        var collision = new BotOwner(); OrbitBotControl.SetBotSleepAllowed(collision, false); Tick(m);
        check(unrelated.IsDormant, "recycled roster ID never wakes another owner");
        m.Roster.RecycledIdLookup = null;

        var reentrant = new BotOwner(); var reentrantLayer = new OrbitBrainLayer(reentrant, 19);
        m.Roster.GetAgent(reentrant).IsDormant = true;
        OrbitBotControl.SetBotSleepAllowed(reentrant, false);
        m.DormancySystem.OnWake = () => {
            OrbitBotControl.SetBotSleepAllowed(reentrant, true);
            OrbitBotControl.SetBotSleepAllowed(reentrant, false);
            OrbitBotControl.SetBotSleepAllowed(new BotOwner(), false);
        };
        Tick(m); m.DormancySystem.OnWake = null;
        check(OrbitBotControl.IsBotSleepBlocked(reentrant) && m.Roster.GetAgent(reentrant) != null, "wake callbacks can replace and add policies without invalidating iteration");
        Tick(m);
        check(reentrantLayer.IsActive(), "reentrant wake retains normal control");
        retry.IsDead = true; retry.GetPlayer.Die(); Tick(m);
        check(!OrbitBotControl.IsBotSleepBlocked(retry), "death clears restriction");
        m.BotExclusions.Forget(spawn);
        check(!OrbitBotControl.IsBotSleepBlocked(spawn), "despawn clears restriction");
        native.BotState = EBotState.Disposed; Tick(m);
        check(!OrbitBotControl.IsBotSleepBlocked(native), "disposed bot pruned");
        m.BotExclusions.Dispose();
        check(!OrbitBotControl.IsBotSleepBlocked(collision) && !OrbitBotControl.SetBotSleepAllowed(new(), false), "raid dispose clears and refuses");
        Singleton<OrbitManager>.Instance = new OrbitManager();
        check(!OrbitBotControl.IsBotSleepBlocked(collision), "next raid has no leaked restriction");
    }
}
