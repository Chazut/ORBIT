using Orbit.Config;
using Orbit.Settings;
using Orbit.Zones;
using Orbit.Systems;
using SPTushonka.Common.Http;

// Only Unity value storage and random range storage are doubled here.
// Configuration loading/resolution, floor selection and HTTP collection use production code.
namespace UnityEngine
{
    public record struct Color(float r, float g, float b, float a);
    public record struct Vector3(float x, float y, float z);
    public record struct Quaternion(float x, float y, float z, float w);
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
        // SPT 5 ships the reworked Interchange layout directly under its native map id.
        var selected = config.ResolveZones("Interchange");
        Check(ReferenceEquals(selected, config.MapZones["Interchange"]), "Native map uses its own zones");
        var bounds = config.ResolveGeometry("Interchange");
        Check(bounds.Min.x == -433 && bounds.Min.y == -442 && bounds.Max.x == 598 && bounds.Max.y == 426,
            "Interchange retains the reworked map footprint");
        var unknownZones = config.ResolveZones("Interchange@unknown");
        Check(!ReferenceEquals(unknownZones, selected) && unknownZones.Value.BuiltinZones.Count == 0
            && ReferenceEquals(config.ResolveZones("Interchange"), selected),
            "Unknown ids have isolated zones and cannot change the native map");
        var knownZones = config.ResolveZones("RezervBase");
        var knownGeometry = config.ResolveGeometry("RezervBase");
        var zones = config.ResolveZones(map);
        Check(zones.Value.BuiltinZones.Count == 0 && zones.Value.CustomZones.Count == 0,
            "Unknown map starts with empty zone defaults, without a known-map fallback");
        Check(!zones.Value.Convergence.Enabled && !WaypointConfig.DefaultConvergenceFor(map).Enabled,
            "Unknown map convergence remains disabled");
        var geometry = config.ResolveGeometry(map);
        Check(geometry.CellSize == 75 && geometry.Min.x == 0 && geometry.Min.y == 0
            && geometry.Max.x == 0 && geometry.Max.y == 0, "Unknown grid is fitted to scene, no foreign bounds");
        Check(ReferenceEquals(zones, config.ResolveZones(map)), "Repeat lookup keeps its local config");
        zones.Reload();
        Check(zones.Value.BuiltinZones.Count == 0, "Generated unknown-map JSON reloads");
        Check(ReferenceEquals(knownZones, config.ResolveZones("RezervBase"))
            && ReferenceEquals(knownGeometry, config.ResolveGeometry("RezervBase")),
            "Unknown map does not overwrite supported-map configuration");
        var rush = new RushSettings();
        Check(rush.Points(map).Count == 0 && rush.Points(map + "@variant").Count == 0,
            "Unknown map/variant has no unrelated Rush/Sniper targets");
        var global = new MapBehaviorOverride { SleepDistance = 300 };
        var overrides = new Dictionary<string, MapBehaviorOverride> {
            ["RezervBase"] = new() { SleepDistance = 120 }
        };
        Check(MapBehaviorOverride.Resolve(overrides, "RezervBase", global).SleepDistance == 120
            && MapBehaviorOverride.Resolve(overrides, map, global).SleepDistance == 300,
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
