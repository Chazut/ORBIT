using Comfort.Common;
using EFT;
using Orbit.Systems;
using UnityEngine;
using UnityEngine.AI;

internal static class NativeOverlapTests
{
    internal static void Run(Action<bool, string> check, Func<NativeGhostSystem> setup)
    {
        BotOwner Hunter(NativeGhostSystem system, BotsGroup group)
        {
            var bot = new BotOwner { BotsGroup = group };
            bot.Profile.Info.Settings.Role = WildSpawnType.pmcBot;
            bot.Brain.LastDecision = (BotLogicDecision)9002;
            bot.Brain.Agent._strategy = new BaseBrain { _owner = bot };
            bot.BotFollower.BossToFollow = new() { Position = new(24, 0, 0) };
            bot.Hunt = new()
            {
                botOwner = bot, active = true, shouldRegroup = true, isRegrouping = true,
                regroupPoint = new(24, 0, 0), NextRegroupPoint = new(24, 0, 0),
            };
            bot.GetPlayer.IsAI = true;
            system.Add(bot);
            bot.gameObject.activeSelf = bot.GetPlayer.gameObject.activeSelf = false;
            Singleton<GameWorld>.Instance.AllAlivePlayersList.Add(bot.GetPlayer);
            bot.Mover.GoToPoint(bot.Hunt.regroupPoint, true, 0.5f);
            return bot;
        }

        var system = setup(); var group = new BotsGroup();
        var a = Hunter(system, group); var b = Hunter(system, group);
        var doors = new DoorSystem();
        bool Safe(Vector3 to) => NativeGhostRelocation.IsSafe(a, a.Position, to, doors);
        check(Safe(new(0.2f, 0, 0)), "overlapping sleeping allies can separate by a fine edge step");
        Singleton<GameWorld>.Instance.MissingBridge = true;
        check(!Safe(new(0.2f, 0, 0)), "unresolved hostility handle keeps guard");
        Singleton<GameWorld>.Instance.MissingBridge = false;
        check(!Safe(new(0.1f, 0, 0)), "insufficient separation stays blocked");
        check(!Safe(new(1.6f, 0, 0)), "overlap exception cannot extend to a long relocation");
        check(!Safe(new(0, 0.7f, 0)), "vertical separation does not clear overlapping bodies");
        b.GetPlayer.Transform.position = new(0.3f, 0, 0);
        check(!Safe(new(0.7f, 0, 0)), "cannot pass through ally even when landing farther away");
        check(Safe(new(-0.2f, 0, 0)), "can move away from an offset overlapping ally");
        b.GetPlayer.Transform.position = new(1, 0, 0);
        check(!Safe(new(-0.2f, 0, 0)), "nearby non-overlapping ally retains three metre guard");
        b.GetPlayer.Transform.position = default;
        b.BotsGroup = new();
        check(!Safe(new(0.2f, 0, 0)), "different ghost group retains guard");
        b.BotsGroup = null;
        check(!Safe(new(0.2f, 0, 0)), "unknown group retains guard");
        b.BotsGroup = group;
        group.Enemies.Add(b.GetPlayer);
        check(!Safe(new(0.2f, 0, 0)), "hostile member never receives separation exception");
        group.Enemies.Clear();
        b.GetPlayer.gameObject.activeSelf = true;
        check(!Safe(new(0.2f, 0, 0)), "awake body still blocks local recovery");
        b.GetPlayer.gameObject.activeSelf = false;
        system.Pin(b, 100f);
        check(!Safe(new(0.2f, 0, 0)), "fighting ally still blocks separation");
        system.Pin(b, 0f);
        system.Pin(a, 100f);
        check(!Safe(new(0.2f, 0, 0)), "fighting recovering bot cannot use exception");
        system.Pin(a, 0f);
        Physics.SweepBlocked = true;
        check(!Safe(new(0.2f, 0, 0)), "separation keeps wall protection");
        Physics.SweepBlocked = false; Physics.CapsuleBlocked = true;
        check(!Safe(new(0.2f, 0, 0)), "separation keeps occupied landing protection");
        Physics.CapsuleBlocked = false; Orbit.Navigation.DangerZones.Inside = true;
        check(!Safe(new(0.2f, 0, 0)), "separation keeps danger protection");
        Orbit.Navigation.DangerZones.Inside = false;
        doors.Doors = [new EFT.Interactive.Door { DoorState=EFT.Interactive.EDoorState.Shut,
            Collider=new Collider { bounds=new Bounds { ContainsPoint=true } } }];
        check(!Safe(new(0.2f, 0, 0)), "closed door still blocks separation");
        doors.Doors[0].DoorState = EFT.Interactive.EDoorState.Open;
        check(Safe(new(0.2f, 0, 0)), "open door allows otherwise safe separation");
        doors.Doors = [];
        var human = new Player(); human.Transform.position = new(50, 0, 0);
        Singleton<GameWorld>.Instance.AllAlivePlayersList.Add(human);
        check(!Safe(new(0.2f, 0, 0)), "human nearby still blocks separation");
        human.Transform.position = new(200, 0, 0); Physics.Occluded = (x, y) => false;
        check(!Safe(new(0.2f, 0, 0)), "human visibility still blocks separation");
        Physics.Occluded = (x, y) => true;
        var stranger = new Player { IsAI = true }; stranger.Transform.position = new(10, 0, 0);
        Singleton<GameWorld>.Instance.AllAlivePlayersList.Add(stranger);
        check(!Safe(new(0.2f, 0, 0)), "awake encounter nearby still blocks separation");

        system = setup(); group = new(); a = Hunter(system, group); b = Hunter(system, group);
        NavMesh.Edge = (from, to) => from.x < 0.15f && to.x > from.x;
        Physics.SweepTest = (from, to) => Vector3.Distance(from, to) >= 0.5f;
        for (var i = 0; i < 1800 && (a.Position.x < 14 || b.Position.x < 14); i++)
        {
            Time.time += 0.1f; Time.deltaTime = 0.1f; Time.frameCount++;
            system.Move(a); system.Move(b);
        }
        check(a.Position.x > 14 && b.Position.x > 14, "two overlapping followers recover across seam then walk toward leader");
        check(!a.gameObject.activeSelf && !b.gameObject.activeSelf && system.WakeReason(a) == null && system.WakeReason(b) == null,
            "both followers stay Ghost during recovery");
        check(a.Hunt.regroupPoint == new Vector3(24, 0, 0) && b.Hunt.regroupPoint == new Vector3(24, 0, 0)
            && a.Hunt.shouldRegroup && b.Hunt.shouldRegroup, "native targets and regroup policy remain authoritative");
    }
}
