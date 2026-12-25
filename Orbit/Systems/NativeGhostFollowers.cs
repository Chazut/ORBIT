using EFT;
#if SPT5
using Orbit.Helpers;
#endif

namespace Orbit.Systems;

// A disposed boss can remain in BotFollower.BossToFollow: native Dispose only clears a living boss.
// Repair that stale relationship before the sleeping brain reads its former leader's disposed mover.
internal static class NativeGhostFollowers
{
    internal static bool Reconcile(BotOwner bot)
    {
        var follower = bot.BotFollower;
        var former = follower?.BossToFollow;
        if (former == null || !former.IsAI || former.IsAlive) return false;

        follower.PatrolDataFollower.Dispose();
        follower.BossToFollow = null;
        // Dispose does not reset IsInited. A fresh controller must not keep the old follower action alive.
#if SPT5
        // SPT 5.0 port: 1.3.5's ctor takes only the owner; set the index and main-way flag as 4.1's ctor did.
        follower.PatrolDataFollower = new PatrolDataFollower(bot) { _index = follower.Index, _IsMainWay_k__BackingField = true };
#else
        follower.PatrolDataFollower = new PatrolDataFollower(bot, follower.Index);
#endif
        if (bot.Boss is { IamBoss: true })
            bot.Boss.SetPatrolMode();
        else
        {
            var chooser = PatrollingData.GetPointChooser(bot, PatrolMode.simple, bot.SpawnProfileData);
            bot.PatrollingData.SetMode(PatrolMode.simple, chooser);
            // Keep the leader elected by the game or faction. Never select an unrelated nearby boss.
            var group = bot.BotsGroup;
            for (var i = 0; group != null && i < group.MembersCount; i++)
            {
#if SPT5
                var candidate = Il2Cpp.Member(group, i);
#else
                var candidate = group.Member(i);
#endif
                if (candidate == null || candidate == bot || candidate.IsDead
                    || candidate.BotState != EBotState.Active || candidate.Boss is not { IamBoss: true }) continue;
                var index = candidate.Boss.Followers.IndexOf(bot);
                if (index >= 0) follower.SetToFollow(candidate.Boss, index, true);
                else candidate.Boss.OfferSelf(bot);
                if (follower.BossToFollow != null) break;
            }
        }
        Log.Info($"NATIVE GHOST FOLLOWER: {bot.Profile.Nickname} released dead leader; promoted={bot.Boss?.IamBoss == true} rejoined={follower.BossToFollow != null}");
        return true;
    }
}
