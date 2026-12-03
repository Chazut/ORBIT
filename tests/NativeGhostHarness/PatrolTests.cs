using EFT;
using Orbit.Systems;
using UnityEngine;
using UnityEngine.AI;
using HarmonyLib;
using System.Reflection.Emit;

internal static class PatrolTests
{
    public static void Run(Action<bool, string> check, Func<NativeGhostSystem> reset)
    {
        BotOwner Bot(AReserveWayAction action, PatrolStatus status = PatrolStatus.stay, BotLogicDecision decision = BotLogicDecision.alternativePatrol)
        {
            var bot = new BotOwner();
            bot.Brain.LastDecision = decision;
            bot.Brain.Agent._strategy = new BaseBrain { _owner = bot };
            bot.PatrollingData.Status = status;
            bot.PatrollingData.CurPatrolPoint = new() { TargetPoint = new() { ActionData = action } };
            return bot;
        }
        void Sleep(NativeGhostSystem system, BotOwner bot)
        {
            check(system.CanSleep(bot), "reserve behaviour can sleep");
            system.Add(bot); bot.gameObject.activeSelf = false;
        }
        void Tick(NativeGhostSystem system, BotOwner bot, PatrollingAlternative node)
        {
            Time.time += .1f; Time.frameCount++;
            NativeGhostSystem.ScheduleBrain(bot.Brain.Agent, out var skip);
            if (!skip) node.UpdateNodeByBrain(new());
            system.Move(bot);
        }
        // The whole group can now sleep. The old blanket metadata check rejects its leader.
        var system = reset();
        var leader = Bot(new WalkReservWay());
        var squad = new[] { leader, Bot(null, decision: BotLogicDecision.followerPatrol), Bot(null, decision: BotLogicDecision.followerPatrol),
            Bot(null, decision: BotLogicDecision.followerPatrol), Bot(null, decision: BotLogicDecision.followerPatrol) };
        check(squad.All(system.CanSleepForTest), "Reshala and four followers pass native eligibility with passive reserve data");
        foreach (var member in squad) Sleep(system, member);
        var node = new PatrollingAlternative(leader);
        var action = (WalkReservWay)leader.PatrollingData.CurPatrolPoint.ActionData;
        for (var i = 0; i < 10; i++) Tick(system, leader, node);
        check(leader.Position == default && action.WaitUntil == 2f, "native reserve wait preserved");
        for (var i = 0; i < 60; i++) Tick(system, leader, node);
        check(leader.Position.x > 5f && system.WakeReason(leader) == null, "original reserve movement proceeds while asleep");
        check(action.Updates > 1 && squad.All(b => !b.gameObject.activeSelf), "original selector updates without waking group");

        foreach (var shallLoot in new[] { false, true })
        {
            system = reset();
            var sit = new SitReservWay { ShallLoot = shallLoot };
            var bot = Bot(sit, PatrolStatus.go); Sleep(system, bot);
            var sitting = new PatrollingAlternative(bot);
            for (var i = 0; i < 100; i++) Tick(system, bot, sitting);
            check(bot.PatrollingData.Arrivals == 1 && sit.Arrivals == 1, "passive arrival dispatched exactly once");
            check(sit.Updates > 1 && sitting.Looting.Calls == 0 && system.WakeReason(bot) == null, "Sit native stay/move semantics preserved, including ShallLoot");
            check(bot.Position == default && !bot.gameObject.activeSelf, "native stationary wait can remain Ghost");
        }

        foreach (var physical in new AReserveWayAction[] { new DropItemReservWay(), new DropItemAndHealReservWay(),
            new UseSurgeKitReservWay(), new ShootReservWay(), new UnknownReservWay(), new ModifiedWalkReservWay() })
        {
            system = reset();
            physical.Pending = true;
            var bot = Bot(physical);
            check(!system.CanSleep(bot), "active physical or unknown reserve action stays awake: " + physical.GetType().Name);
            bot.PatrollingData.Status = PatrolStatus.go;
            bot.PatrollingData.CurPatrolPoint.Position = new(5, 0, 0);
            Sleep(system, bot);
            var native = new PatrollingAlternative(bot);
            for (var i = 0; i < 80 && system.WakeReason(bot) == null; i++) Tick(system, bot, native);
            check(bot.Position.x > 4f, "physical reserve destination reached in Ghost");
            check(system.WakeReason(bot)?.Contains("patrol arrival") == true, "wake requested before physical reserve arrival");
            check(bot.PatrollingData.Arrivals == 0 && physical.Arrivals == 0 && physical.Updates == 0, "arrival and action state untouched before wake");
            native.UpdateNodeByBrain(new());
            check(physical.Updates == 0, "pending wake cannot execute remaining reserve tick");
            system.Remove(bot); bot.gameObject.activeSelf = true;
            native.UpdateNodeByBrain(new());
            check(bot.PatrollingData.Arrivals == 1 && physical.Arrivals == 1 && physical.Updates == 1, "original arrival and update resume once awake");
            check(physical is ModifiedWalkReservWay || physical.PhysicalOperations == 1, "pending physical action is not lost");
            if (physical is DropItemReservWay or DropItemAndHealReservWay or UseSurgeKitReservWay)
            {
                bot.Medecine.Using = true;
                check(!system.CanSleep(bot), "in-flight medicine remains protected after script flag clears");
                bot.Medecine.Using = false;
                bot.Inventory.Events.Add(new EFT.InventoryLogic.ItemEventArgs());
                check(!system.CanSleep(bot), "in-flight item operation remains protected after script flag clears");
                bot.Inventory.Events.Clear();
                Sleep(system, bot);
                for (var i = 0; i < 20; i++) Tick(system, bot, native);
                check(physical.PhysicalOperations == 1 && system.WakeReason(bot) == null,
                    "completed one-shot leaves remaining native wait ghostable without replaying it");
                MeasureGuard(bot);
                check(MeasureGuard(bot) == 0, "completed-action guard uses cached reader without allocations");
                bot.PatrollingData.Status = PatrolStatus.go;
                bot.PatrollingData.CurPatrolPoint.Position = bot.Position;
                var priorArrivals = physical.Arrivals;
                native.UpdateNodeByBrain(new());
                check(system.WakeReason(bot)?.Contains("patrol arrival") == true && physical.Arrivals == priorArrivals && !physical.Pending,
                    "returning to a completed script still defers a new physical arrival before rearming it");
            }
        }

        // The chooser can replace a passive point inside the very same native tick.
        system = reset(); var switched = Bot(new WalkReservWay()); Sleep(system, switched);
        var replacement = new UnknownReservWay { Pending = true };
        switched.PatrollingData.OnChoose = () => switched.PatrollingData.CurPatrolPoint.TargetPoint.ActionData = replacement;
        new PatrollingAlternative(switched).UpdateNodeByBrain(new());
        check(system.WakeReason(switched)?.Contains("patrol update") == true && replacement.Updates == 0 && replacement.Pending,
            "transpiled native call defers unknown replacement before it consumes pending state");
        system.Remove(switched); switched.gameObject.activeSelf = true;
        new PatrollingAlternative(switched).UpdateNodeByBrain(new());
        check(replacement.PhysicalOperations == 1 && !replacement.Pending, "same-tick replacement resumes its unconsumed action awake");

        // An old point is not an active interaction during Partizan's supported mine approach.
        system = reset(); var partisan = Bot(new DropItemReservWay(), decision: BotLogicDecision.goToCoverPointTactical);
        partisan.Profile.Info.Settings.Role = WildSpawnType.bossPartisan;
        partisan.Boss.BossLogic = new BossPartisan(); partisan.Brain.BaseBrain.CurLayerInfo = new PartisanPlantingTargetManyLayer();
        check(system.CanSleep(partisan), "stale reserve metadata no longer blocks Partizan approach");
        partisan.MinesData.Planting = true;
        check(!system.CanSleep(partisan), "actual Partizan planting still protected");

        foreach (var operation in new[] { "take", "drop" })
        {
            system = reset(); var bot = Bot(new SitReservWay()); Sleep(system, bot);
            MoveNode<CoreActionResultParams> physicalNode = operation == "take" ? new PatrolTakeItemsNode(bot) : new PatrolDropItemsNode(bot);
            physicalNode.UpdateNodeByBrain(new());
            check(physicalNode.Calls == 0 && system.WakeReason(bot) != null, "reserve physical leaf deferred: " + operation);
            system.Remove(bot); bot.gameObject.activeSelf = true;
            physicalNode.UpdateNodeByBrain(new());
            check(physicalNode.Calls == 1, "reserve physical leaf works awake: " + operation);
        }

        system = reset(); var snapshotBot = Bot(new WalkReservWay());
        NativeGhostDiagnostics.Refuse(snapshotBot, "sample");
        for (var i = 0; i < 100; i++) NativeGhostDiagnostics.Refuse(snapshotBot, "sample");
        check(Log.Messages.Count(m => m.Contains("NATIVE GHOST REFUSED:")) == 1, "refusal snapshot still limited to once per minute");
        check(Log.Messages.Any(m => m.Contains("patrolAction=WalkReservWay") && m.Contains("patrolStatus=stay") && m.Contains("patrolResult=")), "action type and state included in bounded diagnostics");
        Time.time = 61; NativeGhostDiagnostics.Refuse(snapshotBot, "sample");
        check(Log.Messages.Count(m => m.Contains("NATIVE GHOST REFUSED:")) == 2, "refusal diagnostic resumes after interval");
        MeasureGuard(snapshotBot);
        var queries = NavMesh.Queries;
        var guardBytes = MeasureGuard(snapshotBot);
        Console.WriteLine($"Patrol guard: {guardBytes} bytes, {NavMesh.Queries - queries} queries for 10000 checks.");
        check(guardBytes == 0 && NavMesh.Queries == queries, "10000 patrol guards add no managed allocations or navigation queries");

        // Patch readiness must fail closed if a later game version changes the call shape.
        var transpiler = AccessTools.Method(typeof(Orbit.Patches.NativeGhostBodyPatches), "GuardPatrolUpdate");
        foreach (var calls in new[] { 0, 2 })
        {
            var il = Enumerable.Range(0, calls).Select(_ => new CodeInstruction(OpCodes.Callvirt,
                AccessTools.Method(typeof(AReserveWayAction), "ManualUpdate"))).ToList();
            var rejected = false;
            try { transpiler.Invoke(null, new object[] { il }); }
            catch (System.Reflection.TargetInvocationException e) { rejected = e.InnerException is InvalidOperationException; }
            check(rejected, "changed reserve call shape rejected: " + calls);
        }
        reset();
    }

    private static bool CanSleepForTest(this NativeGhostSystem system, BotOwner bot) => system.CanSleep(bot);

    [global::System.Runtime.CompilerServices.MethodImpl(global::System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static long MeasureGuard(BotOwner bot)
    {
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 10000; i++) NativeGhostPatrol.BodyReason(bot);
        return GC.GetAllocatedBytesForCurrentThread() - before;
    }
}
