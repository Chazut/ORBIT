using System.Collections.Generic;
using EFT;
using Orbit.Entities;
using Orbit.Helpers;
using Orbit.Navigation;
#if SPT5
using Orbit.Zones;
#endif
using UnityEngine;
using UnityEngine.AI;

namespace Orbit.Systems;

public partial class WaypointSystem
{
    private static bool CanPatrolLocally(DispatchSearch search)
    {
        var leader = search.Leader;
        var squad = search.Squad;
        return squad is { Size: 1, ExtractRequested: false } && IsSquadIslanded(squad)
            && !leader.SoloExtractRequested && !leader.Bot.Profile.WillBeAPlayerScav()
            && leader.Bot.SpawnBotZone != null && !leader.PatrolCare.Surgery.Requested
            && leader.Bot.Memory is { IsUnderFire: false, GoalEnemy: null } && Time.time >= squad.GhostFightUntil
            && leader.Objective.Status is not (ObjectiveStatus.Looting or ObjectiveStatus.Extracting)
            && leader.LootHandler?.LootTaskRunning != true;
    }

    // A native patrol point is useful even when there is no path off the island.
    // Keep these destinations private and let normal movement take the bot there.
    private IEnumerable<Waypoint> SearchLocalPatrol(DispatchSearch search)
    {
        var progress = search.Leader.Stuck.SpawnProgress;
        if (!progress.PatrolDue(search.Origin, Time.time)) yield break;
        var zone = search.Leader.Bot.SpawnBotZone;
        var candidates = new List<Vector3>();
        if (zone.PatrolWays != null)
            foreach (var way in zone.PatrolWays)
            {
                if (way?.PatrolType != PatrolType.patrolling || way.Points == null) continue;
                foreach (var point in way.Points)
                    if (point != null && ScavPatrol.WithinZone(search.Origin, point.Position))
                        candidates.Add(point.Position);
            }
        foreach (var spawn in zone.SpawnPoints)
            if (spawn != null && ScavPatrol.WithinZone(search.Origin, spawn.Position))
                candidates.Add(spawn.Position);

        const int budget = 8;
        var radialCount = 0;
#if SPT5
        // Give every native point a turn before sharing the existing budget.
        // A zone with no nearby points gets a second chance after the first cooldown.
        var misses = progress.PatrolMisses;
        if (misses > 0 && (candidates.Count == 0 || misses >= 2 && misses * budget >= candidates.Count))
            radialCount = 4;
#endif
        var nativeCount = Mathf.Min(budget - radialCount, candidates.Count);
        for (var i = 0; i < nativeCount + radialCount; i++)
        {
            yield return null;
            if (!CanPatrolLocally(search)) yield break;
#if SPT5
            var radial = i >= nativeCount;
            var candidate = radial
                ? PatrolProbe(search.Origin, search.Squad.Id + misses, i - nativeCount)
                : candidates[progress.NextPatrolIndex(candidates.Count)];
#else
            var candidate = candidates[progress.NextPatrolIndex(candidates.Count)];
#endif
            if (!NavMesh.SamplePosition(candidate, out var hit, 1.5f, NavMesh.AllAreas)
                || !ScavPatrol.WithinZone(search.Origin, hit.position)
                || !IsValidCell(WorldToCell(hit.position)) || DangerZones.IsInside(hit.position)) continue;
#if SPT5
            if (radial && WorldToCell(hit.position) != WorldToCell(search.Origin)) continue;
#endif
            search.Queries++;
            if (!IsReachableFromPosition(search.Origin, hit.position)) continue;
            var corners = _reachabilityScratchPath.corners;
            if (!ScavPatrol.SafeRoute(search.Origin, hit.position, corners)) continue;
            // A locked door can be far from the endpoint on a winding route.
            var doors = CollectNearbyLockedDoors(search.Origin, ScavPatrol.MaxRouteLength + 2f);
            if (doors != null && doors.Exists(door => LockedDoorPath.Crosses(door, corners))) continue;
            var target = CreateVirtualWaypoint(hit.position, ScavPatrol.Tag);
            var floor = ZoneFloorForCell(search.Squad, WorldToCell(hit.position));
            if (!MatchesDestinationFloor(floor, target))
            {
#if SPT5
                if (!radial || misses < 2 || !TryStayOnCurrentFloor(search, target, floor, corners)) continue;
#else
                continue;
#endif
            }
            search.LocalPatrol = true;
            yield return target;
            yield break;
        }
        progress.PatrolFailed(search.Origin, Time.time);
    }

#if SPT5
    // A hotspot on another storey can cover the whole cell. After repeated
    // failures a private walk may stay on this floor without visiting the hotspot.
    private bool TryStayOnCurrentFloor(DispatchSearch search, Waypoint target, string preference, Vector3[] corners)
    {
        if (search.Squad.MainObjectives?.Exists(main => !main.Completed) == true
            || string.IsNullOrEmpty(preference) || !FloorSelection.IsKnown(_mapId, preference)) return false;
        var map = FloorCatalog.For(_mapId);
        var actor = search.Leader.Position;
        var floor = map?.Resolve(actor.x, actor.y, actor.z);
        if (floor == null || FloorSelection.Contains(preference, floor)
            || WorldToCell(actor) != WorldToCell(target.Position)) return false;

        bool SameFloor(Vector3 p) => map.Resolve(p.x, p.y, p.z) == floor;
        if (!SameFloor(search.Origin) || !SameFloor(target.Position)) return false;
        // Even a small ramp can cross a catalogue boundary inside SafeRoute's height limit.
        for (var i = 0; i < corners.Length; i++)
        {
            if (!SameFloor(corners[i])) return false;
            if (i == 0) continue;
            var length = Vector3.Distance(corners[i - 1], corners[i]);
            for (float step = 2f; step < length; step += 2f)
                if (!SameFloor(Vector3.Lerp(corners[i - 1], corners[i], step / length))) return false;
        }
        target.RecoveryPatrolFloor = floor;
        return true;
    }

    private static Vector3 PatrolProbe(Vector3 origin, int phase, int index)
    {
        // Rotate the four bearings between retries without consuming gameplay RNG.
        var angle = (phase % 4 * .125f + index * .5f) * Mathf.PI;
        var radius = index % 2 == 0 ? 18f : 20f;
        return origin + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * radius;
    }
#endif
}
