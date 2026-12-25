#if SPT5
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Orbit.Helpers;

// SPT 5.0 port. On 4.1, Unity's UnitySynchronizationContext brought every `await` back to the main thread.
// Under BepInEx 6 (IL2CPP, CoreCLR) that context lives on the IL2CPP side and managed code doesn't see it, so
// SynchronizationContext.Current is null on the main thread and continuations would resume on the thread pool,
// where any Unity call is unsafe. ORBIT installs its own context on the main thread and pumps it every frame
// from OrbitRunner.Update, before anything else runs.
internal sealed class MainThreadContext : SynchronizationContext
{
    private readonly ConcurrentQueue<(SendOrPostCallback, object)> _queue = new();
    private readonly int _thread = Environment.CurrentManagedThreadId;

    public override void Post(SendOrPostCallback d, object state) => _queue.Enqueue((d, state));

    public override void Send(SendOrPostCallback d, object state)
    {
        if (Environment.CurrentManagedThreadId == _thread)
        {
            d(state);
            return;
        }
        using var done = new ManualResetEventSlim();
        Exception error = null;
        Post(_ =>
        {
            try { d(state); }
            catch (Exception e) { error = e; }
            finally { done.Set(); }
        }, null);
        done.Wait();
        if (error != null) throw new AggregateException(error);
    }

    public override SynchronizationContext CreateCopy() => this;

    // Runs what was queued before this call; work queued while running waits for the next frame.
    internal void Pump()
    {
        int count = _queue.Count;
        while (count-- > 0 && _queue.TryDequeue(out var item))
        {
            try { item.Item1(item.Item2); }
            catch (Exception e) { Log.Error($"MainThread: continuation threw: {e}"); }
        }
    }
}

internal static class MainThread
{
    private static MainThreadContext _context;
    private static readonly List<Action> Polls = new();

    internal static bool IsInstalled => _context != null;

    // Call from the Unity main thread (OrbitRunner.Update).
    internal static void Pump()
    {
        if (_context == null)
        {
            var before = SynchronizationContext.Current;
            _context = new MainThreadContext();
            Log.Info($"MainThread: installed ORBIT main-thread context (was {before?.GetType().FullName ?? "none"})");
        }
        if (SynchronizationContext.Current != _context) SynchronizationContext.SetSynchronizationContext(_context);
        for (int i = Polls.Count - 1; i >= 0; i--)
        {
            var poll = Polls[i];
            Polls.RemoveAt(i);
            poll();
        }
        _context.Pump();
    }

    // The game's inventory transactions return IL2CPP tasks. Faults inside them never reach the managed
    // runtime and a C# ContinueWith can't be hung on them, so poll IsCompleted once a frame and complete a
    // managed task with the result. A faulted or cancelled game task becomes a managed exception.
    internal static Task<T> Await<T>(Il2CppSystem.Threading.Tasks.Task<T> task)
    {
        if (task == null) return Task.FromException<T>(new InvalidOperationException("Game returned no task"));
        var source = new TaskCompletionSource<T>();
        void Poll()
        {
            try
            {
                if (!task.IsCompleted)
                {
                    Polls.Add(Poll);
                    return;
                }
                if (task.IsFaulted) source.TrySetException(new InvalidOperationException("Game task faulted: " + (task.Exception?.ToString() ?? "no detail")));
                else if (task.IsCanceled) source.TrySetCanceled();
                else source.TrySetResult(task.Result);
            }
            catch (Exception e)
            {
                source.TrySetException(e);
            }
        }
        if (task.IsCompleted) Poll();
        else Polls.Add(Poll);
        return source.Task;
    }
}
#endif
