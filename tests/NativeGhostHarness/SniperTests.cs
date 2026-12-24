using EFT;
using Orbit.Systems;
using UnityEngine;
using UnityEngine.AI;

internal static class SniperTests
{
    public static void Run(Action<bool, string> check, Func<NativeGhostSystem> reset)
    {
        BotOwner Sniper(BotLogicDecision action = BotLogicDecision.lay)
        {
            var bot = new BotOwner();
            bot.Profile.Info.Settings.Role = WildSpawnType.marksman;
            bot.Brain.LastDecision = action;
            bot.Brain.Agent._strategy = new BaseBrain { _owner = bot };
            bot.Brain.BaseBrain.CurLayerInfo = new MarksmanTargetLayer(bot, 0);
            bot.Memory.IsInCover = true;
            bot.GetPlayer.MovementContext.IsInPronePose = true;
            return bot;
        }
        var policy = new SniperTypePolicy(); var specimen = Sniper();
        policy._cfg.DormantScavs = true; policy._cfg.DormantOthers = false;
        check(policy.Eligible(specimen), "snipers use Scavs ON independently of Others");
        policy._cfg.DormantScavs = false; policy._cfg.DormantOthers = true;
        check(!policy.Eligible(specimen), "snipers use Scavs OFF independently of Others");
        policy._cfg.DormantScavs = true;
        specimen.Profile.Info.Settings.Role = WildSpawnType.assault;
        check(policy.Eligible(specimen), "ordinary scav unchanged");
        specimen.Profile.Info.MainProfileNickname = "player";
        check(!policy.Eligible(specimen), "player scav remains standard policy");
        specimen.Profile.Info.Settings.Role = WildSpawnType.pmcBEAR;
        check(!policy.Eligible(specimen) && !policy.Eligible(null), "PMC and absent bot unchanged");

        foreach (var action in new[] { BotLogicDecision.lay, BotLogicDecision.holdPosition, BotLogicDecision.simplePatrol, BotLogicDecision.runToCover })
        {
            var system = reset(); var bot = Sniper(action);
            check(system.CanSleep(bot), "sniper can sleep: " + action);
            system.Add(bot); bot.gameObject.activeSelf = false;
            check(Log.Messages.Any(x => x.Contains("adapter=Sniper scav ready;")), "sniper sleep diagnostic");
            Time.time = 1;
            NativeGhostSystem.ScheduleBrain(bot.Brain.Agent, out var skip);
            check(!skip, "sniper original brain remains scheduled");
            AICoreActionResult<BotLogicDecision, CoreActionResultParams>? decision = new() { Action = action };
            NativeGhostSystem.GuardDecision(bot.Brain.Agent._strategy, ref decision);
            check(decision.HasValue && system.WakeReason(bot) == null, "sniper action remains permitted: " + action);
            var queries = NavMesh.Queries;
            for (var tick = 0; tick < 100; tick++) { Time.time += .1f; Time.frameCount++; system.Move(bot); }
            check(bot.Position == default && NavMesh.Queries == queries, "idle sniper keeps position without path searches");
            if (action == BotLogicDecision.runToCover)
            {
                bot.Mover.GoToPoint(new(10, 0, 0), false, .5f);
                for (var tick = 0; tick < 30; tick++) { Time.time += .1f; Time.frameCount++; system.Move(bot); }
                check(bot.Position.x > 2 && system.WakeReason(bot) == null, "sniper follows original cover order while Ghost");
            }
        }
        foreach (var mode in new[] { "enemy", "under-fire", "combat-layer", "role", "reload", "navmesh" })
        {
            var system = reset(); var bot = Sniper();
            if (mode == "enemy") bot.Memory.GoalEnemy = new();
            if (mode == "under-fire") bot.Memory.IsUnderFire = true;
            if (mode == "combat-layer") bot.Brain.BaseBrain.CurLayerInfo = new MarksmanEnemyLayer();
            if (mode == "standing") bot.GetPlayer.MovementContext.IsInPronePose = false;
            if (mode == "pose") bot.GetPlayer.PoseLevel = .5f;
            if (mode == "cover") bot.Memory.IsInCover = false;
            if (mode == "role") bot.Profile.Info.Settings.Role = WildSpawnType.assault;
            if (mode == "reload") bot.WeaponManager.Reload.Reloading = true;
            if (mode == "navmesh") NavMesh.Passable = false;
            check(!system.CanSleep(bot), "sniper sleep protection: " + mode);
        }
        foreach (var mode in new[] { "enemy", "under-fire", "combat-layer", "shoot" })
        {
            var system = reset(); var bot = Sniper();
            system.Add(bot); bot.gameObject.activeSelf = false;
            if (mode == "enemy") bot.Memory.GoalEnemy = new();
            if (mode == "under-fire") bot.Memory.IsUnderFire = true;
            if (mode == "combat-layer") bot.Brain.BaseBrain.CurLayerInfo = new MarksmanEnemyLayer();
            if (mode == "standing") bot.GetPlayer.MovementContext.IsInPronePose = false;
            if (mode == "prone-request") new BotLay { _owner = bot }.TryLay();
            AICoreActionResult<BotLogicDecision, CoreActionResultParams>? decision = new() { Action = mode == "shoot" ? BotLogicDecision.shootFromPlace : BotLogicDecision.lay };
            NativeGhostSystem.GuardDecision(bot.Brain.Agent._strategy, ref decision);
            check(!decision.HasValue && system.WakeReason(bot) != null, "sniper wakes before unsafe action: " + mode);
        }
        var coverSystem = reset(); var combatCover = Sniper(BotLogicDecision.runToCover);
        combatCover.Brain.BaseBrain.CurLayerInfo = new MarksmanEnemyLayer();
        check(!coverSystem.CanSleep(combatCover), "combat cover cannot borrow peaceful sniper permission");

        BotOwner StandbySniper(BotStandByType type = BotStandByType.goToSave)
        {
            var bot=Sniper(BotLogicDecision.standBy);
            bot.Brain.BaseBrain.CurLayerInfo=new StandByLogicLayer();
            bot.StandBy.StandByType=type;
            bot.StandBy.CurPoint=new(250,40,30);
            return bot;
        }
        check(!NativeGhostPolicy.Supports("standBy",null,false,false), "standby never gets generic permission");
        foreach(var standby in new[]{BotStandByType.goToSave,BotStandByType.paused,BotStandByType.active})
        foreach(var preference in new[]{true,false})
        {
            var bridge=reset(); var bot=StandbySniper(standby); bot.StandBy.CanDoStandBy=preference;
            var pos=bot.Position;
            var goal=bot.StandBy.CurPoint;
            check(bridge.CanSleep(bot),"peaceful standby sniper admitted: "+standby);
            check(bot.StandBy.CanDoStandBy==preference && bot.StandBy.StandByType==standby && bot.StandBy.CurPoint==goal,
                "eligibility is read-only, including before later group gates fail");
            bridge.Add(bot);
            check(bot.gameObject.activeSelf && bot.Position==pos && bot.StandBy.Activations==1,"handoff happens once before body deactivation without movement");
            check(!bot.StandBy.CanDoStandBy && bot.StandBy.StandByType==BotStandByType.active,"handoff releases the native standby layer");
            if(standby!=BotStandByType.active)check(bot.StandBy.CurPoint==null,"native Activate clears stale standby cover goal");
            bot.gameObject.activeSelf=false; Time.time=1;
            NativeGhostSystem.ScheduleBrain(bot.Brain.Agent,out var skip);
            check(!skip,"standby sniper keeps scheduled native decisions");
            AICoreActionResult<BotLogicDecision,CoreActionResultParams>? next=new(){Action=BotLogicDecision.standBy};
            NativeGhostSystem.GuardDecision(bot.Brain.Agent._strategy,ref next);
            check(next.HasValue && bridge.WakeReason(bot)==null,"cached released standby decision does not cause wake loop");
            var queries=NavMesh.Queries;
            for(int tick=0;tick<100;tick++){bot.StandBy.UpdateNode();Time.time+=.1f;bridge.Move(bot);}
            check(bot.StandBy.PhysicalNodeCalls==0 && bot.Position==pos && NavMesh.Queries==queries,"standby never runs cover/teleport operations or invents a route in Ghost");
            bot.Brain.BaseBrain.CurLayerInfo=new MarksmanTargetLayer(bot, 0);
            next=new(){Action=BotLogicDecision.simplePatrol};NativeGhostSystem.GuardDecision(bot.Brain.Agent._strategy,ref next);
            check(next.HasValue && bridge.WakeReason(bot)==null,"native patrol selection resumes after handoff");
            bot.Mover.GoToPoint(new(10,0,0),false,.5f);
            for(int tick=0;tick<20;tick++){Time.time+=.1f;Time.frameCount++;bridge.Move(bot);}
            check(bot.Position.x>1 && bridge.WakeReason(bot)==null,"sniper follows its subsequent native order in Ghost");
            check(bridge.Remove(bot) && bot.StandBy.CanDoStandBy==preference,"wake restores original standby preference");
            check(bot.StandBy.StandByType==BotStandByType.active,"wake does not restore stale native paused state near player");
            check(Log.Messages.Count(x=>x.Contains("sniper standby handoff"))==1,"handoff log emitted only once per entry");
        }
        foreach(var mode in new[]{"enemy","under-fire","combat-layer","role","memory","standby","reload","navmesh","inventory","door"})
        {
            var bridge=reset();var bot=StandbySniper();
            if(mode=="enemy")bot.Memory.GoalEnemy=new();
            if(mode=="under-fire")bot.Memory.IsUnderFire=true;
            if(mode=="combat-layer")bot.Brain.BaseBrain.CurLayerInfo=new MarksmanEnemyLayer();
            if(mode=="role")bot.Profile.Info.Settings.Role=WildSpawnType.assault;
            if(mode=="memory")bot.Memory=null;
            if(mode=="standby")bot.StandBy=null;
            if(mode=="reload")bot.WeaponManager.Reload.Reloading=true;
            if(mode=="navmesh")NavMesh.Passable=false;
            if(mode=="inventory")bot.Inventory.Events.Add(new EFT.InventoryLogic.ItemEventArgs());
            if(mode=="door")bot.DoorOpener.Interacting=true;
            check(!bridge.CanSleep(bot),"standby admission preserves protection: "+mode);
            check(bot.StandBy==null || bot.StandBy.Activations==0,"refused sniper never exits native standby: "+mode);
        }
        foreach(var mode in new[]{"enemy","under-fire","combat-layer","rearmed-flag","rearmed-state","shoot"})
        {
            var bridge=reset();var bot=StandbySniper();bridge.Add(bot);bot.gameObject.activeSelf=false;
            if(mode=="enemy")bot.Memory.GoalEnemy=new();
            if(mode=="under-fire")bot.Memory.IsUnderFire=true;
            if(mode=="combat-layer")bot.Brain.BaseBrain.CurLayerInfo=new MarksmanEnemyLayer();
            if(mode=="rearmed-flag")bot.StandBy.CanDoStandBy=true;
            if(mode=="rearmed-state")bot.StandBy.StandByType=BotStandByType.goToSave;
            AICoreActionResult<BotLogicDecision,CoreActionResultParams>? next=new(){Action=mode=="shoot"?BotLogicDecision.shootFromPlace:BotLogicDecision.standBy};
            NativeGhostSystem.GuardDecision(bot.Brain.Agent._strategy,ref next);
            if(next.HasValue)bot.StandBy.UpdateNode();
            check(!next.HasValue && bridge.WakeReason(bot)!=null && bot.StandBy.PhysicalNodeCalls==0,"standby wakes before unsafe body execution: "+mode);
            check(bot.StandBy.Activations==1,"no Activate call on inactive body: "+mode);
        }
        var teardown=reset();var torn=StandbySniper();teardown.Add(torn);torn.gameObject.activeSelf=false;NativeGhostSystem.Clear();
        check(torn.StandBy.CanDoStandBy && !NativeGhostSystem.HasSleepers,"raid cleanup restores standby preference and clears ownership");
        var failing=reset();var failed=StandbySniper();failed.StandBy.FailActivation=true;var threw=false;
        try { failing.Add(failed); } catch(InvalidOperationException) { threw=true;failing.Remove(failed); }
        check(threw && failed.gameObject.activeSelf && failed.StandBy.CanDoStandBy && !NativeGhostSystem.HasSleepers,"sleep recipe rollback restores preference after failed handoff");
        var costSystem=reset();var costBot=StandbySniper();costSystem.Add(costBot);costBot.gameObject.activeSelf=false;
        // Warm runtime type-name/JIT caches before measuring steady state.
        for(int i=0;i<10000;i++)NativeGhostMarksman.CanKeepStandByDecision(costBot,BotLogicDecision.standBy);
        var queriesBefore=NavMesh.Queries;
        var allocationsBefore=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<10000;i++)NativeGhostMarksman.CanKeepStandByDecision(costBot,BotLogicDecision.standBy);
        var allocated=GC.GetAllocatedBytesForCurrentThread()-allocationsBefore;
        Console.WriteLine($"Sniper standby guard: {allocated} bytes, {NavMesh.Queries-queriesBefore} queries for 10000 checks.");
        check(allocated==0 && NavMesh.Queries==queriesBefore,"standby decision guard adds no allocations or path queries across 10000 calls");
        reset();
    }
}

internal class MarksmanEnemyLayer { }
internal class StandByLogicLayer { }
