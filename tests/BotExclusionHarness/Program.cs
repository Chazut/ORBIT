using Comfort.Common;
using EFT;
using Orbit.Api;
using Orbit.Core;
using Orbit.Entities;
using UnityEngine;

var checks = 0;
void Check(bool ok, string why) { checks++; if (!ok) throw new Exception(why); }
OrbitManager NewRaid()
{
    Time.time = 100;
    Orbit.Log.Messages.Clear();
    return Singleton<OrbitManager>.Instance = new OrbitManager();
}
Agent Add(OrbitManager manager, BotOwner bot, bool ghost = false)
{
    var agent = new Agent { Bot = bot, IsDormant = ghost };
    manager.Roster.Agents.Add(bot, agent);
    bot.gameObject.activeSelf = !ghost;
    return agent;
}

Check(!OrbitBotControl.ExcludeBot(new()), "No raid must reject request");
var m = NewRaid();
Check(!OrbitBotControl.ExcludeBot(null), "Null rejected");
Check(!OrbitBotControl.ExcludeBot(new() { IsDead = true }), "Dead rejected");
Check(!OrbitBotControl.ExcludeBot(new() { BotState = EBotState.Disposed }), "Disposed rejected");
Check(!OrbitBotControl.ExcludeBot(new() { GetPlayer = new() { IsYourPlayer = true } }), "Human rejected");
Check(!OrbitBotControl.ExcludeBot(new() { GetPlayer = new() { AIData = new() { IsAI = false } } }), "Remote human rejected");
var normal = new BotOwner();
var ordinaryAgent = Add(m, normal);
m.BotExclusions.Tick();
Check(ordinaryAgent.IsActive && !OrbitBotControl.IsBotExcluded(normal), "No automatic exclusion or name detection");
var external = new BotOwner();
var agent = Add(m, external);
external.Mover.Pause = true;
Check(OrbitBotControl.ExcludeBot(external, "PBT"), "Explicit request accepted");
Check(!agent.IsActive && OrbitBotControl.IsBotExcluded(external), "Control released immediately");
Check(m.Roster.GetAgent(external) == agent, "No roster mutation inside a brain callback");
Check(OrbitBotControl.ExcludeBot(external, "PBT"), "Duplicate accepted");
Check(Orbit.Log.Messages.Count == 1, "Duplicate not logged twice");
m.BotExclusions.Tick();
Check(m.Roster.GetAgent(external) == null && agent.LootHandler.Retired, "Agent and loot retired");
Check(m.DetachedAlive == 1 && m.Deaths == 0, "Living detach does not simulate death");
Check(m.Roster.GetAgent(normal) == ordinaryAgent && ordinaryAgent.IsActive, "Squad peers not excluded");
Check(!external.Mover.Pause && !external.StandBy.CanDoStandBy, "Move pause released and standby disabled");
Check(m.DormancySystem.AgentWakes == 0 && m.DormancySystem.NativeWakes == 0, "Awake bot not PostActivated again");
m.BotExclusions.Tick();
Check(m.DetachedAlive == 1 && external.StandBy.Activations == 1, "Completed cleanup runs once");
Check(OrbitBotControl.IsBotExcluded(external), "Exclusion persists while the other mod is idle");
for (var i = 0; i < 100; i++) m.BotExclusions.Tick();
var allocationStart = GC.GetAllocatedBytesForCurrentThread();
for (var i = 0; i < 10000; i++) m.BotExclusions.Tick();
Check(GC.GetAllocatedBytesForCurrentThread() == allocationStart, "Completed exclusions cause no per-frame allocations");

var ghost = new BotOwner();
var ghostAgent = Add(m, ghost, true);
m.DormancySystem.Safe = false;
Check(OrbitBotControl.ExcludeBot(ghost), "Late Ghost request accepted");
m.BotExclusions.Tick();
Check(ghostAgent.IsDormant && !ghost.gameObject.activeSelf && !ghostAgent.IsActive, "Unsafe Ghost stays suspended, no unsafe body activation");
Check(m.Roster.GetAgent(ghost) != null && ghostAgent.LootHandler.Retired, "Retain wake tracking, cancel inventory");
var attempts = m.DormancySystem.AgentWakes;
m.BotExclusions.Tick();
Check(attempts == m.DormancySystem.AgentWakes, "Pending wake retries bounded");
m.DormancySystem.Safe = true;
Time.time += 0.25f;
m.BotExclusions.Tick();
Check(!ghostAgent.IsDormant && ghost.gameObject.activeSelf && m.Roster.GetAgent(ghost) == null, "Successful safe wake then detach");
Check(m.DormancySystem.CancelledShots > 0 && m.DormancySystem.CancelledQueues > 0, "Old staged wake/audio cancelled");

var native = new BotOwner();
native.gameObject.activeSelf = false;
m.DormancySystem._vanillaDormant.Add(native);
Check(OrbitBotControl.ExcludeBot(native), "Native Ghost without ORBIT agent accepted");
m.BotExclusions.Tick();
Check(native.gameObject.activeSelf && !m.DormancySystem._vanillaDormant.Contains(native), "Native sleep ownership released");
Check(m.DormancySystem.NativeWakes == 1, "Native wake uses its own recipe");

var spawn = new BotOwner { BotState = EBotState.PreActive };
Check(OrbitBotControl.ExcludeBot(spawn), "Can request before brain activation");
m.BotExclusions.Tick();
Check(spawn.StandBy.Activations == 0, "No forced activation of initializing spawn");
spawn.BotState = EBotState.Active;
Time.time += .25f;
m.BotExclusions.Tick();
Check(spawn.StandBy.Activations == 1, "Completes after native initialization");

var oldLife = new BotOwner();
Check(OrbitBotControl.ExcludeBot(oldLife), "Old lifetime accepted");
var newLife = new BotOwner();
Check(!OrbitBotControl.IsBotExcluded(newLife), "Same profile/id not inherited by pooled/new lifetime");
oldLife.IsDead = true;
m.BotExclusions.Tick();
Check(!OrbitBotControl.IsBotExcluded(oldLife), "Death drops retained reference");
m.BotExclusions.Forget(external);
Check(!OrbitBotControl.IsBotExcluded(external), "Despawn event drops entry");
var replacement = new Agent { Bot = new BotOwner() };
m.Roster.RecycledIdLookup = replacement;
var staleOwner = new BotOwner();
Check(OrbitBotControl.ExcludeBot(staleOwner), "Stale owner reference is isolated");
m.BotExclusions.Tick();
Check(replacement.IsActive && !replacement.LootHandler.Retired, "Recycled BSG id never detaches a different bot");
m.Roster.RecycledIdLookup = null;
var wrongThread = Task.Run(() => OrbitBotControl.ExcludeBot(new())).GetAwaiter().GetResult();
Check(!wrongThread, "Background caller rejected before Unity access");

var retry = new BotOwner();
Add(m, retry);
OrbitBotControl.ExcludeBot(retry, "PBT\r\nforged log");
Check(!Orbit.Log.Messages.Last().Contains('\n'), "Source cannot inject log lines");
m.ThrowRemoval = true;
m.BotExclusions.Tick();
Check(m.Roster.GetAgent(retry) != null, "Teardown failure preserves retry state");
m.ThrowRemoval = false;
Time.time += .25f;
m.BotExclusions.Tick();
Check(m.Roster.GetAgent(retry) == null, "One failing bot does not permanently block cleanup");
m.BotExclusions.Dispose();
Check(!OrbitBotControl.IsBotExcluded(retry) && !OrbitBotControl.ExcludeBot(new()), "Disposed raid refuses and clears");
NewRaid();
Check(!OrbitBotControl.IsBotExcluded(ghost), "No exclusion carried into next raid");
BrainInitializationTests.Run(Check);
EnableTests.Run(Check);
SleepTests.Run(Check);
Console.WriteLine($"Bot exclusions and re-enable: {checks} checks passed.");
