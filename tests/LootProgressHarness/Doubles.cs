namespace UnityEngine
{
    public static class Time { public static float realtimeSinceStartup; }
}
namespace Orbit
{
    public static class Log
    {
        public static readonly List<string> Messages = new();
        public static void Debug(string message) => Messages.Add(message);
        public static void Info(string message) => Messages.Add(message);
        public static void Warning(string message) => Messages.Add(message);
    }
}
namespace Orbit.Looting
{
    public partial class OrbitLootHandler
    {
        internal bool HasLiveOwner=true;
        internal void Retire(){HasLiveOwner=false;LootTaskRunning=false;}
        private float _lastLootActivityTime;
        private CancellationTokenSource _cts;
        public bool LootTaskRunning { get; private set; }
        public bool LastSessionCancelled { get; private set; }
        public bool LastSessionFailed,LastSessionRetryable;
        private bool OwnsSession(CancellationToken ct)=>ct==_cts.Token;
        internal void CheckInventoryForSession(CancellationToken ct) { }
        private string Nick => "VIOLENCE";
        private Target CurrentTarget = new();
        private string CurrentTargetKind => "Corpse";
        private sealed class Target { public string name = "corpseBot22"; }
        public CancellationToken Token => _cts.Token;
        public float LastActivity => _lastLootActivityTime;
        public void Begin()
        {
            _cts?.Cancel();
            _cts = new();
            LootTaskRunning = true;
            LastSessionCancelled = false;
            LastSessionFailed=LastSessionRetryable=false;
            BumpLootActivity();
        }
        public void Poll() => Update();
        public void Finish() => LootTaskRunning = false;
    }
}
namespace Orbit.Looting
{
    public static class Singleton<T> where T:new() {public static T Instance=new();}
    public class BotRoster
    {
        public class Agent {public OrbitLootHandler LootHandler;}
        public Agent GetAgent(WeaponSwap.BotOwner bot)=>new(){LootHandler=bot.GetPlayer.gameObject.Handler};
    }
    public static class LootActorGuard
    {
        public static void RequireOrbitOwned(WeaponSwap.BotOwner bot, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            if (bot.GetPlayer.gameObject.Handler?.HasLiveOwner == false) throw new OperationCanceledException(ct);
        }
        public static void RequireCurrent(WeaponSwap.BotOwner bot,CancellationToken ct)=>ct.ThrowIfCancellationRequested();
        public static Task<T> TrackTransaction<T>(WeaponSwap.BotOwner bot,Task<T> task)=>task;
        public static Task<T> AwaitTransaction<T>(Task<T> task,CancellationToken ct)=>task.WaitAsync(ct);
    }
}
namespace Orbit.Looting.WeaponSwap
{
    public interface IOperationResult { }
    public sealed class SwapResult : IOperationResult { }
    public static class CorpseSwapPatch
    {
        public static SwapResult Pending;
        public static void Track(SwapResult result, InventoryController inventory) => Pending = result;
        public static void Finished(SwapResult result)
        {
            if (Pending != result) throw new Exception("Wrong pending swap");
            Pending = null;
        }
    }
    public struct MoveResult : IOperationResult { public bool Protected, Secure; }
    internal static class PackNStrapCompat
    {
        public static bool TakesProtectedItem<T>(T op) => op is MoveResult { Protected: true };
    }
    internal static class RaidLootPlacement
    {
        public static bool GoesIntoSecureSlot<T>(T op, InventoryController inventory) => op is MoveResult { Secure: true };
    }
    public struct OperationResult<T> where T : IOperationResult { public T Value; }
    public record NetworkResult(bool Succeed, string Error = "failed");
    public class InventoryController
    {
        public Task<NetworkResult> Next = Task.FromResult(new NetworkResult(true));
        public Task<NetworkResult> TryRunNetworkTransaction<T>(OperationResult<T> op, object callback) where T : IOperationResult => Next;
    }
    public class GameObject
    {
        public OrbitLootHandler Handler;
        public T GetComponent<T>() where T : class => Handler as T;
    }
    public class Hands
    {
        public Hands Item => this;
        public string LocalizedName() => "fixture";
    }
    public class Player
    {
        public GameObject gameObject = new();
        public InventoryController InventoryController = new();
        public Hands HandsController;
        public int FastForwards;
        public void FastForwardCurrentOperations() => FastForwards++;
    }
    public class BotOwner { public Player GetPlayer = new(); }
    public partial class WeaponSwapper
    {
        private static string DescribeRefusal<T>(BotOwner bot, T operation) => "test failure";
    }
}
static class TestClock
{
    public static Orbit.Looting.OrbitLootHandler Handler;
    public static Task SettleAsync(int milliseconds, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        UnityEngine.Time.realtimeSinceStartup += milliseconds / 1000f;
        Handler.Poll();
        token.ThrowIfCancellationRequested();
        return Task.CompletedTask;
    }
}
