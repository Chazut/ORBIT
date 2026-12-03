using EFT;
using Orbit.Systems;
using UnityEngine;

static class FollowerSuccessionTests
{
    internal static void Run(Action<bool,string> check, Func<NativeGhostSystem> create)
    {
        BotOwner Bot() { var b=new BotOwner(); b.Brain.LastDecision=BotLogicDecision.followerPatrol;
            b.Brain.Agent._strategy=new BaseBrain{_owner=b}; return b; }
        foreach (bool registered in new[]{false,true})
        {
            var sys=create(); var follower=Bot(); var successor=Bot(); successor.Boss.IamBoss=true;
            var dead=new Boss { IsAlive=false, IamBoss=true };
            follower.BotFollower.BossToFollow=dead;
            var old=follower.BotFollower.PatrolDataFollower;
            old.IsInited=true; old.followerAIBase=new object();
            follower.BotsGroup=new(){ Members=new(){follower,successor},MembersCount=2 };
            if(registered) successor.Boss.Followers.Add(follower);
            check(sys.CanSleep(follower),"dead-leader follower can enter native Ghost before the next brain tick");
            sys.Add(follower);follower.gameObject.activeSelf=false;Time.time=1;
            check(NativeGhostSystem.ScheduleBrain(follower.Brain.Agent,out var skip) && !skip,"orphan repair allows the same sleeping brain tick");
            check(follower.BotFollower.BossToFollow==successor.Boss,"survivor follows the living leader elected in its own group");
            check(old.Disposed && !ReferenceEquals(old,follower.BotFollower.PatrolDataFollower),"disposed follower action cannot survive succession");
            check(follower.BotFollower.PatrolDataFollower.IsInited,"successor follower controller is activated");
            check(successor.Boss.Followers.Count==1,"succession never duplicates a registered follower");
            check(sys.WakeReason(follower)==null && !follower.gameObject.activeSelf,"leader death does not wake the follower");
            var controller=follower.BotFollower.PatrolDataFollower;
            Time.time=2;NativeGhostSystem.ScheduleBrain(follower.Brain.Agent,out skip);
            check(ReferenceEquals(controller,follower.BotFollower.PatrolDataFollower),"healthy successor is not repeatedly rebound");
        }
        {
            create();var promoted=Bot();promoted.Boss.IamBoss=true;
            promoted.BotFollower.BossToFollow=new(){IsAlive=false};
            check(NativeGhostFollowers.Reconcile(promoted),"promoted survivor drops former boss");
            check(promoted.BotFollower.BossToFollow==null && promoted.Boss.PatrolResets==1,"promoted survivor resumes its native boss patrol");
            check(!promoted.BotFollower.PatrolDataFollower.IsInited,"promoted survivor cannot tick disposed follower action");
        }
        {
            create();var orphan=Bot();orphan.BotFollower.BossToFollow=new(){IsAlive=false};
            var invalid=Bot();invalid.IsDead=true;invalid.Boss.IamBoss=true;
            var inactive=Bot();inactive.BotState=EBotState.NonActive;inactive.Boss.IamBoss=true;
            var refusing=Bot();refusing.Boss.IamBoss=true;refusing.Boss.RefuseFollowers=true;
            orphan.BotsGroup=new(){Members=new(){orphan,invalid,inactive,refusing},MembersCount=4};
            check(NativeGhostFollowers.Reconcile(orphan),"orphan without an accepting living leader is repaired");
            check(orphan.BotFollower.BossToFollow==null && orphan.PatrollingData.Mode==PatrolMode.simple,"no forced promotion, unrelated leader, or refusal bypass");
            check(!orphan.BotFollower.PatrolDataFollower.IsInited,"orphan can use normal patrol without disposed action");
        }
        foreach(var leader in new Leader[]{null,new(){IsAlive=true},new(){IsAI=false,IsAlive=false}})
        {
            var bot=Bot();bot.BotFollower.BossToFollow=leader;var controller=bot.BotFollower.PatrolDataFollower;
            check(!NativeGhostFollowers.Reconcile(bot) && ReferenceEquals(controller,bot.BotFollower.PatrolDataFollower),"unowned, healthy and human follower relationships are untouched");
        }
        var healthy=Bot();healthy.BotFollower.BossToFollow=new();
        Measure(healthy);
        var allocated=Measure(healthy);
        check(allocated==0,$"healthy follower check allocates nothing, got {allocated}");
    }
    static long Measure(BotOwner bot)
    {
        var before=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<10000;i++)NativeGhostFollowers.Reconcile(bot);
        return GC.GetAllocatedBytesForCurrentThread()-before;
    }
}
