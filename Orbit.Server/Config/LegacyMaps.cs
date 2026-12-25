#if SPT5
using System.Text.Json;
using System.Text.Json.Nodes;
using Orbit.Server.Zones;
using Orbit.Settings;
using Orbit.Zones;

namespace Orbit.Server.Config;

/// <summary>
/// Brings configs, presets and zone packs made on SPT 4.1 up to the 5.0 maps. On 4.1 the current Customs, Interchange
/// and Lighthouse layouts came from map mods and had their own entries ("Interchange@rework"). On 5.0 those layouts are
/// the maps, so the entries merge into one. Shipped rush points that stood on old spawns or doors are replaced too.
/// </summary>
public static class LegacyMaps
{
    private static readonly Dictionary<string, string> Variants = new(StringComparer.OrdinalIgnoreCase)
    {
        ["bigmap@fums13"] = "bigmap", ["Interchange@rework"] = "Interchange", ["Lighthouse@rework"] = "Lighthouse",
    };

    private static readonly JsonSerializerOptions Snake = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    /// <summary>Every map key a zone file or pack can use, old ones included.</summary>
    public static readonly string[] FileIds = [.. ZoneStoreService.MapIds, .. Variants.Keys];

    public static bool IsVariant(string id) => Variants.ContainsKey(id);
    public static string BaseOf(string id) => Variants.GetValueOrDefault(id, id);

    // This setting only exists in 5.0 builds. A 5.0 config never used the variant entries in a raid, so they are stale.
    private static bool MadeOn5(JsonNode? config) =>
        config is JsonObject root && root["multi_step"] is JsonObject steps && steps.ContainsKey("labs_blackout_chance");

    // The variant entry held the layout 5.0 uses, so it wins, unless only the plain entry was ever edited.
    private static Dictionary<string, T> Merge<T>(Dictionary<string, T> maps, bool madeOn5, Func<string, T, bool> isDefault)
    {
        if (!maps.Keys.Any(IsVariant)) return maps;
        var result = maps.Where(p => !IsVariant(p.Key)).ToDictionary(p => p.Key, p => p.Value);
        foreach (var (key, value) in maps)
        {
            if (!Variants.TryGetValue(key, out var id)) continue;
            var existing = result.Keys.FirstOrDefault(k => k.Equals(id, StringComparison.OrdinalIgnoreCase));
            if (existing != null && (madeOn5 || isDefault(id, value))) continue;
            result[existing ?? id] = value;
        }
        return result;
    }

    public static Dictionary<string, MapZoneModel> UpgradeZones(Dictionary<string, MapZoneModel> maps, JsonElement? config,
        ZoneStoreService zones) => Merge(maps, config is { ValueKind: JsonValueKind.Object } c && MadeOn5(JsonNode.Parse(c.GetRawText())),
            (id, model) => zones.IsDefault(id, model));

    public static void UpgradeRush(ZonePackModel pack)
    {
        if (pack.RushPoints != null) pack.RushPoints = UpgradeRush(pack.RushPoints, false);
    }

    public static bool NeedsUpgrade(JsonElement config)
    {
        var before = JsonNode.Parse(config.GetRawText())!.AsObject();
        var after = before.DeepClone().AsObject();
        UpgradeConfig(after);
        return !JsonNode.DeepEquals(before, after);
    }

    /// <summary>Upgrades a raw config in place. Does nothing to one that is already current.</summary>
    public static void UpgradeConfig(JsonObject config)
    {
        var madeOn5 = MadeOn5(config);
        if (config["map_overrides"] is JsonObject overrides)
            foreach (var key in overrides.Select(p => p.Key).Where(IsVariant).ToArray())
            {
                var id = overrides.Select(p => p.Key).FirstOrDefault(k => k.Equals(BaseOf(key), StringComparison.OrdinalIgnoreCase)) ?? BaseOf(key);
                if (!madeOn5 && overrides[key] is JsonObject variant)
                {
                    // On 4.1 the variant's values were laid over the plain map's values.
                    if (overrides[id] is not JsonObject target) overrides[id] = target = new JsonObject();
                    foreach (var (name, value) in variant)
                        if (value != null) target[name] = value.DeepClone();
                }
                overrides.Remove(key);
            }
        if (config["rush"] is not JsonObject rush || rush["maps"] is not JsonObject maps) return;
        var points = maps.Deserialize<Dictionary<string, List<RushPoint>>>(Snake)!;
        if (points.Any(p => p.Value == null || p.Value.Contains(null!))) return; // rejected by the validation that follows
        var upgraded = UpgradeRush(points, madeOn5);
        if (!ReferenceEquals(upgraded, points)) rush["maps"] = JsonSerializer.SerializeToNode(upgraded, Snake);
    }

    private static Dictionary<string, List<RushPoint>> UpgradeRush(Dictionary<string, List<RushPoint>> maps, bool madeOn5)
    {
        if (!maps.Any(p => IsVariant(p.Key) || p.Value.Any(point => IsRetired(BaseOf(p.Key), point)))) return maps;
        var defaults = RushDefaults.Create();
        var current = maps.ToDictionary(p => p.Key, p => ReplaceRetired(BaseOf(p.Key), p.Value, defaults));
        return Merge(current, madeOn5, (id, points) => Key(points) == Key(defaults[id]));

        static string Key(List<RushPoint> points) => string.Join("\n", points.OrderBy(p => p.Id, StringComparer.Ordinal)
            .Select(p => JsonSerializer.Serialize(p)));
    }

    private static bool IsRetired(string map, RushPoint p) => p.Kind switch
    {
        "Spawn" => OldSpawns.TryGetValue(map, out var old) && old.Any(o => o.Id == p.Id && Near(p, o.X, o.Y, o.Z)),
        // Lightkeeper's stash on the island, which was listed as Lighthouse's marked room.
        "Marked" => map == "Lighthouse" && p.DoorId == "door_Lighthouse_Complex_00009",
        // Gluhar's Lighthouse zone came from a map mod.
        "Boss" => map == "Lighthouse" && p.Boss == "bossGluhar",
        // The old layout's TechLight and roof points; the current layout has its own.
        "Custom" => p.Id == "48b4403069fc47a1a053fa5910a5a70b" && Near(p, 93.772865f, 36.735f, 50.922386f),
        "Sniper" => p.Id == "1e7132bc704c48e1acdb02f9e769708a" && Near(p, -174.90305f, 21.452f, -348.70786f),
        _ => false,
    };

    // A point somebody moved is theirs and stays.
    private static bool Near(RushPoint p, float x, float y, float z) =>
        Math.Abs(p.X - x) < .01f && Math.Abs(p.Y - y) < .01f && Math.Abs(p.Z - z) < .01f;

    private static List<RushPoint> ReplaceRetired(string map, List<RushPoint> points, Dictionary<string, List<RushPoint>> defaults)
    {
        var retired = points.Where(p => IsRetired(map, p)).ToList();
        if (retired.Count == 0) return points;
        var result = points.Except(retired).ToList();
        foreach (var group in retired.GroupBy(p => p.Kind))
        {
            if (group.Key == "Boss") continue;
            // Only add what this version introduced; an old point missing from the list was deleted on purpose.
            // The old Interchange list, known by its TechLight point, had no Tagilla sites either.
            var sites = defaults[map].Where(p => p.Kind == group.Key ? IsNew(map, p) : group.Key == "Custom" && p.Boss == "bossTagilla");
            foreach (var point in sites.Where(p => result.All(r => r.Id != p.Id)).ToList())
            {
                var added = point.Copy();
                if (group.Key == point.Kind && group.Key != "Sniper") added.Enabled = group.Any(p => p.Enabled);
                result.Add(added);
            }
        }
        return result;
    }

    private static bool IsNew(string map, RushPoint p) => p.Kind != "Spawn"
        || int.Parse(p.Id[(p.Id.LastIndexOf('-') + 1)..]) > LastOldSpawn[map];

    // Highest spawn sector number shipped before 5.0; later numbers are the new ones.
    private static readonly Dictionary<string, int> LastOldSpawn = new() 
    {
        ["bigmap"] = 24, ["factory4_day"] = 6, ["factory4_night"] = 6, ["Interchange"] = 37, ["RezervBase"] = 16, ["Shoreline"] = 31, ["Woods"] = 34, ["TarkovStreets"] = 35, ["Sandbox"] = 15, ["Sandbox_high"] = 15, ["Lighthouse"] = 15, ["laboratory"] = 19, ["Labyrinth"] = 5,
    };

    // Shipped spawn sectors that no longer have a PMC spawn nearby.
    private static readonly Dictionary<string, (string Id, float X, float Y, float Z)[]> OldSpawns = new()
    {
        ["bigmap"] =
        [
            ("spawn-2", 363.141f, 1.32f, -109.225f), ("spawn-15", 19.389f, 1.141f, -66.09f), ("spawn-24", 659.519f, 1.13f, -60.333f),
        ],
        ["Interchange"] =
        [
            ("spawn-1", -182.89f, 21.452f, 133.53f), ("spawn-3", -252.88f, 21.452f, 57.74f), ("spawn-4", 110.49f, 20.062f, -353.2f), ("spawn-5", -203.93f, 21.452f, -77.83f),
            ("spawn-6", 367.557f, 16.802f, -188.871f), ("spawn-7", 234.23f, 19.812f, -288.46f), ("spawn-8", 298.75f, 21.662f, -423.15f), ("spawn-9", 273.33f, 21.46f, -46),
            ("spawn-12", -78.72f, 22.662f, 288.95f), ("spawn-13", 278.444f, 21.412f, 333.002f), ("spawn-14", 398.5f, 18.25f, -393), ("spawn-15", -64.834f, 21.381f, 196.823f),
            ("spawn-16", 314.933f, 17.042f, -137.221f), ("spawn-17", 384.959f, 15.122f, -294.962f), ("spawn-18", 59.11f, 21.452f, 269.98f), ("spawn-19", -218.2f, 21.452f, 5.43f),
            ("spawn-20", -320.802f, 23.393f, 143.043f), ("spawn-21", 284.123f, 20.983f, -195.844f), ("spawn-22", 4.96f, 21.452f, 253.92f), ("spawn-23", -134.85f, 27.232f, 199.64f),
            ("spawn-24", -167.013f, 21.452f, -389.174f), ("spawn-25", -22.916f, 20.448f, -348.08f), ("spawn-26", 0.61f, 21.46f, -404.91f), ("spawn-27", 434.9f, 16.88f, -258.8f),
            ("spawn-28", -260.36f, 21.43f, 219.11f), ("spawn-29", -256.85f, 21.6f, 131.94f), ("spawn-31", 167.432f, 22.952f, 385.537f), ("spawn-32", 242.69f, 19.914f, 94.02f),
            ("spawn-33", 164.577f, 21.4f, -69.529f), ("spawn-34", -245.08f, 21.34f, -269.19f), ("spawn-35", 37.958f, 21.445f, 193.436f), ("spawn-36", 201.6f, 19.35f, -389.19f),
            ("spawn-37", 304.99f, 18.88f, -302.77f),
        ],
        ["RezervBase"] =
        [
            ("spawn-11", -143.15f, -6.866f, -131.07f),
        ],
        ["Shoreline"] =
        [
            ("spawn-1", -917.42f, -58.32f, 254.24f), ("spawn-2", -788.9f, -40.049f, 40.31f), ("spawn-3", -936.45f, -55.47f, 163.39f), ("spawn-5", 409.83f, -54.32f, 90.91f),
            ("spawn-7", 420.55f, -54.49f, 153.66f), ("spawn-10", -837.81f, -55.44f, 279.81f), ("spawn-12", -810.46f, -59.17f, 458.04f), ("spawn-13", -845.37f, -45.631f, 123.57f),
            ("spawn-14", 269.37f, -56.42f, 188.09f), ("spawn-15", 136.01f, -40.571f, -188.54f), ("spawn-16", 342.23f, -56.29f, 116.64f), ("spawn-17", -597.4f, -45.41f, 155.61f),
            ("spawn-18", 235.57f, -56.13f, 129.72f), ("spawn-19", -816.48f, -41.13f, 2.33f), ("spawn-20", -693.97f, -59.57f, 497.6f), ("spawn-21", -667.78f, -54.45f, 324.84f),
            ("spawn-23", 293.57f, -62.851f, 327.62f), ("spawn-24", -689.077f, -51.15f, 403.95f), ("spawn-25", -844.5f, -46.377f, 59.5f), ("spawn-26", 318.4f, -54.56f, -144.01f),
            ("spawn-27", 446.35f, -53.9f, -74.74f), ("spawn-28", -683.59f, -40.09f, 122.38f), ("spawn-29", -581.52f, -43.541f, 109.78f), ("spawn-30", -753.81f, -40.641f, 120.44f),
            ("spawn-31", -749.71f, -37.611f, -50.68f),
        ],
        ["Woods"] =
        [
            ("spawn-4", -502.046f, 20.766f, -46.367f), ("spawn-11", 465.16f, -14.391f, 167.44f), ("spawn-21", -498.21f, -1.884f, 283.89f), ("spawn-23", -542.07f, 12.379f, -432.8f),
            ("spawn-24", 61.22f, 9.034f, -657.75f), ("spawn-29", 292.442f, 12.457f, -558.904f), ("spawn-31", 293.83f, 13.969f, -702.96f), ("spawn-32", -164.88f, -3.56f, 336.23f),
            ("spawn-33", 271.81f, -8.931f, 267.5f), ("spawn-34", 302.13f, 15.059f, -389.42f),
        ],
        ["TarkovStreets"] =
        [
            ("spawn-12", 118.4f, 3.57f, 425.68f), ("spawn-18", 158.93f, 3, 233.74f), ("spawn-20", 153.43f, -1.3f, -64.16f), ("spawn-27", 51.26f, 2.71f, 419.42f),
            ("spawn-33", 92.25f, -1.638f, -70.25f), ("spawn-34", -194.165f, 2.34f, 371.84f), ("spawn-35", -249.92f, 2.32f, 232.53f),
        ],
        ["Sandbox"] =
        [
            ("spawn-4", 117.507f, 22.89f, -8.844f),
        ],
        ["Sandbox_high"] =
        [
            ("spawn-5", 117.507f, 22.89f, -8.844f),
        ],
        ["Lighthouse"] =
        [
            ("spawn-1", 113.113f, 4.995f, 104.741f), ("spawn-2", 75.29f, 9.556f, 394.98f), ("spawn-3", 105.923f, 0.805f, 427.295f), ("spawn-4", -444.616f, 28.865f, -372.493f),
            ("spawn-5", -134.977f, 6.025f, 482.101f), ("spawn-6", -59.777f, 5.991f, 332.251f), ("spawn-7", -221.127f, 13.225f, -186.749f), ("spawn-8", -10.61f, 1.496f, -119.47f),
            ("spawn-9", 111.743f, 0.384f, -161.499f), ("spawn-10", 75.353f, 8.805f, 226.641f), ("spawn-11", -168.237f, 30.415f, -65.029f), ("spawn-12", -385.147f, 24.925f, -509.979f),
            ("spawn-13", -159.287f, 30.365f, 260.931f), ("spawn-14", -315.82f, 0.226f, -345.76f), ("spawn-15", -100.1f, 0.676f, 544.86f),
        ],
        ["laboratory"] =
        [
            ("spawn-sector-2", -279.05f, 0.06f, -338.94f), ("spawn-sector-6", -156.94f, 0.06f, -418.27f), ("spawn-sector-9", -117.229f, 4.181f, -335.658f), ("spawn-sector-12", -119.386f, 4.181f, -363.961f),
            ("spawn-sector-19", -169.698f, -3.981f, -295.891f),
        ],
    };
}
#endif
