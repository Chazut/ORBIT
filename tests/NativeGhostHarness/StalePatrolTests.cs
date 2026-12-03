using EFT;
using UnityEngine;
using DrakiaXYZ.BigBrain.Brains;

static class StalePatrolTests
{
    internal static void Run(Action<bool,string> check, Func<NativeGhostSystem> reset)
    {
        BrainManager.CustomLogicsReadOnly[typeof(SAIN.SeekCoverAction)] = 9910;
        foreach (var block in new[] { "none", "enemy", "under-fire", "medicine", "combat-layer", "non-sain", "native", "custom-result" })
        {
            reset(); var bot = new BotOwner();
            var brain = new BaseBrain { _owner = bot, CurLayerInfo = new FollowerPatrolLayer() };
            bot.Brain.Agent._strategy = brain;
            AICoreActionResult<BotLogicDecision,CoreActionResultParams>? result = new((BotLogicDecision)9910,"stale");
            LayerDecisionDouble.Next = BotLogicDecision.followerPatrol;
            if (block == "enemy") bot.Memory.GoalEnemy = new();
            if (block == "under-fire") bot.Memory.IsUnderFire = true;
            if (block == "medicine") bot.Medecine.Using = true;
            if (block == "combat-layer") brain.CurLayerInfo = new PartisanFightLayer();
            if (block == "non-sain") result = new((BotLogicDecision)9999,"another mod");
            if (block == "native") result = new(BotLogicDecision.holdPosition,"native");
            if (block == "custom-result") LayerDecisionDouble.Next = (BotLogicDecision)9999;
            var previous = result;
            NativeGhostSystem.RefreshPeacefulDecision(brain,ref result);
            check(result.Value.Action == (block == "none" ? BotLogicDecision.followerPatrol : previous.Value.Action), "stale patrol decision: "+block);
            if (block == "none") {
                bot.Brain.LastDecision=result.Value.Action;
                check(new NativeGhostSystem(new DoorSystem()).CanSleep(bot),"released SAIN result permits native sleep");
                var calls=LayerDecisionDouble.Calls;
                NativeGhostSystem.RefreshPeacefulDecision(brain,ref result);
                check(LayerDecisionDouble.Calls==calls,"healthy native decision does not call GetDecision twice");
            }
        }
    }
}
namespace SAIN { public class SeekCoverAction {} }
