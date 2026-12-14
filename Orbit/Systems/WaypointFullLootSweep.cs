using System.Collections.Generic;
using EFT.Interactive;
using Orbit.Entities;
using Orbit.Navigation;
using Orbit.Tasks.Actions;
using UnityEngine;

namespace Orbit.Systems;

public partial class WaypointSystem
{
    internal static MainObjective EngagedLootSweep(Squad squad)
    {
        if (squad?.MainObjectives == null || squad.ExtractRequested) return null;
        foreach (var main in squad.MainObjectives)
            if (main.FullLootSweep && main.LootValueEnteredAt > 0f && !main.AreaReturnDeferred
                && main.CanPursue(squad.MainObjectives)) return main;
        return null;
    }

    internal bool CoveredByMainRoll(Squad squad, Waypoint point)
    {
        if (squad?.MainObjectives == null || point.Category is not (WaypointCategory.LooseLoot or WaypointCategory.ContainerLoot))
            return false;
        foreach (var main in squad.MainObjectives)
            if (main.Type == MainObjectiveType.LootValue && !main.Completed
                && (main.FullLootSweep || main.LootValueEnteredAt > 0f)
                && main.CellCoords == WorldToCell(point.Position)) return true;
        return false;
    }

    internal bool ReservedForFullLootSweep(Squad squad, Waypoint point)
    {
        if (squad?.MainObjectives == null || point.Category is not (WaypointCategory.LooseLoot or WaypointCategory.ContainerLoot))
            return false;
        foreach (var main in squad.MainObjectives)
            if (!main.Completed && main.FullLootSweep && main.CellCoords == WorldToCell(point.Position)) return true;
        return false;
    }

    // Claims and temporary access refusals delay a visit. Only finished, ineligible or
    // known-inaccessible points stop counting towards completion.
    internal bool SweepPointOutstanding(Squad squad, Waypoint point)
    {
        if (point.Category is not (WaypointCategory.ContainerLoot or WaypointCategory.LooseLoot)
            || point.Target == null || IsUnavailableLooseLoot(point) || squad.CompletedPoiIds.Contains(point.Id)
            || IsSquadKnownUnreachable(squad, point.Id) || HasFailedDoorOnPath(squad, point)) return false;
        if (point.LockedDoorsOnPath != null)
            foreach (var door in point.LockedDoorsOnPath)
                if (door != null && door.DoorState == EDoorState.Locked
                    && (!IsSquadPmc(squad) || !MultiStepAccess.CanForceUnlock(door))) return false;
        foreach (var member in squad.Members)
            if (member?.Bot != null && !member.Bot.IsDead && !member.ValueSkippedPoiIds.Contains(point.Id)
                && !member.AccessRejectedPoiIds.BlockedApproach(point.Id, member.Position, Time.time)
                && GotoObjectiveAction.IsLootableForAgent(member, point)) return true;
        return false;
    }

    internal Waypoint FindSweepPoint(Squad squad, Vector2Int cell, Agent member = null, HashSet<int> exclude = null)
    {
        if (!IsValidCell(cell) || !_cells[cell.x, cell.y].HasWaypoints) return null;
        var origin = member?.Position ?? squad.Leader.Position;
        Waypoint nearest = null;
        var best = float.PositiveInfinity;
        foreach (var point in _cells[cell.x, cell.y].Waypoints)
        {
            var distance = (point.Position - origin).sqrMagnitude;
            if (distance >= best || exclude?.Contains(point.Id) == true || _claims.ContainsKey(point.Id)
                || !SweepPointOutstanding(squad, point) || !CanSelectMemberDoorTarget(squad, point)) continue;
            if (member != null && !GotoObjectiveAction.IsLootableForAgent(member, point)) continue;
            // Shared dispatch has already prepared paths in frame-budgeted slices.
            // Member splinters go through TryPrepareMemberWaypoint before movement.
            if (member == null && !IsWaypointReachable(point, squad)) continue;
            best = distance;
            nearest = point;
        }
        return nearest;
    }
}
