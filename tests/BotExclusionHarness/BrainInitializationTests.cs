using Comfort.Common;
using EFT;
using Orbit.Api;
using Orbit.Brain;
using Orbit.Core;
using UnityEngine;

static class BrainInitializationTests
{
    internal static void Run(Action<bool, string> check)
    {
        Time.time = 100;
        var manager = Singleton<OrbitManager>.Instance = new();
        void Tick() { Time.time += .3f; manager.BotExclusions.Tick(); }

        // Same order as EFT AICoreAgent's constructor: BigBrain runs before Brain.Agent is assigned.
        var bot = new BotOwner();
        bool threw = false;
        try { bot.Brain.ActiveLayerName(); } catch (NullReferenceException) { threw = true; }
        check(threw, "native name accessor reproduces Harmony's missing Agent failure");
        var layer = new OrbitBrainLayer(bot, 19);
        var agent = manager.Roster.GetAgent(bot);
        check(agent != null && !agent.IsActive, "spawn attaches without prematurely claiming movement");
        check(bot.Brain.Agent == null && bot.Brain.BaseBrain.CurLayerInfo == null,
            "constructor does not invent or activate native brain state");
        check(bot.Brain.BaseBrain.Subscribers == 1, "spawn keeps its layer-change subscription");
        check(manager.DoorSystem.Registered.Contains(bot.GetPlayer.CharacterController.GetCollider()),
            "door registration completes before native agent assignment");
        check(layer.IsActive(), "layer can participate in initial brain selection");
        bot.Brain.Agent = new();
        bot.Brain.BaseBrain.Select("OrbitBrainLayer");
        check(agent.IsActive && bot.Mover.Stops == 1, "first ORBIT selection claims movement normally");
#if SPT5
        var goon = new BotOwner();
        var bird = new FollowerBirdEyeLayersStrategy();
        goon.Brain.BaseBrain = bird;
        var patrolLayer = new OrbitBrainLayer(goon, 19);
        check(bird.Active && patrolLayer.IsActive(), "Birdeye retains native patrol until ORBIT takes control");
        bird.Select("OrbitBrainLayer");
        bird.Select("OrbitBrainLayer");
        check(!bird.Active && bird.Changes == 1, "ORBIT suspends Birdeye's patrol exactly once");
        bird.Select("SAIN : Combat Layer");
        check(bird.Active && bird.Changes == 2, "combat handoff restores Birdeye's fallback");
        bird.Select("OrbitBrainLayer");
        OrbitBotControl.ExcludeBot(goon); Tick();
        check(bird.Active, "deferred exclusion restores patrol even without a layer change");
        OrbitBotControl.EnableBot(goon); Tick();
        check(!bird.Active, "reattachment to the current ORBIT layer suspends patrol");
        bird._layers[FollowerBirdEyeLayersStrategy.PATROL_LOGIC] = new("other mod");
        bird.Select("AvoidDanger");
        check(!bird.Active, "a replacement in the same slot is never activated");
        bird.Active = true;
        bird.Select("OrbitBrainLayer");
        check(bird.Active, "a different patrol layer is never suppressed");
        bird.Active = false;
        bird._layers[FollowerBirdEyeLayersStrategy.PATROL_LOGIC] = new BirdEyePatrolLayer();
        bird.Select("OrbitBrainLayer");
        bird.Select("AvoidDanger");
        check(!bird.Active, "a previously inactive native patrol stays inactive");
#endif
        bot.Brain.BaseBrain.Select("SAIN : Combat Layer");
        check(!agent.IsActive && !layer.IsActive(), "combat immediately retains control after spawn");

        // Runtime enable reads the actual selected strategy, not AICoreAgent's cached display name.
        bot.Brain.Agent.UsingLayer = "OrbitBrainLayer";
        OrbitBotControl.ExcludeBot(bot); Tick();
        OrbitBotControl.EnableBot(bot); Tick();
        check(!manager.Roster.GetAgent(bot).IsActive && !layer.IsActive(),
            "enable cannot steal combat control using a stale native display name");
        bot.Brain.BaseBrain.Select("OrbitBrainLayer");
        bot.Brain.Agent.UsingLayer = "Patrol";
        OrbitBotControl.ExcludeBot(bot); Tick();
        OrbitBotControl.EnableBot(bot); Tick();
        check(manager.Roster.GetAgent(bot).IsActive,
            "enable restores an already selected ORBIT layer without waiting for another event");

        // svastonoleg on Streets. BigBrain can keep the previous layer name while polling lower layers.
        var waiting = new BotOwner();
        waiting.Brain.Agent = new();
        var patrol = new OrbitBrainLayer(waiting, 19);
        waiting.Brain.BaseBrain.Select("AvoidDanger");
        waiting.BewareBTR.Danger = true;
        Time.time += 6f;
        check(!patrol.IsActive(), "live BTR still has priority");
        waiting.BewareBTR.Danger = false;
        Time.time += 2.8f;
        check(!patrol.IsActive(), "retain the short gap after the last live BTR report");
        Time.time += .3f;
        check(patrol.IsActive(), "cached AvoidDanger cannot renew its own grace period");
        waiting.Brain.BaseBrain.Select("OrbitBrainLayer");
        check(manager.Roster.GetAgent(waiting).IsActive, "patrol recovers before the next sleep cycle");

        var early = new BotOwner();
        OrbitBotControl.ExcludeBot(early, "PBT");
        var excludedLayer = new OrbitBrainLayer(early, 19);
        check(manager.Roster.GetAgent(early) == null && !excludedLayer.IsActive(),
            "PBT exclusion before construction keeps the layer inert");
        early.Brain.BaseBrain.Select("PbtCheater");
        early.Brain.Agent = new() { UsingLayer = "PbtCheater" };
        Tick();
        check(manager.Roster.GetAgent(early) == null, "cheater selection never reattaches an excluded bot");
        OrbitBotControl.EnableBot(early); Tick();
        check(manager.Roster.GetAgent(early) != null && !manager.Roster.GetAgent(early).IsActive,
            "enable does not override PBT's selected layer");
        early.Brain.BaseBrain.Select("OrbitBrainLayer");
        check(manager.Roster.GetAgent(early).IsActive, "enabled bot responds to a later normal handoff");

        var awake = new BotOwner();
        OrbitBotControl.SetBotSleepAllowed(awake, false, "Deep");
        var awakeLayer = new OrbitBrainLayer(awake, 19);
        check(manager.Roster.GetAgent(awake) != null && OrbitBotControl.IsBotSleepBlocked(awake),
            "sleep-only policy before construction preserves ORBIT admission");
        awake.Brain.Agent = new();
        awake.Brain.BaseBrain.Select("OrbitBrainLayer"); Tick();
        check(manager.Roster.GetAgent(awake).IsActive && awakeLayer.IsActive(),
            "sleep-only bot receives normal ORBIT control after initialization");

        var danger = new BotOwner();
        danger.Brain.BaseBrain.Select("AvoidDanger");
        danger.Brain.Agent = new() { UsingLayer = "Patrol" };
        var dangerLayer = new OrbitBrainLayer(danger, 19);
        check(!dangerLayer.IsActive() && !manager.Roster.GetAgent(danger).IsActive,
            "attachment preserves active native emergency despite stale display name");
        danger.Brain.BaseBrain.Select("Patrol");
        check(!dangerLayer.IsActive(), "danger grace survives initial attachment");
        Time.time += 4;
        check(dangerLayer.IsActive(), "normal eligibility resumes after danger grace");

        // A replaced brain is also constructed before its new native Agent is assigned.
        var oldBrain = bot.Brain.BaseBrain;
        bot.Brain.BaseBrain = new();
        bot.Brain.Agent = null;
        var replacement = new OrbitBrainLayer(bot, 19);
        check(!manager.Roster.GetAgent(bot).IsActive && !layer.IsActive(),
            "replacement during initialization does not retain stale ORBIT ownership");
        oldBrain.Select("OrbitBrainLayer");
        check(!manager.Roster.GetAgent(bot).IsActive, "obsolete brain cannot claim movement");
        bot.Brain.Agent = new();
        bot.Brain.BaseBrain.Select("OrbitBrainLayer");
        check(manager.Roster.GetAgent(bot).IsActive && replacement.IsActive(),
            "replacement layer regains control only after selection");
        bot.IsDead = true; bot.GetPlayer.Die();
        check(manager.Roster.GetAgent(bot) == null && bot.Brain.BaseBrain.Subscribers == 0,
            "successful initialization still cleans up on death");
        manager.BotExclusions.Dispose();
    }
}
