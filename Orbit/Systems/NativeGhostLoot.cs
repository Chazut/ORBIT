using System;
using System.Collections.Generic;
using System.Linq.Expressions;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using EFT;
using EFT.InventoryLogic;
using HarmonyLib;
using UnityEngine;
#if SPT5
using Orbit.Helpers;
#endif

namespace Orbit.Systems;

// Keep the native arrival, waits, item selection and transaction completion. Equipment changes
// still run awake: the native equip path can throw worn gear or require a hands animation.
internal static class NativeGhostLoot
{
    private const int EquipItems = 1, LootItems = 2;
    private const float TransactionTimeout = 15f;
    private static readonly Func<PatrolLootPointsData, bool> Looting = Reader<bool>("_lootingNow");
    private static readonly Func<PatrolLootPointsData, Task> MoveTask = Reader<Task>("_moveItemTask");
    private static readonly Func<PatrolLootPointsData, int> State = StateReader();
    private static readonly Func<PatrolLootPointsData, int> Index = Reader<int>("_moveItemIndex");
    private static readonly Func<PatrolLootPointsData, List<Item>> Equipment = Reader<List<Item>>("_allItemsToLootCache");
    private static readonly Func<PatrolLootPointsData, List<Item>> Storage = Reader<List<Item>>("_notEquipableItemsToLoot");
#if SPT5
    private static readonly Orbit.Helpers.GameTable<PatrolLootPointsData, Transfer> Transfers = new();
#else
    private static readonly ConditionalWeakTable<PatrolLootPointsData, Transfer> Transfers = new();
#endif

    private sealed class Transfer
    {
        internal Task Task;
        internal Item Item;
        internal AILootPoint Point;
        internal float Started;
        internal readonly HashSet<ItemEventArgs> Events = new();
    }

#if SPT5
    // SPT 5.0 [2026-12-09]: a native bot looting while asleep on 1.3.5. The game's async StartLooting runs on the
    // sleeping body when nothing at the point would be equipped (an equip needs a hands change, which never finishes
    // on an inactive body). A session still running after AsleepTimeout wakes the bot, which finishes it awake.
    private sealed class AsleepLoot
    {
        internal AILootPoint Point;
        internal float Started;
        internal int ItemsBefore;
        internal bool Seen, Quiet;
    }
    // the point a bot's last asleep loot never started at: a bot parked at a point whose run hangs (see RunStall) comes
    // back to it every few seconds, so its sessions there go unlogged until it loots somewhere else
    private sealed class NeverStarted { internal AILootPoint Point; }
    private static readonly Orbit.Helpers.GameTable<PatrolLootPointsData, NeverStarted> Never = new();

    private const float AsleepTimeout = 60f, AsleepStartGrace = 10f;
    internal static bool TracksStart;
    // Each bot's StartLooting run, from its async state machine's steps (StartLooting itself is inlined into
    // ComeToLootPoint on 1.3.5, so a patch on it never runs on the game's own path).
    // A run that makes no progress for RunStall seconds is stalled, and its bot may sleep: 1.3.5 leaves some runs going
    // for good, awake, at the same few loot points every raid (Customs' loose points 825 and 1385: bots stood there 10 to
    // 17 min in raids 47 and 48, their runs still stepping in a loop). Progress: the run's await changing, the bot moving
    // or its item count changing, sampled at most every ProgressEvery seconds.
    private const float RunStall = 30f, ProgressEvery = 2f;
    private sealed class LootRun
    {
        internal bool Done;
        internal int State, Seen = int.MinValue, Items = -1;
        internal Vector3 Place;
        internal float Progress, Sampled = float.MinValue;
    }
    private static readonly Orbit.Helpers.GameTable<PatrolLootPointsData, LootRun> Runs = new();

    // after each step of a StartLooting run: state -2 is the run over (done, failed or cancelled), anything else a
    // run waiting on its next step
    internal static void Stepped(PatrolLootPointsData data, int state)
    {
        if (data == null) return;
        if (!Runs.TryGetValue(data, out var run)) { run = new LootRun(); Runs.Add(data, run); }
        // (a new run after one that ended: sampled afresh, not judged by the old one's last progress)
        if (run.Done && state != -2) run.Sampled = float.MinValue;
        run.Done = state == -2;
        run.State = state;
    }

    // 1.3.5 keeps _lootingTokenSource after the loot ends, so on its own it read "looting" for the rest of the raid
    // and kept every bot that had looted once awake ("native-loot-active").
    private static bool Running(BotOwner bot, PatrolLootPointsData data)
    {
        if (data._lootingTokenSource == null) return false;
        if (TracksStart)
        {
            if (!Runs.TryGetValue(data, out var run) || run.Done) return false;
            var now = Time.time;
            if (now - run.Sampled >= ProgressEvery)
            {
                run.Sampled = now;
                var place = bot.Position;
                var items = CarriedItems(bot);
                if (run.State != run.Seen || items != run.Items || (place - run.Place).sqrMagnitude > 0.25f)
                {
                    run.Seen = run.State;
                    run.Items = items;
                    run.Place = place;
                    run.Progress = now;
                }
            }
            return now - run.Progress < RunStall;
        }
        return Il2Cpp.Decision(bot) == BotLogicDecision.goToLootPointNode;
    }
    private static readonly Orbit.Helpers.GameTable<PatrolLootPointsData, AsleepLoot> Asleep = new();

#endif
    private static bool Ready => Looting != null && MoveTask != null && State != null
        && Index != null && Equipment != null && Storage != null;

    private static Func<PatrolLootPointsData, T> Reader<T>(string name)
    {
        try
        {
#if SPT5
            // SPT 5.0: 1.3.5 rewrote native looting (no _lootState/_lootingNow/_moveItemTask), so these stay null,
            // Ready is false and a natively looting bot keeps the awake path ("native-loot-contract").
            var field = GameField.Find(typeof(PatrolLootPointsData), name);
            if (field == null || !typeof(T).IsAssignableFrom(GameField.TypeOf(field))) return null;
#else
            var field = AccessTools.Field(typeof(PatrolLootPointsData), name);
            if (field == null || !typeof(T).IsAssignableFrom(field.FieldType)) return null;
#endif
            var data = Expression.Parameter(typeof(PatrolLootPointsData), "data");
            return Expression.Lambda<Func<PatrolLootPointsData, T>>(
#if SPT5
                Expression.Convert(GameField.Access(data, field), typeof(T)), data).Compile();
#else
                Expression.Convert(Expression.Field(data, field), typeof(T)), data).Compile();
#endif
        }
        catch { return null; }
    }

    private static Func<PatrolLootPointsData, int> StateReader()
    {
        try
        {
#if SPT5
            var field = GameField.Find(typeof(PatrolLootPointsData), "_lootState");
            if (field == null || !GameField.TypeOf(field).IsEnum
                || Enum.GetName(GameField.TypeOf(field), 0) != "AssembleAllItemsToLoot"
                || Enum.GetName(GameField.TypeOf(field), EquipItems) != "EquipItems"
                || Enum.GetName(GameField.TypeOf(field), LootItems) != "LootItems") return null;
#else
            var field = AccessTools.Field(typeof(PatrolLootPointsData), "_lootState");
            if (field == null || !field.FieldType.IsEnum
                || Enum.GetName(field.FieldType, 0) != "AssembleAllItemsToLoot"
                || Enum.GetName(field.FieldType, EquipItems) != "EquipItems"
                || Enum.GetName(field.FieldType, LootItems) != "LootItems") return null;
#endif
            var data = Expression.Parameter(typeof(PatrolLootPointsData), "data");
            return Expression.Lambda<Func<PatrolLootPointsData, int>>(
#if SPT5
                Expression.Convert(GameField.Access(data, field), typeof(int)), data).Compile();
#else
                Expression.Convert(Expression.Field(data, field), typeof(int)), data).Compile();
#endif
        }
        catch { return null; }
    }

    // SPT 5.0 [2026-12-08]: on 1.3.5 (not Ready) a bot may sleep on its way to a loot point; it wakes on arrival
    // (Defer) and loots awake through the game's own StartLooting.
    internal static bool Supports(BotOwner bot, BotLogicDecision decision)
#if SPT5
        => decision == BotLogicDecision.goToLootPointNode
            && bot?.PatrollingData?.LootData?.CachedLootPoint != null
            && (Ready || !Running(bot, bot.PatrollingData.LootData)
                || Asleep.TryGetValue(bot.PatrollingData.LootData, out _));
#else
        => decision == BotLogicDecision.goToLootPointNode && Ready
            && bot?.PatrollingData?.LootData?.CachedLootPoint != null;
#endif

    internal static bool HasPendingTransfer(BotOwner bot)
        => Ready && bot?.PatrollingData?.LootData is { } data && MoveTask(data) != null;

    internal static bool ReleaseUnreachablePoint(BotOwner bot, NativeGhostNavigation navigation)
    {
        if (!navigation.PersistentlyInvalid || !Ready || bot.Memory.GoalEnemy != null || bot.Memory.IsUnderFire)
            return false;
        var data = bot.PatrollingData?.LootData;
        var point = data?.CachedLootPoint;
        if (point == null || Looting(data) || MoveTask(data) != null
            || !navigation.SameGoal(point.Position) || !navigation.ConfirmInvalidPath()) return false;

        // Let the native chooser record this point as visited and select the next one.
        // Never synthesize arrival, empty the point or interrupt an inventory transaction.
        data.DropCachedPoint(PatrolLootPointsData.EAIDropLootPointCause.Dist);
        Log.Info($"NATIVE GHOST: {bot.Profile.Nickname} released unreachable loot point: {navigation.Summary}");
        navigation.Cancel();
        bot.Mover.ActualPathController.Stop();
        bot.Mover.IsMoving = false;
        return true;
    }

    private static bool RealLoot(BotOwner bot)
        => bot?.Settings?.FileSettings?.Patrol?.USE_REAL_LOOTING == true;

    internal static string BodyReason(BotOwner bot)
    {
        var data = bot?.PatrollingData?.LootData;
        if (data == null || !RealLoot(bot)) return null;
#if SPT5
        // SPT 5.0 [2026-12-08]: 1.3.5 loots through the async StartLooting (no _lootState/_moveItemTask). Only a bot
        // whose loot is running needs its body; any other bot with real looting may sleep. Before this every scav
        // with real looting was refused sleep ("native-loot-contract", the top refusal on Customs and Interchange).
        if (!Ready) return AsleepReason(bot, data);
#else
        if (!Ready) return "native-loot-contract";
#endif
        var task = MoveTask(data);
        if (task != null)
        {
            // Never adopt a transaction started awake or by a different inventory path.
            if (!NativeGhostSystem.RetainsNativeState(bot)
                || !Transfers.TryGetValue(data, out var transfer) || transfer.Task != task)
                return "native-loot-unowned-transaction";
            if (task.IsFaulted || task.IsCanceled) return "native-loot-transaction-failed";
            if (!task.IsCompleted && Time.time - transfer.Started >= TransactionTimeout)
                return "native-loot-transaction-timeout";
            if (data.CachedLootPoint != transfer.Point || State(data) != LootItems)
                return "native-loot-transaction-state";
        }
        if (!Looting(data)) return null;
        if (data.CachedLootPoint == null) return "native-loot-target-lost";
        var state = State(data);
        if (state < 0 || state > LootItems) return "native-loot-state";
        if (state != EquipItems) return null;
        var inventory = bot.GetPlayer?.InventoryController;
        if (inventory == null) return "native-loot-inventory-missing";
        var items = Equipment(data);
        // Completion advances the index before processing the next item in the same native tick.
        var index = Index(data) + (task?.IsCompleted == true ? 1 : 0);
        if (items == null || index < 0) return "native-loot-state";
        if (index >= items.Count) return null;
        var item = items[index];
        if (item == null) return "native-loot-item-missing";
#if SPT5
        // 1.3.5 added the loot source, canEquipPistol and the player id (4.1: item, withoutPrimaryWeaponSlot: true).
        return inventory.FindEquipmentSlotToReplaceWithBetterItem(EBotLootSource.LootPointContainer, item, false, true, bot.GetPlayer.PlayerId, out _) is { Succeeded: true } slot && slot.Value != null
#else
        return inventory.FindEquipmentSlotToReplaceWithBetterItem(item, true, out _) != null
#endif
            ? "native-loot-equipment" : null;
    }

    internal static bool OwnsEvent(BotOwner bot, ItemEventArgs operation)
    {
        var data = bot?.PatrollingData?.LootData;
#if SPT5
        if (data != null && !Ready)
            return Asleep.TryGetValue(data, out _) && NativeGhostSystem.RetainsNativeState(bot);
#endif
        return data != null && Ready && NativeGhostSystem.RetainsNativeState(bot)
            && Transfers.TryGetValue(data, out var transfer) && transfer.Task == MoveTask(data)
#if SPT5
            && transfer.Task != null && Orbit.Helpers.Same.Ref(operation.Item, transfer.Item)
#else
            && transfer.Task != null && ReferenceEquals(operation.Item, transfer.Item)
#endif
            && transfer.Events.Contains(operation);
    }

    internal static bool DeferArrival(BotOwner bot) => Defer(bot);
    internal static bool DeferUpdate(BotOwner bot) => Defer(bot);

    private static bool Defer(BotOwner bot)
    {
        if (!NativeGhostSystem.RetainsNativeState(bot)) return false;
#if SPT5
        // SPT 5.0 [2026-12-08]: 1.3.5's StartLooting needs the body. A sleeper reaching its loot point wakes to loot.
        if (!Ready)
        {
            var data = bot.PatrollingData?.LootData;
            if (data?.CachedLootPoint == null) return NativeGhostSystem.DeferBodyOperation(bot, "native-loot-arrival");
            if (Asleep.TryGetValue(data, out var session) && session.Point == data.CachedLootPoint) return false;
            var refusal = AsleepRefusal(bot, data.CachedLootPoint);
            if (refusal != null) return NativeGhostSystem.DeferBodyOperation(bot, "native-loot-arrival:" + refusal);
            Asleep.Remove(data);
            var quiet = Never.TryGetValue(data, out var never) && never.Point != null && never.Point.Id == data.CachedLootPoint.Id;
            Asleep.Add(data, new AsleepLoot { Point = data.CachedLootPoint, Started = Time.time, ItemsBefore = CarriedItems(bot), Quiet = quiet });
            if (!quiet) Log.Info($"NATIVE GHOST LOOT: {bot.Profile.Nickname} ({bot.Profile.Info.Settings.Role}) loots asleep at point {data.CachedLootPoint.Id} {data.CachedLootPoint._pos} container={data.CachedLootPoint.LootableContainer?.Id} door={data.CachedLootPoint.LootableContainer?.DoorState}");
            return false;
        }
#endif
        if (!NativeGhostSystem.OwnsInactiveMovement(bot)) return true;
        return NativeGhostSystem.DeferUnsafeLoot(bot);
    }

    // The postfix only recognizes the storage transfer just started by this native update.
    // Keep the task in BSG's state, including through a wake: only BSG consumes its result.
    internal static void AfterUpdate(BotOwner bot)
    {
        if (!Ready || !NativeGhostSystem.OwnsInactiveMovement(bot) || !RealLoot(bot)) return;
        var data = bot.PatrollingData?.LootData;
        if (data == null) return;
        var task = MoveTask(data);
        if (task == null) { Transfers.Remove(data); return; }
        if (Transfers.TryGetValue(data, out var existing) && existing.Task == task) return;
        if (State(data) != LootItems) return;
        var items = Storage(data);
        var index = Index(data);
        if (items == null || index < 0 || index >= items.Count) return;
        Transfers.Remove(data);
        var transfer = new Transfer { Task = task, Item = items[index], Point = data.CachedLootPoint, Started = Time.time };
        foreach (var operation in bot.GetPlayer.InventoryController.SelectEvents<ItemEventArgs>())
#if SPT5
            if (Orbit.Helpers.Same.Ref(operation.Item, transfer.Item)) transfer.Events.Add(operation);
#else
            if (ReferenceEquals(operation.Item, transfer.Item)) transfer.Events.Add(operation);
#endif
        Transfers.Add(data, transfer);
        Log.Debug($"NATIVE GHOST LOOT: {bot.Profile.Nickname} storage transfer started; item={transfer.Item?.Id}");
    }

    internal static void Forget(BotOwner bot)
    {
        var data = bot?.PatrollingData?.LootData;
#if SPT5
        if (data == null) return;
        Transfers.Remove(data);
        if (Asleep.TryGetValue(data, out var session)) End(bot, data, session, "woke");
#else
        if (data != null) Transfers.Remove(data);
#endif
    }

#if SPT5
    // 1.3.5: why a bot whose loot is running needs its body, or null. Also ends finished asleep sessions.
    private static string AsleepReason(BotOwner bot, PatrolLootPointsData data)
    {
        var running = Running(bot, data);
        if (!Asleep.TryGetValue(data, out var session)) return running ? "native-loot-active" : null;
        if (running) session.Seen = true;
        var age = Time.time - session.Started;
        if (!running)
        {
            if (session.Seen || age > AsleepStartGrace) End(bot, data, session, session.Seen ? "done" : "never-started");
            return null;
        }
        if (!NativeGhostSystem.RetainsNativeState(bot))
        {
            End(bot, data, session, "woke");
            return "native-loot-active";
        }
        if (age > AsleepTimeout)
        {
            End(bot, data, session, "timeout");
            return "native-loot-asleep-timeout";
        }
        return null;
    }

    private static void End(BotOwner bot, PatrolLootPointsData data, AsleepLoot session, string how)
    {
        Asleep.Remove(data);
        if (how == "never-started")
        {
            if (!Never.TryGetValue(data, out var never)) { never = new NeverStarted(); Never.Add(data, never); }
            never.Point = session.Point;
        }
        else Never.Remove(data);
        if (session.Quiet && how == "never-started") return;
        Log.Info($"NATIVE GHOST LOOT END: {bot?.Profile?.Nickname} {how} after {Time.time - session.Started:F1}s, "
            + $"items {session.ItemsBefore} -> {CarriedItems(bot)}");
    }

    // Null when the bot can loot this point asleep: nothing there would be equipped.
    private static string AsleepRefusal(BotOwner bot, AILootPoint point)
    {
        try
        {
            if (!RealLoot(bot)) return null;
            var root = PatrolLootPointsData.GetLootFromLootPoint(point);
            if (root == null) return null;
            var player = bot.GetPlayer;
            var inventory = player?.InventoryController;
            if (inventory == null) return "inventory-missing";
            foreach (var item in root.GetAllItems())
            {
                if (item == null) continue;
                if (Equips(inventory, EBotLootSource.LootPointContainer, item, player.PlayerId)
                    || Equips(inventory, EBotLootSource.LootPointItem, item, player.PlayerId)) return "equipment";
            }
            return null;
        }
        catch (Exception e) { return "check-" + e.GetType().Name; }
    }

    private static bool Equips(InventoryController inventory, EBotLootSource source, Item item, int playerId)
        => inventory.FindEquipmentSlotToReplaceWithBetterItem(source, item, false, true, playerId, out _) is { Succeeded: true } slot
            && slot.Value != null;

    private static int CarriedItems(BotOwner bot)
    {
        try
        {
            var equipment = bot?.GetPlayer?.Inventory?.Equipment;
            if (equipment == null) return -1;
            var count = 0;
            foreach (var _ in equipment.GetAllItems()) count++;
            return count;
        }
        catch { return -1; }
    }
#endif
}
