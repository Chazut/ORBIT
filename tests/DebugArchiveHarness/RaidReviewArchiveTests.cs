using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Orbit.Helpers;

internal static class RaidReviewArchiveTests
{
    private static byte[] Fixture(string raidId, string format = "raid-review", bool table = true)
    {
        using var memory = new MemoryStream();
        using (var zip = new ZipArchive(memory, ZipArchiveMode.Create, true))
        {
            using (var writer = new StreamWriter(zip.CreateEntry("manifest.json").Open()))
                writer.Write(new JObject { ["format"] = format, ["version"] = 1, ["positionVersion"] = "V4", ["raidId"] = raidId });
            if (table) using (var writer = new StreamWriter(zip.CreateEntry("tables/raid.json").Open())) writer.Write("[]");
        }
        return memory.ToArray();
    }
    private static HttpResponseMessage ZipResponse(byte[] bytes)
    {
        var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) };
        response.Content.Headers.ContentType = new MediaTypeHeaderValue("application/zip");
        return response;
    }
    private static JObject Report(string path)
    { using var zip = ZipFile.OpenRead(path); using var text = new StreamReader(zip.GetEntry("report.json").Open()); return JObject.Parse(text.ReadToEnd()); }
    private static byte[] Entry(string path, string name)
    { using var zip = ZipFile.OpenRead(path); var entry = zip.GetEntry(name); if (entry == null) return null; using var input = entry.Open(); using var output = new MemoryStream(); input.CopyTo(output); return output.ToArray(); }

    internal static async Task Run()
    {
        var root = Path.Combine(AppContext.BaseDirectory, "rr-portable-debug/tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root); File.WriteAllText(Path.Combine(root, "LogOutput.log"), "test session");
        var checks = 0; void Check(bool ok, string why) { checks++; if (!ok) throw new Exception(why); }
        var handler = new RaidReviewTests.FakeServer { Start = DateTimeOffset.UtcNow };
        using var client = new HttpClient(handler);
        var logs = new List<string>();
        var context = new RaidReviewDebug.Context { Server = "http://fixture", ProfileId = "owner" };
        var archive = new DebugArchive(root, "test", client, logs.Add);
        var payload = Fixture(handler.Id);
        handler.ArchiveResponse = _ => Task.FromResult(ZipResponse(payload));
        archive.BeginRaid("Shoreline", context);
        var active = await archive.Create(Task.CompletedTask, () => null);
        Check(handler.Exports == 0 && (string)Report(active)["RaidReview"]["Archive"] == "Raid in progress", "live raid never starts portable export");
        archive.FinishRaid(Task.CompletedTask, () => null);
        var output = await archive.Create(Task.CompletedTask, () => null);
        Check(handler.Exports == 1, "only explicit debug creation requests ZIP, not end-of-raid caching");
        Check((string)Report(output)["RaidReview"]["Archive"] == "Included", "portable archive included");
        Check(Entry(output, "RaidReview/raid-export.zip").SequenceEqual(payload), "RR ZIP bytes preserved inside outer ZIP");
        Check(Entry(output, "RaidReview/positions.json") != null && Entry(output, "BepInEx/LogOutput.log") != null, "existing JSON and logs preserved");
        Check(System.Text.Encoding.UTF8.GetString(Entry(output, "README.txt")).Contains("Import raid"), "README explains nested import");
        Check(logs.Any(l => l.Contains("archive=Included")), "inclusion logged");

        handler.ArchiveResponse = _ => {
            var response = ZipResponse(payload); response.Headers.Add("X-RR-Warning", "Position recording is unavailable."); return Task.FromResult(response);
        };
        output = await archive.Create(Task.CompletedTask, () => null);
        Check((string)Report(output)["RaidReview"]["Archive"] == "Included" && (string)Report(output)["RaidReview"]["Status"] == "Partial", "RR warning keeps useful archive but marks incomplete diagnostics");
        Check(Report(output)["RaidReview"]["Warnings"].ToString().Contains("Position recording is unavailable."), "RR export warning preserved in report");

        handler.ArchiveResponse = _ => Task.FromResult(ZipResponse(Fixture(Guid.NewGuid().ToString())));
        output = await archive.Create(Task.CompletedTask, () => null);
        Check((string)Report(output)["RaidReview"]["Archive"] == "Cached", "wrong raid never replaces existing archive");
        Check(Entry(output, "RaidReview/raid-export.zip").SequenceEqual(payload), "valid cached archive retained byte for byte");
        Check(Report(output)["RaidReview"]["Warnings"].ToString().Contains("selected raid"), "wrong identity reported");
        handler.Offline = true;
        output = await new DebugArchive(root, "restart", client).Create(Task.CompletedTask, () => null);
        Check((string)Report(output)["RaidReview"]["Archive"] == "Cached" && Entry(output, "RaidReview/raid-export.zip").SequenceEqual(payload), "offline restart retains exact matching cached archive");
        File.WriteAllText(Path.Combine(root, "ORBIT/debug/last-raid", archive.Snapshot().Id + "-rr", RaidReviewDebug.ArchiveName), "broken");
        output = await new DebugArchive(root, "restart", client).Create(Task.CompletedTask, () => null);
        Check(Entry(output, "RaidReview/raid-export.zip") == null && Entry(output, "RaidReview/positions.json") != null, "invalid cached ZIP excluded without losing JSON");
        handler.Offline = false;

        foreach (var mode in new[] { "404", "405", "html", "json", "invalid", "wrong-raid", "wrong-format", "missing-table", "truncated", "500", "409", "oversize", "timeout" })
        {
            archive.BeginRaid("Shoreline", context); handler.Start = DateTimeOffset.UtcNow; archive.FinishRaid(Task.CompletedTask, () => null);
            handler.ArchiveResponse = async token =>
            {
                if (mode == "timeout") throw new OperationCanceledException();
                await Task.CompletedTask;
                if (int.TryParse(mode, out var status)) return new((HttpStatusCode)status);
                if (mode is "html" or "json") return new(HttpStatusCode.OK) { Content = new StringContent(mode == "html" ? "<html>old RR</html>" : "{}", System.Text.Encoding.UTF8, mode == "html" ? "text/html" : "application/json") };
                var response = ZipResponse(mode switch {
                    "invalid" => new byte[] { 1, 2, 3 },
                    "wrong-raid" => Fixture(Guid.NewGuid().ToString()),
                    "wrong-format" => Fixture(handler.Id, "other"),
                    "missing-table" => Fixture(handler.Id, table: false),
                    "truncated" => payload.Take(payload.Length - 20).ToArray(),
                    _ => payload });
                if (mode == "oversize") response.Content.Headers.ContentLength = 512L * 1024 * 1024 + 1;
                return response;
            };
            output = await archive.Create(Task.CompletedTask, () => null);
            var rr = Report(output)["RaidReview"];
            Check(Entry(output, "RaidReview/raid-export.zip") == null && Entry(output, "BepInEx/LogOutput.log") != null && Entry(output, "RaidReview/positions.json") != null, mode + " leaves usable debug ZIP without bad archive");
            bool unsupported = mode is "404" or "405" or "html" or "json";
            Check((string)rr["Archive"] == (unsupported ? "Unsupported" : "Missing"), mode + " reason disclosed");
            if (unsupported) Check((string)rr["Status"] == "Included" && rr["Warnings"].Count() == 0 && (bool)rr["Transfers"].Last["Skipped"], mode + " old RR is normal optional absence");
            else Check((string)rr["Status"] == "Partial" && rr["Warnings"].Count() > 0, mode + " export failure clearly reported");
        }
        handler.ExitStatus = "";
        var before = handler.Exports;
        output = await archive.Create(Task.CompletedTask, () => null);
        Check(handler.Exports == before && (string)Report(output)["RaidReview"]["Archive"] == "Raid in progress", "RR END not processed yet skips export");
        archive.BeginRaid("Woods"); archive.FinishRaid(Task.CompletedTask, () => null);
        output = await archive.Create(Task.CompletedTask, () => null);
        Check(handler.Exports == before && Entry(output, "RaidReview/raid-export.zip") == null, "RR absent does not inherit another raid archive");
        Check(!Directory.GetFiles(root, "*.part", SearchOption.AllDirectories).Any(), "partial downloads cleaned up");
        Console.WriteLine($"PASS {checks} optional portable RR archive checks; {root}");
    }

    internal static async Task RealServer(string server)
    {
        using var client = new HttpClient();
        using var listing = new JsonTextReader(new StringReader(await client.GetStringAsync(server + "/api/raids"))) { DateParseHandling = DateParseHandling.None };
        var rows = JArray.Load(listing);
        var raid = rows.OfType<JObject>().First(r => !string.IsNullOrEmpty((string)r["exitStatus"]));
        var root = Path.Combine(AppContext.BaseDirectory, "rr-portable-debug/real", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, "ORBIT/debug/last-raid"));
        var start = DateTimeOffset.Parse((string)raid["time"], System.Globalization.CultureInfo.InvariantCulture).UtcDateTime;
        var record = new DebugArchive.RaidRecord { Id = Guid.NewGuid().ToString("N"), Map = (string)raid["location"] + (string.IsNullOrEmpty((string)raid["locationVariant"]) ? "" : "@" + raid["locationVariant"]), StartedUtc = start.AddSeconds(-1), EndedUtc = start.AddSeconds(1), RaidReview = new() { Server = server, ProfileId = (string)raid["profileId"] } };
        File.WriteAllText(Path.Combine(root, "ORBIT/debug/last-raid.json"), JsonConvert.SerializeObject(record));
        File.WriteAllText(Path.Combine(root, "ORBIT/debug/last-raid", record.Id + ".log"), "isolated real-raid export check");
        var path = await new DebugArchive(root, "test", client).Create(Task.CompletedTask, () => null);
        if ((string)Report(path)["RaidReview"]["Archive"] != "Included") throw new Exception(Report(path).ToString());
        var bytes = Entry(path, "RaidReview/raid-export.zip");
        using var nested = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
        using var metadata = new StreamReader(nested.GetEntry("manifest.json").Open());
        if ((string)JObject.Parse(metadata.ReadToEnd())["raidId"] != (string)raid["raidId"]) throw new Exception("Wrong real raid");
        using var import = await client.PostAsync(server + "/api/raids/import", new ByteArrayContent(bytes));
        import.EnsureSuccessStatusCode();
        var result = JObject.Parse(await import.Content.ReadAsStringAsync());
        if ((string)result["raidId"] != (string)raid["raidId"] || (bool?)result["alreadyExists"] != true) throw new Exception(result.ToString());
        Console.WriteLine($"PASS real RR HTTP export nested in ORBIT ZIP and accepted by RR import; bytes={bytes.Length}; ZIP={path}");
    }
}
