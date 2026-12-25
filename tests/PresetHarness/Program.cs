using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Nodes;
using Orbit.Server.Config;
using Orbit.Server.Presets;
using Orbit.Server.Zones;
using SPTarkov.Common.Models.Logging;

var checks = 0;
void Check(bool ok, string message)
{
    if (!ok) throw new Exception(message);
    checks++;
}
void Reject(Action action, string message)
{
    try { action(); } catch { checks++; return; }
    throw new Exception(message);
}
static bool Equal(string a, string b) => JsonElement.DeepEquals(JsonSerializer.Deserialize<JsonElement>(a), JsonSerializer.Deserialize<JsonElement>(b));
static float LootDistance(string json) => JsonNode.Parse(json)!["loot"]!["detect_distance"]!.GetValue<float>();
var root = Path.Combine(Path.GetTempPath(), "orbit-preset-tests-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(root);
Raid267Checks.Run(Open,Check,Reject);
try
{
    ReviewChecks.Run(Open, Check, Reject);
    MapPreviewChecks.Run(Check);
    RushPackChecks.Run(Open, Check, Reject);
    DoorCaptureChecks.Run(Open, Check, Reject);
    TravelChecks.Run(Open, Check, Reject);
    SquadLootWaitChecks.Run(Open, Check, Reject);
    SniperChecks.Run(Open, Check, Reject);
    var clean = Open("clean");
    Check(clean.Presets.Error == null && clean.Presets.ActiveId == "default" && clean.Presets.Choices.Count == 1, "Fresh installation selects Default");
    Check(Directory.Exists(clean.Presets.AddonDirectory), "Addon directory created automatically");
    Check(Equal(clean.Presets.ConfigForGame(), ConfigService.DefaultJson), "Default config matches shipped config");
    var shippedZones = clean.Presets.ZonesForGame();
    clean.Zones.GetWorking("RezervBase");
    Check(!clean.Presets.TrackEdits(), "Opening a map is not an edit");
    clean.Configs.Config.Loot.DetectDistance = 130;
    Check(LootDistance(clean.Presets.ConfigForGame()) == 80, "Unsaved config cannot leak into game endpoint");
    Check(clean.Presets.TrackEdits() && clean.Presets.ActiveName == "Custom" && !clean.Presets.ReadOnly, "First edit creates personal Custom");
    var customId = clean.Presets.ActiveId;
    Check(clean.Configs.GetPendingChanges().Count == 1, "Auto fork leaves edit pending");
    Check(!clean.Presets.TrackEdits() && clean.Presets.Choices.Count == 2, "Repeated polling creates only one Custom");
    clean.Zones.GetWorking("RezervBase").CustomZones.Add(new() { Name = "Bunker PMC", FloorId = "bunkers", BotTypes = ["PMC"] });
    Check(Equal(clean.Presets.ZonesForGame(), shippedZones), "Unsaved zones cannot leak into game endpoint");
    clean.Presets.Save();
    Check(LootDistance(clean.Presets.ConfigForGame()) == 130 && clean.Presets.ZonesForGame().Contains("Bunker PMC"), "Save applies config and zones together");
    Check(clean.Configs.GetPendingChanges().Count == 0 && clean.Zones.GetPendingMaps().Count == 0, "Save clears both pending baselines");
    clean.History.Track(); clean.Configs.Config.Loot.DetectDistance = 145; clean.History.Track();
    clean.Presets.Switch("default");
    Check(Equal(clean.Presets.ConfigForGame(), ConfigService.DefaultJson) && Equal(clean.Presets.ZonesForGame(), shippedZones), "Default is unchanged by edits to Custom");
    Check(!clean.History.CanUndo && !clean.History.CanRedo, "Switch clears undo history across presets");
    clean.Presets.Switch(customId);
    Check(LootDistance(clean.Presets.ConfigForGame()) == 145 && clean.Presets.ZonesForGame().Contains("Bunker PMC"), "Switch saved outgoing edits");
    clean.Presets.Duplicate("Quiet raids");
    var quietId = clean.Presets.ActiveId;
    clean.Configs.Config.General.SquadRally = false;
    clean.Presets.Save();
    clean.Presets.Switch(customId);
    Check(clean.Configs.Config.General.SquadRally, "Editing a duplicate leaves source preset intact");
    clean.Presets.Rename("Original tuning");
    Check(clean.Presets.ActiveName == "Original tuning", "Rename preserves active identity");
    Reject(() => clean.Presets.Rename("default"), "Reserved name accepted");
    Reject(() => clean.Presets.Duplicate("Quiet raids"), "Duplicate name accepted");
    Reject(() => clean.Presets.Delete(customId), "Active preset deletion accepted");
    Reject(() => clean.Presets.Delete("default"), "Default deletion accepted");
    clean.Presets.Delete(quietId);
    Check(clean.Presets.Choices.All(p => p.Id != quietId), "Inactive personal preset deleted");
    var reopened = Open("clean");
    Check(reopened.Presets.ActiveId == customId && reopened.Presets.ActiveName == "Original tuning" && reopened.Presets.ZonesForGame().Contains("Bunker PMC"), "Selection and content survive restart");

    clean.Presets.Switch("default");
    clean.Zones.GetWorking("RezervBase").CustomZones.Add(new() { Name = "Zone only" });
    Check(clean.Presets.TrackEdits() && clean.Presets.ActiveName == "Custom", "Zone-only edit forks Default");
    clean.Zones.DiscardAllPending();
    Check(!clean.Presets.ZonesForGame().Contains("Zone only") && clean.Zones.GetPendingMaps().Count == 0, "Discard removes pending zone edit");
    clean.Zones.GetWorking("RezervBase").CustomZones.Add(new() { Name = "Reset test" });
    clean.Presets.Save();
    clean.Zones.ResetWorkingToDefault("RezervBase");
    Check(clean.Presets.ZonesForGame().Contains("Reset test") && clean.Zones.GetPendingMaps().Contains("RezervBase"), "Reset map is unsaved until Save");
    clean.Zones.DiscardAllPending();
    Check(clean.Zones.GetWorking("RezervBase").CustomZones.Any(z => z.Name == "Reset test"), "Discard restores zone reset");

    var rush = Open("rush22");
    rush.Configs.Config.Rush.Aggressive.Chance = .73f;
    rush.Configs.Config.Rush.Maps["bigmap"] = new() { new() { Id="custom-1", Name="Test custom", Kind="Custom", X=10, Y=3, Z=20, SearchSeconds=48 } };
    rush.Configs.Config.Rush.Maps["Interchange@rework"] = new();
    rush.Presets.Save();
    var rushAgain = Open("rush22");
    Check(rushAgain.Configs.Config.Rush.Aggressive.Chance == .73f, "Rush personality survives save/restart");
    Check(rushAgain.Configs.Config.Rush.Points("bigmap").Count == 1 && rushAgain.Configs.Config.Rush.Points("bigmap")[0].Y == 3, "Authored rush catalogue replaces native points and retains height");
    Check(rushAgain.Configs.Config.Rush.Points("Interchange@rework").Count == 0, "Empty variant remains explicitly disabled");
    var rushExport = AddonDiscovery.Parse(LegacyExport(rush.Presets), "rush.json", rush.Zones);
    Check(rushExport.Config!.Value.GetProperty("rush").GetProperty("maps").GetProperty("bigmap")[0].GetProperty("name").GetString() == "Test custom", "Rush points survive addon export");
    var legacyRush = ConfigService.NormalizeJson("{\"config_version\":2}");
    Check(JsonNode.Parse(legacyRush)!["rush"]!["enabled"]!.GetValue<bool>(), "Legacy configs receive rush defaults");
    foreach(var bad in new[]{"{\"chance\":2}","{\"chance\":-1}"})
        Reject(() => ConfigService.NormalizeJson("{\"rush\":{\"average\":"+bad+"}}"), "Rush invalid chance accepted");
    var behavior = Open("behavior22");
    behavior.Configs.Config.Ambush.Average.KillAmbushChance = .4f;
    behavior.Configs.Config.Ambush.Extracts.Enabled = false;
    behavior.Configs.Config.Ambush.Cautious.AirdropDurationMax = 210;
    behavior.Configs.Config.Movement.SprintByType["Goons"] = 0;
    behavior.Configs.Config.Movement.SprintByType["Scav"] = .25f;
    behavior.Configs.Config.MapOverrides["bigmap"] = new() { WakeDistance = 100, SleepDistance = 150, GuardDurationMin = 10, QuestWeightScale = 2 };
    behavior.Presets.Save();
    var behaviorId = behavior.Presets.ActiveId;
    var behaviorJson = behavior.Presets.ConfigForGame();
    Check(behaviorJson.Contains("map_overrides") && behaviorJson.Contains("quest_weight_scale"), "Map tuning reaches game endpoint");
    var behaviorRestart = Open("behavior22");
    Check(behaviorRestart.Configs.Config.Ambush.Average.KillAmbushChance == .4f
        && !behaviorRestart.Configs.Config.Ambush.Extracts.Enabled
        && behaviorRestart.Configs.Config.Ambush.Cautious.AirdropDurationMax == 210, "Ambush settings survive save and restart");
    Check(behaviorRestart.Configs.Config.MapOverrides["bigmap"].WakeDistance == 100 && behaviorRestart.Configs.Config.Movement.For("Goons") == 0, "Map overrides and sprint survive restart");
    var behaviorExport = AddonDiscovery.Parse(LegacyExport(behavior.Presets), "behavior.json", behavior.Zones);
    Check(behaviorExport.Config!.Value.GetProperty("ambush").GetProperty("cautious").GetProperty("airdrop_duration_max").GetSingle() == 210, "ZIP preserves ambush settings");
    Check(behaviorExport.Config!.Value.GetProperty("map_overrides").GetProperty("bigmap").GetProperty("wake_distance").GetSingle() == 100, "ZIP config round-trip preserves map settings");
    behavior.History.Track();
    behavior.Configs.Config.MapOverrides.Remove("bigmap");
    behavior.History.Track();
    Check(behavior.Configs.GetPendingChanges().Any(c => c.Path == "map_overrides.bigmap"), "Removing map override appears as unsaved change");
    behavior.Configs.DiscardChanges();
    Check(behavior.Configs.Config.MapOverrides.ContainsKey("bigmap"), "Discard restores removed override");
    behavior.Presets.Switch("default");
    Check(behavior.Configs.Config.Ambush.Extracts.Enabled && behavior.Configs.Config.Ambush.Average.KillAmbushChance == .30f, "Default preset restores ambush settings");
    Check(behavior.Configs.Config.MapOverrides.Count == 0 && behavior.Configs.Config.Movement.For("Goons") == .5f, "Default preset clears overrides and restores sprint");
    behavior.Presets.Switch(behaviorId);
    Check(behavior.Configs.Config.MapOverrides["bigmap"].WakeDistance == 100, "Switching back restores map values");
    var oldBehavior = ConfigService.NormalizeJson("{\"config_version\":2}");
    Check(JsonNode.Parse(oldBehavior)!["ambush"]!["average"]!["kill_ambush_chance"]!.GetValue<float>() == .30f, "Old config receives ambush defaults");
    var ambushPartial = ConfigService.NormalizeJson("{\"ambush\":{\"average\":{\"extract_main_chance\":0},\"enabled\":false}}");
    Check(!JsonNode.Parse(ambushPartial)!["ambush"]!["enabled"]!.GetValue<bool>() && JsonNode.Parse(ambushPartial)!["ambush"]!["average"]!["extract_main_chance"]!.GetValue<float>() == 0, "Disabled and explicit zero settings are preserved");
    foreach (var badAmbush in new[] { "null", "{\"hotspots\":null}", "{\"average\":{\"kill_ambush_chance\":2}}", "{\"extracts\":{\"distance_max\":1}}", "{\"cautious\":null}" })
        Reject(() => ConfigService.NormalizeJson("{\"ambush\":" + badAmbush + "}"), "Invalid ambush config accepted");
    Check(JsonNode.Parse(oldBehavior)!["map_overrides"]!.AsObject().Count == 0, "Old config gets empty overrides");
    Check(JsonNode.Parse(oldBehavior)!["movement"]!["sprint_by_type"]!["Scav"]!.GetValue<float>() == 0, "Old config preserves walking scavs");
    var resetOverlay = AddonDiscovery.OverlayConfig(behaviorJson, JsonSerializer.Deserialize<JsonElement>("{\"map_overrides\":{}}"));
    Check(JsonNode.Parse(resetOverlay)!["map_overrides"]!.AsObject().Count == 0, "Explicit empty override collection clears previous preset maps");
    var inherited = ConfigService.NormalizeJson("{\"map_overrides\":{\"Woods\":{\"wake_distance\":null}}}");
    Check(JsonNode.Parse(inherited)!["map_overrides"]!["Woods"]!["wake_distance"] == null, "Null map value round-trips as inheritance");
    foreach (var bad in new[] {
        "{\"map_overrides\":null}", "{\"map_overrides\":{\"Unknown\":{}}}", "{\"map_overrides\":{\"Woods\":null}}",
        "{\"map_overrides\":{\"Woods\":{\"wake_distance\":500}}}",
        "{\"map_overrides\":{\"Woods\":{\"guard_duration_min\":999}}}",
        "{\"map_overrides\":{\"Woods\":{\"quest_weight_scale\":-1}}}",
        "{\"map_overrides\":{\"Interchange\":{\"wake_distance\":120},\"Interchange@rework\":{\"sleep_distance\":100}}}",
        "{\"movement\":{\"sprint_by_type\":{\"Goons\":1.1}}}", "{\"movement\":null}", "{\"movement\":{\"sprint_by_type\":null}}"
    }) Reject(() => ConfigService.NormalizeJson(bad), "Invalid behavior tuning accepted: " + bad);
    behavior.Configs.Config.MapOverrides["Woods"] = new() { WakeDistance = float.NaN };
    Reject(() => behavior.Presets.Save(), "Non-finite setting accepted");

    var legacyRoot = Path.Combine(root, "legacy");
    Directory.CreateDirectory(Path.Combine(legacyRoot, "zones"));
    var legacyConfig = """{"config_version":2,"loot":{"detect_distance":92},"general":{"squad_rally":false}}""";
    var legacyZones = """{"BuiltinZones":{"ZoneSubCommand":{"Radius":{"Min":45,"Max":99},"Force":{"Min":2,"Max":3},"FloorId":"base"}},"CustomZones":[{"Name":"2.0 custom","Position":{"x":3,"y":5}}]}""";
    File.WriteAllText(Path.Combine(legacyRoot, "config.json"), legacyConfig);
    File.WriteAllText(Path.Combine(legacyRoot, "zones", "RezervBase.json"), legacyZones);
    var legacy = Open("legacy");
    Check(legacy.Presets.Error == null && legacy.Presets.ActiveName == "Custom", "2.0 tuning migrated to Custom");
    Check(LootDistance(legacy.Presets.ConfigForGame()) == 92 && !legacy.Configs.Config.General.SquadRally && legacy.Configs.Config.GhostMode.NativeGhostMovement, "Migration retains old settings and fills new defaults");
    Check(legacy.Zones.GetWorking("RezervBase").BuiltinZones["ZoneSubCommand"].FloorId == "bunkers", "Migration refreshes built-in floors");
    Check(legacy.Zones.GetWorking("RezervBase").CustomZones[0].FloorId == null && legacy.Zones.GetWorking("RezervBase").CustomZones[0].Position.X == 3, "Migration preserves legacy custom scope and position");
    var backup = Path.Combine(legacyRoot, "presets", "legacy-2.0");
    Check(File.ReadAllText(Path.Combine(backup, "config.json")) == legacyConfig && File.ReadAllText(Path.Combine(backup, "zones", "RezervBase.json")) == legacyZones, "Migration keeps exact original files");
    var legacyCount = legacy.Presets.Choices.Count;
    var legacyAgain = Open("legacy");
    Check(legacyAgain.Presets.Choices.Count == legacyCount && File.ReadAllText(Path.Combine(backup, "config.json")) == legacyConfig, "Migration is idempotent");
    var defaultRoot = Path.Combine(root, "old-default");
    Directory.CreateDirectory(Path.Combine(defaultRoot, "zones"));
    var oldDefault = JsonNode.Parse(ConfigService.DefaultJson)!;
    oldDefault["ai_limiter"]!.AsObject().Remove("native_ghost_movement");
    oldDefault["ai_limiter"]!.AsObject().Remove("wake_for_spectators");
    oldDefault["ai_limiter"]!.AsObject().Remove("allow_ghost_by_type");
    oldDefault["ai_limiter"]!.AsObject().Remove("ghost_awake_behavior");
    File.WriteAllText(Path.Combine(defaultRoot, "config.json"), oldDefault.ToJsonString());
    var oldDefaultMap = JsonSerializer.SerializeToNode(clean.Zones.DefaultSnapshot()["RezervBase"])!;
    oldDefaultMap.AsObject().Remove("SchemaVersion");
    foreach (var zone in oldDefaultMap["BuiltinZones"]!.AsObject()) zone.Value!.AsObject().Remove("FloorId");
    File.WriteAllText(Path.Combine(defaultRoot, "zones", "RezervBase.json"), oldDefaultMap.ToJsonString());
    var oldDefaults = Open("old-default");
    Check(oldDefaults.Presets.ActiveId == "default" && oldDefaults.Presets.Choices.Count == 1, "Untouched old defaults do not create a spurious Custom");
    Check(oldDefaults.Configs.Config.GhostMode.GhostAwakeBehavior == "sleep_awake", "Old config inherits preferred Ghost sleep mode");
    Check(oldDefaults.Configs.Config.GhostMode.WakeForSpectators, "Old config inherits spectator wake default");
    var permissions = oldDefaults.Configs.Config.GhostMode.AllowGhostByType;
    Check(permissions.Count == 18 && permissions.Values.All(allow => allow), "Old presets allow every Ghost type");
    permissions["Goons"] = false;
    permissions["PlayerScav"] = false;
    oldDefaults.Configs.Config.GhostMode.GhostAwakeBehavior = "wake_ghost";
    oldDefaults.Presets.Save();
    var gamePolicy = JsonNode.Parse(Open("old-default").Presets.ConfigForGame())!["ai_limiter"]!;
    Check(!gamePolicy["allow_ghost_by_type"]!["Goons"]!.GetValue<bool>()
        && !gamePolicy["allow_ghost_by_type"]!["PlayerScav"]!.GetValue<bool>()
        && gamePolicy["allow_ghost_by_type"]!["Scav"]!.GetValue<bool>() && gamePolicy["dormant_goons"]!.GetValue<bool>(),
        "Game receives saved permissions independently of sleep distances after restart");
    Check(Open("old-default").Configs.Config.GhostMode.GhostAwakeBehavior == "wake_ghost", "Encounter mode survives preset save and restart");
    oldDefaults.Presets.Switch("default");
    Check(oldDefaults.Configs.Config.GhostMode.AllowGhostByType["Goons"], "Default preset has independent Ghost permissions");
    Check(oldDefaults.Configs.Config.GhostMode.GhostAwakeBehavior == "sleep_awake", "Default preset keeps preferred sleep mode");
    var zonesOnlyRoot = Path.Combine(root, "old-zones");
    Directory.CreateDirectory(Path.Combine(zonesOnlyRoot, "zones"));
    File.WriteAllText(Path.Combine(zonesOnlyRoot, "zones", "RezervBase.json"), legacyZones);
    Check(Open("old-zones").Presets.ActiveName == "Custom", "Zone-only legacy tuning also creates Custom");

    var addons = legacy.Presets.AddonDirectory;
    var globalFile = Path.Combine(addons, "global.json");
    var partialGlobal = """{"loot":{"detect_distance":175}}""";
    File.WriteAllText(globalFile, partialGlobal);
    File.WriteAllText(Path.Combine(addons, "zones.json"), """{"Format":"orbit-zones/1","Name":"Bunkers","Maps":{"RezervBase":{"BuiltinZones":{"ZoneSubCommand":{"FloorId":"base"}},"CustomZones":[{"Name":"Addon zone","FloorId":"bunkers","BotTypes":["PMC"]}]}}}""");
    Directory.CreateDirectory(Path.Combine(addons, "nested"));
    File.WriteAllText(Path.Combine(addons, "nested", "Woods.json"), """{"BuiltinZones":{},"CustomZones":[{"Name":"Woods addon"}]}""");
    File.WriteAllText(Path.Combine(addons, "bad.json"), """{"Format":"orbit-preset/99"}""");
    File.WriteAllText(Path.Combine(addons, "broken.json"), "{");
    File.WriteAllText(Path.Combine(addons, "null.json"), """{"general":null}""");
    legacy.Presets.RefreshAddons(force: true);
    Check(legacy.Presets.Choices.Count(p => p.Source != null) == 3 && legacy.Presets.AddonErrors.Count == 3, "Discovery classifies valid files and isolates malformed addons");
    var globalId = legacy.Presets.Choices.Single(p => p.Name == "global").Id;
    var zoneId = legacy.Presets.Choices.Single(p => p.Name == "Bunkers").Id;
    var beforeAddonZones = legacy.Presets.ZonesForGame();
    legacy.Presets.Switch(globalId);
    Check(LootDistance(legacy.Presets.ConfigForGame()) == 175 && !legacy.Configs.Config.General.SquadRally && Equal(beforeAddonZones, legacy.Presets.ZonesForGame()), "Partial settings addon keeps other settings and all zones");
    legacy.Presets.Switch(zoneId);
    Check(LootDistance(legacy.Presets.ConfigForGame()) == 175 && legacy.Presets.ZonesForGame().Contains("Addon zone"), "Zone-only addon keeps global settings");
    Check(legacy.Zones.GetWorking("RezervBase").BuiltinZones["ZoneSubCommand"].FloorId == "bunkers", "Addon cannot override native built-in floors");
    Check(Equal(JsonNode.Parse(beforeAddonZones)!["Woods"]!.ToJsonString(), JsonNode.Parse(legacy.Presets.ZonesForGame())!["Woods"]!.ToJsonString()), "Unspecified maps preserved");
    var addonRestart = Open("legacy");
    Check(addonRestart.Presets.ActiveId == zoneId && LootDistance(addonRestart.Presets.ConfigForGame()) == 175 && addonRestart.Presets.ZonesForGame().Contains("Addon zone"), "Partial addon snapshot survives restart with inherited settings");
    File.Delete(Path.Combine(addons, "zones.json"));
    legacy.Presets.RefreshAddons(force: true);
    Check(legacy.Presets.ActiveId == zoneId && legacy.Presets.Choices.Any(p => p.Id == zoneId) && legacy.Presets.ZonesForGame().Contains("Addon zone"), "Removing active addon source preserves active snapshot");
    Check(Open("legacy").Presets.ZonesForGame().Contains("Addon zone"), "Missing addon snapshot survives restart");
    legacy.Configs.Config.Loot.DetectDistance = 188;
    Check(legacy.Presets.TrackEdits() && legacy.Presets.ActiveName == "Custom 2", "Editing addon forks a uniquely named personal copy");
    legacy.Presets.Save();
    Check(File.ReadAllText(globalFile) == partialGlobal, "Editing addon never modifies source files");
    var export = LegacyExport(legacy.Presets);
    var parsedExport = AddonDiscovery.Parse(export, "shared.json", legacy.Zones);
    Check(parsedExport.Config.HasValue && parsedExport.Maps.Count == ZoneStoreService.MapIds.Length && parsedExport.Maps["RezervBase"].CustomZones[0].BotTypes![0] == "PMC", "Full preset export round-trips settings, maps, floors and bot types");
    File.WriteAllText(Path.Combine(addons, "shared.json"), export);
    legacy.Presets.RefreshAddons(force: true);
    var sharedId = legacy.Presets.Choices.Single(p => p.Source == "shared.json").Id;
    legacy.Presets.Switch("default"); legacy.Presets.Switch(sharedId);
    Check(LootDistance(legacy.Presets.ConfigForGame()) == 188 && legacy.Presets.ZonesForGame().Contains("Addon zone"), "Combined addon applies settings and maps");

    var updates = Open("updates");
    var updateFile = Path.Combine(updates.Presets.AddonDirectory, "updatable.json");
    static string UpdatePayload(string name, int distance) => JsonSerializer.Serialize(new
    {
        Format = "orbit-preset/1", Name = name,
        Config = new { loot = new { detect_distance = distance } },
        Maps = new Dictionary<string, MapZoneModel> { ["RezervBase"] = new() { CustomZones = [new() { Name = name, FloorId = "bunkers" }] } },
    });
    File.WriteAllText(updateFile, UpdatePayload("Version 1", 160));
    updates.Presets.RefreshAddons(force: true);
    var updateId = updates.Presets.Choices.Single(p => p.Source != null).Id;
    updates.Presets.Switch(updateId);
    var updateOtherMap = JsonNode.Parse(updates.Presets.ZonesForGame())!["Woods"]!.ToJsonString();
    File.WriteAllText(updateFile, UpdatePayload("Version 2", 170));
    updates.Presets.RefreshAddons(force: true);
    Check(updates.Presets.ActiveId == updateId && updates.Presets.ActiveName == "Version 2" && LootDistance(updates.Presets.ConfigForGame()) == 170 && updates.Presets.ZonesForGame().Contains("Version 2"), "Active addon update automatically applies config and maps without switching");
    Check(Equal(updateOtherMap, JsonNode.Parse(updates.Presets.ZonesForGame())!["Woods"]!.ToJsonString()), "Addon update preserves unspecified maps");
    Check(!updates.History.CanUndo && updates.Configs.GetPendingChanges().Count == 0 && updates.Zones.GetPendingMaps().Count == 0, "Addon update rebinds editor baselines and resets old history");
    File.WriteAllText(updateFile, "{");
    updates.Presets.RefreshAddons(force: true);
    Check(LootDistance(updates.Presets.ConfigForGame()) == 170 && updates.Presets.AddonErrors.Count == 1, "Incomplete addon update keeps last valid version");
    File.WriteAllText(updateFile, UpdatePayload("Version 3", 180));
    var restartedUpdate = Open("updates");
    Check(restartedUpdate.Presets.ActiveId == updateId && restartedUpdate.Presets.ActiveName == "Version 3" && LootDistance(restartedUpdate.Presets.ConfigForGame()) == 180, "Server restart loads a newer addon automatically");
    restartedUpdate.Configs.Config.Loot.DetectDistance = 200;
    File.WriteAllText(updateFile, UpdatePayload("Version 4", 190));
    restartedUpdate.Presets.RefreshAddons(force: true);
    Check(restartedUpdate.Presets.ActiveName == "Custom" && restartedUpdate.Configs.Config.Loot.DetectDistance == 200 && LootDistance(restartedUpdate.Presets.ConfigForGame()) == 180, "Addon update cannot discard a concurrent unsaved personal edit");
    restartedUpdate.Presets.Save();
    var editedAddonCopy = restartedUpdate.Presets.ActiveId;
    restartedUpdate.Presets.Switch(updateId);
    Check(LootDistance(restartedUpdate.Presets.ConfigForGame()) == 190 && restartedUpdate.Presets.ZonesForGame().Contains("Version 4"), "Updated addon remains selectable after personal copy protection");
    restartedUpdate.Presets.Switch(editedAddonCopy);
    Check(LootDistance(restartedUpdate.Presets.ConfigForGame()) == 200 && restartedUpdate.Presets.ZonesForGame().Contains("Version 3"), "Personal copy stays independent from addon updates");
    restartedUpdate.Presets.Switch(updateId);
    var updateLibrary = Path.Combine(root, "updates", "presets", "library.json");
    File.Move(updateLibrary, updateLibrary + ".held"); Directory.CreateDirectory(updateLibrary);
    File.WriteAllText(updateFile, UpdatePayload("Version 5", 205));
    restartedUpdate.Presets.RefreshAddons(force: true);
    Check(restartedUpdate.Presets.ActiveId == updateId && LootDistance(restartedUpdate.Presets.ConfigForGame()) == 190 && restartedUpdate.Presets.AddonErrors.Any(e => e.Contains("update could not be saved")), "Failed addon update keeps saved selection and reports the failure");
    Directory.Delete(updateLibrary); File.Move(updateLibrary + ".held", updateLibrary);
    restartedUpdate.Presets.RefreshAddons(force: true);
    Check(LootDistance(restartedUpdate.Presets.ConfigForGame()) == 205 && restartedUpdate.Presets.AddonErrors.Count == 0, "Addon update retries successfully after persistence is restored");
    File.WriteAllText(updateFile, UpdatePayload("Version 6", 215));
    await Task.Delay(5100); // exercise the real scan interval without an editor polling
    Check(LootDistance(restartedUpdate.Presets.ConfigForGame()) == 215 && restartedUpdate.Presets.ActiveName == "Version 6", "Client fetch detects addon updates while the editor is closed");

    var folders = Open("folders");
    folders.Configs.Config.General.SquadRally = false;
    folders.Configs.Config.Loot.DetectDistance = 123;
    folders.Presets.Save();
    var folderPersonalId = folders.Presets.ActiveId;
    var bundleDir = Path.Combine(folders.Presets.AddonDirectory, "Live-like");
    Directory.CreateDirectory(Path.Combine(bundleDir, "maps"));
    var bundleConfig = Path.Combine(bundleDir, "config-1.0.json");
    var bundleZones = Path.Combine(bundleDir, "zones-1.0.json");
    File.WriteAllText(bundleConfig, """{"loot":{"detect_distance":165}}""");
    File.WriteAllText(bundleZones, """{"Format":"orbit-zones/1","Name":"Ignored file label","Maps":{"RezervBase":{"CustomZones":[{"Name":"Bundle bunker","FloorId":"bunkers","BotTypes":["PMC"]}]}}}""");
    File.WriteAllText(Path.Combine(bundleDir, "maps", "Woods.json"), """{"CustomZones":[{"Name":"Nested forest"}]}""");
    File.WriteAllText(Path.Combine(folders.Presets.AddonDirectory, "standalone.json"), partialGlobal);
    folders.Presets.RefreshAddons(force: true);
    Check(folders.Presets.Choices.Count(p => p.Source != null) == 2 && folders.Presets.ActiveId == folderPersonalId,
        "Folder files become one choice alongside root files without changing a personal selection");
    var bundleChoice = folders.Presets.Choices.Single(p => p.Name == "Live-like");
    Check(bundleChoice.Source == "Live-like/" && bundleChoice.Contents == "Settings + 2 map(s)", "Folder name and combined contents describe its single preset");
    folders.Presets.Switch(bundleChoice.Id);
    Check(LootDistance(folders.Presets.ConfigForGame()) == 165 && !folders.Configs.Config.General.SquadRally
        && folders.Presets.ZonesForGame().Contains("Bundle bunker") && folders.Presets.ZonesForGame().Contains("Nested forest"),
        "One selection combines settings, zone packs and nested single-map files while preserving missing settings");
    Check(Open("folders").Presets.ActiveId == bundleChoice.Id, "Folder selection survives restart");
    var patchFile = Path.Combine(bundleDir, "zz-override.json");
    File.WriteAllText(patchFile, """{"loot":{"detect_distance":185},"general":{"squad_rally":true}}""");
    folders.Presets.RefreshAddons(force: true);
    Check(LootDistance(folders.Presets.ConfigForGame()) == 185 && folders.Configs.Config.General.SquadRally,
        "Adding a config fragment updates the folder and later paths override overlapping settings");
    File.WriteAllText(patchFile, "{");
    File.WriteAllText(bundleConfig, """{"loot":{"detect_distance":210}}""");
    folders.Presets.RefreshAddons(force: true);
    Check(LootDistance(folders.Presets.ConfigForGame()) == 185 && folders.Presets.AddonErrors.Count == 1
        && folders.Presets.Choices.Count(p => p.Id == bundleChoice.Id) == 1
        && folders.Presets.Choices.Any(p => p.Source == "standalone.json"),
        "A broken component prevents a partial folder update, retains one saved choice and leaves other addons usable");
    File.Delete(patchFile);
    File.Move(bundleConfig, Path.Combine(bundleDir, "config-2.0.json"));
    File.Move(bundleZones, Path.Combine(bundleDir, "zones-2.0.json"));
    folders.Presets.RefreshAddons(force: true);
    Check(folders.Presets.ActiveId == bundleChoice.Id && LootDistance(folders.Presets.ConfigForGame()) == 210
        && folders.Presets.ZonesForGame().Contains("Bundle bunker"), "Versioned filenames may change without losing the selected folder or automatic updates");
    File.WriteAllText(patchFile, UpdatePayload("Latest map", 215));
    folders.Presets.RefreshAddons(force: true);
    Check(folders.Presets.ZonesForGame().Contains("Latest map") && !folders.Presets.ZonesForGame().Contains("Bundle bunker"),
        "Overlapping maps follow documented path order and replace a complete map");
    folders.Configs.Config.Loot.DetectDistance = 230;
    File.WriteAllText(patchFile, UpdatePayload("Next bundle", 225));
    folders.Presets.RefreshAddons(force: true);
    Check(!folders.Presets.ReadOnly && folders.Configs.Config.Loot.DetectDistance == 230
        && LootDistance(folders.Presets.ConfigForGame()) == 215, "Folder refresh protects pending personal edits in Custom");
    folders.Presets.Save();
    folders.Presets.Switch(bundleChoice.Id);
    Check(LootDistance(folders.Presets.ConfigForGame()) == 225, "Updated folder remains selectable after automatic Custom copy");

    foreach (var oldSource in new[] { "Live-like/config-2.0.json", "Live-like/zones-2.0.json" })
    {
        var upgradeName = "folder-upgrade-" + Path.GetFileNameWithoutExtension(oldSource);
        var upgrade = Open(upgradeName);
        Directory.CreateDirectory(Path.Combine(upgrade.Presets.AddonDirectory, "Live-like"));
        foreach (var file in Directory.GetFiles(bundleDir, "*.json"))
            File.Copy(file, Path.Combine(upgrade.Presets.AddonDirectory, "Live-like", Path.GetFileName(file)));
        var oldFileAddon = AddonDiscovery.Parse(File.ReadAllText(Path.Combine(upgrade.Presets.AddonDirectory, oldSource)), oldSource, upgrade.Zones);
        var oldSelection = new PresetLibrary
        {
            ActiveId = oldFileAddon.Id,
            ActiveAddon = new UserPreset
            {
                Id = oldFileAddon.Id, Name = oldFileAddon.Name, AddonRevision = oldFileAddon.Revision,
                Snapshot = new PresetSnapshot
                {
                    Config = JsonSerializer.Deserialize<JsonElement>(ConfigService.DefaultJson), Maps = upgrade.Zones.DefaultSnapshot(),
                },
            },
        };
        File.WriteAllText(Path.Combine(root, upgradeName, "presets", "library.json"), JsonSerializer.Serialize(oldSelection));
        var upgraded = Open(upgradeName);
        Check(upgraded.Presets.Error == null && upgraded.Presets.ActiveId == bundleChoice.Id && upgraded.Presets.ActiveName == "Live-like"
            && upgraded.Presets.Choices.Count(p => p.Source != null) == 1,
            "An old selected component migrates into one folder preset: " + oldSource);
        Check(LootDistance(upgraded.Presets.ConfigForGame()) == 225 && upgraded.Presets.ZonesForGame().Contains("Next bundle")
            && Open(upgradeName).Presets.ActiveId == bundleChoice.Id, "Migrated selection combines the folder and persists across restart: " + oldSource);
    }
    var singleFolder = Open("single-folder");
    Directory.CreateDirectory(Path.Combine(singleFolder.Presets.AddonDirectory, "baseline"));
    File.WriteAllText(Path.Combine(singleFolder.Presets.AddonDirectory, "baseline", "zones.json"), UpdatePayload("File title", 150));
    singleFolder.Presets.RefreshAddons(force: true);
    Check(singleFolder.Presets.Choices.Single(p => p.Source != null).Name == "baseline", "A one-file folder also uses the folder identity and name");
    var manyDir = Path.Combine(root, "too-many-addons");
    Directory.CreateDirectory(manyDir);
    for (var i = 0; i < 257; i++) File.WriteAllText(Path.Combine(manyDir, $"{i:D3}.json"), partialGlobal);
    var tooMany = AddonDiscovery.Scan(manyDir, clean.Zones);
    Check(tooMany.Addons.Count == 0 && tooMany.Errors.Count == 1, "Scan limit rejects incomplete discovery instead of loading a partial folder");

    var scene = Open("scene");
    scene.Zones.GetWorking("RezervBase");
    scene.Zones.RecordNativeFloors("RezervBase", new() { ["ZoneSubStorage"] = "base|bunkers" });
    Check(!scene.Presets.TrackEdits() && scene.Presets.ActiveId == "default", "Native metadata refresh is not a user edit");
    scene.Presets.Duplicate("Scene test");
    scene.Zones.GetWorking("RezervBase").CustomZones.Add(new() { Name = "Pending" });
    scene.Zones.RecordNativeFloors("RezervBase", new() { ["ZoneSubStorage"] = "bunkers" });
    Check(scene.Zones.GetPendingMaps().Count == 1 && scene.Zones.GetWorking("RezervBase").CustomZones.Any(z => z.Name == "Pending"), "Scene update retains pending edits in selected preset");
    scene.Presets.Save(); scene.Presets.Switch("default");
    Check(!scene.Presets.ZonesForGame().Contains("Pending"), "Switch does not carry custom zones between complete presets");

    foreach (var raiders in new[] {false, true})
    foreach (var rogues in new[] {false, true})
    {
        var key = $"factions-{raiders}-{rogues}";
        var factions = Open(key);
        factions.Configs.Config.Factions.VanillaRaiders = raiders;
        factions.Configs.Config.Factions.VanillaRogues = rogues;
        factions.Presets.Save();
        var restarted = Open(key);
        Check(restarted.Configs.Config.Factions.VanillaRaiders == raiders && restarted.Configs.Config.Factions.VanillaRogues == rogues, "Independent faction settings survive save and restart");
        var exported = AddonDiscovery.Parse(LegacyExport(factions.Presets), "factions.json", factions.Zones);
        var fields = exported.Config!.Value.GetProperty("factions");
        Check(fields.GetProperty("vanilla_raiders").GetBoolean() == raiders && fields.GetProperty("vanilla_rogues").GetBoolean() == rogues, "Independent faction settings survive preset export and import");
    }
    foreach (var value in new[] {false, true})
    {
        var oldFactions = Open($"legacy-factions-{value}");
        oldFactions.Configs.ImportJson($"{{\"factions\":{{\"vanilla_raiders\":{value.ToString().ToLowerInvariant()}}}}}");
        Check(oldFactions.Configs.Config.Factions.VanillaRaiders == value && oldFactions.Configs.Config.Factions.VanillaRogues, "Old config retains raider choice and previously native Rogues");
    }

    var spectator = Open("spectator");
    Check(spectator.Configs.Config.GhostMode.WakeForSpectators, "New config enables spectator wake");
    spectator.Configs.Config.GhostMode.WakeForSpectators = false;
    Check(spectator.Presets.TrackEdits(), "Spectator edit forks a protected preset");
    Check(JsonNode.Parse(spectator.Presets.ConfigForGame())!["ai_limiter"]!["wake_for_spectators"]!.GetValue<bool>(), "Unsaved spectator setting cannot leak into raid");
    spectator.Presets.Save();
    var spectatorId = spectator.Presets.ActiveId;
    Check(!JsonNode.Parse(spectator.Presets.ConfigForGame())!["ai_limiter"]!["wake_for_spectators"]!.GetValue<bool>(), "Game config exposes saved false");
    Check(!Open("spectator").Configs.Config.GhostMode.WakeForSpectators, "Spectator false survives restart");
    var spectatorExport = AddonDiscovery.Parse(LegacyExport(spectator.Presets), "spectating.json", spectator.Zones);
    Check(!spectatorExport.Config!.Value.GetProperty("ai_limiter").GetProperty("wake_for_spectators").GetBoolean(), "Spectator false survives preset export and import");
    spectator.Presets.Switch("default");
    Check(spectator.Configs.Config.GhostMode.WakeForSpectators, "Default preset retains enabled setting");
    spectator.Presets.Switch(spectatorId);
    Check(!spectator.Configs.Config.GhostMode.WakeForSpectators, "Custom false survives switching presets");

    var hearing = Open("hearing-controls");
    hearing.Configs.ImportJson("""{"ai_limiter":{"ghost_hearing_bosses_pct":19}}""");
    var hearingValues = new (string Key, string Prop, float Default, float Custom)[] {
        ("players_range", "PlayersRange", 350, 480), ("players_suppressed_range", "PlayersSuppressedRange", 120, 160),
        ("vanilla_range", "VanillaRange", 200, 240), ("vanilla_suppressed_range", "VanillaSuppressedRange", 80, 90),
#if SPT5
        ("ruaf_pct", "RuafPct", 50, 42), ("black_division_pct", "BlackDivisionPct", 75, 58),
#else
        ("factions_range", "FactionsRange", 350, 420), ("factions_suppressed_range", "FactionsSuppressedRange", 120, 140),
#endif
        ("min_shots", "MinShots", 4, 7), ("cooldown_seconds", "CooldownSeconds", 150, 90),
        ("memory_seconds", "MemorySeconds", 45, 30), ("cluster_radius", "ClusterRadius", 60, 25),
    };
    foreach (var item in hearingValues)
    {
        var prop = typeof(GhostModeConfig).GetProperty("GhostHearing" + item.Prop)!;
        Check(Convert.ToSingle(prop.GetValue(hearing.Configs.Config.GhostMode)) == item.Default, "Legacy config gains hearing default: " + item.Key);
        prop.SetValue(hearing.Configs.Config.GhostMode, Convert.ChangeType(item.Custom, prop.PropertyType));
        Check(JsonNode.Parse(hearing.Presets.ConfigForGame())!["ai_limiter"]!["ghost_hearing_" + item.Key]!.GetValue<float>() == item.Default,
            "Unsaved hearing edit does not leak: " + item.Key);
    }
    Check(hearing.Configs.Config.GhostMode.GhostHearingBossesPct == 19, "New hearing settings preserve legacy probabilities");
    hearing.Presets.TrackEdits(); hearing.Presets.Save();
    var hearingId = hearing.Presets.ActiveId;
    var restoredHearing = Open("hearing-controls");
    var hearingExport = AddonDiscovery.Parse(LegacyExport(hearing.Presets), "hearing.json", hearing.Zones);
    foreach (var item in hearingValues)
    {
        var prop = typeof(GhostModeConfig).GetProperty("GhostHearing" + item.Prop)!;
        Check(Convert.ToSingle(prop.GetValue(restoredHearing.Configs.Config.GhostMode)) == item.Custom, "Hearing setting survives restart: " + item.Key);
        Check(hearingExport.Config!.Value.GetProperty("ai_limiter").GetProperty("ghost_hearing_" + item.Key).GetSingle() == item.Custom,
            "Hearing setting survives addon export/import: " + item.Key);
    }
    hearing.Presets.Switch("default");
    foreach (var item in hearingValues)
        Check(JsonNode.Parse(hearing.Presets.ConfigForGame())!["ai_limiter"]!["ghost_hearing_" + item.Key]!.GetValue<float>() == item.Default,
            "Default preset uses hearing defaults: " + item.Key);
    hearing.Presets.Switch(hearingId);
    foreach (var item in hearingValues)
        Check(JsonNode.Parse(hearing.Presets.ConfigForGame())!["ai_limiter"]!["ghost_hearing_" + item.Key]!.GetValue<float>() == item.Custom,
            "Custom preset retains hearing edits: " + item.Key);

    foreach (var values in new[] { (Raiders: 0, Rogues: 100), (Raiders: 100, Rogues: 0), (Raiders: 17, Rogues: 83) })
    {
        var key = $"raider-rogue-hearing-{values.Raiders}-{values.Rogues}";
        var split = Open(key);
        Check(split.Configs.Config.GhostMode.GhostHearingRaidersPct == 50 && split.Configs.Config.GhostMode.GhostHearingRoguesPct == 50, "Separate hearing defaults are 50 percent");
        split.Configs.Config.GhostMode.GhostHearingRaidersPct = values.Raiders;
        split.Configs.Config.GhostMode.GhostHearingRoguesPct = values.Rogues;
        split.Presets.Save();
        var restarted = Open(key);
        Check(restarted.Configs.Config.GhostMode.GhostHearingRaidersPct == values.Raiders && restarted.Configs.Config.GhostMode.GhostHearingRoguesPct == values.Rogues, "Independent hearing probabilities survive save and restart");
        var exported = AddonDiscovery.Parse(LegacyExport(split.Presets), "split.json", split.Zones);
        var fields = exported.Config!.Value.GetProperty("ai_limiter");
        Check(fields.GetProperty("ghost_hearing_raiders_pct").GetInt32() == values.Raiders && fields.GetProperty("ghost_hearing_rogues_pct").GetInt32() == values.Rogues, "Independent hearing probabilities survive export/import");
    }
    var legacyHearing = Open("legacy-raider-hearing");
    legacyHearing.Configs.ImportJson("""{"ai_limiter":{"ghost_hearing_raiders_pct":17}}""");
    Check(legacyHearing.Configs.Config.GhostMode.GhostHearingRaidersPct == 17 && legacyHearing.Configs.Config.GhostMode.GhostHearingRoguesPct == 50, "Legacy config retains Raider value and initializes the new Rogue setting");


    var author = Open("zip-author");
    author.Presets.Duplicate("Personal version 2.1");
    var authorId = author.Presets.ActiveId;
    author.Configs.Config.Loot.DetectDistance = 177;
    author.Zones.GetWorking("RezervBase").CustomZones.Add(new()
        { Name = "Upper bunker", FloorId = "bunkers", BotTypes = ["PMC"], Position = new() { X = 3, Y = 5 } });
    var savedBeforeExport = author.Presets.ConfigForGame();
    var libraryBeforeExport = File.ReadAllBytes(Path.Combine(root, "zip-author", "presets", "library.json"));
    foreach (var invalid in new[] { "", "  ", "Live-Like 1.3", "Preset２", "Preset١", "Preset²", "Preset𝟚", "../escape", "a/b", "a\\b", "C:folder", "a*", "a?", "a|", "a<", "a>", "a\"", "name.", "CON", "con.txt", "NUL", "AUX", "PRN", "CONOUT$", "a\nb", new string('a', 61) })
        Reject(() => author.Presets.Export(invalid), "Invalid export name accepted: " + invalid);
    var zip = author.Presets.Export("  Live-Like  ");
    Check(zip.FileName == "Live-Like.zip", "Explicit trimmed name determines download filename");
    Check(author.Presets.ActiveId == authorId && author.Presets.ActiveName == "Personal version 2.1"
        && Equal(savedBeforeExport, author.Presets.ConfigForGame())
        && libraryBeforeExport.SequenceEqual(File.ReadAllBytes(Path.Combine(root, "zip-author", "presets", "library.json")))
        && author.Configs.GetPendingChanges().Count > 0 && author.Zones.GetPendingMaps().Count > 0,
        "Export captures edits without renaming, saving, selecting or modifying the original library");
    var accentZip = author.Presets.Export("Évasion nocturne");
    Check(Entries(accentZip).Keys.All(k => k.Contains("/Évasion nocturne/")), "Valid Unicode folder names are preserved");
    var files = Entries(zip);
    const string prefix = "SPT_Runtime/user/mods/ORBIT/addon/Live-Like/";
    Check(files.Keys.Order().SequenceEqual(new[] { prefix + "config.json", prefix + "zones.json" }), "Archive has exactly two JSON files at the game-root install path");
    var configPart = AddonDiscovery.Parse(files[prefix + "config.json"], "config.json", author.Zones);
    var zonePart = AddonDiscovery.Parse(files[prefix + "zones.json"], "zones.json", author.Zones);
    Check(configPart.Config.HasValue && configPart.Maps.Count == 0 && LootDistance(configPart.Config.Value.GetRawText()) == 177,
        "Config file is independently recognized and contains current edits");
    Check(!zonePart.Config.HasValue && zonePart.Maps.Count == ZoneStoreService.MapIds.Length
        && zonePart.Maps["RezervBase"].CustomZones.Single(z => z.Name == "Upper bunker").BotTypes![0] == "PMC"
        && zonePart.Maps["RezervBase"].CustomZones.Single(z => z.Name == "Upper bunker").FloorId == "bunkers",
        "Zone file independently round-trips all maps, floor and bot filters");
    foreach (var scope in new[] { "both", "config", "zones" })
    {
        var gameRoot = Path.Combine(root, "install-" + scope);
        foreach (var (path, json) in files)
        {
            if (scope != "both" && !path.EndsWith(scope + ".json")) continue;
            var destination = Path.Combine(gameRoot, path);
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.WriteAllText(destination, json);
        }
        var receiver = Open("install-" + scope + "/SPT_Runtime/user/mods/ORBIT");
        receiver.Presets.Switch(receiver.Presets.Choices.Single(p => p.Source != null).Id);
        Check(receiver.Presets.AddonErrors.Count == 0 && receiver.Presets.ActiveName == "Live-Like",
            "Extracted addon discovers as one named preset: " + scope);
        Check(LootDistance(receiver.Presets.ConfigForGame()) == (scope == "zones" ? 80 : 177)
            && receiver.Presets.ZonesForGame().Contains("Upper bunker") == (scope != "config"),
            "Independent install preserves omitted part: " + scope);
        if (scope == "both")
        {
            var originalId = receiver.Presets.ActiveId;
            author.Configs.Config.Loot.DetectDistance = 199;
            author.Zones.GetWorking("RezervBase").CustomZones.Single(z => z.Name == "Upper bunker").Name = "Updated bunker";
            using var stream = new MemoryStream(author.Presets.Export("Live-Like").Bytes);
            using var archive = new ZipArchive(stream);
            archive.ExtractToDirectory(gameRoot, overwriteFiles: true);
            receiver.Presets.RefreshAddons(force: true);
            Check(receiver.Presets.ActiveId == originalId && receiver.Presets.Choices.Count(p => p.Source != null) == 1
                && Directory.GetFiles(Path.Combine(receiver.Presets.AddonDirectory, "Live-Like")).Length == 2,
                "Overwrite update retains addon identity and creates no extra files or choices");
            Check(LootDistance(receiver.Presets.ConfigForGame()) == 199
                && receiver.Presets.ZonesForGame().Contains("Updated bunker") && !receiver.Presets.ZonesForGame().Contains("Upper bunker"),
                "Overwrite update automatically applies both new settings and zones");
        }
    }


    foreach (var parts in Enum.GetValues<PresetParts>())
    {
        var partialZip = author.Presets.Export("Selected parts", parts);
        var zipEntries = Entries(partialZip);
        Check(zipEntries.Count == (parts == PresetParts.ConfigAndZones ? 2 : 1), "ZIP contains only requested parts: " + parts);
        Check(zipEntries.Keys.Any(k => k.EndsWith("/config.json")) == (parts != PresetParts.ZonesOnly)
            && zipEntries.Keys.Any(k => k.EndsWith("/zones.json")) == (parts != PresetParts.ConfigOnly), "ZIP selection matches filenames: " + parts);
        foreach (var file in zipEntries)
            Check(AddonDiscovery.Parse(file.Value, Path.GetFileName(file.Key), author.Zones) != null, "Selected ZIP part loads independently");
    }
    Reject(() => author.Presets.Export("Invalid selection", (PresetParts)99), "Invalid ZIP parts accepted");

    foreach (var version in new[] { "1.3.0-RC1", "  2.1-test.2  ", "1.0+build", "", "   " })
    foreach (var parts in Enum.GetValues<PresetParts>())
    {
        var versionZip = author.Presets.Export("Live-Like", parts, version);
        Check(versionZip.FileName == "Live-Like" + (string.IsNullOrWhiteSpace(version) ? "" : "-" + version.Trim()) + ".zip",
            "Version suffix only affects ZIP name: " + version);
        var plainEntries = Entries(author.Presets.Export("Live-Like", parts));
        var versionEntries = Entries(versionZip);
        Check(plainEntries.Keys.Order().SequenceEqual(versionEntries.Keys.Order())
            && plainEntries.All(e => Equal(e.Value, versionEntries[e.Key])), "Version leaves internal paths and content unchanged: " + parts);
    }
    foreach (var version in new[] { "../escape", "a/b", "a\\b", "name:ads", "with space", "<bad>", "line\nbreak", new string('a', 41) })
        Reject(() => author.Presets.Export("Live-Like", version: version), "Invalid version accepted: " + version);

    foreach (var sourceKind in new[] { "default", "personal", "addon" })
    foreach (var parts in new[] { PresetParts.ConfigOnly, PresetParts.ZonesOnly })
    {
        var key = "partial-" + sourceKind + "-" + parts;
        var mixed = Open(key);
        mixed.Presets.Duplicate("Source");
        mixed.Configs.Config.Loot.DetectDistance = 161;
        mixed.Configs.Config.General.SquadRally = false;
        mixed.Zones.GetWorking("RezervBase").CustomZones.Add(new() { Name = "Source zone", FloorId = "bunkers", BotTypes = ["PMC"] });
        mixed.Presets.Save();
        var personalSourceId = mixed.Presets.ActiveId;
        var partialAddonPath = Path.Combine(mixed.Presets.AddonDirectory, "source.json");
        var partialAddonPayload = LegacyExport(mixed.Presets);
        File.WriteAllText(partialAddonPath, partialAddonPayload);
        mixed.Presets.RefreshAddons(force: true);
        var sourceId = sourceKind == "default" ? "default" : sourceKind == "personal" ? personalSourceId
            : mixed.Presets.Choices.Single(p => p.Source == "source.json").Id;
        mixed.Presets.Switch("default");
        mixed.Presets.Duplicate("Destination");
        mixed.Configs.Config.Loot.DetectDistance = 130;
        mixed.Zones.GetWorking("Woods").CustomZones.Add(new() { Name = "Destination zone" });
        mixed.Presets.Save();
        var destinationId = mixed.Presets.ActiveId;
        // Pending values must survive in the unselected part and in the outgoing personal preset.
        mixed.Configs.Config.Loot.DetectDistance = 147;
        mixed.Zones.GetWorking("Woods").CustomZones.Add(new() { Name = "Pending zone" });
        var sourceConfig = sourceKind == "default" ? ConfigService.DefaultJson
            : JsonNode.Parse(partialAddonPayload)!["Config"]!.ToJsonString();
        var sourceMaps = sourceKind == "default" ? JsonSerializer.Serialize(mixed.Zones.DefaultSnapshot())
            : JsonNode.Parse(partialAddonPayload)!["Maps"]!.ToJsonString();
        var currentConfig = mixed.Configs.ToJson();
        var currentMaps = JsonSerializer.Serialize(mixed.Zones.CapturePreset());
        var choicesBefore = mixed.Presets.Choices.Count;
        mixed.Presets.Switch(sourceId, parts);
        var customMixedId = mixed.Presets.ActiveId;
        Check(mixed.Presets.ActiveName == "Custom" && !mixed.Presets.ReadOnly && customMixedId != sourceId
            && mixed.Presets.Choices.Count == choicesBefore + 1, "Partial selection creates one editable Custom: " + key);
        Check(Equal(mixed.Presets.ConfigForGame(), parts == PresetParts.ConfigOnly ? sourceConfig : currentConfig)
            && Equal(mixed.Presets.ZonesForGame(), parts == PresetParts.ZonesOnly ? sourceMaps : currentMaps),
            "Only requested part is replaced; pending other part preserved: " + key);
        Check(mixed.Configs.GetPendingChanges().Count == 0 && mixed.Zones.GetPendingMaps().Count == 0,
            "Custom selection has consistent saved baselines: " + key);
        var reopenedMixed = Open(key);
        Check(reopenedMixed.Presets.ActiveId == customMixedId && Equal(reopenedMixed.Presets.ConfigForGame(), mixed.Presets.ConfigForGame())
            && Equal(reopenedMixed.Presets.ZonesForGame(), mixed.Presets.ZonesForGame()), "Partial Custom survives restart: " + key);
        var mixedConfig = mixed.Presets.ConfigForGame();
        var mixedMaps = mixed.Presets.ZonesForGame();
        Check(File.ReadAllText(partialAddonPath) == partialAddonPayload, "Selecting part never modifies addon file");
        File.WriteAllText(partialAddonPath, UpdatePayload("Future addon", 231));
        mixed.Presets.RefreshAddons(force: true);
        Check(mixed.Presets.ActiveId == customMixedId && Equal(mixedConfig, mixed.Presets.ConfigForGame())
            && Equal(mixedMaps, mixed.Presets.ZonesForGame()), "Custom is independent of addon updates: " + key);
        mixed.Presets.Switch(destinationId);
        Check(LootDistance(mixed.Presets.ConfigForGame()) == 147 && mixed.Presets.ZonesForGame().Contains("Pending zone"),
            "Outgoing pending edits were saved: " + key);
        mixed.Presets.Switch(personalSourceId);
        Check(LootDistance(mixed.Presets.ConfigForGame()) == 161 && mixed.Presets.ZonesForGame().Contains("Source zone")
            && !mixed.Presets.ZonesForGame().Contains("Pending zone"), "Personal source remains unchanged: " + key);
        mixed.Presets.Switch("default", PresetParts.ZonesOnly);
        Check(mixed.Presets.ActiveName == "Custom 2", "Repeated partial selections get distinct Custom names");
    }
    var onePart = Open("one-part-selection");
    File.WriteAllText(Path.Combine(onePart.Presets.AddonDirectory, "only-config.json"), partialGlobal);
    File.WriteAllText(Path.Combine(onePart.Presets.AddonDirectory, "only-zones.json"), """{"Format":"orbit-zones/1","Maps":{"Woods":{"CustomZones":[{"Name":"Partial forest"}]}}}""");
    onePart.Presets.RefreshAddons(force: true);
    var configOnlyChoice = onePart.Presets.Choices.Single(p => p.Source == "only-config.json");
    var zonesOnlyChoice = onePart.Presets.Choices.Single(p => p.Source == "only-zones.json");
    Check(configOnlyChoice.HasConfig && !configOnlyChoice.HasZones && !zonesOnlyChoice.HasConfig && zonesOnlyChoice.HasZones,
        "Picker advertises only parts actually present in an addon");
    Reject(() => onePart.Presets.Switch(configOnlyChoice.Id, PresetParts.ZonesOnly), "Config-only addon allowed missing zones");
    Reject(() => onePart.Presets.Switch(zonesOnlyChoice.Id, PresetParts.ConfigOnly), "Zones-only addon allowed missing config");
    Reject(() => onePart.Presets.Switch("default", (PresetParts)999), "Invalid selection enum accepted");
    Check(onePart.Presets.ActiveId == "default" && onePart.Presets.Choices.Count == 3, "Rejected choices do not create Custom or change selection");
    onePart.Configs.Config.General.SquadRally = false;
    onePart.Zones.GetWorking("RezervBase").CustomZones.Add(new() { Name = "Keep current bunker" });
    onePart.Presets.Switch(configOnlyChoice.Id, PresetParts.ConfigOnly);
    Check(!onePart.Configs.Config.General.SquadRally && LootDistance(onePart.Presets.ConfigForGame()) == 175
        && onePart.Presets.ZonesForGame().Contains("Keep current bunker"), "Partial config addon overlays specified fields and keeps current zones");
    onePart.Presets.Switch(zonesOnlyChoice.Id, PresetParts.ZonesOnly);
    Check(LootDistance(onePart.Presets.ConfigForGame()) == 175 && onePart.Presets.ZonesForGame().Contains("Keep current bunker")
        && onePart.Presets.ZonesForGame().Contains("Partial forest"), "Partial zones addon changes supplied maps only and keeps current config");
    onePart.Presets.Switch(configOnlyChoice.Id);
    Check(onePart.Presets.ReadOnly && onePart.Presets.ActiveId == configOnlyChoice.Id, "All-parts selection still activates partial addon normally");

    var failure = Open("failure");
    failure.Presets.Duplicate("Failure test");
    var libraryPath = Path.Combine(root, "failure", "presets", "library.json");
    var previous = File.ReadAllText(libraryPath);
    var previousId = failure.Presets.ActiveId;
    File.Move(libraryPath, libraryPath + ".held");
    Directory.CreateDirectory(libraryPath);
    failure.Configs.Config.Loot.DetectDistance = 166;
    Reject(() => failure.Presets.Switch("default"), "Blocked persistence unexpectedly switched preset");
    Check(failure.Presets.ActiveId == previousId && LootDistance(failure.Presets.ConfigForGame()) == 80 && failure.Configs.Config.Loot.DetectDistance == 166, "Failed save retains active snapshot and pending edits");
    Check(File.ReadAllText(libraryPath + ".held") == previous, "Failed transaction preserves previous library");
    Directory.Delete(libraryPath); File.Move(libraryPath + ".held", libraryPath);
    File.Move(libraryPath, libraryPath + ".held"); Directory.CreateDirectory(libraryPath);
    Reject(() => failure.Presets.Switch("default", PresetParts.ConfigOnly), "Failed partial save unexpectedly applied selection");
    Check(failure.Presets.ActiveId == previousId && failure.Configs.Config.Loot.DetectDistance == 166,
        "Failed partial save preserves selection and pending settings");
    Directory.Delete(libraryPath); File.Move(libraryPath + ".held", libraryPath);
    failure.Presets.Save();
    Check(LootDistance(failure.Presets.ConfigForGame()) == 166, "Save can be retried after failure");
    File.WriteAllText(libraryPath, "{");
    var brokenLibrary = Open("failure");
    Check(brokenLibrary.Presets.Error != null && File.ReadAllText(libraryPath) == "{", "Malformed library is never overwritten");
    Reject(() => brokenLibrary.Presets.Save(), "Malformed library permitted overwrite");

    var brokenRoot = Path.Combine(root, "bad-legacy");
    Directory.CreateDirectory(brokenRoot);
    File.WriteAllText(Path.Combine(brokenRoot, "config.json"), "{");
    var badLegacy = Open("bad-legacy");
    Check(badLegacy.Presets.Error != null && File.ReadAllText(Path.Combine(brokenRoot, "config.json")) == "{" && !File.Exists(Path.Combine(brokenRoot, "presets", "library.json")), "Malformed legacy config blocks migration without loss");
    Reject(() => AddonDiscovery.Parse("""{"Format":"orbit-zones/1","Maps":{"../escape":{}}}""", "bad-map.json", clean.Zones), "Unsafe map ID accepted");
    Reject(() => AddonDiscovery.Parse("""{"Format":"orbit-zones/1","Maps":{"RezervBase":{"BuiltinZones":null}}}""", "null-map.json", clean.Zones), "Null zone collection accepted");
    Reject(() => AddonDiscovery.Parse("""{"Format":"orbit-zones/1","Maps":{"RezervBase":{"CustomZones":[{"FloorId":"nonexistent"}]}}}""", "bad-floor.json", clean.Zones), "Unknown floor accepted");
    Reject(() => AddonDiscovery.Parse("""{"config_version":99,"loot":{"detect_distance":60}}""", "future.json", clean.Zones), "Future config version accepted");
    var clamped = AddonDiscovery.Parse("""{"Format":"orbit-zones/1","Maps":{"RezervBase":{"CustomZones":[{"Radius":{"Min":-10,"Max":0},"Force":{"Min":-99,"Max":99}}]}}}""", "clamp.json", clean.Zones);
    Check(clamped.Maps["RezervBase"].CustomZones[0].Radius.Min == 10 && clamped.Maps["RezervBase"].CustomZones[0].Force.Max == 10, "Addon zone values use the existing pack import bounds");
    Console.WriteLine($"PASS: {checks} preset checks (production services, isolated files, no SPT host or raid)");
}
finally
{
    var resolved = Path.GetFullPath(root);
    if (!resolved.StartsWith(Path.GetFullPath(Path.GetTempPath()), StringComparison.OrdinalIgnoreCase)
        || !Path.GetFileName(resolved).StartsWith("orbit-preset-tests-")) throw new InvalidOperationException("Unexpected test cleanup path.");
    Directory.Delete(resolved, recursive: true);
}

(ConfigService Configs, ZoneStoreService Zones, EditHistoryService History, PresetService Presets) Open(string name)
{
    var directory = Path.Combine(root, name);
    Directory.CreateDirectory(directory);
    var configs = new ConfigService(new TestLogger<ConfigService>()) { ModDirectory = directory };
    var zones = new ZoneStoreService(new TestLogger<ZoneStoreService>()) { ModDirectory = directory };
    var history = new EditHistoryService(configs, zones);
    var presets = new PresetService(configs, zones, history, new TestLogger<PresetService>());
    presets.Initialize();
    return (configs, zones, history, presets);
}

static Dictionary<string, string> Entries(PresetExport export)
{
    using var stream = new MemoryStream(export.Bytes);
    using var archive = new ZipArchive(stream);
    return archive.Entries.ToDictionary(entry => entry.FullName, entry =>
    {
        using var reader = new StreamReader(entry.Open());
        return reader.ReadToEnd();
    });
}
// Keep legacy combined-file coverage while obtaining current content through the ZIP exporter.
static string LegacyExport(PresetService presets)
{
    var files = Entries(presets.Export("Shared setup"));
    return JsonSerializer.Serialize(new
    {
        Format = "orbit-preset/1", Name = presets.ActiveName,
        Config = AddonDiscovery.OverlayRushPoints(JsonSerializer.Deserialize<JsonElement>(files.Single(e => e.Key.EndsWith("/config.json")).Value),
            JsonSerializer.Deserialize<ZonePackModel>(files.Single(e => e.Key.EndsWith("/zones.json")).Value)!.RushPoints!),
        Maps = JsonSerializer.Deserialize<JsonElement>(files.Single(e => e.Key.EndsWith("/zones.json")).Value).GetProperty("Maps"),
    });
}
