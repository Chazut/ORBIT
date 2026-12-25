using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Orbit.Zones;
#if SPT5
using Orbit.Helpers;
using System.Text.Json;
using System.Text.Json.Serialization;
using SPTushonka.Common.Http;
#else
using Newtonsoft.Json;
using SPT.Common.Http;
#endif

namespace Orbit.Systems;

public partial class WaypointSystem
{
    private Dictionary<string, string> CollectNativeZoneFloors()
    {
        var result = new Dictionary<string, string>();
#if SPT5
        var hasCatalog = !string.IsNullOrEmpty(_mapId) && FloorCatalog.For(_mapId) != null;
#else
        var hasCatalog = !string.IsNullOrEmpty(_zoneKey) && FloorCatalog.For(_zoneKey) != null;
#endif
        foreach (var zone in _botsController.BotSpawner._allBotZones)
        {
            if (zone == null) continue;
            if (!hasCatalog)
            {
                // Keep an unrestricted entry for every native zone used by advection.
                result[zone.name] = null;
                continue;
            }
            var points = new List<NativeFloorPoint>();
            foreach (var spawn in zone.SpawnPoints)
            {
                var p = spawn.Position;
                points.Add(new NativeFloorPoint(p.x, p.y, p.z));
            }
            if (zone.PatrolWays != null)
                foreach (var way in zone.PatrolWays)
                {
                    if (way?.Points == null) continue;
                    foreach (var point in way.Points)
                    {
                        if (point == null) continue;
                        var p = point.Position;
                        points.Add(new NativeFloorPoint(p.x, p.y, p.z));
                        for (var i = 0; i < point.SubPointsCount; i++)
                        {
                            var sub = point.GetSubPoint(i);
                            if (sub == null) continue;
                            p = sub.Position;
                            points.Add(new NativeFloorPoint(p.x, p.y, p.z));
                        }
                    }
                }
#if SPT5
            var floors = NativeFloorResolver.Resolve(_mapId, points);
#else
            var floors = NativeFloorResolver.Resolve(_zoneKey, points);
#endif
            result[zone.name] = floors;
#if SPT5
            if (floors == null) Log.Warning($"ZONE NATIVE: map={_mapId} zone={zone.name} floors=unknown points={points.Count}");
            else Log.Info($"ZONE NATIVE: map={_mapId} zone={zone.name} floors={floors} points={points.Count}");
#else
            if (floors == null) Log.Warning($"ZONE NATIVE: map={_zoneKey} zone={zone.name} floors=unknown points={points.Count}");
            else Log.Info($"ZONE NATIVE: map={_zoneKey} zone={zone.name} floors={floors} points={points.Count}");
#endif
        }
        if (!hasCatalog)
        {
#if SPT5
            Log.Info($"ZONE NATIVE: map={_mapId} editor sync skipped (no floor catalog)");
#else
            Log.Info($"ZONE NATIVE: map={_zoneKey} editor sync skipped (no floor catalog)");
#endif
            return result;
        }
        // Only immutable JSON crosses to the HTTP continuation; no Unity objects on background threads.
#if SPT5
        _ = ReportNativeZoneFloors(OrbitJson.Serialize(new
            { MapId = _mapId, CatalogRevision = FloorCatalog.RevisionFor(_mapId), Floors = result }));
#else
        _ = ReportNativeZoneFloors(JsonConvert.SerializeObject(new
            { MapId = _zoneKey, CatalogRevision = FloorCatalog.RevisionFor(_zoneKey), Floors = result }));
#endif
        return result;
    }

    private static async Task ReportNativeZoneFloors(string json)
    {
        try
        {
            await RequestHandler.PostJsonAsync("/orbit/zones/native-floors", json);
        }
        catch (Exception ex)
        {
            Log.Warning($"ZONE NATIVE: editor sync failed: {ex.Message}; in-game native floors remain active");
        }
    }
}
