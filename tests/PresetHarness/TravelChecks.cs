using System.Text.Json;
using System.Text.Json.Nodes;
using Orbit.Server.Config;
using Orbit.Server.Presets;
using Orbit.Server.Zones;
using Orbit.Settings;

static class TravelChecks
{
    public static void Run(
        Func<string, (ConfigService Configs, ZoneStoreService Zones, EditHistoryService History, PresetService Presets)> open,
        Action<bool,string> check, Action<Action,string> reject)
    {
        var initial = open("travel");
        var legacy = JsonNode.Parse(ConfigService.DefaultJson)!;
        foreach (var name in new[] { "timmy", "cautious", "average", "aggressive", "very_aggressive" })
            legacy["personalities"]![name]!.AsObject().Remove("travel");
        legacy["personalities"]!["timmy"]!["sprint_propensity"] = .17f;
        initial.Configs.ImportJson(legacy.ToJsonString());
        initial.Presets.Save();
        var resumed = open("travel");
        var config = resumed.Configs.Config.Personalities;
        check(config.Timmy.SprintPropensity == .17f, "Legacy custom sprint retained");
        var pairs = new[] { ("Timmy",config.Timmy), ("Cautious",config.Cautious), ("Average",config.Average),
            ("Aggressive",config.Aggressive), ("VeryAggressive",config.VeryAggressive) };
        foreach (var (name, archetype) in pairs)
            check(JsonSerializer.Serialize(archetype.Travel) == JsonSerializer.Serialize(TravelStyle.For(name)),
                "Legacy saved preset receives " + name + " travel defaults");
        config.Cautious.Travel.CoverPreference = .85f;
        config.Cautious.Travel.MaxDetourRatio = 1.75f;
        config.Timmy.Travel.Enabled = false;
        config.VeryAggressive.Travel.PauseChance = .18f;
        resumed.Presets.Save();
        var saved = open("travel");
        check(saved.Configs.Config.Personalities.Cautious.Travel.CoverPreference == .85f
            && saved.Configs.Config.Personalities.Cautious.Travel.MaxDetourRatio == 1.75f,
            "Custom route parameters survive saved preset restart");
        check(!saved.Configs.Config.Personalities.Timmy.Travel.Enabled
            && saved.Configs.Config.Personalities.VeryAggressive.Travel.PauseChance == .18f,
            "Enable toggle and per-archetype pause parameters survive restart");
        var exported = saved.Configs.ToJson();
        check(exported.Contains("cover_preference") && exported.Contains("exposed_sprint_chance")
            && exported.Contains("pause_duration_min"), "All nested travel fields use snake case for client");
        var imported = open("travel-import");
        imported.Configs.ImportJson(exported); imported.Presets.Save();
        check(imported.Configs.Config.Personalities.Cautious.Travel.MaxDetourRatio == 1.75f,
            "Export/import retains per-archetype travel controls");
        foreach(var invalid in new[] { float.NaN, float.PositiveInfinity, -.1f, 1.1f })
        {
            var style=TravelStyle.For("Timmy");style.CoverPreference=invalid;
            reject(style.Validate,"Invalid exposure preference accepted");
        }
        var bad=TravelStyle.For("Cautious");bad.MaxDetourRatio=.9f;
        reject(bad.Validate,"Sub-baseline route cap accepted");
        bad=TravelStyle.For("Cautious");bad.PauseDurationMin=4;bad.PauseDurationMax=2;
        reject(bad.Validate,"Reversed pause bounds accepted");
    }
}
