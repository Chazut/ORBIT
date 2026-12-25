using Orbit.Looting;
using Orbit.Looting.WeaponSwap;
using UnityEngine;

static class Program
{
    static int checks;
    static void Check(bool value, string label) { checks++; if (!value) throw new Exception(label); }
    static Task<bool> Move(BotOwner bot, CancellationToken ct)
        => WeaponSwapper.RunGuardedTransactionAsync(bot, new OperationResult<MoveResult>(), "BackpackMove", "VIOLENCE", ct);
    static async Task Main()
    {
        Time.realtimeSinceStartup = 0;
        var handler = new OrbitLootHandler();
        var bot = new BotOwner();
        bot.GetPlayer.gameObject.Handler = handler;
        TestClock.Handler = handler;
        handler.Begin();
        // Raid140: preparation, twelve item transfers and the final bag swap exceed 30 seconds.
        Time.realtimeSinceStartup = 5;
        for (var index = 0; index < 13; index++)
        {
            Check(await Move(bot, handler.Token), "bag transfer succeeds");
            Check(!handler.LastSessionCancelled, "active transfer must not trigger inactivity cancellation");
        }
        Check(Time.realtimeSinceStartup > 30, "fixture covers a long multi-item bag swap");
        Check(!handler.Token.IsCancellationRequested, "loot session remains active after bag swap");
        Time.realtimeSinceStartup = handler.LastActivity + 29.9f;
        handler.Poll();
        Check(!handler.LastSessionCancelled, "watchdog waits for the inactivity threshold");
        Time.realtimeSinceStartup += .2f;
        handler.Poll();
        Check(handler.LastSessionCancelled && handler.Token.IsCancellationRequested, "real inactivity still cancels");

        handler.Begin();
        var previous = handler.Token;
        var pending = new TaskCompletionSource<NetworkResult>();
        bot.GetPlayer.InventoryController.Next = pending.Task;
        var oldTransaction = Move(bot, previous);
        handler.StopLooting();
        handler.Begin();
        var started = handler.LastActivity;
        Time.realtimeSinceStartup += 10;
        pending.SetResult(new NetworkResult(true));
        try { await oldTransaction; } catch (OperationCanceledException) { }
        Check(handler.LastActivity == started && !handler.LastSessionCancelled,
            "late completion cannot extend or cancel a replacement session");

        // Successful transactions with unrelated, cancelled or ended session tokens are ignored.
        bot.GetPlayer.InventoryController.Next = Task.FromResult(new NetworkResult(true));
        await Move(bot, CancellationToken.None);
        Check(handler.LastActivity == started, "unrelated token cannot report loot progress");
        using (var cancelled = new CancellationTokenSource())
        {
            cancelled.Cancel();
            try { await Move(bot, cancelled.Token); } catch (OperationCanceledException) { }
            Check(handler.LastActivity == started, "cancelled transaction cannot report progress");
        }
        handler.Finish();
        await Move(bot, handler.Token);
        Check(handler.LastActivity == started, "finished session ignores late transaction success");

        handler.Begin();
        started = handler.LastActivity;
        Time.realtimeSinceStartup += 4;
        bot.GetPlayer.InventoryController.Next = Task.FromResult(new NetworkResult(false));
        Check(!await Move(bot, handler.Token), "failed transaction remains failure");
        Check(handler.LastSessionFailed&&!handler.LastSessionRetryable,"transaction refusal reaches the owning session result");
        Check(handler.LastActivity == started, "failure does not keep session alive");
        bot.GetPlayer.InventoryController.Next = Task.FromException<NetworkResult>(new Exception("inventory failure"));
        Check(!await Move(bot, handler.Token), "throwing transaction remains failure");
        Check(handler.LastActivity == started, "exception does not keep session alive");
        bot.GetPlayer.InventoryController.Next = new TaskCompletionSource<NetworkResult>().Task;
        Check(!await Move(bot, handler.Token), "hung network transaction still times out");
        Check(handler.LastSessionRetryable,"timeout is eligible for a bounded retry");
        Check(handler.LastActivity == started && bot.GetPlayer.FastForwards > 0, "timeout does not count as progress");
        Time.realtimeSinceStartup = started + 30.1f;
        handler.Poll();
        Check(handler.LastSessionCancelled, "failed swaps still allow inactivity recovery");
#if SPT5
        handler.Begin();
        var delayed = new TaskCompletionSource<NetworkResult>();
        bot.GetPlayer.InventoryController.Next = delayed.Task;
        var swap = new SwapResult();
        var response = WeaponSwapper.RunGuardedTransactionAsync(bot, new OperationResult<SwapResult> { Value=swap },
            "LateSwap", "VIOLENCE", handler.Token);
        Check(CorpseSwapPatch.Pending == swap, "native swap registered before transfer");
        handler.StopLooting();
        try { await response; } catch (OperationCanceledException) { }
        Check(CorpseSwapPatch.Pending == swap, "canceling the waiter must not forget an unfinished swap");
        delayed.SetResult(new NetworkResult(true));
        Check(CorpseSwapPatch.Pending == null, "late transaction completion releases the swap");
#endif
        Console.WriteLine($"Loot progress: {checks} checks passed (production transaction and watchdog, virtual settle clock and engine doubles).");
    }
}
