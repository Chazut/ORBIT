using EFT;
using Orbit.Entities;
using Orbit.Systems;
using UnityEngine;

internal static class ManagedJoiningTests
{
    internal static void Run(Action<bool,string> check)
    {
        foreach (var wakePreferred in new[]{false,true})
        foreach (var reversed in new[]{false,true})
        {
            Time.time=1000;
            var sys=new DormancySystem();
            var old=new Agent{Bot=new(){GetPlayer=new(){Position=new(400,0,0)}}};
            var squad=new Squad{Members=new(){old}};old.Squad=squad;sys.Add(old);
            sys.Run(new(){old},new(){squad},wakePreferred);
            check(old.IsDormant,"first member sleeps before late join");
            var sleptAt=squad.DormancySleptAt;
            Time.time+=20;
            var recruit=new Agent{Bot=new(){GetPlayer=new(){Position=new(405,0,0)}},Squad=squad};sys.Add(recruit);
            squad.Members.Add(recruit);
            if(reversed)squad.Members.Reverse();
            sys.Run(new(){old,recruit},new(){squad},wakePreferred);
            check(old.IsDormant && recruit.IsDormant,"late managed member joins existing Ghost squad in either order/mode");
            check(sys.SleepCalls[old]==1 && sys.SleepCalls[recruit]==1,"existing sleeper is never slept twice");
            check(squad.DormancySleptAt==sleptAt && old.Bot.Activations==0,"joining preserves grace and sleeping body");
            for(var tick=0;tick<120;tick++){Time.time+=.5f;sys.Run(new(){old,recruit},new(){squad},wakePreferred);}
            check(old.IsDormant && recruit.IsDormant && old.Bot.Activations==0 && recruit.Bot.Activations==0,"joined group remains asleep over a minute");
            check(sys.SleepCalls[old]==1 && sys.SleepCalls[recruit]==1,"no repeated sleep recipe after reconciliation");
        }

        foreach (var wakePreferred in new[]{false,true})
        foreach (var blocker in new[]{"combat","under-fire","targeted","human","hysteresis-ring","scope","floor","cooldown","meds","inventory","recent-damage","sleeping-damage","extract","hands","loot-animation","door-animation","preactive","nonactive","external-inactive","outside-blocker","loot-disabled"})
        {
            Time.time=2000;
            var sys=new DormancySystem();
            var old=new Agent{Bot=new(){GetPlayer=new(){Position=new(400,0,0)}}};
            var squad=new Squad{Members=new(){old}};old.Squad=squad;sys.Add(old);
            sys.Run(new(){old},new(){squad},wakePreferred);
            Time.time+=20;
            var recruit=new Agent{Bot=new(){GetPlayer=new(){Position=new(405,0,0)}},Squad=squad};
            sys.Add(recruit);squad.Members.Add(recruit);
            switch(blocker)
            {
                case "combat": recruit.Bot.Memory.GoalEnemy=new();break;
                case "under-fire": recruit.Bot.Memory.IsUnderFire=true;break;
                case "targeted": sys._targetedBy[recruit.Player.ProfileId]=new Player();break;
                case "human": recruit.Player.Position=new(150,0,0);break;
                case "hysteresis-ring": recruit.Player.Position=new(230,0,0);break;
                case "scope": recruit.Bot.Scoped=true;break;
                case "floor": sys._minAwakeBots=1;break;
                case "cooldown": squad.DormancySleepAllowedAt=Time.time+20;break;
                case "meds": recruit.Bot.Medecine.Using=true;break;
                case "inventory": recruit.BusyInventory=true;break;
                case "recent-damage": recruit.LastHpDropTime=Time.time;break;
                case "sleeping-damage": old.Player.HealthController.Hp=400;break;
                case "extract": recruit.SoloExtractRequested=recruit.NearExfil=true;break;
                case "hands": recruit.Player.HandsController.Busy=true;break;
                case "loot-animation": recruit.LootHandler=new();recruit.LootHandler.Begin(true);break;
                case "door-animation": recruit.Player.MovementContext.IsAnimatorInteractionOn=true;break;
                case "preactive": recruit.Bot.BotState=EBotState.PreActive;break;
                case "nonactive": recruit.Bot.BotState=EBotState.NonActive;break;
                case "external-inactive": recruit.Bot.gameObject.SetActive(false);break;
                case "outside-blocker": sys.AddNative(new(){Eligible=false,GetPlayer=new(){Position=new(410,0,0)}});break;
                case "loot-disabled": sys._cfg.GhostLooting=false;recruit.LootHandler=new(){LootTaskRunning=true};break;
            }
            var state=recruit.Bot.BotState;var body=recruit.Bot.gameObject.activeSelf;
            sys.Run(new(){old,recruit},new(){squad},wakePreferred);
            check(!old.IsDormant && !recruit.IsDormant,"unsafe newcomer wakes existing squad: "+blocker);
            check(old.Bot.Activations==1 && recruit.Bot.Activations==0,"wake recipe runs only for former sleepers: "+blocker);
            check(recruit.Bot.BotState==state && recruit.Bot.gameObject.activeSelf==body,"newcomer retains native activation state: "+blocker);
            check(sys.SleepCalls[old]==1 && !sys.SleepCalls.ContainsKey(recruit),"blocked newcomer never enters sleep recipe: "+blocker);
            check(sys.WakeEvents.Count==1 && sys.WakeEvents[0].player==old.Player,"one wake event for the body that actually woke: "+blocker);
            if(blocker is "targeted" or "sleeping-damage")
                check(squad.DormancySleepAllowedAt==Time.time+30,"strong wake cause retains its recovery delay");
        }

        foreach(var wakePreferred in new[]{false,true})
        {
            Time.time=3000;
            var sys=new DormancySystem();
            var old=new Agent{Bot=new(){GetPlayer=new(){Position=new(400,0,0)}}};
            var squad=new Squad{Members=new(){old}};old.Squad=squad;sys.Add(old);sys.Run(new(){old},new(){squad},wakePreferred);
            var recruit=new Agent{Bot=new(){GetPlayer=new(){Position=new(405,0,0)}},Squad=squad,DormantHpBaseline=500};
            squad.Members.Add(recruit);sys.Add(recruit);Time.time+=20;
            sys._minAwakeBots=1;
            var far=new BotOwner{Eligible=false,GetPlayer=new(){Position=new(1000,0,0)}};sys.AddNative(far);
            sys.Run(new(){old,recruit},new(){squad},wakePreferred);
            check(old.IsDormant && recruit.IsDormant && sys._lastAwakeStandard==1,"floor subtracts only the awake standard newcomer");
            check(squad.DormancySleepAllowedAt<Time.time && recruit.DormantHpBaseline==440,"awake newcomer does not use its stale Ghost HP baseline");

            Time.time+=20;
            var third=new Agent{Bot=new(){GetPlayer=new(){Position=new(415,0,0)}},Squad=squad};
            third.Bot.Profile.Info.Settings.Role=WildSpawnType.assault;
            squad.Members.Add(third);sys.Add(third);
            sys.Run(new(){old,recruit,third},new(){squad},wakePreferred);
            check(third.IsDormant && sys._lastAwakeStandard==1,"default-dormant newcomer consumes no standard awake slot");
            check(sys.SleepCalls[old]==1 && sys.SleepCalls[recruit]==1 && sys.SleepCalls[third]==1,"successive joins retain each existing sleeper");
        }
    }
}
