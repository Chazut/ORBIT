using EFT;
using Orbit.Entities;
using Orbit.Systems;
using UnityEngine;

internal static class Raid216TargetingTests
{
    internal static void Run(Action<bool,string> check)
    {
        foreach (var native in new[]{false,true})
        foreach (var scenario in new[]{"remembered","visible-no-shot","stale-shot-flag","old-personal", "future-sighting",
            "recent-personal","shootable","never-personal"})
        {
            Time.time=1200;
            var system=new DormancySystem();
            var target=new Agent { IsDormant=true }; target.Player.Position=new(800,0,0);
            var squad=new Squad { Members=new(){target} }; target.Squad=squad;
            if(native)system.AddNative(target.Bot,true);else system.Add(target);
            var source=new BotOwner(); source.GetPlayer.Position=new(1287,0,0);
            source.Profile.Info.Settings.Role=WildSpawnType.bossZryachiy;
            var enemy=new EnemyInfo { Person=target.Player,Owner=source,PersonalShoot=12 };
            switch(scenario)
            {
                case "visible-no-shot": enemy.IsVisible=true;break;
                case "stale-shot-flag": enemy.CanShoot=true;break;
                case "old-personal": enemy.HaveSeenPersonal=true;enemy.PersonalLastSeenTime=1100;break;
                case "future-sighting": enemy.HaveSeenPersonal=true;enemy.PersonalLastSeenTime=1201;break;
                case "recent-personal": enemy.HaveSeenPersonal=true;enemy.PersonalLastSeenTime=1199;break;
                case "shootable": enemy.IsVisible=enemy.CanShoot=true;break;
                case "never-personal": enemy.PersonalLastSeenTime=1199;break;
            }
            source.Memory.GoalEnemy=enemy;system.AddNative(source);system.Scan();
            var reason=native?system.NativeReason(target.Bot):system.Reason(squad);
            check((reason?.Cause==GhostWakeCause.Targeted)==(scenario is "recent-personal" or "shootable"),"raid216 targeting "+native+" "+scenario);
            check(ReferenceEquals(source.Memory.GoalEnemy,enemy),"native target memory preserved");
            if(scenario=="recent-personal")
            {
                Time.time+=4;system.Scan();
                check(system._targetedBy.Count==0,"recent visual grace expires without refreshing native memory");
            }
            source.Memory.GoalEnemy.PersonalLastSeenTime=float.NaN;source.Memory.GoalEnemy.IsVisible=false;
            system.Scan();check(system._targetedBy.Count==0,"invalid personal timestamp cannot wake");
        }
    }
}
