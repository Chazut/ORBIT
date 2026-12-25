using Comfort.Common;
using EFT;
using Orbit.Core;
using Orbit.Entities;
using Orbit.Patches;
using Orbit.Systems;
using UnityEngine;
using SainEnemy=SAIN.SAINComponent.Classes.EnemyClasses.Enemy;
using SainController=SAIN.SAINComponent.Classes.EnemyClasses.SAINEnemyController;

internal static class SpawnContactTests
{
    private static (DormancySystem sys, Agent pmc, BotOwner sniper, EnemyInfo contact) Setup(bool activate=true)
    {
        Singleton<OrbitManager>.Instance=null;
        Time.time=1000;
        var sys=new DormancySystem();
        // This fixture advances simulated frames without waiting on the real stopwatch.
        sys._cfg.WakeIntervalMs=0;
        sys._gameWorld.AllAlivePlayersList.Add(new(){AIData=new(){IsAI=false},Position=new(0,0,0)});
        var pmc=new Agent{Bot=new(){GetPlayer=new(){Position=new(725,1,0)}}};
        pmc.Player.Profile.Nickname="Appleseed24";
        pmc.Squad=new(){Members=new(){pmc}};
        var sniper=new BotOwner{GetPlayer=new(){Position=new(699,14,-7)}};
        sniper.Profile.Info.Settings.Role=WildSpawnType.marksman;
        sys.Add(pmc);sys.AddNative(sniper);
        Singleton<OrbitManager>.Instance=new(){DormancySystem=sys};
        pmc.Bot.PreActivate();sniper.PreActivate();
        if(activate){pmc.Bot.Activate();sniper.Activate();}
        return(sys,pmc,sniper,new(){Owner=pmc.Bot,Person=sniper.GetPlayer});
    }

    internal static void Run(Action<bool,string> check)
    {
#if SPT5
        SPTushonka.Reflection.Patching.ModulePatch.OnEnable = patch =>
        {
            var t = patch.GetType();
            var harmony = new HarmonyLib.Harmony(t.FullName);
            HarmonyLib.HarmonyMethod Find(string name) =>
                t.GetMethod(name) is { } method ? new HarmonyLib.HarmonyMethod(method) : null;
            harmony.Patch(patch.TargetForTests(), prefix: Find("Prefix"), postfix: Find("Postfix"), finalizer: Find("Finalizer"));
        };
#endif
        new GhostSpawnRegistrationPatch().Enable();
        new GhostSpawnActivationPatch().Enable();
        new GhostSpawnContactPatch().Enable();
        new GhostSpawnFirstSightPatch().Enable();
        new DormantVisionPatch().Enable();
        new GhostSpawnSainContactPatch().Enable();
        {
            var (sys,pmc,sniper,contact)=Setup(false);
            Time.time+=45;
            pmc.Bot.Activate();sniper.Activate();
            check(sys.DeferSpawnContact(contact),"long loading: full first-active window survives expired preparation timer");
            contact.CheckLookEnemy();
            check(!contact.HaveSeenPersonal&&!contact.IsVisible&&!contact.CanShoot&&contact.VisionEvaluations==0,"first vision is deferred before native sight reports");
            var sain=new SainController();sain.ChooseEnemy(new(){EnemyInfo=contact});
            check(sain.GoalEnemy==null&&pmc.Bot.Memory.GoalEnemy==null,"SAIN and BSG both remain peaceful before first sleep poll");
            sys.Scan();sys.Run(new(){pmc},new(){pmc.Squad});
            check(pmc.IsDormant&&sys._vanillaDormant.Contains(sniper),"raid170 PMC and sniper sleep on first ready poll");
            sys.Wake(pmc.Squad,new(GhostWakeCause.HumanProximity,"test"));
            sys.WakeNative(sniper,new(GhostWakeCause.HumanProximity,"test"));
            for(var i=0;i<10 && sys.Pending>0;i++){Time.frameCount++;Time.realtimeSinceStartup+=.01f;sys.Pump();}
            pmc.Bot.Activate();sniper.Activate();
            pmc.Bot.PreActivate();pmc.Bot.Activate();
            contact.CheckLookEnemy();
            sain.ChooseEnemy(new(){EnemyInfo=contact});
            check(contact.HaveSeenPersonal&&contact.IsVisible&&sain.GoalEnemy!=null&&pmc.Bot.Memory.GoalEnemy==contact,"later wake and repeated PreActivate cannot rearm first contact hold");
        }
        {
            var(sys,pmc,sniper,contact)=Setup();
            contact.SetCanShoot(true);contact.SetVisible(true);
            check(!contact.HaveSeenPersonal&&!contact.IsVisible&&!contact.CanShoot&&pmc.Bot.Memory.GoalEnemy==null,"direct first sight ignores geometry CanShoot before sight history exists");
            contact.SetCanShoot(true);contact.CheckLookEnemy();
            check(contact.VisionEvaluations==0&&!contact.CanShoot,"vision entry clears stale geometry shoot flag without running reports");
            contact.SetVisible(false);
            check(contact.SightWrites>=1,"visibility-off calls remain native");
        }
        {
            var(sys,pmc,sniper,contact)=Setup();
            Time.time+=8;
            sys.RegisterSpawn(pmc.Bot);sys.RegisterFirstActivation(pmc.Bot);
            contact.CheckLookEnemy();
            check(contact.VisionEvaluations==1&&contact.HaveSeenPersonal,"eight-second bound remains strict; registrations never extend it");
        }
        foreach(var gate in new[]{"human-owner","human-target","human-contact","no-human","second-human","scope-owner","scope-target","hurt-owner","hurt-target","under-fire-owner","under-fire-target","goal-owner","goal-target","seen","visible","fired","hands","meds","grenade","floor","policy","opt-out-owner","opt-out-target","disabled","no-native","no-movement","spectator","real-fights","wake-preferred","old-target","expired-owner","unsafe-member"})
        {
            var(sys,pmc,sniper,contact)=Setup();
            switch(gate)
            {
                case "human-owner":pmc.Player.Position=new(200,0,0);break;
                case "human-target":sniper.GetPlayer.Position=new(200,0,0);break;
                case "human-contact":contact.Person=sys._gameWorld.AllAlivePlayersList[0];break;
                case "no-human":sys._gameWorld.AllAlivePlayersList.RemoveAt(0);break;
                case "second-human":sys._gameWorld.AllAlivePlayersList.Add(new(){AIData=new(){IsAI=false},Position=new(700,0,0)});break;
                case "scope-owner":pmc.Bot.Scoped=true;break;
                case "scope-target":sniper.Scoped=true;break;
                case "hurt-owner":pmc.Player.HealthController.Hp=439;break;
                case "hurt-target":sniper.GetPlayer.HealthController.Hp=439;break;
                case "under-fire-owner":pmc.Bot.Memory.IsUnderFire=true;break;
                case "under-fire-target":sniper.Memory.IsUnderFire=true;break;
                case "goal-owner":pmc.Bot.Memory.GoalEnemy=new();break;
                case "goal-target":sniper.Memory.GoalEnemy=new();break;
                case "seen":contact.HaveSeenPersonal=true;break;
                case "visible":contact.IsVisible=true;break;
                case "fired":contact.PersonalShoot=1;break;
                case "hands":pmc.Player.HandsController.Busy=true;break;
                case "meds":sniper.Medecine.Using=true;break;
                case "grenade":pmc.Bot.WeaponManager.Grenades.ThrowindNow=true;break;
                case "floor":sys._minAwakeBots=1;break;
                case "policy":sys._cfg.DormantScavs=false;break;
                case "opt-out-owner":sys._cfg.AllowGhostByType["PMC"]=false;break;
                case "opt-out-target":sys._cfg.AllowGhostByType["SniperScav"]=false;break;
                case "disabled":sys._enabled=false;break;
                case "no-native":sys._cfg.NativeGhostMovement=false;break;
                case "no-movement":sys.GhostMovementEnabled=false;break;
                case "spectator":sys._spectatorSuspended=true;break;
                case "real-fights":sys._fightsMode=DormancySystem.GhostFightsMode.Real;break;
                case "wake-preferred":sys._cfg.GhostAwakeBehavior="wake_ghost";break;
                case "old-target":Time.time+=8;var old=sniper;pmc.Bot=new(){GetPlayer=pmc.Player};pmc.Player.AIData.BotOwner=pmc.Bot;sys.RegisterSpawn(pmc.Bot);contact.Owner=pmc.Bot;break;
                case "expired-owner":Time.time+=8;break;
                case "unsafe-member":sniper.BotsGroup=new();sniper.BotsGroup.Members.Add(new(){GetPlayer=new(){Position=new(705,0,0)}});break;
            }
            check(!sys.DeferSpawnContact(contact,firstSight:true),"contact gate retained: "+gate);
            contact.SetVisible(true);
            check(contact.IsVisible&&contact.SightWrites==1,"native first sight preserved: "+gate);
            var sain=new SainController();sain.ChooseEnemy(new(){EnemyInfo=contact});
            check(sain.GoalEnemy!=null&&pmc.Bot.Memory.GoalEnemy==contact,"SAIN and BSG agree when combat is allowed: "+gate);
        }
        {
            var(sys,pmc,sniper,contact)=Setup();
            var sain=new SainController();sain.ChooseEnemy(null);
            check(sain.Changes==1,"SAIN clear calls are never blocked");
            contact.HaveSeenPersonal=true;sain.ChooseEnemy(new(){EnemyInfo=contact});
            var next=new EnemyInfo{Owner=pmc.Bot,Person=sniper.GetPlayer};
            sain.ChooseEnemy(new(){EnemyInfo=next});
            check(sain.GoalEnemy.EnemyInfo==next,"established SAIN goal changes are untouched");
        }
        {
            var(sys,pmc,sniper,contact)=Setup();
            contact.HaveSeenPersonal=true;Orbit.Systems.Log.Messages.Clear();
            for(int i=0;i<10000;i++)sys.DeferSpawnContact(contact);
            check(Orbit.Systems.Log.Messages.Count==1,"contact refusal logged once for ten thousand repeated checks");
            pmc.Bot.Memory.GoalEnemy=contact;
            for(int i=0;i<10000;i++)sys.Eligible(pmc.Squad);
            check(Orbit.Systems.Log.Messages.Count==2,"initial sleep refusal once per minute, separate from contact event");
            check(Orbit.Systems.Log.Messages.Last().Contains(sniper.ProfileId)&&Orbit.Systems.Log.Messages.Last().Contains("firstActive=True"),"sleep diagnostic retains target and activation evidence");
        }
        Singleton<OrbitManager>.Instance=null;
    }
}
