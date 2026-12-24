using EFT;
using Orbit.Entities;
using Orbit.Systems;
using UnityEngine;

internal static class WakeDiagnosticTests
{
    public static void Run(Action<bool,string> check)
    {
        foreach (var wakePreferred in new[] { false, true })
        {
            Time.time = 2000;
            var sys = new DormancySystem();
            var a = new Agent { IsDormant = true, Bot = new() { GetPlayer = new() { Position = new(500,0,0) } } };
            var b = new Agent { IsDormant = true, Bot = new() { GetPlayer = new() { Position = new(510,0,0) } } };
            var squad = new Squad { Members = new() { a,b } };
            a.Squad=b.Squad=squad; sys.Add(a);sys.Add(b);
            var trigger = new BotOwner { GetPlayer = new() { ProfileId="trigger", Profile=new(){Nickname="awake neighbour"}, Position = new(530,0,0) } };
            trigger.Memory.IsUnderFire=true; sys.AddNative(trigger);
            sys.Run(new(){a,b},new(){squad},wakePreferred);
            check(sys.WakeEvents.Count==2,"Both members receive wake attribution: "+wakePreferred);
            check(sys.WakeEvents.All(e=>e.reason.Cause==GhostWakeCause.BotProximity && e.reason.TriggerProfileId=="trigger" && e.reason.TriggerName=="awake neighbour" && e.reason.MemberProfileId==a.Player.ProfileId && e.reason.Distance==30),"Squad retains real triggering neighbor and member: "+wakePreferred);
            sys.Run(new(){a,b},new(){squad},wakePreferred);
            check(sys.WakeEvents.Count==2,"Awake bots do not repeat wake events: "+wakePreferred);
            var native=new BotOwner { GetPlayer=new(){Position=new(520,0,0)} };sys.AddNative(native,true);
            var reason=sys.NativeReason(native);
            check(reason?.Cause==GhostWakeCause.BotProximity && reason.Value.TriggerProfileId!=null,"Native wake also identifies neighbor");
            sys.WakeNative(native,reason.Value);
            check(sys.WakeEvents.Count==3,"Native wake event recorded once");
        }
    }
}
