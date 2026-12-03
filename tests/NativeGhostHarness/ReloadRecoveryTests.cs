using EFT;
using EFT.InventoryLogic;
using Orbit.Helpers;
using Orbit.Systems;
using UnityEngine;

static class ReloadRecoveryTests
{
    internal static void Run(Action<bool,string> check, Func<NativeGhostSystem> create)
    {
        (NativeGhostSystem system, BotOwner bot, Player.FirearmController hands) Setup(bool failFlag = false)
        {
            var system=create();PerformanceJournal.Events.Clear();var bot=new BotOwner();bot.Brain.LastDecision=BotLogicDecision.simplePatrol;
            bot.Brain.Agent._strategy=new BaseBrain { _owner=bot };
            var weapon=new Weapon();var hands=new Player.FirearmController { Item=weapon,CurrentHandsOperation=new Player.FirearmController.Idling() };
            bot.GetPlayer.HandsController=hands;bot.WeaponManager.ShootController=hands;bot.WeaponManager.CurrentWeapon=weapon;
            var reload=bot.WeaponManager.Reload;reload._weapon=weapon;reload.Reloading=true;reload._reloadFailDebug=failFlag;
            return(system,bot,hands);
        }
        void Tick(NativeGhostSystem system,BotOwner bot,float start,float end)
        { for(var t=start;t<=end;t+=.5f){Time.time=t;system.CanSleep(bot);} }
        foreach(var failedBefore in new[]{false,true})
        {
            var(system,bot,hands)=Setup(failedBefore);
            Tick(system,bot,0,49.5f);check(bot.WeaponManager.Reload.Reloading,"young-style stale state needs age and stable confirmation");
            Time.time=50;check(system.CanSleep(bot),"stale reload recovered before admission");
            check(!bot.WeaponManager.Reload.Reloading&&bot.WeaponManager.Reload.WatchdogCalls==1,"watchdog invoked once with previous failure="+failedBefore);
            check(hands.Item.Magazine.Count==29&&hands.Item.ChamberAmmoCount==1&&bot.GetPlayer.InventoryController.Transactions==0,"no ammunition or inventory change");
            check(ReferenceEquals(hands.CurrentHandsOperation,hands.CurrentOperation)&&hands.CurrentOperation is Player.FirearmController.Idling,"idle hands preserved");
            check(PerformanceJournal.Events.Any(x=>x.Contains("state=recovered")&&x.Contains(failedBefore?"idle-flag-reset":"native-timeout")),"recovery retained in performance journal");
        }
        foreach(var block in new[]{"reload","unknown-operation","pending-idle","animation","interaction","launcher","inventory","weapon","controller","destroyed","hands-missing","operation-missing","combat","under-fire","inactive","dead","medicine","grenade","weapon-switch","door","snapshot-error","invalid-age"})
        {
            var(system,bot,hands)=Setup();
            switch(block)
            {
                case "reload":hands.CurrentHandsOperation=new Player.FirearmController.BaseReloadOperation();break;
                case "unknown-operation":hands.CurrentHandsOperation=new Player.FirearmController.FirearmOperation();break;
                case "pending-idle":((Player.FirearmController.Idling)hands.CurrentOperation).Pending=true;break;
                case "animation":hands.Processing=true;break;
                case "interaction":hands.Interaction=true;break;
                case "launcher":hands.Launcher=true;break;
                case "inventory":bot.GetPlayer.InventoryController.Events.Add(new());break;
                case "weapon":bot.WeaponManager.CurrentWeapon=new();break;
                case "controller":bot.WeaponManager.ShootController=new();break;
                case "destroyed":hands.Destroyed=true;break;
                case "hands-missing":bot.GetPlayer.HandsController=null;break;
                case "operation-missing":hands.CurrentHandsOperation=null;break;
                case "combat":bot.Memory.GoalEnemy=new();break;
                case "under-fire":bot.Memory.IsUnderFire=true;break;
                case "inactive":bot.gameObject.activeSelf=false;break;
                case "dead":bot.IsDead=true;break;
                case "medicine":bot.Medecine.Using=true;break;
                case "grenade":bot.WeaponManager.Grenades.ThrowindNow=true;break;
                case "weapon-switch":bot.WeaponManager.Selector.IsWeaponReady=false;break;
                case "door":bot.DoorOpener.Interacting=true;break;
                case "snapshot-error":hands.ThrowSnapshot=true;break;
                case "invalid-age":bot.WeaponManager.Reload._reloadStartTime=float.NaN;break;
            }
            Tick(system,bot,0,120);
            check(bot.WeaponManager.Reload.Reloading&&bot.WeaponManager.Reload.WatchdogCalls==0,"do not recover "+block);
            check(Log.Messages.Count(x=>x.StartsWith("NATIVE RELOAD:"))<=5,"bounded reports "+block);
        }
        // Native age alone is insufficient: recent progress, changing hands or missing polls reset stability.
        foreach(var change in new[]{"ammo","magazine","operation","restart","gap","combat","inventory"})
        {
            var(system,bot,hands)=Setup();Tick(system,bot,45,49);
            switch(change)
            {
                case "ammo":hands.Item.Magazine.Count++;break;
                case "magazine":hands.Item.Magazine=new();break;
                case "operation":hands.CurrentHandsOperation=new Player.FirearmController.Idling();break;
                case "restart":bot.WeaponManager.Reload.Reloading=true;break;
                case "combat":bot.Memory.GoalEnemy=new();break;
                case "inventory":bot.GetPlayer.InventoryController.Events.Add(new());break;
            }
            Time.time=change=="gap"?60:49.5f;system.CanSleep(bot);
            Time.time+=.5f;system.CanSleep(bot);
            check(bot.WeaponManager.Reload.Reloading,"progress/uncertainty restarts stability: "+change);
        }
        // A true reload may finish late; wait five quiet seconds after physical completion.
        {
            var(system,bot,hands)=Setup(true);hands.CurrentHandsOperation=new Player.FirearmController.BaseReloadOperation();
            Tick(system,bot,0,120);hands.CurrentHandsOperation=new Player.FirearmController.Idling();
            Tick(system,bot,120.5f,125);check(bot.WeaponManager.Reload.Reloading,"do not clear at physical transition");
            Time.time=125.5f;check(system.CanSleep(bot),"recovery only after real operation finishes");
        }
        // Removed bots and raid teardown must not retain stable-age observations.
        foreach(var clear in new[]{false,true})
        {
            var(system,bot,hands)=Setup();Tick(system,bot,45,49);
            if(clear)NativeGhostDiagnostics.Clear();else NativeGhostDiagnostics.Forget(bot);
            Time.time=50;system.CanSleep(bot);check(bot.WeaponManager.Reload.Reloading,"lifecycle reset="+clear);
        }
        // Both native reload types have a conservative 45-second minimum.
        {
            var(system,bot,hands)=Setup();bot.WeaponManager.Reload._reloadType=BotReload.EReloadType.AmmoReload;
            Tick(system,bot,0,49.5f);check(bot.WeaponManager.Reload.Reloading,"internal reload is not shortened");
            Time.time=50;check(system.CanSleep(bot),"old idle internal reload can recover");
        }
        // Healthy bots do not create observations or per-poll allocations.
        {
            var(system,bot,hands)=Setup();bot.WeaponManager.Reload.Reloading=false;
            for(var i=0;i<10000;i++)NativeReloadRecovery.BeforeSleep(bot);
            _=GC.GetAllocatedBytesForCurrentThread();
            var before=GC.GetAllocatedBytesForCurrentThread();
            for(var i=0;i<10000;i++)NativeReloadRecovery.BeforeSleep(bot);
            var allocated=GC.GetAllocatedBytesForCurrentThread()-before;
            check(allocated==0,"healthy reload guard allocates nothing: "+allocated);
            check(bot.WeaponManager.Reload.WatchdogCalls==0,"healthy guard never invokes watchdog");
        }
        // Recovery must not shorten the engine's existing reload cooldown.
        {
            var(system,bot,hands)=Setup();bot.WeaponManager.Reload._nextReloadTime=75;
            Tick(system,bot,45,50);
            check(!bot.WeaponManager.Reload.Reloading&&bot.WeaponManager.Reload._nextReloadTime==75,"existing longer cooldown preserved");
        }
        NativeReloadRecovery.Clear();
    }
}

namespace Orbit.Helpers
{
    enum TransitionPhase { NativeBindings, HearingTypeLookup, HearingCompile, HearingComponentRead, HearingCategory, WakeNavigation, OptionalTypeLookup }
    readonly struct NoTiming : IDisposable { public void Dispose() {} }
    static class TransitionPerformance { internal static NoTiming Measure(TransitionPhase phase)=>new(); }
    static class PerformanceJournal
    {
        internal static readonly List<string> Events=new();
        internal static void Event(string kind,string profileId=null,string detail=null,int squadId=-1)=>Events.Add(kind+" "+detail);
        internal static NoTiming Measure(TransitionPhase phase,string kind,string detail=null,string profile=null,bool always=false)=>new();
    }
}
