using EFT;
using EFT.Interactive;
using Orbit.Systems;
using UnityEngine;
using UnityEngine.AI;

internal static class NativeDoorTests
{
    internal static void Run(Action<bool, string> check, Func<NativeGhostSystem> reset)
    {
        BotOwner Bot()
        {
            var bot = new BotOwner();
            bot.Brain.LastDecision = BotLogicDecision.simplePatrol;
            bot.Brain.Agent._strategy = new BaseBrain { _owner = bot };
            return bot;
        }
        void Sleep(NativeGhostSystem system, BotOwner bot)
        {
            check(system.CanSleep(bot), "door test bot sleeps");
            system.Add(bot);
            bot.gameObject.activeSelf = false;
            bot.Mover.GoToPoint(new(10, 0, 0), false, 0.5f);
            bot.Mover.ActualPathController.IncCornerIndex();
        }
        void Tick(NativeGhostSystem system, BotOwner bot, float time)
        { Time.time = time; Time.frameCount++; system.Move(bot); }
        foreach (var entry in new[] { "route", "status", "pass", "interact", "wait", "sequence", "manual", "interaction" })
        {
            reset();
            var door = new Door { DoorState = EDoorState.Shut };
            var system = new NativeGhostSystem(new DoorSystem { Doors = [door] });
            var bot = Bot();
            Sleep(system, bot);
            bot.DoorOpener._currentDoorLink = new() { Door = door };
            var path = bot.Mover.ActualPathController.CurPath;
            switch (entry)
            {
                case "route": Tick(system, bot, 1); break;
                case "status": check(bot.DoorOpener.UpdateDoorInteractionStatus() == DoorInteractionStatus.OpeningDoor, "pending status"); break;
                case "pass": check(!bot.DoorOpener.TryPassCurrentDoor(), "no fake physical approach"); break;
                case "interact": bot.DoorOpener.Interact(door, EInteractionType.Open); break;
                case "wait": bot.DoorOpener.WaitForDoorOpen(); break;
                case "sequence": bot.DoorOpener.RunEnteringDoorSequence(); break;
                case "manual": bot.DoorOpener.ManualUpdate(); break;
                case "interaction": bot.DoorOpener.InteractionWithDoor(); break;
            }
            check(door.Opens == 1 && bot.DoorOpener.Calls == 0 && system.WakeReason(bot) == null, entry + " opens world door only");
            Tick(system, bot, 2);
            check(bot.Position == default && ReferenceEquals(path, bot.Mover.ActualPathController.CurPath), "opening preserves route and position");
            NativeGhostSystem.ScheduleBrain(bot.Brain.Agent, out var skip);
            check(skip, "brain waits without replacing native target");
            bot.DoorOpener.WaitForDoorOpen();
            check(door.Opens == 1 && bot.Mover.ActualPathController.HavePath, "repeated native wait neither reopens nor stops route");
            door.DoorState = EDoorState.Open;
            Tick(system, bot, 3);
            check(bot.Position == default, "state Open alone cannot pass closed leaf");
            door.CurrentAngle = 90;
            Tick(system, bot, 4);
            check(bot.Position.x > 0 && system.WakeReason(bot) == null, "resumes original goal once leaf settles");
            check(!bot.DoorOpener.Interacting && !bot.DoorOpener._enteringDoorSequence
                && bot.Mover.CurrentState == EBotMoverState.Default, "no stale physical door state");
            NativeGhostSystem.ScheduleBrain(bot.Brain.Agent, out skip);
            check(!skip, "brain resumes after door completes");
            system.Remove(bot); bot.gameObject.activeSelf = true;
            bot.DoorOpener.Interact(door, EInteractionType.Open);
            check(bot.DoorOpener.Calls == 1, "awake door handler untouched");
        }
        foreach (var mode in new[] { "locked", "breach", "disabled", "inoperable", "special", "timeout", "exception", "close" })
        {
            reset();
            Door door = mode == "special" ? new SpecialDoor() : new Door();
            door.DoorState = mode == "locked" ? EDoorState.Locked : EDoorState.Shut;
            door.enabled = mode != "disabled"; door.Operatable = mode != "inoperable";
            if (mode == "exception") door.OnOpen = () => throw new InvalidOperationException("test");
            var system = new NativeGhostSystem(new DoorSystem { Doors = [door] });
            var bot = Bot(); Sleep(system, bot);
            bot.DoorOpener._currentDoorLink = new() { Door = door };
            bot.DoorOpener._doBreach = mode == "breach";
            if (mode == "close") bot.DoorOpener.Interact(door, EInteractionType.Close);
            else Tick(system, bot, 1);
            if (mode == "timeout") Tick(system, bot, 15);
            check(system.WakeReason(bot)?.Contains("door") == true && bot.Position == default, mode + " requests body before crossing");
            check(door.DoorState != EDoorState.Open && door.CurrentAngle == 0, mode + " never forces door open");
        }
        reset();
        var shared = new Door { DoorState = EDoorState.Shut };
        var group = new NativeGhostSystem(new DoorSystem { Doors = [shared] });
        var first = Bot(); var second = Bot(); Sleep(group, first); Sleep(group, second);
        Tick(group, first, 1); Tick(group, second, 1);
        check(shared.Opens == 1, "group shares opening instead of restarting animation");
        shared.DoorState = EDoorState.Open; shared.CurrentAngle = 90;
        Tick(group, first, 2); Tick(group, second, 2);
        check(first.Position.x > 0 && second.Position.x > 0, "both members resume after shared door");

        reset();
        shared = new Door { DoorState = EDoorState.Shut };
        group = new NativeGhostSystem(new DoorSystem { Doors = [shared] });
        first = Bot(); Sleep(group, first);
        group.Pin(first, 10);
        first.DoorOpener.UpdateDoorInteractionStatus(); Tick(group, first, 1);
        check(shared.Opens == 0 && first.Position == default, "simulated fight cannot open a new door");
        Tick(group, first, 11);
        check(shared.Opens == 1, "door opens once fight ends");

        reset();
        Orbit.Helpers.FikaDetection.FikaLoaded = true;
        shared = new Door { DoorState = EDoorState.Shut };
        group = new NativeGhostSystem(new DoorSystem { Doors = [shared] });
        var notices = 0;
        Action<Door, Orbit.Api.OrbitDoorEvents.Operation> notice = (door, operation) => { if (door == shared && operation == Orbit.Api.OrbitDoorEvents.Operation.Open) notices++; };
        Orbit.Api.OrbitDoorEvents.Changed += notice;
        first = Bot(); Sleep(group, first); Tick(group, first, 1);
        check(first.GetPlayer.NetworkOpens == 0 && shared.Opens == 1 && notices == 1, "Fika native Ghost uses world door and one addon notification without body interaction");
        Tick(group, first, 2);
        check(notices == 1, "native door wait does not repeat addon notification");
        Orbit.Api.OrbitDoorEvents.Changed -= notice;
        Orbit.Helpers.FikaDetection.FikaLoaded = false;

        reset();
        shared = new Door { DoorState = EDoorState.Shut };
        group = new NativeGhostSystem(new DoorSystem { Doors = [shared] });
        first = Bot(); Sleep(group, first); Tick(group, first, 1);
        first.Memory.GoalEnemy = new();
        NativeGhostSystem.ScheduleBrain(first.Brain.Agent, out var combatSkip);
        check(combatSkip && group.WakeReason(first)?.Contains("combat") == true, "door wait still checks real combat");

        reset();
        shared = new Door { DoorState = EDoorState.Open, CurrentAngle = 0 };
        group = new NativeGhostSystem(new DoorSystem { Doors = [shared] });
        first = Bot(); Sleep(group, first); Tick(group, first, 1);
        check(first.Position == default && shared.Opens == 0, "new arrival waits for already opening leaf");
        var motion = Orbit.Api.OrbitDoorPose.Interaction(shared);
        motion.ResultState = EDoorState.Open; motion.ResultAngle = -90; motion.Duration = 2;
        shared.CurrentAngle = 90; Tick(group, first, 1.5f);
        check(first.Position == default, "Ghost waits for the requested side of the swing");
        shared.CurrentAngle = -90; Tick(group, first, 2);
        check(first.Position.x > 0 && group.WakeReason(first) == null, "new arrival resumes after leaf opens");

        reset();
        var busy = Bot();
        busy.DoorOpener._enteringDoorSequence = true;
        check(!group.CanSleep(busy), "in-flight native entry sequence finishes awake");
        busy.DoorOpener._enteringDoorSequence = false; busy.Mover.CurrentState = EBotMoverState.NearDoor;
        check(!group.CanSleep(busy), "physical door approach is not adopted as a patrol goal");

        foreach (var destruction in new[] { "mover", "controller", "path", "standby", "remove" })
        {
            var system = reset(); var bot = Bot(); Sleep(system, bot);
            var mover = bot.Mover; var brain = bot.Brain.Agent;
            if (destruction is "mover" or "remove") bot.Mover = null;
            if (destruction == "controller") bot.Mover.ActualPathController = null;
            if (destruction == "path") bot.Mover.ActualPathController.Stop();
            if (destruction == "standby") bot.StandBy = null;
            if (destruction == "remove") check(system.Remove(bot), "remove tolerates disposed mover");
            NativeGhostSystem.Clear();
            check(!NativeGhostSystem.HasSleepers && !NativeGhostSystem.ScheduleBrain(brain, out _), "teardown clears all old references: " + destruction);
            check(!NativeGhostSystem.TryMoveOrder(mover, new(1, 0, 0), .5f, out _), "disposed mover no longer intercepted");
            var fresh = Bot(); Sleep(system, fresh); Tick(system, fresh, 1);
            check(fresh.Position.x > 0, "new raid can initialize and move: " + destruction);
        }

        var zsystem = reset(); var zryachiy = Bot();
        zryachiy.Profile.Info.Settings.Role = WildSpawnType.bossZryachiy;
        zryachiy.Brain.LastDecision = BotLogicDecision.lay;
        zryachiy.Brain.BaseBrain.CurLayerInfo = new ZryachiyPatrolLayer();
        zryachiy.Memory.IsInCover = true;
        check(!zsystem.CanSleep(zryachiy), "Zryachiy finishes physical posture awake");
        zryachiy.GetPlayer.MovementContext.IsInPronePose = true;
        check(zsystem.CanSleep(zryachiy), "settled peaceful Zryachiy can sleep");
        zsystem.Add(zryachiy); zryachiy.gameObject.activeSelf = false;
        Tick(zsystem, zryachiy, 1);
        NativeGhostSystem.ScheduleBrain(zryachiy.Brain.Agent, out var zskip);
        check(!zskip && zryachiy.Position == default, "Zryachiy keeps native brain and stationary wait");
        AICoreActionResult<BotLogicDecision, CoreActionResultParams>? result = new() { Action = BotLogicDecision.lay };
        NativeGhostSystem.GuardDecision(zryachiy.Brain.Agent._strategy, ref result);
        check(result.HasValue && zsystem.WakeReason(zryachiy) == null, "peaceful lay remains allowed");
        new BotLay { _owner = zryachiy }.TryLay();
        check(zsystem.WakeReason(zryachiy)?.Contains("BotLay.TryLay") == true, "physical posture attempt wakes before side effects");
        foreach (var action in new[] { BotLogicDecision.heal, BotLogicDecision.crawl, BotLogicDecision.teleportToCover, BotLogicDecision.runToCover })
            check(!NativeGhostPolicy.Supports(action.ToString(), null, false, false, peacefulLay: true), "lay adapter cannot authorize " + action);
        foreach (var mode in new[] { "enemy", "fire", "standing", "cover", "role", "layer" })
        {
            zsystem = reset(); zryachiy = Bot();
            zryachiy.Profile.Info.Settings.Role = mode == "role" ? WildSpawnType.assault : WildSpawnType.bossZryachiy;
            zryachiy.Brain.LastDecision = BotLogicDecision.lay;
            zryachiy.Brain.BaseBrain.CurLayerInfo = mode == "layer" ? new object() : new ZryachiyPatrolLayer();
            zryachiy.Memory.IsInCover = mode != "cover";
            zryachiy.Memory.IsUnderFire = mode == "fire";
            zryachiy.Memory.GoalEnemy = mode == "enemy" ? new() : null;
            zryachiy.GetPlayer.MovementContext.IsInPronePose = mode != "standing";
            check(!zsystem.CanSleep(zryachiy), "lay guard: " + mode);
        }
        reset();
        var diagnosticBot = Bot();
        var diagnostic = new NativeGhostNavigation(diagnosticBot, new DoorSystem());
        diagnostic.Request(new(10, 0, 0), .5f);
        diagnostic.Blocked("navmesh-edge", new(.15f, 0, 0), new(10, 0, 0), new(.14f, 0, 0), new(.12f, 0, 0));
        var lines = Log.Messages.Count(x => x.Contains("blocked segment:"));
        diagnostic.Blocked("navmesh-edge", new(.15f, 0, 0), new(10, 0, 0));
        check(Log.Messages.Count(x => x.Contains("blocked segment:")) == lines, "segment detail rate limited");
        Time.time = 31;
        diagnostic.Request(new(10, 0, 0), .5f);
        diagnostic.Blocked("navmesh-edge", new(.15f, 0, 0), new(10, 0, 0));
        check(Log.Messages.Any(x => x.Contains("blocked segment:") && x.Contains("repeat=3")), "repeated boundary counted across repaths");
        check(Log.Messages.Any(x => x.Contains("projected=(0.140,0.000,0.000)") || x.Contains("projected=(0,140,0,000,0,000)")), "projection logged at millimetre precision");
        Physics.CapsuleBlocked = true;
        check(!NativeGhostRelocation.IsSafe(diagnosticBot, default, new(1,0,0), new DoorSystem(), out var unsafeReason)
            && unsafeReason == "occupied-volume", "occupied landing diagnostic");
        Physics.CapsuleBlocked = false; Physics.SweepBlocked = true;
        check(!NativeGhostRelocation.IsSafe(diagnosticBot, default, new(1,0,0), new DoorSystem(), out unsafeReason)
            && unsafeReason == "solid-wall", "solid wall diagnostic");
    }
    private class SpecialDoor : Door { }
}
