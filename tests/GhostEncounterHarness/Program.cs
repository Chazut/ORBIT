using Orbit.Systems;
using Orbit.Entities;
using Orbit.Looting;
using UnityEngine;
using EFT;
int checks=0;
void Check(bool yes,string why){ if(!yes)throw new Exception(why);checks++; }
if(args.Contains("--wake-only")){StagedWakeTests.RunCurrent(Check);Console.WriteLine($"PASS {checks} staged wake checks");return;}
if(args.Contains("--targeting-only")){TargetingTests.Run(Check);Raid216TargetingTests.Run(Check);StagedWakeTests.RunCurrent(Check);Console.WriteLine($"PASS {checks} targeting and wake checks");return;}
Agent Make(float x,bool ghost=false)=>new(){IsDormant=ghost,Bot=new(){GetPlayer=new(){Position=new(x,0,0)}}};
// An inventory refusal on an already sleeping actor must wake the body even
// during the normal neighbour grace period and far from the player.
{
    var sys=new DormancySystem();var bot=Make(900,true);
    bot.LootHandler=new(){NeedsAwakeInventory=true};
    var squad=new Squad{Members=new(){bot},DormancySleptAt=Time.time};sys.Add(bot);
    Check(sys.Reason(squad)?.Message?.Contains("inventory operation")==true,"blocked Ghost inventory requests wake without neighbour");
    bot.LootHandler.NeedsAwakeInventory=false;
    Check(sys.Reason(squad)==null,"healthy sleeping inventory does not wake");
    bot.IsDormant=false;bot.LootHandler.NeedsAwakeInventory=true;
    Check(sys.Reason(squad)==null,"awake actor is not repeatedly woken for inventory");
}
foreach(var nativeMovement in new[]{false,true})
{
    var sys=new DormancySystem();sys._cfg.NativeGhostMovement=nativeMovement;
    var first=new BotOwner{GetPlayer=new(){Position=new(900,0,0)}};
    var busy=new BotOwner{GetPlayer=new(){Position=new(910,0,0)}};busy.Medecine.Using=true;
    sys.AddNative(first);sys.AddNative(busy);
    Check(!sys.NativeEligible(busy),"medical hands prevent both native and stationary Ghost admission");
    sys.TrySleepNative(new object(),new(){first,busy});
    Check(sys._vanillaDormant.Count==0&&first.gameObject.activeSelf,"preflight refuses entire group before any sleep");
    busy.Medecine.Using=false;sys.TrySleepNative(new object(),new(){first,busy});
    Check(sys._vanillaDormant.Count==2,"ready group still sleeps in either mode");
}
foreach(var blocker in new[]{"none","combat","under-fire","targeted","human","scope","floor","cooldown","meds","awaiting-care","inventory","damage","extract","hands","loot-animation","door-animation"})
{
    var sys=new DormancySystem(); var ghost=Make(320,true); var awake=Make(300);
    var gs=new Squad{Members=new(){ghost}}; var candidate=new Squad{Members=new(){awake}};
    switch(blocker){
        case "combat": awake.Bot.Memory.GoalEnemy=new(); break;
        case "under-fire": awake.Bot.Memory.IsUnderFire=true; break;
        case "targeted":sys._targetedBy.Add(awake.Player.ProfileId, new Player());break;
        case "human":awake.Player.Position=new(245,0,0);break;
        case "scope":awake.Bot.Scoped=true;break;
        case "floor":sys._minAwakeBots=1;break;
        case "cooldown":candidate.DormancySleepAllowedAt=Time.time+20;break;
        case "meds":awake.Bot.Medecine.Using=true;break;
        case "awaiting-care":awake.PatrolCare.FollowUpUntil=Time.time+3;break;
        case "inventory":awake.BusyInventory=true;break;
        case "damage":awake.LastHpDropTime=Time.time-5;break;
        case "extract":awake.SoloExtractRequested=awake.NearExfil=true;break;
        case "hands":awake.Player.InventoryController.IsChangingWeapon=true;break;
        case "loot-animation":awake.LootHandler=new();awake.LootHandler.Begin(true);break;
        case "door-animation":awake.Player.MovementContext.IsAnimatorInteractionOn=true;break;
    }
    sys.Add(ghost);sys.Add(awake);sys.Run(new(){ghost,awake},new(){gs,candidate});
    Check(awake.IsDormant==(blocker=="none"),"awake eligibility: "+blocker);
    Check(ghost.IsDormant==(blocker=="none"),"existing ghost preserved only if safe: "+blocker);
}
foreach(var nativeGhost in new[]{false,true}) foreach(var eligible in new[]{false,true})
{
    var sys=new DormancySystem();var a=Make(320,!nativeGhost);var squad=new Squad{Members=new(){a}};
    var native=new BotOwner { Eligible=eligible,GetPlayer=new(){Position=new(300,0,0)} };
    if(nativeGhost&&!eligible)a.Bot.Memory.GoalEnemy=new();
    sys.Add(a);sys.AddNative(native,nativeGhost);sys.Run(new(){a},new(){squad});
    Check(a.IsDormant==eligible,"mixed ORBIT/native result");
    Check(sys._vanillaDormant.Contains(native)==eligible,"mixed native/ORBIT result");
}
{
    var sys=new DormancySystem();var old=Make(320,true);var newBot=Make(300);
    old.Bot.Scoped=true; var wake=new Squad{Members=new(){old}};var candidate=new Squad{Members=new(){newBot}};
    sys.Add(old);sys.Add(newBot);sys.Run(new(){old,newBot},new(){wake,candidate});
    Check(!old.IsDormant&&!newBot.IsDormant,"priority wake blocks candidate before any sleep");
    Check(wake.DormancySleepAllowedAt==Time.time+5,"scope wake sets short cooldown before candidates");
}
{
    var handler=new OrbitLootHandler{LootTaskRunning=true,CurrentTarget=new()};var agent=Make(500);
    var target=handler.CurrentTarget;handler._swappedWeaponIds.Add("weapon");
    using(handler.Begin(true)) Check(!handler.CanEnterGhost,"handoff rejects physical async operation");
    Check(handler.CanEnterGhost,"completed physical operation can hand off");
    handler.EnterGhost(agent);
    Check(handler.DormantMode&&handler.LootTaskRunning&&ReferenceEquals(target,handler.CurrentTarget),"same running loot session and target retained");
    Check(handler.Releases==1&&agent.GhostHandsResync,"release mover hold and defer weapon redraw");
    handler.EnterGhost(agent);Check(handler.Releases==1,"repeated handoff does not release again");
    handler._bot.GetPlayer.HandsController.Busy=true;Check(!handler.CanEnterGhost,"hands busy blocks handoff even after async callback");
}
// A player exists in the world while its BotOwner is still being initialized.
foreach(var state in new EBotState?[]{null,EBotState.PreActive,EBotState.NonActive,EBotState.Active})
{
    var sys=new DormancySystem();var ghost=Make(320,true);var awake=Make(310);
    var gs=new Squad{Members=new(){ghost}};var ready=new Squad{Members=new(){awake}};
    sys.Add(ghost);sys.Add(awake);
    var blocker=new Player{Position=new(300,0,0)};
    if(state.HasValue)blocker.AIData.BotOwner=new(){BotState=state.Value,Eligible=false,GetPlayer=blocker};
    sys._gameWorld.AllAlivePlayersList.Add(blocker);
    sys.Run(new(){ghost,awake},new(){gs,ready});
    Check(ghost.IsDormant==(state!=EBotState.Active),"spawning neighbour cannot wake ghost: "+state);
    Check(awake.IsDormant==(state!=EBotState.Active),"spawning neighbour cannot block sleep: "+state);
}
AwakeLimitTests.Run(Check);
GhostTypeTests.Run(Check);
WakeDiagnosticTests.Run(Check);
LifecycleTests.Run(Check);
TargetingTests.Run(Check);
JoiningTests.Run(Check);
SpawnGroupTests.Run(Check);
SpawnContactTests.Run(Check);
ManagedJoiningTests.Run(Check);
StagedWakeTests.RunCurrent(Check);
Console.WriteLine($"Ghost encounters and lifecycle: {checks} checks passed (production coordination, collection, eligibility and wake methods; engine doubles)");
