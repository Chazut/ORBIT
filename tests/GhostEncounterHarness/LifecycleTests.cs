using EFT;
using Orbit.Entities;
using Orbit.Systems;
using UnityEngine;

internal static class LifecycleTests
{
    public static void Run(Action<bool,string> check)
    {
        BotOwner Bot(float x=400,WildSpawnType role=WildSpawnType.pmcBEAR)
        {
            var bot=new BotOwner{GetPlayer=new(){Position=new(x,0,0)}};
            bot.Profile.Info.Settings.Role=role;
            return bot;
        }
        foreach(var cause in Enum.GetValues<GhostWakeCause>())
        {
            Time.time=1000;
            var sys=new DormancySystem();var a=new Agent{Bot=Bot(),IsDormant=true};var squad=new Squad{Members=new(){a}};
            sys.Add(a);var b=Bot(600);sys.AddNative(b,true);
            var reason=new GhostWakeReason(cause,"test");
            var delay=cause is GhostWakeCause.Damage or GhostWakeCause.Targeted or GhostWakeCause.RealFight or GhostWakeCause.NativeFallback or GhostWakeCause.Spectator ? 30:5;
            sys.Wake(squad,reason);sys.WakeNative(b,reason);
            check(squad.DormancySleepAllowedAt==1000+delay && sys._vanillaSleepAllowedAt[b]==1000+delay,"same cause delay for Agent and native: "+cause);
            Time.time=1000+delay-.01f;
            check(!sys.Eligible(squad) && !sys.NativeEligible(b),"minimum delay enforced: "+cause);
            Time.time=1000+delay;
            check(sys.Eligible(squad) && sys.NativeEligible(b),"peaceful group eligible at delay expiry: "+cause);
            foreach(var blocker in new[]{"combat","under-fire","targeted","human","meds","hands","damage"})
            {
                a.Bot.Memory.GoalEnemy=b.Memory.GoalEnemy=null;
                a.Bot.Memory.IsUnderFire=b.Memory.IsUnderFire=false;
                sys._targetedBy.Clear();a.Player.Position=new(400,0,0);b.GetPlayer.Position=new(600,0,0);
                a.Bot.Medecine.Using=b.Medecine.Using=false;
                a.Player.HandsController.Busy=b.GetPlayer.HandsController.Busy=false;
                a.LastHpDropTime=-9999;sys._vanillaHpDropAt.Clear();
                if(blocker=="combat")a.Bot.Memory.GoalEnemy=b.Memory.GoalEnemy=new();
                if(blocker=="under-fire")a.Bot.Memory.IsUnderFire=b.Memory.IsUnderFire=true;
                if(blocker=="targeted"){sys._targetedBy.Add(a.Player.ProfileId, new Player());sys._targetedBy.Add(b.ProfileId, new Player());}
                if(blocker=="human"){a.Player.Position=new(200,0,0);b.GetPlayer.Position=new(200,0,0);}
                if(blocker=="meds")a.Bot.Medecine.Using=b.Medecine.Using=true;
                if(blocker=="hands")a.Player.HandsController.Busy=b.GetPlayer.HandsController.Busy=true;
                if(blocker=="damage"){a.LastHpDropTime=Time.time;sys._vanillaHpDropAt[b]=Time.time;}
                check(!sys.Eligible(squad) && !sys.NativeEligible(b),"expiry cannot bypass "+blocker+" after "+cause);
            }
        }
        foreach(var trigger in new[]{"human","scope","proximity","targeted","damage","extraction","native-fallback"})
        {
            var sys=new DormancySystem();var a=new Agent{Bot=Bot(),IsDormant=true};var squad=new Squad{Members=new(){a}};
            sys.Add(a);var b=Bot(600);sys.AddNative(b,true);
            var expected=GhostWakeCause.HumanProximity;
            if(trigger=="human"){a.Player.Position=new(100,0,0);b.GetPlayer.Position=new(100,0,0);}
            if(trigger=="scope"){a.Bot.Scoped=b.Scoped=true;expected=GhostWakeCause.ScopedView;}
            if(trigger=="proximity"){sys.AddNative(Bot(420));sys.AddNative(Bot(620));expected=GhostWakeCause.BotProximity;}
            if(trigger=="targeted"){sys._targetedBy.Add(a.Player.ProfileId, new Player());sys._targetedBy.Add(b.ProfileId, new Player());expected=GhostWakeCause.Targeted;}
            if(trigger=="damage"){a.Player.HealthController.Hp=b.GetPlayer.HealthController.Hp=400;expected=GhostWakeCause.Damage;}
            if(trigger=="extraction"){a.SoloExtractRequested=a.NearExfil=true;expected=GhostWakeCause.Extraction;}
            if(trigger=="native-fallback"){sys._nativeGhosts.Reasons[b]="unsupported action";expected=GhostWakeCause.NativeFallback;}
            if(trigger!="native-fallback")check(sys.Reason(squad)?.Cause==expected,"production Agent wake classifier: "+trigger);
            if(trigger!="extraction")check(sys.NativeReason(b)?.Cause==expected,"production native wake classifier: "+trigger);
        }
        foreach(var wakePreferred in new[]{false,true})
        foreach(var role in new[]{WildSpawnType.pmcBEAR,WildSpawnType.pmcUSEC,WildSpawnType.assault,WildSpawnType.bossKilla})
        {
            Time.time=2000;
            var sys=new DormancySystem();var bot=Bot(240,role);
            if(role==WildSpawnType.assault)bot.Profile.Info.MainProfileNickname="SPT-generated AI scav with Killa brain";
            sys.AddNative(bot);
            sys.Run(new(),new(),wakePreferred);
            var standard=role!=WildSpawnType.bossKilla;
            check(sys._vanillaGroups.ContainsKey(bot),"native circuit collects Agent-less type "+role);
            check(sys._vanillaDormant.Contains(bot)==!standard,"standard and default distance preserved: "+role);
            bot.GetPlayer.Position=new(400,0,0);
            sys.Run(new(),new(),wakePreferred);
            check(sys._vanillaDormant.Contains(bot) && !bot.gameObject.activeSelf,"eligible Agent-less bot sleeps without takeover: "+role);
            check(sys._botRoster.GetAgent(bot)==null && sys._nativeGhosts.Sleepers.Contains(bot),"native driver retained: "+role);
        }
        {
            var sys=new DormancySystem();var near=new Agent{Bot=Bot(100),IsDormant=true};var hurt=new Agent{Bot=Bot(400),IsDormant=true};
            var squad=new Squad{Members=new(){near,hurt}};sys.Add(near);sys.Add(hurt);hurt.Player.HealthController.Hp=400;
            check(sys.Reason(squad)?.Cause==GhostWakeCause.Damage,"damage on later member wins over earlier human proximity");
            var first=Bot(100);var second=Bot(400);var key=new Group();first.BotsGroup=second.BotsGroup=key;
            sys.AddNative(first,true);sys.AddNative(second,true);second.GetPlayer.HealthController.Hp=400;sys.Run(new(){near,hurt},new(){squad});
            check(squad.DormancySleepAllowedAt==Time.time+30 && sys._vanillaSleepAllowedAt[key]==Time.time+30,"strongest cause sets group cooldown in both circuits");
        }
        foreach(var wakePreferred in new[]{false,true})
        {
            var sys=new DormancySystem{_minAwakeBots=1};var a=new Agent{Bot=Bot(400)};var squad=new Squad{Members=new(){a}};
            sys.Add(a);var b=Bot(600);sys.AddNative(b);
            sys.Run(new(){a},new(){squad},wakePreferred);
            check((a.IsDormant?0:1)+(sys._vanillaDormant.Contains(b)?0:1)==1 && sys._lastAwakeStandard==1,"shared standard floor counts Agent-less bots in either mode");
            var scoped=new DormancySystem();var c=Bot();c.Scoped=true;scoped.AddNative(c);scoped.Run(new(),new(),wakePreferred);
            check(!scoped._vanillaDormant.Contains(c),"scoped view prevents initial native sleep in either mode");
        }
        foreach(var scenario in new[]{"scavs-off","bosses-off","human","btr","preactive","unsupported","agent"})
        {
            var sys=new DormancySystem();var bot=Bot();
            if(scenario=="scavs-off"){bot.Profile.Info.Settings.Role=WildSpawnType.assault;sys._cfg.DormantScavs=false;}
            if(scenario=="bosses-off"){bot.Profile.Info.Settings.Role=WildSpawnType.bossKilla;sys._cfg.DormantBosses=false;}
            if(scenario=="human")bot.GetPlayer.AIData.IsAI=false;
            if(scenario=="btr")bot.Profile.Info.Settings.Role=WildSpawnType.shooterBTR;
            if(scenario=="preactive")bot.BotState=EBotState.PreActive;
            if(scenario=="unsupported")bot.Eligible=false;
            if(scenario=="agent")sys._botRoster.Agents[bot]=new(){Bot=bot};
            sys.AddNative(bot);sys.Run(new(),new());
            check(!sys._vanillaDormant.Contains(bot),"native expansion preserves exclusion: "+scenario);
        }
        {
            var sys=new DormancySystem();var b=Bot();sys.AddNative(b);sys.Run(new(),new());
            var a=new Agent{Bot=b};var squad=new Squad{Members=new(){a}};a.Squad=squad;
            sys._botRoster.Agents[b]=a;sys.Run(new(){a},new(){squad});
            check(!sys._vanillaDormant.Contains(b) && !sys._nativeGhosts.Sleepers.Contains(b) && b.gameObject.activeSelf && b.Activations==1,"late Agent takes over a restored active body exactly once");
            check(!sys._vanillaGroups.ContainsKey(b) && !a.IsDormant,"one owner during handoff cooldown");
            Time.time+=5;sys.Run(new(){a},new(){squad});
            check(a.IsDormant && !sys._nativeGhosts.Sleepers.Contains(b),"subsequent sleep belongs only to the Agent");
        }
        {
            Time.time=5000;var sys=new DormancySystem();var a=new Agent{Bot=Bot(400),IsDormant=true};var squad=new Squad{Members=new(){a}};
            var b=Bot(420);b.Eligible=false;sys.Add(a);sys.AddNative(b);
            sys.Run(new(){a},new(){squad});
            check(!a.IsDormant && squad.DormancySleepAllowedAt==5005,"ineligible neighbour still wakes Ghost with short delay");
            Time.time=5005;sys.Run(new(){a},new(){squad});
            check(!a.IsDormant,"short delay cannot force sleep beside an ineligible awake bot");
            b.Eligible=true;sys.Run(new(){a},new(){squad});
            check(a.IsDormant && sys._vanillaDormant.Contains(b),"both sleep together as soon as neighbour is eligible");
            var wakes=Log.Messages.Count(x=>x.Contains(" awake:"));
            for(int i=0;i<120;i++){Time.time+=.5f;sys.Run(new(){a},new(){squad});}
            check(a.IsDormant && sys._vanillaDormant.Contains(b) && wakes==Log.Messages.Count(x=>x.Contains(" awake:")),"no wake/sleep ping-pong for the next minute");
        }
    }
}
