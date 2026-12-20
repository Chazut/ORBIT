using System;
using Comfort.Common;
using EFT.Interactive;
using Orbit.Core;
using Orbit.Entities;
using Orbit.Tasks.Actions;

static class ExtractionRemovalTests
{
    private static Scenario Foot()
    {
        var scenario = new Scenario();
        scenario.Car.Settings.ExfiltrationType = EExfiltrationType.Individual;
        scenario.Car.Status = EExfiltrationStatus.RegularMode;
        return scenario;
    }

    public static void Run(Action<bool, string> check)
    {
        // Woods, group 0. The game removes the loot carrier synchronously while a third
        // member is still approaching the exit. A late notification must be harmless too.
        foreach (var synchronous in new[] { true, false })
        {
            var scene = Foot();
            var first = scene.Add(false);
            var carrier = scene.Add(false);
            var last = scene.Add(false);
            var manager = Singleton<OrbitManager>.Instance;
            void Notify(Agent agent)
            {
                manager.RemoveAgent(agent, agent.ExtractionInProgress ? AgentRemoval.Extracted : AgentRemoval.Death);
            }
            int calls = 0;
            foreach (var member in new[] { first, carrier })
            {
                member.Bot.LeaveData.Removing = () =>
                {
                    calls++;
                    if (synchronous) Notify(member);
                };
                check(ExtractAction.ForceDespawn(member), "a valid exit completes the extraction");
                if (!synchronous) Notify(member);
                check(manager.Removals[member] == AgentRemoval.Extracted && !member.ExtractionInProgress,
                    $"departing member retired as extracted, synchronous={synchronous}");
            }
            check(calls == 2 && manager.Removals.Count == 2 && scene.Squad.Members.Count == 1
                && scene.Squad.Members[0] == last, "each departure retires one member");
            manager.RemoveAgent(last);
            check(manager.Removals[last] == AgentRemoval.Death, "a real death during approach keeps the death path");
        }

        {
            var scene = Foot();
            var departing = scene.Add(false);
            var other = scene.Add(false);
            var manager = Singleton<OrbitManager>.Instance;
            departing.Bot.LeaveData.Removing = () =>
            {
                if (!departing.ExtractionInProgress || other.ExtractionInProgress)
                    throw new Exception("the departure marker must be limited to the departing agent");
                manager.RemoveAgent(other);
                throw new Exception("native exit refused");
            };
            scene.Tick(0);
            scene.Tick(5);
            check(manager.HasAgent(departing) && !departing.ExtractionInProgress
                && departing.Objective.Status == ObjectiveStatus.Failed, "a failed exit leaves the agent available for replanning");
            check(manager.Removals[other] == AgentRemoval.Death, "another bot can die during RemoveFromMap");
            manager.RemoveAgent(departing);
            check(manager.Removals[departing] == AgentRemoval.Death, "a failed attempt cannot mask a later death");
        }

        {
            var scene = Foot();
            var bot = scene.Add(false);
            var manager = Singleton<OrbitManager>.Instance;
            bot.Bot.LeaveData.Removing = () => throw new Exception("watchdog exit refused");
            check(!ExtractAction.ForceDespawn(bot) && bot.Objective.Status == ObjectiveStatus.Extracting
                && !bot.ExtractionInProgress && manager.HasAgent(bot), "a failed watchdog attempt preserves the approach");
            bot.Bot.LeaveData.Removing = () =>
            {
                manager.RemoveAgent(bot, AgentRemoval.Extracted);
                throw new Exception("a later listener failed after removal");
            };
            check(ExtractAction.ForceDespawn(bot) && !bot.ExtractionInProgress && manager.Removals.Count == 1,
                "a late listener failure cannot restart a completed departure");
        }
    }
}
