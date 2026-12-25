using System;
using System.Threading;
using System.Threading.Tasks;
using Comfort.Common;
using EFT;
using Orbit.Core;

namespace Orbit.Looting;

internal static class LootActorGuard
{
    internal static bool IsCurrent(BotOwner bot, Player player)
    {
        if (bot == null || player == null || bot.IsDead || bot.BotState == EBotState.Disposed
#if SPT5
            || !Orbit.Helpers.Same.Ref(bot.GetPlayer, player) || player.InventoryController == null)
#else
            || !ReferenceEquals(bot.GetPlayer, player) || player.InventoryController == null)
#endif
            return false;
        // Numeric bot IDs and body GameObjects can both be recycled. Ghost intentionally disables
        // the body, so activeInHierarchy and the native AI update state are not lifetime checks.
#if SPT5
        var agent = OrbitSingleton<BotRoster>.Instance?.GetAgent(bot);
        return agent != null && Orbit.Helpers.Same.Ref(agent.Bot, bot) && Orbit.Helpers.Same.Ref(agent.Player, player);
#else
        var agent = Singleton<BotRoster>.Instance?.GetAgent(bot);
        return agent != null && ReferenceEquals(agent.Bot, bot) && ReferenceEquals(agent.Player, player);
#endif
    }

    internal static void RequireCurrent(BotOwner bot, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (!IsCurrent(bot, bot?.GetPlayer)) throw new OperationCanceledException(ct);
    }

    /// <summary>
    /// True while ORBIT's layer owns the bot: <c>Agent.IsActive</c> is cleared by <c>OrbitBrainLayer.OnLayerChanged</c> the moment another layer (SAIN's combat layer, a heal layer) is chosen,
    /// and a dormant ghost keeps it set (dormancy is ORBIT's own state). The hands and the weapon selector of a bot ORBIT does not own are another controller's: the weapon swap and its session-end sync never touch them.
    /// </summary>
    internal static bool OrbitOwnsBody(BotOwner bot)
    {
#if SPT5
        var agent = OrbitSingleton<BotRoster>.Instance?.GetAgent(bot);
        return agent != null && Orbit.Helpers.Same.Ref(agent.Bot, bot) && agent.IsActive;
#else
        var agent = Singleton<BotRoster>.Instance?.GetAgent(bot);
        return agent != null && ReferenceEquals(agent.Bot, bot) && agent.IsActive;
#endif
    }

    /// <summary>
    /// <see cref="RequireCurrent"/> plus the layer yield: an in-flight async weapon swap is cancelled at its next checkpoint once ORBIT no longer owns the bot. The loot session's own cancel (<c>LootContainerAction.Deactivate</c>)
    /// only runs on the next task-manager pass and only when a task is assigned; this closes the gap for every checkpoint of <c>WeaponSwapper</c>.
    /// </summary>
    internal static void RequireOrbitOwned(BotOwner bot, CancellationToken ct)
    {
        RequireCurrent(bot, ct);
        if (!OrbitOwnsBody(bot)) throw new OperationCanceledException(ct);
    }

    internal static Task<T> TrackTransaction<T>(BotOwner bot, Task<T> task)
    {
#if SPT5
        var agent = OrbitSingleton<BotRoster>.Instance?.GetAgent(bot);
        if (agent != null && Orbit.Helpers.Same.Ref(agent.Bot, bot)) agent.LootHandler?.TrackInventoryTransaction(task);
#else
        var agent = Singleton<BotRoster>.Instance?.GetAgent(bot);
        if (agent != null && ReferenceEquals(agent.Bot, bot)) agent.LootHandler?.TrackInventoryTransaction(task);
#endif
        return task;
    }

    // Cancellation stops our continuation, not an inventory operation owned by EFT/Fika. Observe a
    // late fault without touching the old controller or fast-forwarding a replacement actor's hands.
    internal static async Task<T> AwaitTransaction<T>(Task<T> task, CancellationToken ct)
    {
        var cancelled = new TaskCompletionSource<bool>();
        using (ct.Register(() => cancelled.TrySetResult(true)))
        {
            if (await Task.WhenAny(task, cancelled.Task) != task || ct.IsCancellationRequested)
            {
                _ = task.ContinueWith(t => { _ = t.Exception; }, CancellationToken.None,
                    TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
                    TaskScheduler.Default);
                ct.ThrowIfCancellationRequested();
            }
            ct.ThrowIfCancellationRequested();
            return await task;
        }
    }
}
