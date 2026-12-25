using System.IO.Compression;
using System.Text.Json;
using Orbit.Server.Config;
using Orbit.Server.Presets;
using Orbit.Server.Zones;
using Orbit.Settings;

static class DoorCaptureChecks
{
    public static void Run(
        Func<string, (ConfigService Configs, ZoneStoreService Zones, EditHistoryService History, PresetService Presets)> open,
        Action<bool, string> check, Action<Action, string> reject)
    {
        var test = open("door-capture");
        var before = test.Presets.ConfigForGame();
        var zones = test.Presets.ZonesForGame();
        var count = test.Configs.Config.Rush.Points("bigmap").Count;
        MarkedDoorCapture Capture(string door = "ref-test-door", string map = "bigmap") => new()
        {
            ExpectedPresetId = test.Presets.DoorCaptureContext().PresetId, DoorId = door, MapId = map,
            X = 13, Y = 9.5f, Z = 24, LootX = 15, LootY = 9.6f, LootZ = 26, Radius = 6, PlacementConfirmed = true,
        };
        var reply = test.Presets.CaptureMarkedDoor(Capture());
        check(reply.Success && reply.Created && !reply.NeedsReview && reply.PresetId.StartsWith("local:"), "Capture forks protected Default and saves automatically");
        check(!test.Presets.ReadOnly && test.Presets.ActiveId == reply.PresetId, "Captured point belongs to active personal preset");
        check(test.Configs.Config.Rush.Points("bigmap").Count == count + 1, "Default map points retained during capture");
        var point = test.Configs.Config.Rush.Points("bigmap").Single(p => p.Id == reply.PointId);
        check(point.Kind == "Marked" && point.Enabled && point.DoorId == "ref-test-door" && point.Y == 9.5f
            && point.LootX == 15 && point.LootY == 9.6f && point.Radius == 6, "Door ID and both measured positions persisted");
        check(test.Presets.ZonesForGame() == zones && test.Configs.GetPendingChanges().Count == 0, "Capture preserves zone settings and has no unsaved point");
        var saved = test.Presets.ConfigForGame();
        var again = test.Presets.CaptureMarkedDoor(Capture());
        check(!again.Created && again.Success && again.PointId == reply.PointId && test.Presets.ConfigForGame() == saved, "Retry is idempotent and preserves tuned point");
        var reloaded = open("door-capture");
        check(reloaded.Presets.ActiveId == reply.PresetId && reloaded.Presets.ConfigForGame() == saved, "Capture survives server restart");
        test.Presets.Switch("default");
        check(test.Presets.ConfigForGame() == before, "Protected Default is unchanged");
        test.Presets.Switch(reply.PresetId);
        var uncertain = Capture("unmapped-room"); uncertain.PlacementConfirmed = false;
        var draft = test.Presets.CaptureMarkedDoor(uncertain);
        check(draft.Created && draft.NeedsReview && !test.Configs.Config.Rush.Points("bigmap").Single(p => p.Id == draft.PointId).Enabled,
            "Unconfirmed room geometry is saved disabled for review");
#if SPT5
        const string originalMap = "bigmap", targetMap = "Interchange";
#else
        const string originalMap = "Interchange", targetMap = "Interchange@rework";
#endif
        var baseMap = JsonSerializer.Serialize(test.Configs.Config.Rush.Points(originalMap));
        var variant = test.Presets.CaptureMarkedDoor(Capture("variant-door", targetMap.ToUpperInvariant()));
        check(variant.Created && test.Configs.Config.Rush.Points(targetMap).Any(p => p.DoorId == "variant-door")
            && JsonSerializer.Serialize(test.Configs.Config.Rush.Points(originalMap)) == baseMap, "Map entries remain separate with canonical case");
        var exported = test.Presets.Export("Captured rooms", PresetParts.ZonesOnly);
        using (var zip = new ZipArchive(new MemoryStream(exported.Bytes)))
        using (var reader = new StreamReader(zip.Entries.Single().Open()))
        {
            var pack = JsonSerializer.Deserialize<ZonePackModel>(reader.ReadToEnd())!;
            check(pack.RushPoints!["bigmap"].Any(p => p.Id == reply.PointId && p.DoorId == "ref-test-door"), "Zones-only addon export contains captured rooms");
        }
        var wrongPreset = Capture("wrong-preset"); wrongPreset.ExpectedPresetId = "default";
        var good = test.Presets.ConfigForGame();
        reject(() => test.Presets.CaptureMarkedDoor(wrongPreset), "Capture must reject a changed active preset");
        test.Configs.Config.Loot.DetectDistance = 123;
        reject(() => test.Presets.CaptureMarkedDoor(Capture("pending-config")), "Unsaved web edits must block capture");
        check(test.Configs.Config.Loot.DetectDistance == 123 && test.Presets.ConfigForGame() == good, "Rejected capture neither saves nor discards unrelated edits");
        test.Presets.Save();
        test.Zones.GetWorking("bigmap").CustomZones.Add(new() { Name = "Pending zone", BotTypes = ["PMC"] });
        reject(() => test.Presets.CaptureMarkedDoor(Capture("pending-zone")), "Unsaved zone edits must block capture");
        test.Presets.Save();
        foreach (var mutate in new Action<MarkedDoorCapture>[]
        {
            c => c.DoorId = "", c => c.DoorId = "door\ninvalid", c => c.DoorId = new string('x', 201),
            c => c.MapId = "../bad", c => c.X = float.NaN, c => c.LootY = float.PositiveInfinity,
            c => c.LootY = 100, c => c.LootZ = 9999, c => c.Radius = 0,
            c => { c.MapId = "TarkovStreets"; c.DoorId = "door_City_SW_01_B_Chekannaya_13_indoor_00000"; },
        })
        {
            var invalid = Capture(); mutate(invalid);
            var baseline = test.Presets.ConfigForGame();
            reject(() => test.Presets.CaptureMarkedDoor(invalid), "Invalid capture must be rejected");
            check(test.Presets.ConfigForGame() == baseline, "Invalid capture leaves saved snapshot unchanged");
        }
        // Simulate a failed atomic replacement without touching any live install.
        var file = Path.Combine(test.Configs.ModDirectory, "presets", "library.json");
        File.Move(file, file + ".backup"); Directory.CreateDirectory(file);
        var prior = test.Presets.ConfigForGame();
        try
        {
            reject(() => test.Presets.CaptureMarkedDoor(Capture("disk-failure")), "Persistence failure must not report success");
            check(test.Presets.ConfigForGame() == prior && !test.Configs.Config.Rush.Points("bigmap").Any(p => p.DoorId == "disk-failure"),
                "Persistence failure keeps working and saved state unchanged");
        }
        finally { Directory.Delete(file); File.Move(file + ".backup", file); }

        var addon = open("door-capture-addon");
        const string addonJson = "{\"loot\":{\"detect_distance\":111},\"rush\":{\"maps\":{\"bigmap\":[]}}}";
        File.WriteAllText(Path.Combine(addon.Presets.AddonDirectory, "rooms.json"), addonJson);
        addon.Presets.RefreshAddons(true);
        addon.Presets.Switch(addon.Presets.Choices.Single(c => c.Id.StartsWith("addon:")).Id);
        var addonId = addon.Presets.ActiveId;
        var addonCapture = Capture(); addonCapture.ExpectedPresetId = addonId;
        var addonReply = addon.Presets.CaptureMarkedDoor(addonCapture);
        check(addonReply.Created && !addon.Presets.ReadOnly && addon.Configs.Config.Loot.DetectDistance == 111, "Protected addon becomes an editable copy retaining its settings");
        addon.Presets.Switch(addonId);
        check(!addon.Configs.Config.Rush.Points("bigmap").Any(p => p.DoorId == "ref-test-door"), "Addon source is unchanged by capture");
        check(File.ReadAllText(Path.Combine(addon.Presets.AddonDirectory, "rooms.json")) == addonJson, "Author addon file remains byte-identical");

        var concurrent = Capture("concurrent-door");
        var results = new System.Collections.Concurrent.ConcurrentBag<MarkedDoorCaptureReply>();
        Parallel.For(0, 8, _ => results.Add(test.Presets.CaptureMarkedDoor(concurrent)));
        check(results.Count(r => r.Created) == 1 && results.All(r => r.Success), "Concurrent retries create exactly one point");
        check(test.Configs.Config.Rush.Points("bigmap").Count(p => p.DoorId == "concurrent-door") == 1, "Concurrent retries preserve unique door points");
    }
}
