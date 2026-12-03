using EFT;
using Orbit.Systems;
using UnityEngine;
using UnityEngine.AI;

internal static class SniperCycleTests
{
    public static void Run(Action<bool,string> check, Func<NativeGhostSystem> reset)
    {
        BotOwner Bot()
        {
            var bot=new BotOwner();
            bot.Profile.Info.Settings.Role=WildSpawnType.marksman;
            bot.Brain.Agent._strategy=new BaseBrain{_owner=bot};
            bot.Brain.BaseBrain.CurLayerInfo=new MarksmanTargetLayer(bot,0);
            bot.Brain.LastDecision=BotLogicDecision.runToCover;
            bot.GetPlayer.PoseLevel=1;
            return bot;
        }
        void Select(BotOwner bot, NativeGhostSystem system, BotLogicDecision expected, Action firstTick = null)
        {
            var layer=(MarksmanTargetLayer)bot.Brain.BaseBrain.CurLayerInfo;
            AICoreActionResult<BotLogicDecision,CoreActionResultParams>? result=layer.GetDecision();
            check(layer.ShallUseNow() && result.Value.Action==expected,"real layer selects "+expected);
            NativeGhostSystem.GuardDecision(bot.Brain.Agent._strategy,ref result);
            check(result.HasValue && system.WakeReason(bot)==null,"guard accepts peaceful transition to "+expected);
            // AICoreAgent.Update commits LastResult after the new node has run.
            firstTick?.Invoke();
            bot.Brain.LastDecision=result.Value.Action;
        }
        foreach(var entry in new[]{"already-prone","standing-lay","walking"})
        {
            var system=reset();var bot=Bot();
            bot.Memory.IsInCover=entry!="walking";
            bot.GetPlayer.MovementContext.IsInPronePose=entry=="already-prone";
            if(entry=="already-prone")bot.GetPlayer.PoseLevel=0;
            bot.Brain.LastDecision=((MarksmanTargetLayer)bot.Brain.BaseBrain.CurLayerInfo).GetDecision().Action;
            check(system.CanSleep(bot),"admit actual layer state: "+entry);
            system.Add(bot);bot.gameObject.activeSelf=false;
            if(entry=="walking")
            {
                bot.Mover.GoToPoint(new(10,0,0),false,.5f);
                for(int i=0;i<15;i++){Time.time+=.1f;system.Move(bot);}
                check(bot.Position.x>1,"native cover order moves before lay");
            }
            bot.Memory.IsInCover=true;
            var node=new LayNode(bot);
            Time.time += .25f;
            Select(bot,system,BotLogicDecision.lay,()=>node.UpdateNodeByBrain(null));
            check(system.WakeReason(bot)==null,"first peaceful LayNode tick accepts the newly validated decision: "+entry);
            var queries=NavMesh.Queries;
            var initialPose=bot.GetPlayer.PoseLevel;
            for(int i=0;i<600;i++)
            {
                Time.time+=.25f;
                NativeGhostSystem.ScheduleBrain(bot.Brain.Agent,out var skip);
                if(!skip)node.UpdateNodeByBrain(null);
            }
            check(system.WakeReason(bot)==null && bot.BotLay.Calls==0,"150s actual LayNode never starts physical prone or wakes: "+entry);
            check(bot.DangerPointsData.Calls>0 && bot.LookData.Calls>0,"native peaceful observation continues");
            check(bot.GetPlayer.PoseLevel==initialPose && NavMesh.Queries==queries,"lay leaves physical posture untouched without path queries");
            check(Log.Messages.Count(x=>x.Contains("sniper posture deferred"))==(entry=="already-prone"?0:1),"posture report bounded to one per entry");

            bot.BotLay.CanProne=false;
            Select(bot,system,BotLogicDecision.holdPosition);
            check(!bot.BotLay.TryLay() && bot.BotLay.Calls==0 && system.WakeReason(bot)==null,"HoldPosition's optional TryLay is also deferred");
            bot.Memory.IsInCover=false;
            Select(bot,system,BotLogicDecision.runToCover);
            var old=bot.Position;
            bot.Mover.GoToPoint(old+new Vector3(10,0,0),false,.5f);
            for(int i=0;i<20;i++){Time.time+=.1f;system.Move(bot);}
            check(bot.Position.x>old.x+1,"leaving overwatch resumes native cover travel");
            bot.Memory.IsInCover=true;bot.BotLay.CanProne=true;
            Time.time += 3f;
            Select(bot,system,BotLogicDecision.lay,()=>node.UpdateNodeByBrain(null));
            check(system.WakeReason(bot)==null,"returning to lay defers posture before LastResult is committed");
            check(system.Remove(bot),"wake releases ghost ownership");
            bot.gameObject.activeSelf=true;bot.GetPlayer.MovementContext.IsInPronePose=false;
            Time.time+=3;
            node.UpdateNodeByBrain(null);
            check(bot.BotLay.Calls==1 && bot.GetPlayer.MovementContext.IsInPronePose,"original LayNode can settle physical posture again after wake");
        }
        foreach(var mode in new[]{"enemy","under-fire","combat-layer","other-role","reload","underbarrel"})
        {
            var system=reset();var bot=Bot();bot.Memory.IsInCover=true;bot.Brain.LastDecision=BotLogicDecision.lay;
            system.Add(bot);bot.gameObject.activeSelf=false;
            if(mode=="enemy")bot.Memory.GoalEnemy=new(){IsVisible=true,CanShoot=true};
            if(mode=="under-fire")bot.Memory.IsUnderFire=true;
            if(mode=="combat-layer")bot.Brain.BaseBrain.CurLayerInfo=new MarksmanEnemyLayer();
            if(mode=="other-role")bot.Profile.Info.Settings.Role=WildSpawnType.assault;
            if(mode=="reload")bot.WeaponManager.HaveBullets=false;
            if(mode=="underbarrel"){bot.WeaponManager.UnderbarrelLauncherController.IsActive=true;bot.WeaponManager.UnderbarrelLauncherController.NeedsReload=true;}
            AICoreActionResult<BotLogicDecision,CoreActionResultParams>? result=new(){Action=BotLogicDecision.lay};
            NativeGhostSystem.GuardDecision(bot.Brain.Agent._strategy,ref result);
            var node=new LayNode(bot);
            Time.time=4;
            if(result.HasValue)node.UpdateNodeByBrain(null);
            check(system.WakeReason(bot)!=null && bot.BotLay.Calls==0 && node._aiming.Calls==0,"real node cannot fight or change body asleep: "+mode);
            check(bot.WeaponManager.Reload.Calls==0 && bot.WeaponManager.UnderbarrelLauncherController.Calls==0,"weapon operations still intercepted: "+mode);
        }
        {
            var native=reset();var scav=Bot();
            scav.Profile.Info.Settings.Role=WildSpawnType.assault;
            scav.Profile.Info.MainProfileNickname="SPT AI scav";
            scav.Brain.BaseBrain.CurLayerInfo=new PatrolAssaultLayer();
            scav.Brain.LastDecision=BotLogicDecision.simplePatrol;
            var brain=scav.Brain.Agent._strategy;
            check(native.CanSleep(scav),"native patrol accepts AI scav even with SPT player-scav marker");
            native.Add(scav);scav.gameObject.activeSelf=false;
            scav.Mover.GoToPoint(new(10,0,0),false,.5f);
            for(int i=0;i<30;i++){Time.time+=.1f;native.Move(scav);}
            check(scav.Position.x>2 && ReferenceEquals(brain,scav.Brain.Agent._strategy) && native.WakeReason(scav)==null,"Agent-less scav retains brain and follows native route");
            check(native.Remove(scav),"native scav ownership released on wake");
        }
        var cost=reset();var specimen=Bot();specimen.Brain.LastDecision=BotLogicDecision.lay;
        cost.Add(specimen);specimen.gameObject.activeSelf=false;
        for(int i=0;i<10000;i++)NativeGhostSystem.DeferProne(specimen);
        var before=GC.GetAllocatedBytesForCurrentThread();var queryBefore=NavMesh.Queries;
        for(int i=0;i<10000;i++)NativeGhostSystem.DeferProne(specimen);
        var bytes=GC.GetAllocatedBytesForCurrentThread()-before;
        check(bytes==0 && NavMesh.Queries==queryBefore,"prone deferral allocates nothing and performs no path queries in steady state");
        Console.WriteLine($"Sniper posture guard: {bytes} bytes, {NavMesh.Queries-queryBefore} queries for 10000 calls.");
        reset();
    }
}
