using EFT;
using Orbit.Systems;
using UnityEngine;
using UnityEngine.AI;

internal static class HearingTests
{
    internal static void Run(Action<bool,string> check, Func<NativeGhostSystem> reset)
    {
        BotOwner Bot(WildSpawnType role = WildSpawnType.assault) {
            var b = new BotOwner(); b.Profile.Info.Settings.Role = role;
            b.Brain.LastDecision = BotLogicDecision.simplePatrol;
            b.Brain.Agent._strategy = new BaseBrain { _owner = b }; return b;
        }
        void Sleep(NativeGhostSystem system, BotOwner b) { system.Add(b); b.gameObject.activeSelf=false; }
        void Step(NativeGhostSystem system, BotOwner b, int count) {
            for(int i=0;i<count;i++) { Time.frameCount++; Time.time+=.1f; system.Move(b); }
        }
        var cases = new (WildSpawnType Role,GhostHearingCategory Category)[] {
            (WildSpawnType.assault,GhostHearingCategory.Scav), (WildSpawnType.marksman,GhostHearingCategory.None),
            (WildSpawnType.bossKnight,GhostHearingCategory.Goons), (WildSpawnType.followerBigPipe,GhostHearingCategory.Goons),
            (WildSpawnType.followerBirdEye,GhostHearingCategory.Goons), (WildSpawnType.bossSanitar,GhostHearingCategory.Bosses),
            (WildSpawnType.bossPartisan,GhostHearingCategory.Bosses), (WildSpawnType.sectantPriest,GhostHearingCategory.Cultists),
            (WildSpawnType.pmcBot,GhostHearingCategory.Raiders), (WildSpawnType.exUsec,GhostHearingCategory.Rogues),
            (WildSpawnType.arenaFighter,GhostHearingCategory.Bloodhounds), (WildSpawnType.pmcBEAR,GhostHearingCategory.Pmc),
            ((WildSpawnType)10,GhostHearingCategory.OtherVanilla), ((WildSpawnType)13715,GhostHearingCategory.Isb),
            ((WildSpawnType)848424,GhostHearingCategory.BlackDivision), ((WildSpawnType)50000,GhostHearingCategory.None),
            ((WildSpawnType)658400,GhostHearingCategory.ArmyOfTwo), ((WildSpawnType)658401,GhostHearingCategory.ArmyOfTwo),
        };
        foreach(var c in cases) check(GhostHearingPolicy.Category(Bot(c.Role))==c.Category,"hearing family "+c.Role);
        var playerScav=Bot(); playerScav.Profile.Info.MainProfileNickname="Player";
        check(GhostHearingPolicy.Category(playerScav)==GhostHearingCategory.PlayerScav,"player scav retains own category");
        foreach(var role in new[]{WildSpawnType.followeruntar,WildSpawnType.ruafRifleman}) {
            var b=Bot(role); var expected=role==WildSpawnType.followeruntar?GhostHearingCategory.UntarHunters:GhostHearingCategory.RuafHunters;
            check(GhostHearingPolicy.Category(b)==GhostHearingCategory.None,"ordinary faction excluded");
            b.Hunt=new(){active=true}; check(GhostHearingPolicy.Category(b)==expected,"active faction hunt enabled");
            if(role==WildSpawnType.followeruntar) b.Components.Add(typeof(TacticalToasterUNTARGH.Components.BotUntarManager),new TacticalToasterUNTARGH.Components.BotUntarManager());
            else b.Components.Add(typeof(RUAFComeHome.Components.BotRuafManager),new RUAFComeHome.Components.BotRuafManager());
            check(GhostHearingPolicy.Category(b)==GhostHearingCategory.None,"assigned checkpoint overrides hunt flag");
        }
        var legacy=Bot(WildSpawnType.pmcBot); legacy.SpawnProfileData.SpawnParams.Id_spawn="hunt";
        Orbit.Brain.OrbitBrainLayer.LegacyUntarHunts=true;
        check(GhostHearingPolicy.Category(legacy)==GhostHearingCategory.UntarHunters,"legacy UNTAR hunt");
        Orbit.Brain.OrbitBrainLayer.LegacyUntarHunts=false;
        check(GhostHearingPolicy.Category(legacy)==GhostHearingCategory.None,"unidentified hunt excluded");
        var rvr=Bot(WildSpawnType.exUsec); rvr.BotsGroup=new(); RoguesVRaiders.SquadRegistry.Members.Add(rvr);
        check(GhostHearingPolicy.Category(rvr)==GhostHearingCategory.RoguesVsRaiders,"RvR registry overrides base rogue");
        RoguesVRaiders.SquadRegistry.Members.Remove(rvr);
        rvr.Profile.Info.Settings.Role=WildSpawnType.pmcBot;
        RoguesVRaiders.SquadRegistry.Members.Add(rvr);
        check(GhostHearingPolicy.Category(rvr)==GhostHearingCategory.RoguesVsRaiders,"RvR registry overrides base raider too");
        RoguesVRaiders.SquadRegistry.Members.Remove(rvr);

        var sniperSystem=reset(); var sniper=Bot(WildSpawnType.marksman); Sleep(sniperSystem,sniper);
        check(!sniperSystem.Investigate(new[]{sniper},new(15,0,0)),"sniper hearing excluded while native Ghost stays supported");
        sniper.Profile.Info.MainProfileNickname="Player";
        sniper.BotsGroup=new(); RoguesVRaiders.SquadRegistry.Members.Add(sniper);
        check(GhostHearingPolicy.Category(sniper)==GhostHearingCategory.None,"sniper cannot bypass exclusion with a mod group or profile tag");
        RoguesVRaiders.SquadRegistry.Members.Remove(sniper);

        var system=reset(); var bot=Bot();
        bot.Mover.ActualPathController.SetPath(bot,bot.Position,new(0,0,20)); Sleep(system,bot);
        check(system.Investigate(new[]{bot},new(15,0,0)),"native investigation starts");
        check(system.IsInvestigating(bot) && !bot.gameObject.activeSelf,"investigation keeps body ghosted");
        check(NativeGhostSystem.ScheduleBrain(bot.Brain.Agent,out var skip)&&skip,"native action paused during detour");
        Step(system,bot,170);
        check(!system.IsInvestigating(bot) && bot.Position.x>10 && system.WakeReason(bot)==null,"arrives, searches and resumes without wake");
        Step(system,bot,180);
        check(Vector3.Distance(bot.Position,new(0,0,20))<.6f,"original destination reached after detour");

        foreach(var order in new[]{"point","way","repeat","cancel"}) {
            system=reset(); bot=Bot(); bot.Mover.ActualPathController.SetPath(bot,bot.Position,new(0,0,20)); Sleep(system,bot);
            check(system.Investigate(new[]{bot},new(15,0,0)),"start before "+order);
            if(order=="point") NativeGhostSystem.TryMoveOrder(bot.Mover,new(0,0,20),.5f,out _);
            if(order=="way") NativeGhostSystem.AllowWayOrder(bot.Mover,new[]{bot.Position,new Vector3(0,0,20)},.5f);
            if(order=="repeat") NativeGhostSystem.TryRepeatGoal(bot.Mover,new(0,0,20),out _);
            if(order=="cancel") NativeGhostSystem.CancelMoveOrder(bot.Mover);
            check(bot.Mover.TargetPoint==new Vector3(15,0,0),"external order cannot replace detour "+order);
            Step(system,bot,350);
            check(!system.IsInvestigating(bot) && system.WakeReason(bot)==null,"detour finishes "+order);
            check(order=="cancel" ? bot.Position.x>10 && bot.Position.z==0 : Vector3.Distance(bot.Position,new(0,0,20))<.6f,"latest mission retained "+order);
        }
        foreach(var failure in new[]{"partial","height","danger","budget","busy","combat","pin","awake","excluded-member"}) {
            system=reset(); bot=Bot(); Sleep(system,bot); var group=new List<BotOwner>{bot};
            if(failure=="partial") NavMesh.Planner=(a,b)=>(NavMeshPathStatus.PathPartial,new[]{a,b});
            if(failure=="height") NavMesh.Sampler=p=>p+new Vector3(0,5,0);
            if(failure=="danger") Orbit.Navigation.DangerZones.Inside=true;
            if(failure=="budget") while(NativeGhostNavigation.TakeQuery()){}
            if(failure=="busy") bot.Medecine.Using=true;
            if(failure=="combat") bot.Memory.IsUnderFire=true;
            if(failure=="pin") system.Pin(bot,100);
            if(failure=="awake") bot.gameObject.activeSelf=true;
            if(failure=="excluded-member") {var guard=Bot(WildSpawnType.followeruntar); Sleep(system,guard); group.Add(guard);}
            check(!system.Investigate(group,new(15,0,0)) && !system.IsInvestigating(bot),"no partial detour on "+failure);
        }
        foreach(var combat in new[]{false,true}) {
            system=reset(); bot=Bot(); bot.Mover.ActualPathController.SetPath(bot,bot.Position,new(0,0,20)); Sleep(system,bot);
            check(system.Investigate(new[]{bot},new(15,0,0)),"start wake case"); Step(system,bot,10);
            bot.Memory.IsUnderFire=combat; system.Remove(bot); bot.gameObject.activeSelf=true;
            NativeGhostSystem.ResyncAfterWake(bot);
            check(!system.IsInvestigating(bot),"wake removes hearing state");
            check(combat ? bot.Mover.TargetPoint==null : bot.Mover.TargetPoint==new Vector3(0,0,20),"wake restores mission only outside combat");
        }
        system=reset(); bot=Bot(); Sleep(system,bot); bot.Mover.DestMoveSpeed=0; bot.Mover.TargetPose=0;
        check(system.Investigate(new[]{bot},new(15,0,0)),"stationary vanilla bot can investigate");
        Step(system,bot,350);
        check(!system.IsInvestigating(bot) && bot.Mover.DestMoveSpeed==0 && bot.Mover.TargetPose==0 && bot.Position.magnitude<.6f,"stationary bot returns to post with its posture and movement settings preserved");
        reset();
    }
}
