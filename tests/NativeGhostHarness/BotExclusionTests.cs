using EFT;
using Orbit.Api;
using Orbit.Systems;
using UnityEngine;

static class BotExclusionTests
{
    internal static void Run(Action<bool, string> check, Func<NativeGhostSystem> create)
    {
        foreach (var restrictions in new[] { OrbitBotControl.Excluded, OrbitBotControl.SleepBlocked })
        {
        var system = create();
        var bot = new BotOwner();
        bot.Brain.LastDecision = BotLogicDecision.simplePatrol;
        bot.Brain.Agent._strategy = new BaseBrain { _owner = bot };
        restrictions.Add(bot);
        check(!system.CanSleep(bot), "excluded native bot never admitted");
        system.Add(bot);
        check(!NativeGhostSystem.ScheduleBrain(bot.Brain.Agent, out _), "direct sleep registration also respects exclusion");
        restrictions.Clear();
        bot.gameObject.activeSelf = true;
        check(system.CanSleep(bot), "re-enabled native bot regains normal Ghost eligibility");
        check(system.CanSleep(bot), "ordinary native bot still admitted");
        system.Add(bot);
        bot.gameObject.activeSelf = false;
        var position = bot.Position;
        restrictions.Add(bot);
        Time.time = 3;
        check(NativeGhostSystem.ScheduleBrain(bot.Brain.Agent, out var skip) && skip,
            "already asleep excluded bot cannot tick its inactive brain while awaiting physical wake");
        system.Move(bot);
        check((position - bot.Position).sqrMagnitude == 0, "pending excluded native bot cannot keep walking as a Ghost");
        system.Remove(bot);
        check(!NativeGhostSystem.ScheduleBrain(bot.Brain.Agent, out _), "wake removes native hook ownership");
        restrictions.Clear();
        }
    }
}
