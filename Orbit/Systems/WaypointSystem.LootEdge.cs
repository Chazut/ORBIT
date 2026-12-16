using EFT.Interactive;
using Orbit.Entities;
using Orbit.Navigation;
using UnityEngine;

namespace Orbit.Systems;

public partial class WaypointSystem
{
    private static bool UsesDirectApproach(Waypoint pick)
        => pick.Category == WaypointCategory.Synthetic || pick.Category is WaypointCategory.LooseLoot or WaypointCategory.ContainerLoot
            && !pick.IsAirdrop && pick.VoronLootDoor == null;

    internal static bool DeferCrossingLoot(Agent member, Waypoint pick, Vector3 origin, Vector3[] corners)
    {
        if (!UsesDirectApproach(pick) || !member.Stuck.Recovery.CrossesFailedDetour(origin, corners)) return false;
        // Containers projected across a wall have their own search for a reachable stand.
        if (pick.Target is LootableContainer container && container != null
            && !LootVisibility.Check(pick.Position + Vector3.up, container, out var wall) && wall.collider != null)
            return false;
        member.AccessRejectedPoiIds.RejectEdge(pick.Id, origin, Time.time, pick.Position);
        return true;
    }

    internal bool DeferRefusedLoot(Agent member, Waypoint pick)
    {
        if (!UsesDirectApproach(pick) || member.Objective.WallApproach != null
            || !member.Stuck.Recovery.WasRefusedAtEdge(member.Position, pick.Position)) return false;

        member.AccessRejectedPoiIds.RejectEdge(pick.Id, member.Position, Time.time, pick.Position);
        ReleaseClaim(pick.Id, member.Id);
        if (member.Squad != null && !CanSelectMemberDoorTarget(member.Squad, pick)) RejectMemberAnchor(member.Squad, pick);
        member.ArrivalFailures.Forget(pick.Id);
        member.Objective.Location = member.Objective.SplinterParent = null;
        member.Objective.Status = ObjectiveStatus.None;
        return true;
    }
}
