using System.Text.Json;
using System.Text.Json.Nodes;
using Orbit.Server.Config;
using Orbit.Server.Presets;
using Orbit.Server.Zones;

static class ReviewChecks
{
    public static void Run(Func<string, (ConfigService Configs, ZoneStoreService Zones, EditHistoryService History, PresetService Presets)> open,
        Action<bool, string> check, Action<Action, string> reject)
    {
        static bool Same(object a, object b) => JsonNode.DeepEquals(JsonSerializer.SerializeToNode(a), JsonSerializer.SerializeToNode(b));
        static PresetReviewField Field(PresetSelectionReview r, string key) => r.Fields().Single(f => f.Key == key);
        var test = open("review");
        var files = Directory.GetFiles(test.Configs.ModDirectory, "*", SearchOption.AllDirectories).ToDictionary(f => f, File.ReadAllText);
        var defaults = test.Presets.ReviewSelection("default", PresetParts.ConfigAndZones);
        check(defaults.Fields().All(f => !f.Changed), "Default review has no differences");
        var defaultSummary = new PresetReviewSummary(defaults.Fields());
        var defaultSnapshot = defaults.Snapshot();
        check(defaultSummary.SettingChanges == 0 && defaultSummary.EntryChanges == 0, "Default summary is unchanged");
        check(defaultSummary.Maps.Sum(m => m.CurrentZones) == defaultSnapshot.Maps.Values.Sum(m => m.BuiltinZones.Count + m.CustomZones.Count), "Empty zone arrays do not inflate map counts");
        check(defaultSummary.Maps.Sum(m => m.CurrentRushPoints) == defaultSnapshot.Config.GetProperty("rush").GetProperty("maps").EnumerateObject().Sum(m => m.Value.GetArrayLength()), "Empty rush arrays do not count as points");
        defaults.Set(Field(defaults, "Config/loot/detect_distance"), JsonValue.Create(91));
        check(defaults.Modified && defaults.CreatesCopy && test.Configs.Config.Loot.DetectDistance == 80, "Draft edit is detached");
        check(files.All(f => File.ReadAllText(f.Key) == f.Value) && test.Presets.Choices.Count == 1, "Opening and editing a review writes no files or preset");
        defaults.RestoreDefault(Field(defaults, "Config/loot/detect_distance"));
        check(!defaults.Modified, "Restoring default also undoes the tweak");

        // Reordering named points must not produce hundreds of false differences.
        var ordered = defaults.Snapshot();
        var cfg = JsonNode.Parse(ordered.Config.GetRawText())!;
        var rushMap = cfg["rush"]!["maps"]!.AsObject().First(p => p.Value is JsonArray a && a.Count > 1);
        var points = rushMap.Value!.AsArray();
        var reversed = new JsonArray(points.Reverse().Select(n => n!.DeepClone()).ToArray());
        cfg["rush"]!["maps"]![rushMap.Key] = reversed;
        test.Configs.ImportJson(cfg.ToJsonString()); test.Presets.Save();
        var reordered = test.Presets.ReviewSelection(test.Presets.ActiveId, PresetParts.ConfigAndZones);
        check(!reordered.Fields().Any(f => f.Changed), "Rush comparison matches point identity, not array position");
        test.Presets.Switch("default");

        var addonPath = Path.Combine(test.Presets.AddonDirectory, "review.json");
        File.WriteAllText(addonPath, """{"Format":"orbit-preset/1","Name":"Review addon","Config":{"loot":{"detect_distance":140}}} """);
        test.Presets.RefreshAddons(true);
        var id = test.Presets.Choices.Single(p => p.Source != null).Id;
        test.Configs.Config.General.SquadRally = false;
        var addon = test.Presets.ReviewSelection(id, PresetParts.ConfigAndZones);
        check(addon.Fields().Any(f => f.Key == "Config/loot/detect_distance" && f.DefaultText == "80" && f.Text == "140"), "Addon comparison uses factory defaults");
        check(addon.Fields().Any(f => f.Key == "Config/general/squad_rally" && f.Changed), "Review includes inherited unsaved settings");
        check(test.Presets.ActiveId == "default" && test.Configs.Config.General.SquadRally == false, "Review does not fork a protected active preset");
        test.Presets.ApplyReview(addon);
        check(test.Presets.ActiveId == id && test.Presets.ReadOnly, "Untweaked full addon stays linked");
        check(test.Presets.Choices.Any(p => p.Name.StartsWith("Custom")), "Outgoing protected edits are preserved");
        check(test.Configs.Config.Loot.DetectDistance == 140 && !test.Configs.Config.General.SquadRally, "Reviewed target exactly applied");

        var edited = test.Presets.ReviewSelection(id, PresetParts.ConfigAndZones);
        edited.Set(Field(edited, "Config/loot/detect_distance"), JsonValue.Create(100));
        test.Presets.ApplyReview(edited);
        check(!test.Presets.ReadOnly && test.Configs.Config.Loot.DetectDistance == 100, "Tweaked addon creates Custom");
        check(File.ReadAllText(addonPath).Contains("140"), "Addon source unchanged");
        var again = open("review");
        check(again.Configs.Config.Loot.DetectDistance == 100 && again.Presets.ActiveId == test.Presets.ActiveId, "Review apply persists across restart");

        var invalid = test.Presets.ReviewSelection("default", PresetParts.ConfigAndZones);
        invalid.Set(Field(invalid, "Config/rush/average/chance"), JsonValue.Create(5));
        var before = test.Configs.ToJson(); var active = test.Presets.ActiveId;
        reject(() => test.Presets.ApplyReview(invalid), "Invalid chance accepted");
        check(test.Configs.ToJson() == before && test.Presets.ActiveId == active, "Invalid apply has no side effects");
        var stale = test.Presets.ReviewSelection("default", PresetParts.ConfigAndZones);
        test.Configs.Config.Loot.DetectDistance = 111;
        reject(() => test.Presets.ApplyReview(stale), "Stale working config accepted");
        test.Configs.Config.Loot.DetectDistance = 100;
        var changedAddon = test.Presets.ReviewSelection(id, PresetParts.ConfigAndZones);
        File.WriteAllText(addonPath, File.ReadAllText(addonPath).Replace("140", "145"));
        reject(() => test.Presets.ApplyReview(changedAddon), "Changed addon accepted without review");
        var removedAddon = test.Presets.ReviewSelection(id, PresetParts.ConfigAndZones);
        File.Delete(addonPath);
        reject(() => test.Presets.ApplyReview(removedAddon), "Deleted addon accepted without review");

        test.Configs.Config.Rush.Maps["bigmap"] = [new() { Id = "review-point", Kind = "Custom", Name = "My point", X = 12, Z = 20 }];
        test.Zones.GetWorking("bigmap").CustomZones.Add(new() { Name = "My zone" });
        var configOnly = test.Presets.ReviewSelection("default", PresetParts.ConfigOnly);
        var retained = configOnly.Snapshot();
        check(retained.Config.GetProperty("rush").GetProperty("maps").GetProperty("bigmap")[0].GetProperty("id").GetString() == "review-point"
            && retained.Maps["bigmap"].CustomZones.Any(z => z.Name == "My zone"), "Config-only preserves unsaved zones and rush points");
        var zoneField = configOnly.Fields().Single(f => f.Key.StartsWith("Maps/bigmap/CustomZones/") && f.Label == "Name" && f.Text == "My zone");
        configOnly.Set(zoneField, JsonValue.Create("Tweaked zone"));
        var pointField = configOnly.Fields().Single(f => f.Key == "Config/rush/maps/bigmap/0/x");
        configOnly.Set(pointField, JsonValue.Create(33));
        test.Presets.ApplyReview(configOnly);
        check(test.Configs.Config.Loot.DetectDistance == 80 && test.Configs.Config.Rush.Maps["bigmap"][0].X == 33
            && test.Zones.GetWorking("bigmap").CustomZones.Any(z => z.Name == "Tweaked zone"), "Zone and point tweaks survive partial selection");
        test.Configs.Config.Loot.DetectDistance = 120;
        var zonesOnly = test.Presets.ReviewSelection("default", PresetParts.ZonesOnly);
        check(zonesOnly.Snapshot().Config.GetProperty("loot").GetProperty("detect_distance").GetDouble() == 120, "Zones-only retains behavior edits");
        check(Same(zonesOnly.Snapshot().Maps, test.Zones.DefaultSnapshot()), "Zones-only restores factory zones");
        test.Presets.ApplyReview(zonesOnly);
        check(test.Configs.Config.Loot.DetectDistance == 120 && !test.Presets.ReadOnly, "Zones-only apply creates a personal copy");

        var removals = test.Presets.ReviewSelection(test.Presets.ActiveId, PresetParts.ConfigAndZones);
        var editedDoc = JsonNode.Parse(removals.Snapshot().Config.GetRawText())!;
        editedDoc["rush"]!["maps"]![rushMap.Key] = new JsonArray();
        test.Configs.ImportJson(editedDoc.ToJsonString()); test.Presets.Save();
        removals = test.Presets.ReviewSelection(test.Presets.ActiveId, PresetParts.ConfigAndZones);
        var removed = removals.Fields().First(f => f.Group.StartsWith("Rush points /") && !f.Exists);
        check(removals.Fields().Select(f => f.Key).Distinct().Count() == removals.Fields().Count, "Removed points retain unique row identities");
        var removalSummary = new PresetReviewSummary(removals.Fields());
        check(removalSummary.Maps.Single(m => m.Id == rushMap.Key).Removed == points.Count, "Removed points stay separate summary entries even with the same insertion index");
        removals.RestoreDefault(removed);
        check(new PresetReviewSummary(removals.Fields()).Maps.Single(m => m.Id == rushMap.Key).Removed == points.Count - 1, "Restoring a point updates the summary");
        check(removals.Fields().Count(f => !f.Exists) < test.Presets.ReviewSelection(test.Presets.ActiveId, PresetParts.ConfigAndZones).Fields().Count(f => !f.Exists), "Removed point can be restored from Default");
        var pending = test.Configs.ToJson();
        var failure = test.Presets.ReviewSelection("default", PresetParts.ConfigAndZones);
        var libraryPath = Path.Combine(test.Configs.ModDirectory, "presets", "library.json");
        using (var held = new FileStream(libraryPath, FileMode.Open, FileAccess.Read, FileShare.None))
            reject(() => test.Presets.ApplyReview(failure), "Locked library apply succeeded");
        check(test.Configs.ToJson() == pending, "Failed disk write leaves working state unchanged");

        var inherited = open("review-overrides");
        inherited.Configs.Config.MapOverrides["bigmap"] = new() { WakeDistance = 120 };
        inherited.Presets.Save();
        var inheritedReview = inherited.Presets.ReviewSelection(inherited.Presets.ActiveId, PresetParts.ConfigAndZones);
        check(inheritedReview.Fields().Count(f => f.Changed && f.Group == "Map overrides") == 1, "Inherited null map fields do not inflate differences");
        var nullable = Field(inheritedReview, "Config/map_overrides/bigmap/wake_distance");
        inheritedReview.Set(nullable, null);
        check(inheritedReview.Fields().All(f => !f.Changed), "Clearing a map override returns to inherited default");
        inherited.Presets.ApplyReview(inheritedReview);
        check(inherited.Configs.Config.MapOverrides["bigmap"].WakeDistance == null, "Nullable tweak persists as inheritance");

        var large = open("review-summary-large");
        large.Configs.Config.Rush.Maps["bigmap"] = Enumerable.Range(0, 250).Select(i => new Orbit.Settings.RushPoint
        { Id = "large-" + i, Name = "Camp " + i, Kind = "Custom", CustomMode = "Camp", X = i, Z = i * 2 }).ToList();
        large.Configs.Config.Loot.DetectDistance = 120;
        large.Presets.Save();
        var largeReview = large.Presets.ReviewSelection(large.Presets.ActiveId, PresetParts.ConfigAndZones);
        var largeSummary = new PresetReviewSummary(largeReview.Fields());
        var largeMap = largeSummary.Maps.Single(m => m.Id == "bigmap");
        check(largeReview.Fields().Count(f => f.Changed) > 2000 && largeMap.Added == 250, "Thousands of point properties collapse into 250 added entries");
        check(largeSummary.SettingChanges == 1 && largeSummary.MapChanges == 1, "Rush points stay out of behavior settings and count as one changed map");
        check(largeMap.Entries.Where(e => e.Status == "Added").All(e => e.Name.StartsWith("Camp ") && e.Description.Contains("Camp")), "Point labels and camp mode stay readable");
        var largeX = Field(largeReview, "Config/rush/maps/bigmap/0/x");
        largeReview.Set(largeX, JsonValue.Create(37));
        check(new PresetReviewSummary(largeReview.Fields()).Maps.Single(m => m.Id == "bigmap").Added == 250, "Editing a coordinate does not add an extra summary entry");
        check(large.Configs.Config.Rush.Maps["bigmap"][0].X == 0, "Summary edits remain detached until Apply");
    }
}
