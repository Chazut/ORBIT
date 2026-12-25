using System.Text.Json;
using System.Text.Json.Nodes;
using Orbit.Server.Config;
using Orbit.Server.Presets;
using Orbit.Server.Zones;
using Orbit.Settings;

static class RushPackChecks
{
    public static void Run(
        Func<string, (ConfigService Configs, ZoneStoreService Zones, EditHistoryService History, PresetService Presets)> open,
        Action<bool, string> check, Action<Action, string> reject)
    {
#if SPT5
        const string mall = "Interchange";
#else
        const string mall = "Interchange@rework";
#endif
        var source = open("rush-pack-source");
        source.Configs.Config.Rush.Maps["bigmap"] = new[] { "Spawn", "Boss", "Marked", "Custom" }
            .Select((kind, i) => new RushPoint
            {
                Id = "point-" + i, Name = kind + " upstairs", Kind = kind, Enabled = i != 1,
                Boss = kind == "Boss" ? "bossBully" : "", DoorId = kind == "Marked" ? "marked-door" : "",
                X = 12 + i, Y = 9.25f, Z = -14, LootX = 15, LootY = 9.5f, LootZ = -16,
                FloorId = "third-floor", Radius = 37, SearchSeconds = 41, Weight = 3,
            }).ToList();
        source.Configs.Config.Rush.Maps[mall] = new();
        source.Zones.GetWorking("bigmap").CustomZones.Add(new() { Name = "Shared hotspot" });
        var packJson = source.Zones.ExportPack(["bigmap", mall], "Shared rush", "Author", "", source.Configs.Config.Rush);
        var pack = JsonSerializer.Deserialize<ZonePackModel>(packJson)!;
        check(pack.Maps.Count == 2 && pack.RushPoints!.Count == 2 && !packJson.Contains("Aggressive"), "Zone pack includes selected map points, no Rush personality settings");
        check(Same(pack.RushPoints!["bigmap"], source.Configs.Config.Rush.Points("bigmap")), "Every Rush point field and all four kinds export from unsaved settings");
        check(pack.RushPoints[mall].Count == 0, "Explicit empty variant exported");

        var target = open("rush-pack-target");
        target.Configs.Config.Rush.Aggressive.Chance = .91f;
        target.Configs.Config.Rush.TravelTimeout = 123;
        target.Presets.Save();
        var beforeConfig = target.Configs.ToJson();
        var beforeZones = JsonSerializer.Serialize(target.Zones.CapturePreset());
        target.History.Reset();
        var result = target.Zones.ImportPack(packJson, target.Configs.Config.Rush);
        check(result.Applied.Count == 2 && result.Skipped.Count == 0, "Zone editor imports both selected maps");
        check(Same(target.Configs.Config.Rush.Points("bigmap"), pack.RushPoints["bigmap"]), "All point fields round-trip through production import");
        check(target.Configs.Config.Rush.Points(mall).Count == 0, "Explicit empty catalogue clears existing variant points");
        check(Same(WithoutPoints(beforeConfig), WithoutPoints(target.Configs.ToJson()))
            && Same(JsonNode.Parse(beforeConfig)!["rush"]!["maps"]!["Woods"], JsonNode.Parse(target.Configs.ToJson())!["rush"]!["maps"]!["Woods"]),
            "Import preserves global settings, personalities and unselected maps");
        check(target.Configs.GetPendingChanges().Count > 0 && target.Zones.GetPendingMaps().Contains("bigmap")
            && Same(JsonNode.Parse(target.Presets.ConfigForGame()), JsonNode.Parse(beforeConfig)), "Imported zones and points remain unsaved and absent from game endpoints");
        check(target.History.Undo() && Same(JsonNode.Parse(beforeConfig), JsonNode.Parse(target.Configs.ToJson()))
            && Same(JsonNode.Parse(beforeZones), target.Zones.CapturePreset()), "One undo restores both config and zones");
        check(target.History.Redo() && Same(target.Configs.Config.Rush.Points("bigmap"), pack.RushPoints["bigmap"]), "Redo restores Rush points with zones");
        target.Presets.Save();
        var restarted = open("rush-pack-target");
        check(Same(restarted.Configs.Config.Rush.Points("bigmap"), pack.RushPoints["bigmap"])
            && restarted.Zones.GetWorking("bigmap").CustomZones.Any(z => z.Name == "Shared hotspot"), "Save persists imported points and hotspots across restart");

        var allJson = source.Zones.ExportPack(ZoneStoreService.MapIds, "All", "", "", source.Configs.Config.Rush);
        var all = JsonSerializer.Deserialize<ZonePackModel>(allJson)!;
        all.ValidateRushPoints();
        check(all.RushPoints!.Count == ZoneStoreService.MapIds.Length, "All-map export covers every supported map and rework");
        var oldJson = source.Zones.ExportPack(["bigmap"], "Old", "", "");
        var pointsBeforeLegacy = JsonSerializer.Serialize(target.Configs.Config.Rush);
        target.Zones.ImportPack(oldJson, target.Configs.Config.Rush);
        check(JsonSerializer.Serialize(target.Configs.Config.Rush) == pointsBeforeLegacy, "Legacy zone pack leaves all Rush settings intact");
        reject(() => target.Zones.ImportPack(packJson), "Point-bearing pack must never silently discard Rush data");
        foreach (var invalid in new[] { "duplicate", "wrong-boss", "missing-door", "null-list", "unselected-map", "invalid-later-zone" })
        {
            var bad = JsonNode.Parse(packJson)!;
            switch (invalid)
            {
                case "duplicate": bad["RushPoints"]!["bigmap"]![1]!["Id"] = "point-0"; break;
                case "wrong-boss": bad["RushPoints"]!["bigmap"]![1]!["Boss"] = "bossGluhar"; break;
                case "missing-door": bad["RushPoints"]!["bigmap"]![2]!["DoorId"] = ""; break;
                case "null-list": bad["RushPoints"]!["bigmap"] = null; break;
                case "unselected-map": bad["RushPoints"]!["Woods"] = new JsonArray(); break;
                case "invalid-later-zone": bad["Maps"]![mall]!["CustomZones"] = null; break;
            }
            var before = target.Configs.ToJson() + JsonSerializer.Serialize(target.Zones.CapturePreset());
            reject(() => target.Zones.ImportPack(bad.ToJsonString(), target.Configs.Config.Rush), "Invalid pack accepted: " + invalid);
            check(before == target.Configs.ToJson() + JsonSerializer.Serialize(target.Zones.CapturePreset()), "Rejected pack is atomic: " + invalid);
            reject(() => AddonDiscovery.Parse(bad.ToJsonString(), "bad.json", target.Zones), "Invalid addon accepted: " + invalid);
        }

        // A Zone Editor export must also work when published as a drop-in addon, including zones-only selection.
        foreach (var parts in new[] { PresetParts.ConfigAndZones, PresetParts.ZonesOnly })
        {
            var consumer = open("rush-addon-" + parts);
            consumer.Configs.Config.Rush.Aggressive.Chance = .87f;
            consumer.Configs.Config.Loot.DetectDistance = 177;
            var before = consumer.Configs.ToJson();
            var folder = Path.Combine(consumer.Presets.AddonDirectory, "Shared points");
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "zones.json"), packJson);
            consumer.Presets.RefreshAddons(force: true);
            var choice = consumer.Presets.Choices.Single(c => c.Source == "Shared points/");
            check(!choice.HasConfig && choice.HasZones, "Point pack still advertises map data, without global settings");
            consumer.Presets.Switch(choice.Id, parts);
            check(Same(consumer.Configs.Config.Rush.Points("bigmap"), pack.RushPoints["bigmap"])
                && consumer.Configs.Config.Rush.Points(mall).Count == 0, "Addon applies points and explicit empty map: " + parts);
            check(Same(WithoutPoints(before), WithoutPoints(consumer.Configs.ToJson())), "Addon preserves other config: " + parts);
            var again = open("rush-addon-" + parts);
            check(Same(again.Configs.Config.Rush.Points("bigmap"), pack.RushPoints["bigmap"]), "Addon points survive restart: " + parts);
        }
    }

    private static bool Same(object? a, object? b) => JsonElement.DeepEquals(JsonSerializer.SerializeToElement(a), JsonSerializer.SerializeToElement(b));
    private static JsonNode WithoutPoints(string config)
    {
        var node = JsonNode.Parse(config)!;
        node["rush"]!.AsObject().Remove("maps");
        return node;
    }
}
