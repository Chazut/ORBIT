using EFT;
using Orbit;
using Orbit.Entities;
using Orbit.Helpers;
using Orbit.Systems;
using UnityEngine;

int checks=0;
bool nativeOnly=args.Contains("--native-only");
var allLogs=new List<string>();
void Check(bool ok,string why){checks++;if(!ok)throw new Exception(why);}
(DormancySystem d,Agent a,Player p,List<Squad> squads) Setup(float distance=180)
{
    Time.time=10;Time.frameCount=1;Physics.Calls=Physics.BlockRay=0;allLogs.AddRange(Log.Messages);Log.Messages.Clear();
    ServerConfig.Rush.Enabled=true;DormancySystem.DormantProfileIds.Clear();
    var a=new Agent{Bot=new(){GetPlayer=new("sniper"),BotsGroup=new()},Squad=new()};
    a.Player.Position=new(0,32,0);a.Bot.GetPlayer.AIData.BotOwner=a.Bot;a.Bot.BotsGroup.Members.Add(a.Bot);
    a.Squad.Members.Add(a);a.Squad.Rush.Sniper.ContactObserver=a;DormancySystem.DormantProfileIds.Add(a.Player.ProfileId);
    var p=new Player("target"){Position=new(distance,32,0)};p.AIData.BotOwner=new(){GetPlayer=p,BotsGroup=new()};
    var d=new DormancySystem();d._gameWorld.AllAlivePlayersList.AddRange([a.Player,p]);
    d._gameWorld.Manager.Bots.Add(a.Bot.ProfileId,new());
    return(d,a,p,[a.Squad]);
}
void Tick(DormancySystem d,List<Squad> s,float dt=.11f){Time.time+=dt;Time.frameCount++;d.Pump(s);}
void Activate(Agent a){a.IsDormant=false;DormancySystem.DormantProfileIds.Remove(a.Player.ProfileId);}
bool Has(string s)=>Log.Messages.Any(x=>x.Contains(s));
foreach(var targetFirst in new[]{true,false})
{
    var(d,a,p,s)=Setup();
    DormancySystem.DormantProfileIds.Add(p.ProfileId);
    d.QueuePair(a,p);
    var other=new Player("other"){Position=new(90,32,0)};
    other.AIData.BotOwner=new(){GetPlayer=other,BotsGroup=new()};
    d._gameWorld.AllAlivePlayersList.Insert(0,other);
    d.QueuePair(a,other);
    if(targetFirst)DormancySystem.DormantProfileIds.Remove(p.ProfileId);
    else Activate(a);
    Tick(d,s);
    Check(Physics.Calls==0&&d.Wakes==0&&a.Bot.Memory.GoalEnemy==null,"no scans or additional wakes while either side sleeps");
    Activate(a);DormancySystem.DormantProfileIds.Remove(p.ProfileId);
    p.AIData.BotOwner.BotState=EBotState.PreActive;
    if(!targetFirst){
        Tick(d,s);
        Check(Physics.Calls==0&&a.Bot.Memory.GoalEnemy==null,"target still activating after leaving dormancy");
    }
    p.AIData.BotOwner.BotState=EBotState.Active;
    Tick(d,s);
    Check(Physics.Calls==3&&d.Wakes==0&&a.Bot.Memory.GoalEnemy?.Person==p,"real contact survives either activation order and preserves first exact target");
    Check(!a.Bot.Memory.GoalEnemy.CanShoot&&a.Bot.Memory.LastSeenCalls==1,"one pending pair never forces shooting");
}
foreach(var change in new[]{"timeout","sight","dead","post","plan","weapon","friendly","weather","range","retreat","settings","threat"})
{
    var(d,a,p,s)=Setup();
    DormancySystem.DormantProfileIds.Add(p.ProfileId);
    d.QueuePair(a,p);
    Activate(a);Tick(d,s);
    if(change!="timeout")DormancySystem.DormantProfileIds.Remove(p.ProfileId);
    switch(change){
        case "timeout":Time.time+=9;break;
        case "sight":Physics.BlockRay=3;break;
        case "dead":p.HealthController.IsAlive=false;break;
        case "post":a.Squad.Rush.Sniper.ContactObserver=null;break;
        case "plan":a.Squad.Rush.Sniper=new(){ContactObserver=a};break;
        case "weapon":a.Scoped=false;break;
        case "friendly":a.Bot.BotsGroup.Hostile=p.AIData.BotOwner.BotsGroup.Hostile=false;break;
        case "weather":a.Bot.Reach=120;break;
        case "range":p.Position=new(320,32,0);break;
        case "retreat":d._gameWorld.AllAlivePlayersList.Remove(p);break;
        case "settings":ServerConfig.Rush.Enabled=false;break;
        case "threat":a.Bot.Memory.GoalEnemy=new(){Person=new Player("danger"),IsVisible=true,CanShoot=true};break;
    }
    Tick(d,s);
    Check(Has("state=cancelled")&&a.Bot.Memory.GoalEnemy?.Person!=p&&a.Bot.Memory.LastSeenCalls==0,"real contact revalidated after wake: "+change);
}
{
    var(d,a,p,s)=Setup();d.Pump(s);
    Check(d.Wakes==1&&d.LastWake.Cause==GhostWakeCause.RealFight,"confirmed awake contact queues normal fight wake");
    Check(d.LastWake.TriggerProfileId==p.ProfileId&&d.LastWake.MemberProfileId==a.Bot.ProfileId,"RR wake records target and spotting member");
    Check(Physics.Calls==3&&a.Bot.Memory.GoalEnemy==null,"three rays required, no target before activation");
    Tick(d,s);Check(a.Bot.Memory.GoalEnemy==null,"queued sleeper waits");
    Activate(a);a.Bot.BotState=EBotState.PreActive;Tick(d,s);Check(a.Bot.Memory.GoalEnemy==null,"wait for native activation, not just IsDormant=false");
    a.Bot.BotState=EBotState.Active;Tick(d,s);
    Check(a.Bot.Memory.GoalEnemy?.Person==p,"native GoalEnemy is exact spotted bot");
    Check(a.Bot.Memory.GoalEnemy.IsVisible&&!a.Bot.Memory.GoalEnemy.CanShoot,"contact seeded once, shooting remains native");
    Check(a.Bot.Memory.GoalEnemy.PersonalLastPos.x==180&&a.Bot.Memory.LastSeenCalls==1,"confirmed position and sight time retained");
    var sain=d._gameWorld.Manager.Bots[a.Bot.ProfileId].EnemyController.GoalEnemy;
    Check(nativeOnly?sain==null:sain?.Target==p&&sain.SeenCalls==1&&sain.LastKnown.x==180,"optional SAIN receives known position and exact goal via compiled bindings");
    Check(Has("state=detected")&&Has("state=target-assigned")&&Has(nativeOnly?"sain=native-only":"sain=assigned"),"both contact and completed handoff logged");
    for(int i=0;i<30;i++)Tick(d,s);
    Check(a.Bot.Memory.LastSeenCalls==1,"no repeated target override");
}
foreach(var guard in new[]{"ghost","human","dead","inactive","btr","friendly","squad","range","weather","no-post","ghost-fight","settings"})
{
    var(d,a,p,s)=Setup();
    switch(guard){
        case "ghost":DormancySystem.DormantProfileIds.Add(p.ProfileId);break;
        case "human":p.AIData.IsAI=false;break;
        case "dead":p.HealthController.IsAlive=false;break;
        case "inactive":p.AIData.BotOwner.BotState=EBotState.PreActive;break;
        case "btr":p.Profile.Info.Settings.Role=WildSpawnType.shooterBTR;break;
        case "friendly":a.Bot.BotsGroup.Hostile=p.AIData.BotOwner.BotsGroup.Hostile=false;break;
        case "squad":a.Squad.Members.Add(new(){Bot=p.AIData.BotOwner});break;
        case "range":p.Position=new(241,32,0);break;
        case "weather":a.Bot.Reach=120;break;
        case "no-post":a.Squad.Rush.Sniper.ContactObserver=null;break;
        case "ghost-fight":a.Squad.GhostFightUntil=100;break;
        case "settings":ServerConfig.Rush.Enabled=false;break;
    }
    for(int i=0;i<25;i++)Tick(d,s);
    Check(d.Wakes==0&&Physics.Calls==0,guard+" never wakes and avoids geometry work");
    if(guard=="friendly")Check(a.Bot.BotsGroup.RollCalls==1&&p.AIData.BotOwner.BotsGroup.RollCalls==1,"chanced friendship is cached");
}
for(int ray=1;ray<=3;ray++)
{
    var(d,a,p,s)=Setup();Physics.BlockRay=ray;d.Pump(s);
    Check(d.Wakes==0&&Physics.Calls==ray,"each of three geometry rays can veto contact");
    Check(Has("state=scan")&&Has("blocked=1"),"blocked geometry diagnosed");
}
foreach(var change in new[]{"dead","ghost","range","sight","post","timeout","existing-threat","despawn","group-removed","native-refused"})
{
    var(d,a,p,s)=Setup();d.Pump(s);Activate(a);
    switch(change){
        case "dead":p.HealthController.IsAlive=false;break;
        case "ghost":DormancySystem.DormantProfileIds.Add(p.ProfileId);break;
        case "range":p.Position=new(350,32,0);break;
        case "sight":Physics.BlockRay=1;break;
        case "post":a.Squad.Rush.Sniper.ContactObserver=null;break;
        case "timeout":Time.time+=9;break;
        case "existing-threat":a.Bot.Memory.GoalEnemy=new(){Person=new Player("danger"),IsVisible=true,CanShoot=true};break;
        case "despawn":d._gameWorld.AllAlivePlayersList.Remove(p);break;
        case "group-removed":a.Squad.Members.Clear();break;
        case "native-refused":a.Bot.BotsGroup.RefuseAdd=true;break;
    }
    Tick(d,s);
    Check(a.Bot.Memory.GoalEnemy?.Person!=p,change+" cancels stale/unsafe handoff");
    Check(Has("state=cancelled")||Has("state=handoff-failed"),change+" is diagnosed");
}
{
    var(d,a,p,s)=Setup();d.QueueFull=true;d.Pump(s);
    for(int i=0;i<100;i++)Tick(d,s);
    Check(a.Bot.Memory.GoalEnemy==null&&Has("activation-timeout"),"full or deferred queue has bounded contact lifetime");
}
{
    var(d,a,p,s)=Setup();d.Pump(s);d.Clear();Activate(a);Tick(d,s);
    Check(a.Bot.Memory.GoalEnemy==null,"spectator/dispose cleanup drops contact references");
}
{
    var(d,a,p,s)=Setup();d._gameWorld.AllAlivePlayersList.Remove(p);
    for(int i=0;i<150;i++)d._gameWorld.AllAlivePlayersList.Add(new("human"+i){AIData=new(){IsAI=false}});
    d._gameWorld.AllAlivePlayersList.Add(p);
    for(int i=0;i<12;i++)Tick(d,s,.01f);
    Check(d.Wakes==0,"cheap candidate work capped at12 per frame");
    for(int i=0;i<3;i++)Tick(d,s,.01f);
    Check(d.Wakes==1,"persistent cursor reaches late candidate without starvation");
}
{
    var(d,a,p,s)=Setup();Physics.BlockRay=3;
    for(int i=0;i<80;i++){
        var q=new Player("awake"+i){Position=new(100,32,i)};q.AIData.BotOwner=new(){GetPlayer=q,BotsGroup=new()};d._gameWorld.AllAlivePlayersList.Add(q);
    }
    var started=Time.time;
    for(int i=0;i<1000;i++){
        var before=Physics.Calls;Tick(d,s,.005f);
        Check(Physics.Calls-before<=3,"global frame ray bound");
        before=Physics.Calls;d.Pump(s);Check(Physics.Calls==before,"duplicate pump in same frame suppressed");
    }
    Check(Physics.Calls<=3*(1+(int)((Time.time-started)/.1f)),"global ten sight tests per second bound");
    Check(Log.Messages.Count(x=>x.Contains("state=scan"))<=1,"scan diagnostics at most once per15seconds");
}
{
    var(d,a,p,s)=Setup(200);d.Pump(s);Activate(a);Tick(d,s);
    a.Bot.LookSensor.HeadPoint=a.Position;
    var enemy=a.Bot.Memory.GoalEnemy;
    var part=new EnemyPart{Position=p.Position,EnemyPlayer=p};
#if SPT5
    // 5.0 checks the additional distance per enemy part, without the 4.1 native postfix.
    foreach(var (input,expected) in new[]{(0f,180f),(-50f,-50f),(1000f,1000f)})
    {
        float extra=input;
        Orbit.Patches.SniperContactRangePatch.Prefix(a.Bot,part,ref extra);
        Check(extra==expected,"per-part range preserves blindness and larger bonuses");
    }
    float unrelated=0;
    Orbit.Patches.SniperContactRangePatch.Prefix(a.Bot,new(){EnemyPlayer=new Player("other")},ref unrelated);
    Check(unrelated==0,"body parts of an unrelated target have no bonus");
    for(int i=0;i<10000;i++){float add=0;SniperContactRange.Extend(a.Bot,p,ref add);}
    long allocated=GC.GetAllocatedBytesForCurrentThread();
    for(int i=0;i<10000;i++){float add=0;SniperContactRange.Extend(a.Bot,p,ref add);}
    Check(GC.GetAllocatedBytesForCurrentThread()==allocated,"per-part allowance allocates zero in warmed checks");
#else
    // Exercise the real range postfix through Harmony and the installed native distance/LOS method.
    var vision=new EnemyPartVision();float gain=1;
    vision.CheckLineOfSight(a.Bot,part,new(),enemy.GetAdditionalSensorDistance(a.Bot),ref gain);
    Check(!vision.HasLineOfSight&&vision.Casts==0,"baseline reproduces loss of a clear 200m contact at native60m");
    var harmony=new HarmonyLib.Harmony("orbit.tests.contact-range");
    harmony.Patch(typeof(EnemyInfo).GetMethod(nameof(EnemyInfo.GetAdditionalSensorDistance)),postfix:
        new HarmonyLib.HarmonyMethod(typeof(Orbit.Patches.SniperContactRangePatch).GetMethod("Postfix",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static)));
    vision.CheckLineOfSight(a.Bot,part,new(),enemy.GetAdditionalSensorDistance(a.Bot),ref gain);
    Check(vision.HasLineOfSight&&vision.Casts==1,"real native sight method checks geometry after target-specific range repair");
    harmony.Patch(typeof(EnemyInfo).GetMethod(nameof(EnemyInfo.GetAdditionalSensorDistance)),postfix:
        new HarmonyLib.HarmonyMethod(typeof(SimulatedSainRange).GetMethod("Postfix")));
    SimulatedSainRange.Value=-50;
    Check(enemy.GetAdditionalSensorDistance(a.Bot)==180,"Harmony order applies range floor after ordinary SAIN modifier");
    SimulatedSainRange.Value=1000;
    Check(enemy.GetAdditionalSensorDistance(a.Bot)==1000,"Harmony order preserves greater SAIN range");
    SimulatedSainRange.Value=0;
    var firing=new SAIN.Components.Enemy{IsVisible=vision.HasLineOfSight,CanShoot=true};
    Check(InstalledSainShoot.GetAimTarget(firing).HasValue,"installed SAIN firing gate accepts visible shootable distant target");
    firing.CanShoot=false;
    Check(!InstalledSainShoot.GetAimTarget(firing).HasValue,"installed SAIN firing gate rejects blocked muzzle");
    firing.CanShoot=true;firing.IsVisible=false;
    Check(!InstalledSainShoot.GetAimTarget(firing).HasValue,"installed SAIN firing gate rejects invisible remembered target");
    Check(a.Bot.LookSensor.VisibleDist==60,"base vision unchanged");
    var other=new EnemyInfo{Owner=a.Bot,Person=new Player("unseen")};
    Check(other.GetAdditionalSensorDistance(a.Bot)==0,"no range extension for other targets");
    float bonus=1000;Orbit.Patches.SniperContactRangePatch.Postfix(enemy,ref bonus);
    Check(bonus==1000,"larger native/SAIN bonus preserved");
    for(int i=0;i<10000;i++){float add=0;SniperContactRange.Extend(enemy,ref add);}
    long allocated=GC.GetAllocatedBytesForCurrentThread();
    for(int i=0;i<10000;i++){float add=0;SniperContactRange.Extend(enemy,ref add);}
    var rangeBytes=GC.GetAllocatedBytesForCurrentThread()-allocated;
    Console.WriteLine($"Range hot path: {rangeBytes} bytes/10000 warmed calls");
    Check(rangeBytes==0,"range hot path allocates zero over10000 warmed checks with engine doubles");
    a.Bot.LookSensor.Facing=false;
    vision.CheckLineOfSight(a.Bot,part,new(),enemy.GetAdditionalSensorDistance(a.Bot),ref gain);
    Check(!vision.HasLineOfSight&&vision.Casts==1,"field of view still rejects contact");
    a.Bot.LookSensor.Facing=true;vision.Wall=true;
    vision.CheckLineOfSight(a.Bot,part,new(),enemy.GetAdditionalSensorDistance(a.Bot),ref gain);
    Check(!vision.HasLineOfSight&&vision.Casts==2,"wall remains blocking even with range allowance");
    vision.Wall=false;vision.Foliage=true;
    vision.CheckLineOfSight(a.Bot,part,new(),enemy.GetAdditionalSensorDistance(a.Bot),ref gain);
    Check(!vision.HasLineOfSight&&vision.ObstacleChecks==3&&gain==0,"native foliage processing still executed");
#endif
    var position=enemy.PersonalLastPos;var seenAt=enemy.PersonalLastSeenTime;
    var optional=d._gameWorld.Manager.Bots[a.Bot.ProfileId].EnemyController.GoalEnemy;
    int rays=Physics.Calls;
    for(int i=0;i<60;i++){
        // Native vision updates the result, ORBIT only reads it and renews the range.
        enemy.GetAdditionalSensorDistance(a.Bot);enemy.IsVisible=true;enemy.CanShoot=true;
        if(optional!=null){optional.IsVisible=true;optional.CanShoot=true;optional.Vision.InLineOfSight=true;}
        enemy.PersonalLastShootTime=Time.time;
        Tick(d,s,.26f);
    }
    Check(enemy.GetAdditionalSensorDistance(a.Bot)==180,"contact remains eligible after more than10s of real sight");
    Check(enemy.PersonalLastPos.x==position.x&&enemy.PersonalLastSeenTime==seenAt&&a.Bot.Memory.LastSeenCalls==1,
        "tracking never fabricates refreshed positions or sight timestamps");
    Check(Physics.Calls==rays,"post-wake tracking adds no raycasts");
    Check(Has("effectiveRange=240")&&Has("hasShot=True"),"effective range and real native shot timestamp logged");
    Check(Log.Messages.Count(x=>x.Contains("state=observed"))<12,"diagnostics bounded under stable combat");
    // Sight disappears behind geometry. Neither target memory nor CanShoot is forced by ORBIT.
    enemy.IsVisible=false;enemy.CanShoot=false;
    if(optional!=null){optional.IsVisible=false;optional.CanShoot=false;optional.Vision.InLineOfSight=false;}
    for(int i=0;i<45;i++){enemy.GetAdditionalSensorDistance(a.Bot);Tick(d,s,.26f);}
    Check(Has("reason=visual-contact-timeout")&&enemy.GetAdditionalSensorDistance(a.Bot)==0,"lost sight expires allowance");
    Check(!enemy.IsVisible&&!enemy.CanShoot&&a.Bot.Memory.GoalEnemy==enemy,"expiry preserves native memory and shooting state");
}
foreach(var guard in new[]{"target-changed","post","dead","ghost","sleep","range","weather","friendly","settings","clear","stale-vision","stale-manager","group-removed"})
{
    var(d,a,p,s)=Setup(200);d.Pump(s);Activate(a);Tick(d,s);
    var e=a.Bot.Memory.GoalEnemy;
    Check(e.GetAdditionalSensorDistance(a.Bot)==180,"range initially granted "+guard);
    switch(guard){
        case "target-changed":a.Bot.Memory.GoalEnemy=new(){Owner=a.Bot,Person=new Player("danger"),IsVisible=true,CanShoot=true};break;
        case "post":a.Squad.Rush.Sniper.ContactObserver=null;break;
        case "dead":p.HealthController.IsAlive=false;break;
        case "ghost":DormancySystem.DormantProfileIds.Add(p.ProfileId);break;
        case "sleep":a.IsDormant=true;break;
        case "range":p.Position=new(250,32,0);break;
        case "weather":a.Bot.Reach=100;break;
        case "friendly":a.Bot.BotsGroup.Enemies.Remove(p);break;
        case "group-removed":a.Bot.BotsGroup=null;break;
        case "settings":ServerConfig.Rush.Enabled=false;break;
        case "clear":d.Clear();break;
        case "stale-manager":Time.time+=3;break;
        case "stale-vision":
            for(int i=0;i<45;i++)Tick(d,s,.26f);break;
    }
    if(guard!="stale-manager")Tick(d,s,.26f);
    Check(e.GetAdditionalSensorDistance(a.Bot)==0,"revoked safely for "+guard);
    Check(e.PersonalLastPos.x==200,"no unseen position updates for "+guard);
}
{
    var(d,a,p,s)=Setup();d.Pump(s);Activate(a);Tick(d,s);
    var e=a.Bot.Memory.GoalEnemy;
    var optional=d._gameWorld.Manager.Bots[a.Bot.ProfileId].EnemyController.GoalEnemy;
    for(int i=0;i<20;i++){
        e.GetAdditionalSensorDistance(a.Bot);e.IsVisible=true;e.CanShoot=false;
        if(optional!=null){optional.IsVisible=true;optional.CanShoot=false;optional.Vision.InLineOfSight=true;}
        Tick(d,s,.26f);
    }
    Check(!e.CanShoot&&e.GetAdditionalSensorDistance(a.Bot)>0,"visible target with blocked muzzle never gets forced CanShoot");
    Check(optional==null||!optional.CanShoot,"SAIN shootability untouched");
}
allLogs.AddRange(Log.Messages);
File.WriteAllLines(Path.Combine(AppContext.BaseDirectory,"sniper-logs.txt"),allLogs);
Console.WriteLine($"Ghost sniper awake: {checks} checks passed, production scanner/LOS/handoff/SAIN bindings, engine doubles.");
