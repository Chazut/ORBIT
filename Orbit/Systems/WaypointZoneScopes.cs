using System;
using System.Collections.Generic;
using Orbit.Entities;
using Orbit.Helpers;
using Orbit.Navigation;
using Orbit.Zones;
using UnityEngine;

namespace Orbit.Systems;

public partial class WaypointSystem
{
    private void LogZoneScopes()
    {
        var types = 0;
        var floors = 0;
        foreach (var zone in _zones)
        {
            if (zone.Scope?.BotTypes != null) types++;
            if (string.IsNullOrEmpty(zone.Scope?.FloorId)) continue;
            floors++;
#if SPT5
            if (!FloorSelection.IsKnown(_mapId, zone.Scope.FloorId))
                Log.Warning($"ZONE SCOPE: unknown floor '{zone.Scope.FloorId}' on {_mapId}; zone has no eligible destination");
        }
        Log.Info($"ZONE SCOPE: loaded map={_mapId} zones={_zones.Count} typeFilters={types} floorFilters={floors}");
#else
            if (!FloorSelection.IsKnown(_zoneKey, zone.Scope.FloorId))
                Log.Warning($"ZONE SCOPE: unknown floor '{zone.Scope.FloorId}' on {_zoneKey}; zone has no eligible destination");
        }
        Log.Info($"ZONE SCOPE: loaded map={_zoneKey} zones={_zones.Count} typeFilters={types} floorFilters={floors}");
#endif
    }

    public bool MatchesZoneFloor(string floorId, Vector3 position)
#if SPT5
        => FloorCatalog.Matches(_mapId, floorId, position.x, position.y, position.z);
#else
        => FloorCatalog.Matches(_zoneKey, floorId, position.x, position.y, position.z);
#endif

    private readonly ZoneFloorArrival _floorArrival = new();

    public bool MatchesZoneFloorAtTarget(string floorId, Vector3 target, Vector3 position)
#if SPT5
        => _floorArrival.Matches(_mapId, floorId, target, position);
#else
        => _floorArrival.Matches(_zoneKey, floorId, target, position);
#endif

    public bool HasReachedZoneFloor(Squad squad, Waypoint target, Vector3 position)
    {
        if (target == null || target.Category == WaypointCategory.Quest || target.Category == WaypointCategory.Exfil) return true;
        var selection = ZoneFloorForCell(squad, WorldToCell(target.Position));
#if SPT5
        if (target.Category == WaypointCategory.Synthetic && target.RecoveryPatrolFloor is { } current)
            return squad is { Size: 1, ExtractRequested: false }
                && squad.MainObjectives?.Exists(main => !main.Completed) != true
                && WorldToCell(position) == WorldToCell(target.Position)
                && FloorSelection.IsKnown(_mapId, selection)
                && MatchesZoneFloor(current, target.Position) && MatchesZoneFloor(current, position);
#endif
        if (string.IsNullOrEmpty(selection)) return true;
#if SPT5
        var targetFloor = FloorCatalog.For(_mapId)?.Resolve(target.Position.x, target.Position.y, target.Position.z);
#else
        var targetFloor = FloorCatalog.For(_zoneKey)?.Resolve(target.Position.x, target.Position.y, target.Position.z);
#endif
        // Several native floors are allowed for routing, but arrival must reach this target's floor.
        return targetFloor != null && FloorSelection.Contains(selection, targetFloor)
            && MatchesZoneFloorAtTarget(targetFloor, target.Position, position);
    }

    public bool HasReachedObjectiveFloor(Agent agent, Waypoint target, Vector3 position)
    {
        var squad = agent?.Squad;
        // Managed destinations own their floor, even where unrelated global zones overlap.
        if (target != null && (target.Category == WaypointCategory.Corpse || target.IsAirdrop
            || squad?.CorpseEscort.IsEscortWaypoint(target) == true
            || squad?.Camp?.Owns(agent) == true
            || squad?.Camp?.Approach?.Owns(agent) == true
            || squad?.Rush?.Owns(agent) == true || squad?.Operation?.Owns(agent) == true
            || squad?.MainApproach.Owns(agent) == true))
        {
            var anchor = target.Category == WaypointCategory.Corpse && target.Target is EFT.Interactive.Corpse body && body != null
                ? LootVisibility.BodyPosition(body) : target.Position;
#if SPT5
            var floor = FloorCatalog.For(_mapId)?.Resolve(anchor.x, anchor.y, anchor.z);
#else
            var floor = FloorCatalog.For(_zoneKey)?.Resolve(anchor.x, anchor.y, anchor.z);
#endif
            return floor == null || MatchesZoneFloorAtTarget(floor, anchor, position);
        }
        return HasReachedZoneFloor(squad, target, position);
    }

    private float ZoneStrength(Zone zone, Vector2 coords)
    {
        var radius = zone.Radius * ServerConfig.Zones.ZoneRadiusScale;
        if (radius <= 0f) return 0f;
        var fraction = Mathf.Clamp01(1f - Vector2.Distance(zone.Coords, coords) * _cellSize / radius);
        return Mathf.Pow(fraction, zone.Decay * ServerConfig.Zones.ZoneFalloffScale)
            * zone.Force * ServerConfig.Zones.ZoneForceScale;
    }

    private Vector2 ScopedAttraction(Squad squad, Vector2Int coords)
    {
        if (squad?.Leader == null || squad.ExtractRequested) return Vector2.zero;
        var kind = ZoneBotType.For(squad.Leader.Bot);
        var force = Vector2.zero;
        foreach (var zone in _zones)
        {
            if (!zone.IsScoped || !zone.Scope.Allows(kind)) continue;
            // Attract toward an upstairs destination even while the bot is downstairs.
            // Repulsion is local to the configured floor, so it cannot push the floor below away.
            if (zone.Force < 0f && !MatchesZoneFloor(zone.Scope.FloorId, squad.Leader.Position)) continue;
#if SPT5
            if (!FloorSelection.IsKnown(_mapId, zone.Scope.FloorId)) continue;
#else
            if (!FloorSelection.IsKnown(_zoneKey, zone.Scope.FloorId)) continue;
#endif
            force += ZoneStrength(zone, coords) * (zone.Coords - (Vector2)coords).normalized;
        }
        return force;
    }

    // A floor applies to a destination cell, never to the bot's starting height. Main objectives
    // keep their chosen floor; ordinary routing uses the strongest positive scoped hotspot here.
    private string ZoneFloorForCell(Squad squad, Vector2Int coords)
    {
        if (squad?.Leader == null || squad.ExtractRequested) return null;
        if (squad.MainObjectives != null)
            foreach (var main in squad.MainObjectives)
                // Null means all floors, not missing information to borrow from another zone.
                if (main.CanPursue(squad.MainObjectives) && main.Type == MainObjectiveType.Kills
                    && main.CellCoords == coords) return main.ZoneFloorId;
        var kind = ZoneBotType.For(squad.Leader.Bot);
        var best = 0f;
        string floor = null;
        foreach (var zone in _zones)
        {
            // An all-floor zone competes on strength too. Otherwise a distant base-only
            // zone can rule out every upstairs target in the centre of the Resort.
            if (zone.Scope == null || !zone.Scope.Allows(kind)) continue;
            // Use the closest point in this cell: a small zone near a cell corner still has a floor.
            var closest = new Vector2(Mathf.Clamp(zone.Coords.x, coords.x - .5f, coords.x + .5f),
                Mathf.Clamp(zone.Coords.y, coords.y - .5f, coords.y + .5f));
            var strength = ZoneStrength(zone, closest);
            if (strength <= 0f || strength < best) continue;
            if (strength == best && !string.IsNullOrEmpty(floor)) continue;
            best = strength;
            floor = zone.Scope.FloorId;
        }
        return floor;
    }

    private bool MatchesDestinationFloor(string floor, Waypoint waypoint)
        => waypoint.Category == WaypointCategory.Quest || waypoint.Category == WaypointCategory.Exfil
            || MatchesZoneFloor(floor, waypoint.Position);

    private float ScopedWaypointWeight(Squad squad, Waypoint waypoint)
    {
        if (squad?.Leader == null || squad.ExtractRequested) return 1f;
        if (waypoint.Category == WaypointCategory.Quest || waypoint.Category == WaypointCategory.Exfil) return 1f;
        var kind = ZoneBotType.For(squad.Leader.Bot);
        var coords = WorldToCellCentered(new Vector2(waypoint.Position.x, waypoint.Position.z));
        var strength = 0f;
        foreach (var zone in _zones)
            if (zone.IsScoped && zone.Scope.Allows(kind) && MatchesZoneFloor(zone.Scope.FloorId, waypoint.Position))
                strength += ZoneStrength(zone, coords);
        // A repeller changes preference, it is not a wall or a permanent exclusion.
        return Mathf.Exp(Mathf.Clamp(strength, -5f, 5f));
    }

    private void LogScopedPick(Squad squad, Vector2Int coords, Waypoint pick)
    {
        var floor = ZoneFloorForCell(squad, coords);
        if (!string.IsNullOrEmpty(floor))
            Log.Debug($"ZONE SCOPE: {squad} type={ZoneBotType.For(squad.Leader.Bot)} floor={floor} picked {pick} Y={pick.Position.y:F2}");
    }

    public readonly struct ZoneAnchor(Vector3 position, string floorId, Vector3 center = default, float radius = 0)
    {
        public readonly Vector3 Position = position;
        public readonly string FloorId = floorId;
        public readonly Vector3 Center = center;
        public readonly float Radius = radius;
    }

    public List<ZoneAnchor> GetPositiveForceZoneAnchors(Squad squad)
    {
        var result = new List<ZoneAnchor>();
        foreach (var _ in ProbeZoneAnchors(squad, result)) { }
        return result;
    }

    // Each suspended squad owns its candidate list. Never retain a live cell enumerator
    // across frames: pickups can disappear while another squad is being serviced.
    internal IEnumerable<bool> ProbeZoneAnchors(Squad squad, List<ZoneAnchor> result)
    {
        var candidates = new List<Waypoint>();
        var kind = ZoneBotType.For(squad.Leader?.Bot);
        foreach (var zone in _zones.ToArray())
        {
            if (!zone.KillMains || (zone.Scope != null && !zone.Scope.Allows(kind))) continue;
            var floor = zone.Scope?.FloorId;
            if (string.IsNullOrEmpty(floor))
            {
                result.Add(new ZoneAnchor(zone.WorldPosition, null, zone.WorldPosition, zone.Radius * ServerConfig.Zones.ZoneRadiusScale));
                continue;
            }
            // Keep the actual floor's reachable POI as anchor. Sampling Y=0 can pick the wrong storey.
            candidates.Clear();
            var radius = zone.Radius * ServerConfig.Zones.ZoneRadiusScale;
            var center = WorldToCell(zone.WorldPosition);
            var window = Mathf.CeilToInt(radius / _cellSize);
            for (var x = Math.Max(0, center.x - window); x <= Math.Min(_gridSize.x - 1, center.x + window); x++)
            for (var y = Math.Max(0, center.y - window); y <= Math.Min(_gridSize.y - 1, center.y + window); y++)
                foreach (var point in _cells[x, y].Waypoints)
                {
                    if (point.Category == WaypointCategory.Quest || point.Category == WaypointCategory.Exfil) continue;
                    if (XzDistanceSqr(zone.WorldPosition, point.Position) > radius * radius) continue;
                    if (!MatchesZoneFloor(floor, point.Position)) continue;
                    if (!SquadCanUseWaypoint(squad, squad.Leader.Bot.Profile.Info.Settings.Role.IsPMC(), point)) continue;
                    candidates.Add(point);
                }
            candidates.Sort((a, b) => XzDistanceSqr(a.Position, zone.WorldPosition).CompareTo(XzDistanceSqr(b.Position, zone.WorldPosition)));
            var found = false;
            for (var i = 0; i < Math.Min(8, candidates.Count); i++)
            {
                var point = candidates[i];
                if (!IsWaypointReachable(point, squad)) { yield return false; continue; }
#if SPT5
                var anchorFloor = FloorCatalog.For(_mapId)?.Resolve(point.Position.x, point.Position.y, point.Position.z);
#else
                var anchorFloor = FloorCatalog.For(_zoneKey)?.Resolve(point.Position.x, point.Position.y, point.Position.z);
#endif
                result.Add(new ZoneAnchor(point.Position, anchorFloor, zone.WorldPosition, zone.Radius * ServerConfig.Zones.ZoneRadiusScale));
                found = true;
                yield return true;
                break;
            }
            if (!found) Log.Debug($"ZONE SCOPE: {squad} floor={floor} has no reachable kill anchor near {zone.WorldPosition}");
        }
    }
}
