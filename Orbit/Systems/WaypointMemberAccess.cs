using System.Collections.Generic;
using Orbit.Entities;
using Orbit.Navigation;
using UnityEngine;

namespace Orbit.Systems;

public partial class WaypointSystem
{
    private readonly Dictionary<Agent, MemberAccessSearch> _memberAccess = new();
    private readonly List<Agent> _expiredMemberAccess = new();

    // Keep the chosen waypoint stable while its access check shares the dispatch path budget.
    // This includes sweeps handed back to the strategy after the preceding pickup finishes.
    private sealed class MemberAccessSearch : IFrameSearch
    {
        private readonly WaypointSystem _owner;
        internal readonly Agent Member;
        internal readonly Squad Squad;
        internal readonly Waypoint Pick, Parent, Anchor, Previous;
        internal readonly Vector3 Origin;
        private readonly int _mainState;
        private readonly bool _extract, _soloExtract;
        private readonly float _started;
        internal bool Done, Reachable;
        private PartialPathChain _chain;
        private Vector3 _pathOrigin;
        private bool _pathStarted;

        internal MemberAccessSearch(WaypointSystem owner, Agent member, Waypoint pick, Waypoint parent)
        {
            _owner = owner; Member = member; Squad = member.Squad;
            Pick = pick; Parent = parent; Anchor = Squad.Objective.Location;
            Previous = member.Objective.Location; Origin = member.Position;
            _mainState = MainSignature(Squad); _extract = Squad.ExtractRequested;
            _soloExtract = member.SoloExtractRequested; _started = Time.time;
        }

        internal bool Valid => Time.time - _started < 3f && Member.Bot != null && !Member.Bot.IsDead
#if SPT5
            && Orbit.Helpers.Same.Ref(Member.Squad, Squad) && Orbit.Helpers.Same.Ref(Anchor, Squad.Objective.Location)
            && Orbit.Helpers.Same.Ref(Previous, Member.Objective.Location) && _mainState == MainSignature(Squad)
#else
            && ReferenceEquals(Member.Squad, Squad) && ReferenceEquals(Anchor, Squad.Objective.Location)
            && ReferenceEquals(Previous, Member.Objective.Location) && _mainState == MainSignature(Squad)
#endif
            && _extract == Squad.ExtractRequested && _soloExtract == Member.SoloExtractRequested
            && (Member.Position - Origin).sqrMagnitude < 25f;

        // One navmesh query per queue step: a chained long route continues on the next step.
        public bool Step()
        {
            if (!Valid) { Done = true; return false; }
            if (!_pathStarted)
            {
                if (_owner.TryReachabilityWithoutPath(Pick, Squad, Origin, Member, out Reachable, out _pathOrigin))
                { Done = true; return false; }
                _pathStarted = true;
                _owner.IsPersonalRoute(Pick, Squad, Origin, Member, out var destination);
                _chain = _owner.StartReachabilityPath(_pathOrigin, destination, Pick.Name, Squad.Id);
            }
            else _owner.ContinueReachabilityPath(ref _chain, Pick.Name, Squad.Id);
            if (_chain.Pending) return true;
            Reachable = _owner.ApplyReachability(Pick, Squad, Origin, Member, _pathOrigin, _chain);
            Done = true;
            return false;
        }
    }

    internal void CancelMemberAccess(Agent member)
    {
        if (_memberAccess.Remove(member, out var search)) CancelFrameSearch(search);
    }

    private void PruneMemberAccess()
    {
        _expiredMemberAccess.Clear();
        foreach (var pair in _memberAccess)
            if (!pair.Value.Valid) _expiredMemberAccess.Add(pair.Key);
        foreach (var member in _expiredMemberAccess) CancelMemberAccess(member);
    }

    internal bool TryResumeMemberWaypoint(Agent member, out Waypoint pick, out Waypoint parent)
    {
        pick = parent = null;
        if (!_memberAccess.TryGetValue(member, out var search)) return false;
        if (!search.Valid) { CancelMemberAccess(member); return false; }
        pick = search.Pick; parent = search.Parent;
        return true;
    }

    // On Interchange, two mall levels can share the same XZ but belong to
    // disconnected NavMesh islands. Height only requests a personal route
    // check. A complete path via stairs is still valid, regardless of length.
    private bool NeedsInterchangeFloorCheck(Waypoint pick, Vector3 origin, out Vector3 destination)
    {
        destination = pick.Position;
        if (pick.Category is not (WaypointCategory.Synthetic or WaypointCategory.Corpse)
            || !string.Equals(_mapId, "Interchange", System.StringComparison.OrdinalIgnoreCase)) return false;
        if (pick.Category == WaypointCategory.Corpse && pick.Target is EFT.Interactive.Corpse body && body != null)
            destination = LootVisibility.BodyPosition(body);
        return Mathf.Abs(destination.y - origin.y) >= 2.5f;
    }

    // A cached grid point can be reachable from the far side of a disconnected area.
    // Check only the final pick, leaving local patrols and virtual objectives alone.
    private bool NeedsLongPatrolCheck(Waypoint pick, Vector3 origin)
        => pick.Category == WaypointCategory.Synthetic
            && (pick.Position - origin).sqrMagnitude > ScavPatrol.MaxRouteLength * ScavPatrol.MaxRouteLength
            && _waypointCells.ContainsKey(pick.Id);

    internal bool TryPrepareMemberWaypoint(Agent member, Waypoint pick, Waypoint parent, out bool pending)
    {
        pending = false;
        var squad = member.Squad;
#if SPT5
        if (squad?.ExtractRequested == true && Orbit.Helpers.Same.Ref(pick, squad.Objective.Location)
#else
        if (squad?.ExtractRequested == true && ReferenceEquals(pick, squad.Objective.Location)
#endif
            && KeyedExfilAccess.Applies(pick) && KeyedExfilAccess.Accepted(squad, null))
        {
            CancelMemberAccess(member);
            if (!squad.CompletedPoiIds.Contains(pick.Id) && KeyedExfilAccess.Available(pick)) return true;
            RejectMemberAnchor(squad, pick);
            return false;
        }
        var unavailable = IsUnavailableLooseLoot(pick);
        var eligibility = squad == null ? "no-squad" : squad.CompletedPoiIds.Contains(pick.Id) ? "already-completed"
            : member.ValueSkippedPoiIds.Contains(pick.Id) ? "personal-value-skip" : unavailable ? "loot-unavailable"
            : _claims.TryGetValue(pick.Id, out var claimant) && claimant != member.Id ? "claimed-by-another-member" : null;
        if (eligibility == null) member.AccessRejectedPoiIds.ClearTemporary(pick.Id);
        if(pick.LockedDoorsOnPath is {Count:>0})
        {
            bool open=true;
            foreach(var door in pick.LockedDoorsOnPath)if(door!=null&&door.DoorState==EFT.Interactive.EDoorState.Locked){open=false;break;}
            if(open)member.AccessRejectedPoiIds.DoorOpened(pick.Id);
        }
        if (MemberRejected(member, pick))
        {
            CancelMemberAccess(member);
            if (member.Squad != null && !CanSelectMemberDoorTarget(member.Squad, pick))
                RejectMemberAnchor(member.Squad, pick);
            return false;
        }
        if (_memberAccess.TryGetValue(member, out var search)
#if SPT5
            && (!search.Valid || !Orbit.Helpers.Same.Ref(search.Pick, pick)))
#else
            && (!search.Valid || !ReferenceEquals(search.Pick, pick)))
#endif
        { CancelMemberAccess(member); search = null; }

        // Recheck live eligibility before consuming a result or opening any carver.
        if (eligibility != null)
        {
            CancelMemberAccess(member);
            if (member.AccessRejectedPoiIds.RejectTemporarily(pick.Id, member.Position, Time.time))
                Log.Debug($"{member} member waypoint temporarily skipped: {pick} reason={eligibility} retry=1s; route not tested");
            // A finished/value-skipped anchor must not be offered again on every member tick.
            // Let the shared dispatcher choose a target another member can actually use.
            if (squad != null && (squad.CompletedPoiIds.Contains(pick.Id)
                || unavailable || AllAliveMembersValueSkipped(squad, pick.Id)))
                RejectMemberAnchor(squad, pick);
            return false;
        }
        if (!CanSelectMemberDoorTarget(squad, pick))
        {
            CancelMemberAccess(member);
            RejectMemberAccess(member, pick, "door-access");
            RejectMemberAnchor(squad, pick);
            return false;
        }

        if (search != null || CategoryAllowsLockedDoorBypass(pick.Category)
            || NeedsInterchangeFloorCheck(pick, member.Position, out _)
            || NeedsLongPatrolCheck(pick, member.Position)
            || pick.Category == WaypointCategory.Synthetic && member.Stuck.Recovery.HasFailedDetour(member.Position))
        {
            if (search == null)
            {
                search = new MemberAccessSearch(this, member, pick, parent);
                _memberAccess.Add(member, search);
                ScheduleFrameSearch(search);
            }
            PumpFrameSearches();
            if (!search.Done) { pending = true; return false; }
            CancelMemberAccess(member);
            if (!search.Valid || !search.Reachable)
            {
                // Invalidated asynchronous work is not evidence that the waypoint is unreachable.
                var personalRefusal = member.AccessRejectedPoiIds.ContainsEdge(pick.Id, member.Position, Time.time);
                if (search.Valid && !personalRefusal) RejectMemberAccess(member, pick, "unreachable");
                // A separated member cannot cancel another member's valid patrol.
                if (!(personalRefusal || NeedsLongPatrolCheck(pick, search.Origin)) || !CanSelectMemberDoorTarget(squad, pick))
                    RejectMemberAnchor(squad, pick);
                return false;
            }
        }

        // The check above discovers doors even for splinters that never went through PickFromCell.
        if (TryPrepareMemberWaypoint(squad, pick)) return true;
        RejectMemberAccess(member, pick, "door-permission");
        RejectMemberAnchor(squad, pick);
        return false;
    }

    private static void RejectMemberAnchor(Squad squad, Waypoint pick)
    {
        // Leave other members' ongoing loot alone, and do not mark the item consumed.
        // The ordinary dispatcher will apply the new door/unreachable filter on the next tick.
#if SPT5
        if (squad != null && Orbit.Helpers.Same.Ref(squad.Objective.Location, pick) && !squad.Objective.RepickRequested)
#else
        if (squad != null && ReferenceEquals(squad.Objective.Location, pick) && !squad.Objective.RepickRequested)
#endif
        {
            squad.Objective.RepickRequested = true;
            Log.Debug($"{squad} member access rejected squad anchor {pick}; requesting a new waypoint");
        }
    }

    private static void RejectMemberAccess(Agent member, Waypoint pick, string reason)
    {
        if (reason == "unreachable" && pick.Category is WaypointCategory.ContainerLoot or WaypointCategory.LooseLoot)
        {
            if (member.AccessRejectedPoiIds.RejectLootRoute(pick.Id, member.Position, pick.Position, Time.time))
                Log.Info($"{member} loot route rejected: {pick} retry=changed-approach-or-nearby-door approachReset=5m origin={member.Position}");
            return;
        }
        if (member.AccessRejectedPoiIds.Reject(pick.Id, member.Position, Time.time, reason!="unreachable"))
            Log.Info($"{member} member access cooldown: {pick} reason={reason} retry=15s minimumRetry=3s approachReset=5m origin={member.Position}");
    }
}
