#nullable disable
using System.IO.Compression;
using System.Net;
using System.Text;
using BepInEx.Bootstrap;
using Comfort.Common;
using Fika.Core.Main.Utils;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Orbit.Debugging;
using Orbit.Helpers;
using Orbit.Server.Debugging;
using Orbit.Server.Routers;
using SPTushonka.Common.Http;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Utils;
using System.Diagnostics;

internal static class RuntimeTests
{
    private sealed class Handler : HttpMessageHandler
    {
        internal DebugRelayStore Store;
        internal List<string> Operations = new();
        internal List<DateTime> PollTimes = new();
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            if (request.RequestUri.AbsolutePath != "/orbit/debug/relay") throw new Exception("Unexpected route");
            var body = await request.Content.ReadAsByteArrayAsync(ct);
            if (!Zlib.IsCompressed(body)) throw new Exception("SPT requires compressed POST bodies");
            var json = Encoding.UTF8.GetString(Zlib.Decompress(body));
            var q = JsonConvert.DeserializeObject<DebugRelayEnvelope>(json);
            lock (Operations)
            {
                Operations.Add(q.Payload.Operation);
                if (q.Payload.Operation == "poll") PollTimes.Add(DateTime.UtcNow);
            }
            var session = request.Headers.GetValues("Cookie").Single().Substring("PHPSESSID=".Length);
            var router = new DebugRelayRouter(new JsonUtil([]), new DebugRelayService { Store = Store });
            var response = await router.HandleStaticAsync("/orbit/debug/relay", json, new MongoId(session), "", ct);
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(
                Zlib.Compress(Encoding.UTF8.GetBytes((string)response), ZlibCompression.Maximum)) };
        }
    }
    // The SPT 5 port has no notification listener. Test its local fallback and
    // real compressed request path independently from the Fika scenario below.
    internal static async Task RunLocal()
    {
        var root = BepInEx.Paths.BepInExRootPath;
        Directory.CreateDirectory(root);
        var host = new string('a', 24);
        var client = new string('b', 24);
        var handler = new Handler { Store = new DebugRelayStore(Path.Combine(root, "server")) };
        using var http = new HttpClient(handler);
        RequestHandler.HttpClient = new Client { HttpClient = http, Profile = host };
        int checks = 0;
        void Check(bool ok, string why) { checks++; if (!ok) throw new Exception(why); }
        async Task<JObject> Export(string id, string map)
        {
            RequestHandler.HttpClient.Profile = id;
            Singleton<EFT.GameWorld>.Instance = new EFT.GameWorld { CurrentProfileId = id, LocationId = map };
            File.WriteAllText(Path.Combine(root, "LogOutput.log"), id);
            DebugExport.WorldStarted();
            DebugExport.WorldEnded();
            DebugExport.Refresh();
            DebugExport.Start();
            var timer = Stopwatch.StartNew();
            while (DebugExport.Busy && timer.Elapsed.TotalSeconds < 10)
            {
                DebugExport.Refresh();
                await Task.Delay(10);
            }
            Check(!DebugExport.Busy && File.Exists(DebugExport.LastPath), "export completes on current client");
            using var zip = ZipFile.OpenRead(DebugExport.LastPath);
            using var log = new StreamReader(zip.GetEntry("BepInEx/LogOutput.log").Open());
            Check(log.ReadToEnd() == id, "local log belongs to this user");
            Check(!zip.Entries.Any(e => e.FullName.StartsWith("Host/")), "no stale remote files");
            using var report = new StreamReader(zip.GetEntry("report.json").Open());
            var json = JObject.Parse(report.ReadToEnd());
            Check((string)json["Raid"]["Map"] == map, "correct map in fresh archive");
            return json;
        }
        try
        {
            Chainloader.PluginInfos["com.fika.core"] = new PluginInfo { Instance = new FakePlugin() };
            FikaBackendUtils.GroupId = host;
            FikaBackendUtils.ServerGuid = Guid.NewGuid();
            FikaBackendUtils.IsServer = true;
            var authority = await Export(host, "Woods");
            Check(handler.Operations.Count == 0, "inactive listener does not poll, upload or send heartbeats");
            Check((bool)authority["Raid"]["Fika"]["Authority"], "host context preserved in local export");

            FikaBackendUtils.IsServer = false;
            var guest = await Export(client, "Woods");
            Check(handler.Operations.SequenceEqual(new[] { "join", "request" }), "compressed host request without polling");
            Check((string)guest["HostDebug"]["Status"] == "Unavailable", "missing host is visible in the report");
            Check(DebugExport.Status.Contains("host files unavailable"), "user sees the missing host status");

            Chainloader.PluginInfos.Clear();
            var solo = await Export(client, "Shoreline");
            Check(handler.Operations.Count == 2, "solo export remains entirely local");
            Check(solo["Raid"]["Fika"]?.Type is null or JTokenType.Null, "solo cannot inherit a Fika link");
        }
        finally { DebugExport.Shutdown(); }
        Console.WriteLine($"PASS {checks} SPT 5 local archive and unavailable-host checks");
    }

    internal static async Task Run()
    {
        var root = BepInEx.Paths.BepInExRootPath; Directory.CreateDirectory(root);
        var hostId = new string('a', 24); var playerId = new string('b', 24);
        var store = new DebugRelayStore(Path.Combine(root, "server"));
        var handler = new Handler { Store = store };
        await using var notifications = await NotificationTestServer.Start(store);
        RequestHandler.HttpClient = new Client { HttpClient = new HttpClient(handler), Profile = hostId, Address = notifications.Address };
        Chainloader.PluginInfos["com.fika.core"] = new PluginInfo { Instance = new FakePlugin() };
        FikaBackendUtils.GroupId = hostId; FikaBackendUtils.ServerGuid = Guid.NewGuid();
        FikaBackendUtils.IsServer = true; FikaBackendUtils.IsHeadless = true; FikaBackendUtils.IsHeadlessGame = true;
        Singleton<EFT.GameWorld>.Instance = new EFT.GameWorld { CurrentProfileId = hostId };
        File.WriteAllText(Path.Combine(root, "LogOutput.log"), "runtime headless log");
        int checks = 0;
        void Check(bool ok, string reason) { checks++; if (!ok) throw new Exception(reason); }
        async Task Pump(Func<bool> done, int maxMs = 25000)
        {
            var until = DateTime.UtcNow.AddMilliseconds(maxMs);
            while (!done() && DateTime.UtcNow < until) { DebugExport.Refresh(); await Task.Delay(10); }
            DebugExport.Refresh(); Check(done(), "runtime operation completed before deadline");
        }
        DebugExport.BeginRaid("Woods");
        DebugExport.WorldStarted();
        DebugExport.WorldEnded();
        RequestHandler.HttpClient.Profile = playerId;
        DebugExport.Refresh();
        Check(notifications.Subscriptions == 0, "restored/recorded host cannot subscribe using a different logged-in profile");
        RequestHandler.HttpClient.Profile = hostId;
        await Pump(() => notifications.Subscriptions > 0);
        var idle = Stopwatch.StartNew();
        await Pump(() => idle.Elapsed.TotalSeconds >= 17);
        Check(handler.Operations.Count == 0, "no HTTP requests or ZIP uploads during 17 seconds of idle subscription");
        var link = new DebugRaidLink { Session = FikaBackendUtils.ServerGuid.ToString("N"), Host = hostId, Map = "Woods", Headless = true };
        store.Handle(playerId, new DebugRelayRequest { Operation = "join", Raid = link });
        var requested = store.Handle(playerId, new DebugRelayRequest { Operation = "request", Raid = link });
        Check(requested.State == "pending", "real routing registers authority");
        var delivery = Stopwatch.StartNew();
        await Pump(() => store.Handle(playerId, new DebugRelayRequest { Operation = "status", Raid = link }).State == "ready");
        Check(delivery.Elapsed.TotalSeconds < 10, "notification starts host collection without waiting for a poll interval");
        Check(!handler.Operations.Contains("poll") && handler.Operations.Contains("accept"), "host acknowledges pushed ticket without polling");
        Check(handler.Operations.Contains("chunk"), "headless serves explicit player request via compressed SPT route");
        var subscriptions = notifications.Subscriptions;
        var requestsBeforeReconnect = handler.Operations.Count;
        notifications.Disconnect();
        await Pump(() => notifications.Subscriptions > subscriptions);
        Check(handler.Operations.Count == requestsBeforeReconnect, "socket reconnect does not poll or retransmit ZIP");
        // Change process role to a remote player; no BotsController.Init on this path.
        RequestHandler.HttpClient.Profile = playerId;
        FikaBackendUtils.IsServer = false; FikaBackendUtils.IsHeadless = false;
        Singleton<EFT.GameWorld>.Instance = new EFT.GameWorld { CurrentProfileId = playerId };
        File.WriteAllText(Path.Combine(root, "LogOutput.log"), "runtime player log");
        DebugExport.WorldStarted(); DebugExport.WorldEnded();
        var before = handler.Operations.Count(op => op == "chunk");
        DebugExport.Start();
        await Pump(() => !DebugExport.Busy);
        Check(File.Exists(DebugExport.LastPath), "player button produces ZIP");
        using (var zip = ZipFile.OpenRead(DebugExport.LastPath))
        {
            using var reader = new StreamReader(zip.GetEntry("report.json").Open());
            var report = JObject.Parse(reader.ReadToEnd());
            Check(report["HostDebug"]?["Status"]?.ToString() == "Included", "button adds matching headless report");
            Check(report["HostDebug"]["Cached"].Value<bool>(), "button reuses cache");
            Check(zip.GetEntry("Host/BepInEx/LogOutput.log") != null, "player export contains host logs");
        }
        Check(handler.Operations.Count(op => op == "chunk") == before, "second player export causes no host upload");
        // A local/solo raid must never reuse a previous Fika association.
        Chainloader.PluginInfos.Clear();
        Singleton<EFT.GameWorld>.Instance = new EFT.GameWorld();
        DebugExport.BeginRaid("Shoreline"); DebugExport.WorldStarted(); DebugExport.WorldEnded();
        var requests = handler.Operations.Count(op => op == "request");
        DebugExport.Start(); await Pump(() => !DebugExport.Busy);
        Check(handler.Operations.Count(op => op == "request") == requests, "solo export remains entirely local");
        // Current local raid must not satisfy an old remote request.
        var reopened = new DebugArchive(root, "test");
        bool failed = false;
        try { await reopened.Create(Task.CompletedTask, () => null, expectedRaid: Guid.NewGuid().ToString("N")); }
        catch (InvalidDataException) { failed = true; }
        Check(failed, "changed raid rejected before host packaging");
        DebugExport.Shutdown();
        Console.WriteLine($"PASS {checks} runtime/HTTP-route checks. Evidence: {root}");
    }
}
