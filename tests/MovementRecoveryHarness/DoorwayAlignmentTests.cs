#if SPT5
using UnityEngine;

internal static class DoorwayAlignmentTests
{
    internal static void Run(Action<bool, string> check)
    {
        // The narrow opening has about 0.25 m of usable capsule travel across the frame.
        // Exercise the real awake follower on a slope with the navmesh shortcut available.
        int Advance(float offset, float along, bool held, bool sprint = false)
        {
            var target = new Vector3(0, 0, 5);
            var (system, bot) = SprintTests.Create(target);
            bot.Movement.Path = new[] { Vector3.zero, new Vector3(offset, .12f, along),
                new Vector3(offset, .2f, along + 1.6f), target };
            bot.Movement.HeldCorners = held ? 2UL : 0;
            bot.Player.Physical.Sprinting = sprint;
            system.Awake(bot);
            return bot.Movement.CurrentCorner;
        }

        check(Advance(.17f, -.45f, true) == 1, "walk back to the held approach despite a clear shortcut");
        check(Advance(.17f, -.16f, true) == 1, "walking capture radius cannot cut across the jamb");
        check(Advance(-.17f, .43f, true, true) == 1, "sprinting cannot cut across the other jamb");
        check(Advance(.05f, .26f, true) == 2, "aligned walker can advance along a sloped doorway");
        check(Advance(.17f, -.45f, false) == 2, "ordinary unheld corners retain the navmesh shortcut");
    }
}
#endif
