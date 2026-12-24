using EFT;
using UnityEngine;

public class AdvAssaultTargetLayer { }
internal static class RuafCoverTests
{
    internal static void Run(Action<bool,string> check, Func<NativeGhostSystem> reset)
    {
        Log.CaptureDebug=true;
        BotOwner Create()
        {
            var b=new BotOwner();b.Profile.Info.Settings.Role=WildSpawnType.ruafRifleman;
            b.Brain.LastDecision=(BotLogicDecision)9021;
            b.Brain.Agent._strategy=new BaseBrain{_owner=b,CurLayerInfo=new AdvAssaultTargetLayer()};
            b.Components[typeof(RUAFComeHome.Components.BotRuafManager)]=new RUAFComeHome.Components.BotRuafManager();
            return b;
        }
        foreach(var action in new[]{BotLogicDecision.runToCover,BotLogicDecision.goToCoverPoint})
        {
            var system=reset();var b=Create();check(system.CanSleep(b),"RUAF checkpoint starts in Ghost");
            system.Add(b);b.gameObject.activeSelf=false;system.Pin(b,2);
            Time.time=1;NativeGhostSystem.ScheduleBrain(b.Brain.Agent,out var skip);check(skip,"fight keeps brain pinned");
            Time.time=2.1f;NativeGhostSystem.ScheduleBrain(b.Brain.Agent,out skip);check(!skip,"brain resumes after simulated fight");
            AICoreActionResult<BotLogicDecision,CoreActionResultParams>? result=new(){Action=action};
            NativeGhostSystem.GuardDecision(b.Brain.Agent._strategy,ref result);
            check(result?.Action==action&&system.WakeReason(b)==null,"Stal/Altay cover transition stays Ghost");
            b.Brain.LastDecision=action;b.Mover.ActualPathController.SetPath(b,b.Position,new(2,0,0));
            for(var i=0;i<40;i++){Time.time+=.1f;Time.frameCount++;system.Move(b);}
            check(Vector3.Distance(b.Position,new(2,0,0))<.11f,"native cover route executes asleep");
            check(system.WakeReason(b)==null,"cover arrival does not wake group");
            check(Log.Messages.Any(x=>x.Contains("NATIVE GHOST COVER:")),"cover transition has bounded context log");
            system.Remove(b);b.gameObject.activeSelf=true;
            check(system.CanSleep(b),"awake checkpoint guard can sleep on same safe cover action");
        }
        foreach(var mode in new[]{"enemy","under-fire","no-checkpoint","invalid-checkpoint","other-faction","combat-layer","heal","grenade","medicine","no-voxel"})
        {
            var system=reset();var b=Create();system.Add(b);b.gameObject.activeSelf=false;
            var action=BotLogicDecision.runToCover;
            switch(mode)
            {
                case "enemy":b.Memory.GoalEnemy=new();break;
                case "under-fire":b.Memory.IsUnderFire=true;break;
                case "no-checkpoint":b.Components.Clear();break;
                case "invalid-checkpoint":((RUAFComeHome.Components.BotRuafManager)b.Components[typeof(RUAFComeHome.Components.BotRuafManager)]).Assigned=false;break;
                case "other-faction":system.Remove(b);b.Profile.Info.Settings.Role=WildSpawnType.assault;b.Components.Clear();system.Add(b);break;
                case "combat-layer":b.Brain.BaseBrain.CurLayerInfo=new CombatCoverLayer();break;
                case "heal":action=BotLogicDecision.heal;break;
                case "grenade":b.WeaponManager.Grenades.ThrowindNow=true;break;
                case "medicine":b.Medecine.Using=true;break;
                case "no-voxel":b.VoxelesPersonalData.CurVoxel=null;break;
            }
            AICoreActionResult<BotLogicDecision,CoreActionResultParams>? result=new(){Action=action};
            NativeGhostSystem.GuardDecision(b.Brain.Agent._strategy,ref result);
            check(!result.HasValue&&system.WakeReason(b)!=null,"RUAF keeps real body/combat guard: "+mode);
        }
        Log.CaptureDebug=false;
    }
}
