using System.IO.Compression;
using System.Net;
using Newtonsoft.Json.Linq;
using Orbit.Helpers;

internal static class RaidReviewTests
{
    internal static async Task Run()
    {
        var checks = 0;
        void Check(bool value, string why) { checks++; if (!value) throw new Exception(why); }
        string Read(string zip, string name)
        { using var z = ZipFile.OpenRead(zip); var e = z.GetEntry(name); if (e == null) return null; using var r = new StreamReader(e.Open()); return r.ReadToEnd(); }
        var root = Path.Combine(AppContext.BaseDirectory, "raid236-debug-rr/tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root); File.WriteAllText(Path.Combine(root, "LogOutput.log"), "test raid log");
        var handler = new FakeServer(); using var client = new HttpClient(handler);
        var context = new RaidReviewDebug.Context { Server = "http://rr.example:1234", ProfileId = "owner" };
        var archive = new DebugArchive(root, "test", client);
        var absent = await archive.Create(Task.CompletedTask, () => null);
        Check(handler.Calls == 0 && Read(absent, "RaidReview/raid.json") == null, "no RR plugin means no requests");
        archive.BeginRaid("Shoreline", context);
        handler.Start = DateTimeOffset.UtcNow;
        archive.FinishRaid(Task.CompletedTask, () => null);
        var zip = await archive.Create(Task.CompletedTask, () => null);
        var report = JObject.Parse(Read(zip, "report.json"));
        Check((string)report["RaidReview"]["RaidId"] == handler.Id, "selected exact matching raid");
        Check((string)report["RaidReview"]["Status"] == "Included", "complete report status");
        Check(report["RaidReview"]["Files"].Count() == 14, "14 replay JSON files included");
        Check(Read(zip, "RaidReview/positions.json") == handler.Positions, "positions preserved");
        Check(Read(zip, "RaidReview/raid.json").Contains("player_inventory"), "inventories and combat in raid JSON");
        Check(Read(zip, "BepInEx/LogOutput.log") == "test raid log", "BepInEx log still present");
        Check(!handler.Paths.Any(p => p.Contains("wrong-raid")), "unrelated raid was never downloaded");
        var previous = Read(zip, "RaidReview/positions.json");
        handler.BadPositions = true;
        zip = await archive.Create(Task.CompletedTask, () => null);
        report = JObject.Parse(Read(zip, "report.json"));
        Check((string)report["RaidReview"]["Status"] == "Partial", "truncated positions disclosed");
        Check((bool)report["RaidReview"]["Cached"], "cached file disclosed");
        Check(Read(zip, "RaidReview/positions.json") == previous, "truncated response never replaces cached positions");
        handler.BadPositions = false; handler.MissingOptional = true;
        zip = await archive.Create(Task.CompletedTask, () => null);
        Check(JObject.Parse(Read(zip, "report.json"))["RaidReview"]["Warnings"].ToString().Contains("404"), "older RR missing optional endpoint is tolerated");
        handler.Offline = true;
        File.WriteAllText(Path.Combine(root, "LogOutput.log"), "new game session");
        var restart = new DebugArchive(root, "restarted", client);
        zip = await restart.Create(Task.CompletedTask, () => null);
        Check(Read(zip, "BepInEx/LogOutput.log") == "test raid log", "restart retains old raid log");
        Check(Read(zip, "RaidReview/positions.json") == previous, "offline RR after restart uses cached replay");
        Check((bool)JObject.Parse(Read(zip, "report.json"))["RaidReview"]["Cached"], "offline cache disclosed in report");
        restart.BeginRaid("Woods"); restart.FinishRaid(Task.CompletedTask, () => null);
        zip = await restart.Create(Task.CompletedTask, () => null);
        Check(Read(zip, "RaidReview/positions.json") == null, "new raid without RR cannot inherit prior replay");
        Check(Directory.GetDirectories(Path.Combine(root, "ORBIT/debug/last-raid"), "*-rr").Length == 0, "old automatic RR cache pruned");

        var record = new DebugArchive.RaidRecord { Id = Guid.NewGuid().ToString("N"), Map = "Shoreline",
            StartedUtc = handler.Start.UtcDateTime.AddSeconds(-30), EndedUtc = handler.Start.UtcDateTime.AddMinutes(10) };
        var rows = System.Text.Json.Nodes.JsonNode.Parse(handler.List()).AsArray();
        Check((string)RaidReviewDebug.Match(rows, record, context)?["raidId"] == handler.Id, "timestamp offsets compared as UTC");
        var duplicate = rows[0].DeepClone(); duplicate["raidId"] = Guid.NewGuid().ToString(); rows.Add(duplicate);
        Check(RaidReviewDebug.Match(rows, record, context) == null, "ambiguous same-profile raids are rejected");
        duplicate["profileId"] = "another-client";
        Check((string)RaidReviewDebug.Match(rows, record, context)?["raidId"] == handler.Id, "Fika client profile isolates its raid");
        Check(RaidReviewDebug.Match(rows, record, new()) == null, "missing profile never guesses among Fika clients");
        record.Map = "Shoreline@rework";
        Check(RaidReviewDebug.Match(rows, record, context) == null, "vanilla raid cannot match a rework");
        rows[0]["locationVariant"] = "rework";
        Check((string)RaidReviewDebug.Match(rows, record, context)?["raidId"] == handler.Id, "ORBIT zone key matches RR map plus variant");
        record.Map = "Shoreline";
        Check(RaidReviewDebug.Match(rows, record, context) == null, "rework cannot match vanilla raid");
        rows[0]["locationVariant"] = "";
        record.StartedUtc = handler.Start.UtcDateTime.AddMinutes(20);
        Check(RaidReviewDebug.Match(rows, record, context) == null, "old raid cannot match new time window");
        foreach (var bad in new[] { "../raid.json", "C:/raid.json", "positions.json/../../profile", "snapshot.json" })
            Check(!RaidReviewDebug.IsExportFile(bad), "archive filename allowlist: " + bad);
        Check(!Directory.GetFiles(root, "*.part", SearchOption.AllDirectories).Any(), "no incomplete response files retained");

        // No cached files exist: bad identity or missing server must leave a useful log ZIP.
        handler.Offline = false; handler.WrongIdentity = true;
        restart.BeginRaid("Shoreline", context); handler.Start = DateTimeOffset.UtcNow;
        zip = await restart.Create(Task.CompletedTask, () => null);
        Check(Read(zip, "RaidReview/raid.json") == null, "mismatched raid response rejected");
        Check(Read(zip, "BepInEx/LogOutput.log") != null, "RR error cannot break debug ZIP");
        handler.WrongIdentity = false; handler.Offline = true;
        zip = await restart.Create(Task.CompletedTask, () => null);
        Check((string)JObject.Parse(Read(zip, "report.json"))["RaidReview"]["Status"] == "Unavailable", "offline without cache reports missing replay");
        Console.WriteLine($"PASS {checks} RR debug export checks; {root}");
    }

    internal sealed class FakeServer : HttpMessageHandler
    {
        internal string Id = Guid.NewGuid().ToString();
        internal DateTimeOffset Start;
        internal bool Offline, BadPositions, MissingOptional, WrongIdentity;
        internal int Calls;
        internal Func<CancellationToken,Task<HttpResponseMessage>> PositionsResponse;
        internal Func<CancellationToken,Task<HttpResponseMessage>> ArchiveResponse;
        internal string ExitStatus = "Survived";
        internal int Exports;
        internal List<string> Paths = new();
        internal string Positions = "{\"bot-id\":[{\"time\":123,\"x\":1,\"y\":7.49,\"z\":3,\"ghost\":true}]}";
        internal string List() => new JArray(
            new JObject { ["raidId"] = Id, ["location"] = "Shoreline", ["profileId"] = "owner", ["time"] = Start.ToOffset(TimeSpan.FromHours(2)).ToString("O"), ["exitStatus"] = ExitStatus },
            new JObject { ["raidId"] = "wrong-raid", ["location"] = "Woods", ["profileId"] = "owner", ["time"] = Start.ToString("O") },
            new JObject { ["raidId"] = "wrong-raid", ["location"] = "Shoreline", ["profileId"] = "owner", ["time"] = Start.AddDays(-1).ToString("O") }).ToString();
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Calls++; var path = request.RequestUri.AbsolutePath; Paths.Add(path);
            if (Offline) throw new HttpRequestException("RR offline");
            if (path.EndsWith("/export"))
            { Exports++; return ArchiveResponse?.Invoke(token) ?? Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound)); }
            if (path.EndsWith("/positions") && PositionsResponse != null) return PositionsResponse(token);
            if (MissingOptional && path.EndsWith("/orbit_ghost_hearing")) return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
            var body = path == "/api/raids" ? List() : path.EndsWith("/positions") ? BadPositions ? "{\"bot-id\":[" : Positions
                : path == "/api/raids/" + Id ? new JObject { ["raidId"] = WrongIdentity ? "wrong-raid" : Id,
                    ["players"] = new JArray(), ["kills"] = new JArray(), ["player_inventory"] = new JArray() }.ToString() : "[]";
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) });
        }
    }
}
