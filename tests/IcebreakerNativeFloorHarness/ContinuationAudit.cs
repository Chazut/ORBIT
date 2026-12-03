using Orbit.Config;
using Orbit.Settings;
using Orbit.Zones;
using Orbit.Systems;
using SPT.Common.Http;

// Only Unity value storage and random range storage are doubled here.
// Configuration loading/resolution, floor selection and HTTP collection use production code.
namespace UnityEngine
{
    public struct Vector2(float x, float y)
    {
        public float x = x, y = y;
        public static Vector2 zero => new(0, 0);
    }
}
namespace Orbit.Config
{
    public struct Range(float min, float max)
    {
        public float Min { get; set; } = min;
        public float Max { get; set; } = max;
    }
}
internal static class ContinuationAudit
{
    internal static void Run(string map)
    {
        var checks = 0;
        void Check(bool ok, string why) { checks++; if (!ok) throw new Exception(why); }
        var config = new WaypointConfig();
        var selected = config.ResolveZones("Interchange@rework", "Interchange");
        Check(ReferenceEquals(selected, config.MapZones["Interchange@rework"]), "Known variant uses its own zones");
        Check(ReferenceEquals(config.ResolveZones("Interchange@unknown", "Interchange"), config.MapZones["Interchange"]),
            "Unknown variant falls back to the base map");
        // The selective-loading prototype adds a two-argument constructor to the 4.1 API.
        if (typeof(WaypointConfig).GetConstructor([typeof(string), typeof(string)]) is { } selective)
        {
            WaypointConfig Load(string key) => (WaypointConfig)selective.Invoke([key, "Interchange"]);
            Check(Load("Interchange@rework").MapZones.Count == 2, "Selective loading reads the variant and base map");
            Check(Load("Interchange@unknown").MapZones.Count == 1, "Selective loading reads the known base only");
            var unknownMap = (WaypointConfig)selective.Invoke(["UnknownLoadFixture", "UnknownLoadFixture"]);
            Check(unknownMap.MapZones.Count == 0, "Selective loading skips unrelated maps");
        }
        var knownZones = config.ResolveZones("RezervBase", "RezervBase");
        var knownGeometry = config.ResolveGeometry("RezervBase", "RezervBase");
        var zones = config.ResolveZones(map, map);
        Check(zones.Value.BuiltinZones.Count == 0 && zones.Value.CustomZones.Count == 0,
            "Unknown map starts with empty zone defaults, without a known-map fallback");
        Check(!zones.Value.Convergence.Enabled && !WaypointConfig.DefaultConvergenceFor(map).Enabled,
            "Unknown map convergence remains disabled");
        var geometry = config.ResolveGeometry(map, map);
        Check(geometry.CellSize == 75 && geometry.Min.x == 0 && geometry.Min.y == 0
            && geometry.Max.x == 0 && geometry.Max.y == 0, "Unknown grid is fitted to scene, no foreign bounds");
        Check(ReferenceEquals(zones, config.ResolveZones(map, map)), "Repeat lookup keeps its local config");
        zones.Reload();
        Check(zones.Value.BuiltinZones.Count == 0, "Generated unknown-map JSON reloads");
        Check(ReferenceEquals(knownZones, config.ResolveZones("RezervBase", "RezervBase"))
            && ReferenceEquals(knownGeometry, config.ResolveGeometry("RezervBase", "RezervBase")),
            "Unknown map does not overwrite supported-map configuration");
        var rush = new RushSettings();
        Check(rush.Points(map).Count == 0 && rush.Points(map + "@variant").Count == 0,
            "Unknown map/variant has no unrelated Rush/Sniper targets");
        var global = new MapBehaviorOverride { SleepDistance = 300 };
        var overrides = new Dictionary<string, MapBehaviorOverride> {
            ["RezervBase"] = new() { SleepDistance = 120 }
        };
        Check(MapBehaviorOverride.Resolve(overrides, "RezervBase", "RezervBase", global).SleepDistance == 120
            && MapBehaviorOverride.Resolve(overrides, map, map, global).SleepDistance == 300,
            "Unknown map uses globals without retaining previous map overrides");
        Check(FloorCatalog.For(map) == null && NativeFloorResolver.Resolve(map, [new(0, 10, 0)]) == null,
            "Old and fixed collectors both resolve missing catalogue to unrestricted metadata");
        Check(FloorCatalog.Matches(map, null, 0, 100, 0) && FloorSelection.IsKnown(map, null),
            "No catalogue accepts an unrestricted selection");
        Check(!FloorCatalog.Matches(map, "base", 0, 0, 0) && !FloorSelection.IsKnown(map, "base"),
            "Unknown named floor does not accidentally match a different map");
        foreach (var supported in Orbit.Server.Zones.ZoneStoreService.MapIds)
            Check(FloorCatalog.For(supported)?.Floors.Length > 0,
                "Supported editor map has a usable catalogue: " + supported);
        RequestHandler.Fail = false;
        RequestHandler.Send = null;
        RequestHandler.Requests.Clear();
        var client = new WaypointSystem();
        var before = client.Collect("Woods", new Zone { name = "SharedName", Spawns = [new() { Position = new(0, 0, 0) }] });
        var unknown = client.Collect(map, new Zone { name = "SharedName", ForbidPointRead = true });
        var after = client.Collect("Woods", new Zone { name = "SharedName", Spawns = [new() { Position = new(0, 0, 0) }] });
        Check(before["SharedName"] == "base" && unknown["SharedName"] == null && after["SharedName"] == "base",
            "Known/unknown/known raids do not retain one another's floor metadata");
        Check(RequestHandler.Requests.Count == 2, "Only known raids post metadata in map transition");
        Check(client.Collect(map).Count == 0 && RequestHandler.Requests.Count == 2,
            "Unknown map with no native zones safely skips reporting");
        Check(Orbit.Looting.WeaponSwap.MapWeaponWeights.Resolve(map).Ergo == 1,
            "Weapon scoring retains the balanced fallback");
        Console.WriteLine($"PASS {checks} unknown-map continuation checks (Unity scene not executed)");
    }
}
