using EFT;
using Orbit.Entities;
using Orbit.Systems;
using UnityEngine;

internal static class SpawnGroupTests
{
    private static (DormancySystem sys, BotOwner ready, BotOwner loading, Agent ghost, Squad squad) Setup()
    {
        Time.time=1000;
        var sys=new DormancySystem();
        sys._gameWorld.AllAlivePlayersList.Add(new(){AIData=new(){IsAI=false},Position=new(0,0,0)});
        var group=new Group();
        BotOwner Raider(float x)=>new(){BotsGroup=group,GetPlayer=new(){Position=new(x,0,0),Profile=new(){Info=new(){Settings=new(){Role=WildSpawnType.pmcBot}}}}};
        var ready=Raider(380);var loading=Raider(385);loading.BotState=EBotState.PreActive;
        group.Members.AddRange(new[]{ready,loading,Raider(382),Raider(383)});
        foreach(var member in group.Members){sys.AddNative(member);sys.RegisterSpawn(member);}
        var ghost=new Agent{IsDormant=true,Bot=new(){GetPlayer=new(){Position=new(430,0,0)}}};
        var squad=new Squad{Members=new(){ghost}};sys.Add(ghost);
        return(sys,ready,loading,ghost,squad);
    }

    internal static void Run(Action<bool,string> check)
    {
        {
            var (sys,ready,loading,ghost,squad)=Setup();
            sys.Run(new(){ghost},new(){squad});
            check(NativeGhostDiagnostics.LastRefusal=="bot-state","mixed RvR squad still waits for actual initialization");
            check(ghost.IsDormant,"raid155: Active Raider cannot wake old Ghost while mate is PreActive");
            check(ready.gameObject.activeSelf && loading.gameObject.activeSelf,"initialization is not frozen by sleeping unfinished bodies");
            check(sys.DeferSpawnContact(new(){Owner=ready,Person=ghost.Player}),"new Raider cannot acquire existing Ghost during the hold");
            Time.time+=.5f;loading.BotState=EBotState.Active;
            sys.Run(new(){ghost},new(){squad});
            check(ready.BotsGroup.Members.All(sys._vanillaDormant.Contains),"all four Raiders enter Ghost on next poll");
            check(ghost.IsDormant&&ghost.Bot.Activations==0,"old neighbour stayed asleep through admission");
            check(!sys.DeferSpawnContact(new(){Owner=ready,Person=ghost.Player}),"Ghost simulation is not intercepted after admission");
            sys.WakeNative(ready,new(GhostWakeCause.NativeFallback,"test fallback"));
            sys.RegisterSpawn(ready);
            check(!sys.DeferSpawnContact(new(){Owner=ready,Person=ghost.Player}),"first admission consumes spawn protection even before eight seconds");
        }
        {
            var (sys,ready,loading,ghost,squad)=Setup();
            var candidate=new Agent{Bot=new(){GetPlayer=new(){Position=new(425,0,0)}}};
            var candidateSquad=new Squad{Members=new(){candidate}};sys.Add(candidate);
            sys.Run(new(){ghost,candidate},new(){squad,candidateSquad});
            check(candidate.IsDormant,"initializing group does not block another safe group's sleep plan");
            check(ghost.IsDormant,"no cascade via newly admitted neighbour");
        }
        {
            var (sys,ready,loading,ghost,squad)=Setup();
            var oldNative=new BotOwner{GetPlayer=new(){Position=new(435,0,0)}};
            sys.AddNative(oldNative,true);oldNative.gameObject.SetActive(false);
            sys.Run(new(){ghost},new(){squad});
            check(sys._vanillaDormant.Contains(oldNative)&&oldNative.Activations==0,"existing native Ghost also stays asleep");
            check(sys.DeferSpawnContact(new(){Owner=ready,Person=oldNative.GetPlayer}),"existing native Ghost cannot become the initial real enemy");
            oldNative.Memory.GoalEnemy=new();oldNative.GetPlayer.HealthController.Hp=350;
            check(sys.DeferSpawnContact(new(){Owner=ready,Person=oldNative.GetPlayer}),"ongoing simulated fight does not require waking its participant");
        }
        foreach(var mode in new[]{"timeout","human","scope","hurt-member","combat-member","under-fire-member","grenade-member","medicine-member","old-member","disabled","spectator","real-fights","wake-preferred","floor","ineligible-role","opt-out-member"})
        {
            var (sys,ready,loading,ghost,squad)=Setup();
            switch(mode)
            {
                case "timeout":Time.time+=8;break;
                case "human":sys._gameWorld.AllAlivePlayersList[0].Position=new(300,0,0);break;
                case "scope":loading.Scoped=true;break;
                case "hurt-member":loading.GetPlayer.HealthController.Hp=400;break;
                case "combat-member":loading.Memory.GoalEnemy=new();break;
                case "under-fire-member":loading.Memory.IsUnderFire=true;break;
                case "grenade-member":loading.WeaponManager.Grenades.ThrowindNow=true;break;
                case "medicine-member":loading.Medecine.Using=true;break;
                case "old-member":Time.time+=9;ready=new(){BotsGroup=loading.BotsGroup,GetPlayer=new(){Position=new(380,0,0)}};loading.BotsGroup.Members.Add(ready);sys.AddNative(ready);sys.RegisterSpawn(ready);break;
                case "disabled":sys._enabled=false;break;
                case "spectator":sys._spectatorSuspended=true;break;
                case "real-fights":sys._fightsMode=DormancySystem.GhostFightsMode.Real;break;
                case "wake-preferred":sys._cfg.GhostAwakeBehavior="wake_ghost";break;
                case "floor":sys._minAwakeBots=1;ready.Profile.Info.Settings.Role=WildSpawnType.pmcBEAR;break;
                case "ineligible-role":loading.Profile.Info.Settings.Role=WildSpawnType.shooterBTR;break;
                case "opt-out-member":loading.Profile.Info.Settings.Role=WildSpawnType.exUsec;sys._cfg.AllowGhostByType["Rogue"]=false;break;
            }
            check(!sys.DeferSpawnContact(new(){Owner=ready,Person=ghost.Player}),"contact protection releases: "+mode);
            // Exercise the production coordinator even when its usual caller would skip a disabled mode.
            sys.Run(new(){ghost},new(){squad});
            check(ghost.IsDormant==(mode=="ineligible-role"),"normal coordinator policy takes precedence over initialization: "+mode);
        }
        foreach(var mode in new[]{"awake-target","target-human-near","target-scoped","awake-target-member","target-under-fire","visible","seen","fired","human-target"})
        {
            var (sys,ready,loading,ghost,squad)=Setup();
            var contact=new EnemyInfo{Owner=ready,Person=ghost.Player};
            switch(mode)
            {
                case "awake-target":sys.DormantProfileIds.Remove(ghost.Player.ProfileId);break;
                case "target-human-near":ghost.Player.Position=new(100,0,0);break;
                case "target-scoped":ghost.Bot.Scoped=true;break;
                case "awake-target-member":ghost.Bot.BotsGroup=new();ghost.Bot.BotsGroup.Members.Add(new(){GetPlayer=new(){Position=new(435,0,0)}});break;
                case "target-under-fire":ghost.Bot.Memory.IsUnderFire=true;break;
                case "visible":contact.IsVisible=true;break;
                case "seen":contact.HaveSeenPersonal=true;break;
                case "fired":contact.PersonalShoot=1;break;
                case "human-target":contact.Person=sys._gameWorld.AllAlivePlayersList[0];break;
            }
            check(!sys.DeferSpawnContact(contact),"old target or established contact remains physical: "+mode);
        }
    }
}
