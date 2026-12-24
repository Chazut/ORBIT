using System.Collections.Generic;
using EFT;
using Orbit.Entities;
using Orbit.Helpers;
using Orbit.Navigation;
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

        var count = Mathf.Min(8, candidates.Count);
        for (var i = 0; i < count; i++)
        {
            yield return null;
            if (!CanPatrolLocally(search)) yield break;
            var candidate = candidates[progress.NextPatrolIndex(candidates.Count)];
            if (!NavMesh.SamplePosition(candidate, out var hit, 1.5f, NavMesh.AllAreas)
                || !ScavPatrol.WithinZone(search.Origin, hit.position)
                || !IsValidCell(WorldToCell(hit.position)) || DangerZones.IsInside(hit.position)) continue;
            search.Queries++;
            if (!IsReachableFromPosition(search.Origin, hit.position)) continue;
            var corners = _reachabilityScratchPath.corners;
            if (!ScavPatrol.SafeRoute(search.Origin, hit.position, corners)) continue;
            // A locked door can be far from the endpoint on a winding route.
            var doors = CollectNearbyLockedDoors(search.Origin, ScavPatrol.MaxRouteLength + 2f);
            if (doors != null && doors.Exists(door => LockedDoorPath.Crosses(door, corners))) continue;
            var target = CreateVirtualWaypoint(hit.position, ScavPatrol.Tag);
            if (!MatchesDestinationFloor(ZoneFloorForCell(search.Squad, WorldToCell(hit.position)), target)) continue;
            search.LocalPatrol = true;
            yield return target;
            yield break;
        }
        progress.PatrolFailed(search.Origin, Time.time);
    }
}
