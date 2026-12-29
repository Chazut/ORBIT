using System.Collections.Generic;
using Comfort.Common;
using EFT;
using EFT.Interactive;
using Orbit.Entities;
using Orbit.Helpers;
using Orbit.Navigation;
using Orbit.Settings;
using UnityEngine;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

namespace Orbit.Systems;

public partial class WaypointSystem
{
    internal System.Func<Agent, Vector3, MainObjective, bool> TrySniperRelocation;
    internal System.Func<Agent, Vector3, bool> TrySniperTransit;
    private List<RushPoint> _rushPoints;
    private Dictionary<string, Door> _rushDoors;
    private readonly Dictionary<string, Audio.SpatialSystem.SpatialAudioPortal> _rushPortals = new();
    private readonly Dictionary<Waypoint, string> _rushCorpses = new();
    internal static float RushRaidSeconds => (float)(Singleton<AbstractGame>.Instance?.GameTimer?.PastTime.TotalSeconds ?? double.PositiveInfinity);

    private Door _voronLootDoor;

    private void InitializeRush()
    {
#if SPT5
        _rushPoints = ServerConfig.Rush.Points(_mapId);
#else
        _rushPoints = ServerConfig.Rush.Points(_zoneKey);
#endif
        _rushDoors = new();
        _rawLockedDoors = new();
        // Reuse the gatherer's scene inventory where possible; this scan is once per raid, never per squad.
        foreach (var door in Object.FindObjectsOfType<Door>(true))
        {
            if (!string.IsNullOrEmpty(door.Id)) _rushDoors[door.Id] = door;
            if (door.DoorState == EDoorState.Locked) _rawLockedDoors.Add(door);
        }
        if (string.Equals(RecordedMap, "Shoreline", System.StringComparison.OrdinalIgnoreCase))
            _rushDoors.TryGetValue(VoronEntranceRoute.MarkedDoorId, out _voronLootDoor);
        foreach (var portal in Object.FindObjectsOfType<Audio.SpatialSystem.SpatialAudioPortal>(true))
        {
            if (portal.FrontRoom != null && !portal.FrontRoom.IsOutdoor) _mappedLootRooms.Add(portal.FrontRoom);
            if (portal.BackRoom != null && !portal.BackRoom.IsOutdoor) _mappedLootRooms.Add(portal.BackRoom);
            if (!string.IsNullOrEmpty(portal.DoorID) && _rushDoors.TryGetValue(portal.DoorID, out var door)
                && (portal.transform.position - door.transform.position).sqrMagnitude < 225f)
                _rushPortals[portal.DoorID] = portal;
        }
    }

    internal Door RushDoor(string id) => _rushDoors.TryGetValue(id, out var door) ? door : null;
    internal System.Func<Agent, Door, bool> OpenRushDoor;
    internal System.Func<Agent, Door, Vector3, bool> CrossOpenDoor;
    internal System.Func<Agent, Vector3[], bool> WalkPhysical;

    internal bool TarconePortal(Door door, out Vector3 center)
    {
        center = default;
        if (door == null || !_rushPortals.TryGetValue(door.Id, out var link) || link == null
            || link.portalCollider == null) return false;
        var box = link.portalCollider;
        center = box.transform.TransformPoint(box.center);
        return true;
    }

    internal bool TarconeAvailable(Agent actor, Waypoint item) =>
        item.Target != null && !actor.ValueSkippedPoiIds.Contains(item.Id) && !IsClaimedByOther(item.Id, actor.Id)
        && Orbit.Tasks.Actions.GotoObjectiveAction.IsLootableForAgent(actor, item) && MarkedLootRemains(item);

    internal MarkedRoomScope MarkedRoom(RushPoint point)
    {
        if (_voronLootDoor != null && point.DoorId == _voronLootDoor.Id)
            return new MarkedRoomScope(VoronEntranceRoute.RoomStand, 9f, VoronEntranceRoute.InLootRoom, "VoronHideout interior");
        SpatialAudioRoom selected = null;
        if (_rushPortals.TryGetValue(point.DoorId, out var portal) && portal != null)
        {
            // The dedicated room is smaller than its adjoining corridor or outdoor volume.
            foreach (var room in new[] { portal.FrontRoom, portal.BackRoom })
                if (room != null && !room.IsOutdoor && room.Bounds.size.sqrMagnitude > 0
                    && (selected == null || room.RoomSize < selected.RoomSize)) selected = room;
        }
        var scope = new MarkedRoomScope(new Vector3(point.LootX, point.LootY, point.LootZ), point.Radius, selected);
        // The Tarcone key opens a hallway. The PCs and safe are in two separate native
        // rooms adjoining that hallway. Only include offices accessible in this raid.
        if (point.DoorId == TarconeWalk.DoorId && selected != null)
        {
            foreach (var id in TarconeWalk.Offices) IncludeOffice(id);
        }
        return scope;

        void IncludeOffice(string id)
        {
            if (!_rushPortals.TryGetValue(id, out var link) || link == null ||
                !_rushDoors.TryGetValue(id, out var door) || door == null) return;
            scope.IncludeOffice(selected, link.FrontRoom, link.BackRoom, link.portalCollider, door.DoorState);
        }
    }
    internal void RegisterRushCorpse(Waypoint corpse, string role)
    {
#if SPT5
        if (corpse != null && RushDefaults.IsBossRushTarget(_mapId, role)) _rushCorpses[corpse] = role;
#else
        if (corpse != null && RushDefaults.IsBossRushTarget(_zoneKey, role)) _rushCorpses[corpse] = role;
#endif
    }

    internal void RememberRushBossKill(Squad squad, Waypoint corpse, string role)
    {
#if SPT5
        if (RushDefaults.IsBossRushTarget(_mapId, role)) squad.BossLoot.RememberKill(role, corpse);
#else
        if (RushDefaults.IsBossRushTarget(_zoneKey, role)) squad.BossLoot.RememberKill(role, corpse);
#endif
    }

    internal MainObjective RollRushMain(Squad squad)
    {
        var cfg = ServerConfig.Rush;
        if (!cfg.Allows(squad.Leader?.BotCategory) || squad.Leader.Bot.Profile.WillBeAPlayerScav()) return null;
        var style = cfg.Style(squad.Personality?.Archetype.ToString());
        if (style.Chance <= 0 || style.Chance < 1 && Random.value >= style.Chance) return null;
        var pools = new Dictionary<string, List<RushPoint>>();
        var scoped = false;
        if (style.Weight("Sniper", RushRaidSeconds) > 0)
            foreach (var member in squad.Members)
                if (SniperEquipment.Eligible(member, cfg.SniperMinZoom)) { scoped = true; break; }
        foreach (var point in _rushPoints)
        {
            if (!point.Enabled || point.Weight <= 0 || style.Weight(point.Kind, RushRaidSeconds) <= 0) continue;
            if (point.Kind == "Sniper" && !scoped) continue;
            var position = new Vector3(point.X, point.Y, point.Z);
            if (point.Kind == "Spawn" && (position - squad.SpawnPosition).sqrMagnitude < Mathf.Pow(cfg.OwnSpawnExclusion + point.Radius, 2)) continue;
#if SPT5
            if (point.Kind == "Boss" && !RushDefaults.IsBossRushTarget(_mapId, point.Boss)) continue;
            if (point.Kind == "Marked" && (!RushDefaults.IsMarkedRushTarget(_mapId, point.DoorId)
#else
            if (point.Kind == "Boss" && !RushDefaults.IsBossRushTarget(_zoneKey, point.Boss)) continue;
            if (point.Kind == "Marked" && (!RushDefaults.IsMarkedRushTarget(_zoneKey, point.DoorId)
#endif
                || RushDoor(point.DoorId) == null || !MultiStepAccess.CanForceUnlock(RushDoor(point.DoorId)))) continue;
            if (!pools.TryGetValue(point.Kind, out var pool)) pools[point.Kind] = pool = new();
            pool.Add(point);
        }
        string kind = null;
        var total = 0f;
        foreach (var pair in pools)
        {
            var weight = style.Weight(pair.Key, RushRaidSeconds);
            total += weight;
            if (kind == null || Random.value * total < weight) kind = pair.Key;
        }
        if (kind == null) return null;
        var points = pools[kind];
        if (kind is "Marked" or "Custom" or "Boss" or "Sniper")
        {
            RushPoint chosen = null;
            total = 0;
            // One resident boss is selected; every configured site for that boss is searched.
            foreach (var p in points)
            { total += p.Weight; if (chosen == null || Random.value * total < p.Weight) chosen = p; }
            points = kind == "Boss" ? points.FindAll(p => p.Boss == chosen.Boss) : new() { chosen };
        }
        var plan = new RushPlan(kind, points, style.SearchScale, style);
        var first = points[0];
        var main = new MainObjective { Type = MainObjectiveType.Rush, Rush = plan,
            Position = new Vector3(first.X, first.Y, first.Z), ZoneFloorId = first.FloorId };
        main.CellCoords = WorldToCell(main.Position);
        plan.Main = main;
        return main;
    }

    internal bool TickRush(Squad squad, bool combat)
    {
        // Knowledge belongs to the squad, so a killer's death cannot erase it. Also
        // handle a kill after the live boss was spotted and the search already ended.
        if (squad.MainObjectives != null)
            foreach (var main in squad.MainObjectives)
                if (main.Rush is { Kind: "Boss" } boss && (!main.Completed || boss.Status == "boss seen")
                    && squad.BossLoot.TryGetKill(boss.BossRole, out var body))
                {
                    boss.End(squad, this, "boss killed by squad");
                    squad.BossLoot.Enqueue(squad, body);
                }
        if (squad.BossLoot.Tick(squad, this, combat)) return true;
        if (squad.Rush == null && squad.MainObjectives != null)
            foreach (var main in squad.MainObjectives)
                if (!main.Completed && main.Rush != null) { squad.Rush = main.Rush; break; }
        if (squad.Rush == null) return false;
        using var timing = PerformanceJournal.Measure(TransitionPhase.StrategyObjectives, "rush-objective", this, squad.Id);
        var result = squad.Rush.Tick(squad, this, combat);
        if (squad.Rush.Main.Completed)
        {
            var marked = squad.Rush.Kind == "Marked";
            squad.Rush = null;
            if (marked) Orbit.Tasks.Actions.LootContainerAction.ReevaluateLootDeparture(squad);
        }
        return squad.BossLoot.Tick(squad, this, combat) || result;
    }

    internal string PerceivedRushBoss(Squad squad, string role, out Waypoint corpse)
    {
        corpse = null;
        foreach (var member in squad.Members)
        {
            if (member.Bot.IsDead || member.SoloExtractRequested) continue;
            // Boss Rush discovery is a proximity rule, independent of awake/Ghost
            // vision. Keep it local to the member's floor, including indoors.
            foreach (var pair in _rushCorpses)
            {
                if (pair.Key.Target is not Corpse body || body == null || pair.Value != role) continue;
                var delta = body.transform.position - member.Position;
                if (delta.sqrMagnitude > 900f || Mathf.Abs(delta.y) > 2.5f) continue;
                corpse = pair.Key;
                return "boss body found";
            }
        }
        foreach (var member in squad.Members)
        {
            if (!member.IsActive || member.Bot.IsDead || member.SoloExtractRequested) continue;
            var enemies = member.Bot.EnemiesController?.EnemyInfos;
            if (enemies != null)
                foreach (var enemy in enemies.Values)
                    if (enemy.IsVisible && enemy.Person?.Profile?.Info?.Settings?.Role.ToString() == role)
                        return "boss seen";
        }
        return null;
    }
}
