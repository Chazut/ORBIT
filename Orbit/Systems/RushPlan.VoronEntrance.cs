using System;
using EFT.Interactive;
using Orbit.Entities;
using Orbit.Settings;
using UnityEngine;

namespace Orbit.Systems;

internal sealed partial class RushPlan
{
    private VoronEntranceRoute _voron;
    private static Vector3 VoronHallHandle => VoronEntranceRoute.VoronHallHandle;
    private static bool IsVoronDoor(WaypointSystem w, Door door) =>
        door != null && door.Id == VoronEntranceRoute.MarkedDoorId
        && string.Equals(w.RecordedMap, "Shoreline", StringComparison.OrdinalIgnoreCase);

    private bool TryStartVoronEntrance(Squad squad, WaypointSystem w, Door door)
    {
        if (_inside || !_doorApproach || _voron != null || !IsVoronDoor(w, door)) return false;
        Release(squad, w);
        _route.Reset();
        _voron = new((leaf, feet) => DoorStep(leaf).InteractionCheck(feet));
        _nextWork = Time.time;
        Log.Info($"RUSH FALLBACK: {squad} site={Step} reason=direct approach failed from={_actor.Position}");
        return true;
    }

    private bool TickVoronRoomEntry(Squad squad, WaypointSystem w, RushPoint site, Door marked)
    {
        if (VoronEntranceRoute.InLootRoom(_actor.Position))
        {
            Release(squad, w);
            _voron = null;
            SetStatus(squad, "looting");
            Log.Info($"RUSH ROOM: {squad} site={Step} entered by {_actor} feet={_actor.Position}");
            return true;
        }
        if (_orders.TryGetValue(_actor, out var order) && (_anchor - VoronEntranceRoute.RoomStand).sqrMagnitude < .01f)
        {
            if (_actor.Objective.Location == order && _actor.Objective.Status is not (ObjectiveStatus.Failed or ObjectiveStatus.Finished)) return true;
            Release(squad, w);
            _voron = null;
        }
        _voron ??= new((leaf, feet) => DoorStep(leaf).InteractionCheck(feet));
        return TickVoronEntrance(squad, w, site, marked);
    }

    private bool TickVoronEntrance(Squad squad, WaypointSystem w, RushPoint site, Door marked)
    {
        if (!w.TryOperationWork(this)) return true;
        _nextWork = Time.time + .25f;
        var previousEntrance = _voron.Entrance;
        var result = _voron.Tick(_actor, w, marked, _actor.Objective.Status is ObjectiveStatus.Failed or ObjectiveStatus.Finished);
        if (result == VoronEntranceRoute.Result.Waiting) return true;
        if (result == VoronEntranceRoute.Result.Failed) return Skip(squad, w, _voron.Detail);
        if (result == VoronEntranceRoute.Result.AtHandle)
        {
            _partial = false;
            if (!_inside || marked.DoorState != EDoorState.Open) return InteractDoor(squad, w, site, marked);
            result = _voron.EnterRoom(_actor, w, marked);
            if (result == VoronEntranceRoute.Result.Waiting) return true;
        }
        Release(squad, w);
        if (result == VoronEntranceRoute.Result.Retry)
        {
            Log.Info($"RUSH FALLBACK: {squad} site={Step} reason={_voron.Detail} entrance={previousEntrance?.Id} feet={_actor.Position}");
            return true;
        }
        var target = _anchor = _inside && _voron.AtHandle ? VoronEntranceRoute.RoomStand : _voron.Target;
        Log.Info($"RUSH FALLBACK: {squad} site={Step} stage={(_inside && _voron.AtHandle ? "room entry" : _voron.Detail)} movement={result} target={target}");
        SetOrder(_actor, Point(w, target, Step, DoorArrivalRadius), w);
        squad.Objective.Location = _orders[_actor];
        squad.Objective.Status = SquadObjectiveState.Active;
        foreach (var member in squad.Members)
            if (member != _actor && member.IsActive && !member.SoloExtractRequested && !CorpseEscort.InFlight(member))
                SetOrder(member, Point(w, target, "Follow rush"), w);
        if (result == VoronEntranceRoute.Result.Crossing) _actor.Objective.Status = ObjectiveStatus.Moving;
        return true;
    }
}
