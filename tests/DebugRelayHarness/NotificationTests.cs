using Orbit.Debugging;
using Orbit.Server.Debugging;
using Orbit.Server.Routers;
using Microsoft.Extensions.DependencyInjection;
using SPTarkov.DI;
using SPTarkov.Server.Core.Servers.Ws;

internal static class NotificationTests
{
    internal static void Run()
    {
        var root = Path.Combine(Path.GetTempPath(), "orbit-notify-" + Guid.NewGuid().ToString("N"));
        var now = DateTime.UtcNow;
        var store = new DebugRelayStore(root, () => now);
        var hostId = new string('a', 24); var clientId = new string('b', 24);
        var host = new DebugRaidLink { Session = Guid.NewGuid().ToString("N"), Host = hostId, Map = "Woods", Authority = true };
        var client = new DebugRaidLink { Session = host.Session, Host = hostId, Map = host.Map };
        var notices = new List<DebugRelayReply>(); var connected = true; var closed = 0; var checks = 0;
        void Check(bool ok, string reason) { checks++; if (!ok) throw new Exception(reason); }
        var services = new ServiceCollection();
        var registry = new DependencyInjectionHandler(services);
        registry.AddInjectableTypesFromAssembly(typeof(DebugRelaySocket).Assembly);
        registry.InjectAll();
        services.AddSingleton(new DebugRelayService { Store = store });
        using (var provider = services.BuildServiceProvider())
            Check(provider.GetServices<IWebSocketConnectionHandler>().Any(h => h is DebugRelaySocket),
                "SPT injectable discovery registers the notification handler");
        DebugRelayReply Call(string who, string op, DebugRaidLink raid, string ticket = null) =>
            store.Handle(who, new DebugRelayRequest { Operation = op, Raid = raid, Ticket = ticket });
        bool Notify(DebugRelayReply r) { notices.Add(r); return true; }
        var subscribe = new DebugRelayRequest { Operation = "subscribe", Raid = host, Final = true };
        using var connection = store.Subscribe(hostId, subscribe, Notify, () => connected, () => closed++);
        Check(notices.Single().State == "subscribed", "subscription never requests an archive");
        Call(clientId, "join", client);
        now = now.AddHours(1);
        var request = Call(clientId, "request", client);
        Check(request.State == "pending" && notices.Last().Ticket == request.Ticket, "host is notified after one hour without a single poll");
        Check(Call(clientId, "request", client).Ticket == request.Ticket && notices.Count == 2, "simultaneous exports share one notification");
        Check(Call(clientId, "accept", client, request.Ticket).State == "error", "guest cannot acknowledge as host");
        now = now.AddSeconds(61);
        Check(Call(clientId, "status", client).State == "failed", "connected but unresponsive host times out after request only");
        Check(Call(hostId, "accept", host, request.Ticket).State == "error", "late notification cannot start an expired export");
        request = Call(clientId, "request", client);
        Check(Call(hostId, "accept", host, request.Ticket).State == "accepted", "new ticket accepted by host");
        now = now.AddMinutes(2);
        Check(Call(clientId, "status", client).State == "pending", "acknowledged preparation may exceed 60 seconds without a heartbeat");
        var replay = new List<DebugRelayReply>();
        using var replacement = store.Subscribe(hostId, subscribe, r => { replay.Add(r); return true; }, () => true, () => { });
        Check(closed == 1 && replay.Last().Ticket == request.Ticket, "replacement closes old subscription and replays pending ticket");
        connection.Dispose();
        Check(Call(clientId, "status", client).State == "pending", "old socket cleanup cannot remove replacement subscription");
        Call(clientId, "cancel", client, request.Ticket);
        Check(Call(hostId, "accept", host, request.Ticket).State == "error", "cancelled ticket cannot start an archive");
        replacement.Dispose();
        Check(Call(clientId, "request", client).State == "unavailable", "offline host detected with no idle heartbeat");
        var rejected = false;
        try { store.Subscribe(clientId, subscribe, Notify, () => true, () => { }); }
        catch (UnauthorizedAccessException) { rejected = true; }
        Check(rejected, "wrong profile cannot subscribe to host's debug files");
        Check(Directory.GetFiles(root, "*.zip*").Length == 0, "notifications, timeouts and cancellations do not create an archive");
        Console.WriteLine($"PASS {checks} notification lifecycle checks");
    }
}
