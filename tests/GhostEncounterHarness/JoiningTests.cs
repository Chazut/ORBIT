using EFT;
using Orbit.Entities;
using Orbit.Systems;
using UnityEngine;

internal static class JoiningTests
{
    internal static void Run(Action<bool,string> check)
    {
        foreach (var mode in new[]{"safe","preactive","nonactive","combat","human","scope","targeted","damage","unsupported","floor","outside-blocker","sleeping-hurt","wake-preferred"})
        {
            Time.time=1000;
            var system=new DormancySystem();
            var key=new Group();
            BotOwner Bot(float x)=>new(){BotsGroup=key,GetPlayer=new(){Position=new(x,0,0)}};
            var leader=Bot(400); var recruit=Bot(405);
            system.AddNative(leader,true); leader.gameObject.SetActive(false);
            system._vanillaGroupSleptAt[key]=900;
            system.AddNative(recruit);
            if(mode=="preactive")recruit.BotState=EBotState.PreActive;
            if(mode=="nonactive")recruit.BotState=EBotState.NonActive;
            if(mode=="combat")recruit.Memory.GoalEnemy=new();
            if(mode=="human")recruit.GetPlayer.Position=new(150,0,0);
            if(mode=="scope")recruit.Scoped=true;
            if(mode=="targeted")system._targetedBy[recruit.ProfileId]=new();
            if(mode=="damage")system._vanillaHpDropAt[recruit]=Time.time;
            if(mode=="unsupported")recruit.Eligible=false;
            if(mode=="floor")system._minAwakeBots=1;
            if(mode=="sleeping-hurt")leader.GetPlayer.HealthController.Hp=400;
            if(mode=="outside-blocker")system.AddNative(new(){Eligible=false,GetPlayer=new(){Position=new(410,0,0)}});
            system.Run(new(),new(),mode=="wake-preferred");
            var safe=mode=="safe";
            var pending=mode is "preactive" or "nonactive";
            check(system._vanillaDormant.Contains(leader)==(safe||pending),"existing member sleep state: "+mode);
            check(system._vanillaDormant.Contains(recruit)==safe,"new member sleep eligibility: "+mode);
            check(system._nativeGhosts.Adds[leader]==1,"no resetting existing native Ghost route/state: "+mode);
            if(safe||pending)
            {
                check(leader.Activations==0 && !leader.gameObject.activeSelf,"existing body never wakes: "+mode);
                check(system._vanillaGroupSleptAt[key]==900,"joining does not renew group grace: "+mode);
            }
            if(pending)
            {
                Time.time+=1;recruit.BotState=EBotState.Active;
                system.Run(new(),new());
                check(system._vanillaDormant.Contains(recruit) && leader.Activations==0,"spawn joins after initialization: "+mode);
            }
            if(safe)
            {
                for(int i=0;i<120;i++){Time.time+=.5f;system.Run(new(),new());}
                check(leader.Activations==0 && recruit.Activations==0 && system._nativeGhosts.Adds[recruit]==1,"no wake cascade or repeated Add over a minute");
            }
        }
    }
}
