using System.IO.Compression;
using System.Net;
using Newtonsoft.Json.Linq;
using Orbit.Helpers;

internal static class RealRaidExport
{
    internal static async Task Run(string root, string evidence)
    {
        var data = JObject.Parse(File.ReadAllText(Path.Combine(evidence, "rr.json")));
        var raid = (JObject)data["raid"][0].DeepClone();
        var id = (string)raid["raidId"];
        foreach (var (key, table) in new[] { ("players", "player"), ("kills", "kills"), ("looting", "looting"),
            ("player_status", "player_status"), ("ballistic", "ballistic"), ("player_inventory", "player_inventory") })
            raid[key] = data[table].DeepClone();
        raid["positionsTracked"] = "COMPILED";
        var responses = new Dictionary<string, string> { ["/api/raids"] = data["raid"].ToString(), ["/api/raids/" + id] = raid.ToString() };
        var positions = File.ReadAllText(Path.Combine(evidence, id + "_V4_positions.json"));
        responses["/api/raids/" + id + "/positions"] = positions;
        foreach (var (endpoint, table) in new[] { ("loose_loot", "loose_loot"), ("bot_quests", "bot_quest"),
            ("bot_objectives", "bot_objective"), ("orbit_field", "orbit_field"), ("orbit_main_objectives", "orbit_main_objectives"),
            ("orbit_bot_objectives", "orbit_bot_objective"), ("switches", "switch_state"), ("airdrop_flights", "airdrop_flight"),
            ("airdrops", "airdrop_landing"), ("orbit_ghost_wake", "orbit_ghost_wake"), ("orbit_ghost_hearing", "orbit_ghost_hearing"),
            ("orbit_ghost_fights", "orbit_ghost_fight") }) responses["/api/raids/" + id + "/" + endpoint] = data[table].ToString();
        using var client = new HttpClient(new DataHandler(responses));
        var exporter = new DebugArchive(root, "real-data-validation", client);
        var path = await exporter.Create(Task.CompletedTask, () => null, new RaidReviewDebug.Context { Server = "http://fixture" });
        using var zip = ZipFile.OpenRead(path);
        string Read(string name) { using var r = new StreamReader(zip.GetEntry(name).Open()); return r.ReadToEnd(); }
        var report = JObject.Parse(Read("report.json"));
        if ((string)report["RaidReview"]["RaidId"] != id || (string)report["RaidReview"]["Status"] != "Included")
            throw new Exception(report.ToString());
        foreach (var response in responses.Where(p => p.Key != "/api/raids"))
        {
            var name = response.Key == "/api/raids/" + id ? "raid" : response.Key.Split('/').Last();
            if (Read("RaidReview/" + name + ".json") != response.Value) throw new Exception("Payload mismatch " + name);
        }
        foreach (var name in report["Raid"]["Diagnostics"].Values<string>())
        {
            using var original = File.OpenRead(Path.Combine(root, "ORBIT/diagnostics", name));
            using var archived = zip.GetEntry("ORBIT/diagnostics/" + name).Open();
            if (!System.Security.Cryptography.SHA256.HashData(original).SequenceEqual(System.Security.Cryptography.SHA256.HashData(archived)))
                throw new Exception("Diagnostic mismatch " + name);
        }
        Console.WriteLine($"PASS real raid {id}: 14 RR JSON payloads and all performance files byte-for-byte; {path}; {new FileInfo(path).Length} bytes");
    }
    private sealed class DataHandler(Dictionary<string, string> responses) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(responses[request.RequestUri.AbsolutePath]) });
    }
}
