using EFT;
using Orbit.Entities;
using Orbit.Navigation;
using Orbit.Systems;
using UnityEngine;
using UnityEngine.AI;

internal static class StairArrivalTests
{
    internal static void Run(Action<bool, string> check)
    {
        foreach (bool basement in new[] { false, true })
        {
            NavMesh.Edge = false;
            MovementSystem.DoorsNearby = false;
            BotGroundPlacement.Supported = _ => true;
            var owner = new BotOwner { Position = new(0, 0, 1.22f) };
            owner.Mover = new() { _owner = owner };
            var bot = new Agent { Bot = owner, Player = new() { Owner = owner }, IsActive = true };
            if (basement) Zb013Walk.Actor = bot;
            else bot.Squad.Rush = new() { WalkingRoom = true };
            bot.Objective.Status = ObjectiveStatus.Moving;
            bot.Movement.Path = new[] { bot.Position, bot.Movement.Target };
            bot.Movement.CurrentCorner = 1;
            bot.Movement.Status = MovementStatus.Moving;
            var system = new MovementSystem();
            system.Awake(bot);
            check(bot.Movement.Status == MovementStatus.Moving, "a physical walk must not end outside the doorway");
            bot.Bot.Position = new(0, 0, .22f);
            system.Awake(bot);
            check(bot.Movement.Status == MovementStatus.Stopped, "a physical walk stops on the destination");
            Zb013Walk.Actor = null;
        }
        foreach (var category in new[] { WaypointCategory.Corpse, WaypointCategory.ContainerLoot })
        {
            NavMesh.Edge = false;
            MovementSystem.DoorsNearby = false;
            BotGroundPlacement.Supported = _ => true;
            var owner = new BotOwner { Position = new(0, 0, 1.22f) };
            owner.Mover = new() { _owner = owner };
            var bot = new Agent { Bot = owner, Player = new() { Owner = owner }, IsActive = true };
            bot.Objective.Location.Category = category;
            bot.Objective.Status = ObjectiveStatus.Looting;
            bot.Movement.Path = new[] { bot.Position, bot.Movement.Target };
            bot.Movement.CurrentCorner = 1;
            bot.Movement.Status = MovementStatus.Moving;
            new MovementSystem().Awake(bot);
            check((bot.Movement.Status == MovementStatus.Moving) == (category == WaypointCategory.Corpse),
                $"{category} after wake at 1.22 m with the search still claimed");
        }
        foreach (var category in new[] { WaypointCategory.LooseLoot, WaypointCategory.ContainerLoot, WaypointCategory.Synthetic })
        foreach (var gap in new[] { .8f, -.8f, .02f })
        {
            NavMesh.Edge = false;
            MovementSystem.DoorsNearby = false;
            BotGroundPlacement.Supported = _ => true;
            var owner = new BotOwner { Position = new(-203.24f, .99f - gap, -100.49f) };
            owner.Mover = new() { _owner = owner };
            var bot = new Agent { Bot = owner, Player = new() { Owner = owner }, IsActive = true };
            bot.Objective.Location.Category = category;
            bot.Objective.Location.Position = bot.Movement.Target = new(-203.4f, .99f, -101.59f);
            bot.Movement.Path = new[] { bot.Position, bot.Movement.Target };
            bot.Movement.CurrentCorner = 1;
            bot.Movement.Status = MovementStatus.Moving;
            var system = new MovementSystem();
            system.Awake(bot);
            bool moreSteps = category != WaypointCategory.Synthetic && Math.Abs(gap) > .35f;
            check(bot.Movement.Status == (moreSteps ? MovementStatus.Moving : MovementStatus.Stopped),
                $"{category} remaining climb {gap}");
            if (!moreSteps) continue;
            bot.Bot.Position = bot.Movement.Target;
            system.Awake(bot);
            check(bot.Movement.Status == MovementStatus.Stopped, "arrival on the landing");
        }
    }
}

namespace Orbit.Navigation
{
    internal static class Zb013Walk
    {
        internal static Agent Actor;
        internal static bool OwnsWalk(Agent agent) => Actor != null && agent == Actor;
    }
}
