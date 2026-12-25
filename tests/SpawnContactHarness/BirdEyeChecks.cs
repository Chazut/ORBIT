#if SPT5
using Comfort.Common;
using EFT;
using Orbit.Patches;

internal static class BirdEyeChecks
{
    public static void Run(Action<bool, string> check)
    {
        var layer = new BirdEyeHoldLayer();
        var world = new GameWorld();
        var memory = layer._owner.Memory;
        var previous = new EnemyInfo { Person = new Player { RaidId = 3 } };
        var current = new EnemyInfo { Person = new Player { RaidId = 4 } };
        layer._lastEnemy = previous;
        check(!BirdEyeHoldTargetPatch.Prefix(layer), "no inventory access during teardown");

        Singleton<GameWorld>.Instance = world;
        world.Alive[4] = current.Person;
        memory.GoalEnemy = current;
        check(BirdEyeHoldTargetPatch.Prefix(layer) && layer._lastEnemy == null,
            "a dead previous target cannot prevent the live handoff");
        check(memory.GoalEnemy == current, "the bot's combat target is unchanged");
        layer._lastEnemy = previous;
        world.Alive[3] = previous.Person;
        check(BirdEyeHoldTargetPatch.Prefix(layer) && layer._lastEnemy == previous,
            "native code still unsubscribes a live previous target");
        world.Alive.Remove(4);
        check(!BirdEyeHoldTargetPatch.Prefix(layer) && memory.GoalEnemy == current,
            "an unavailable new target only skips BirdHold's inventory callback");
        memory.GoalEnemy = null;
        check(BirdEyeHoldTargetPatch.Prefix(layer), "native clearing still runs");
        Singleton<GameWorld>.Instance = null;
    }
}

public class BirdEyeHoldLayer
{
    public BotOwner _owner = new();
    public EnemyInfo _lastEnemy;
    public void OnGoalEnemyChanged(BotOwner owner) { }
}

namespace EFT
{
    public class GameWorld
    {
        public readonly Dictionary<int, Player> Alive = new();
        public Player GetAlivePlayerByRaidID(int id) => Alive.GetValueOrDefault(id);
    }
}
#endif
