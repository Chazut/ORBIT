using System.Collections.Generic; using EFT; using EFT.Interactive; using Orbit.Entities; using Orbit.Navigation; using UnityEngine; namespace Orbit.Systems {public partial class WaypointSystem {
    internal bool TryOperationPoint(Agent actor, OperationStep step, OperationRouteSearch search,
        out Vector3 point, out bool final, int expansion, IReadOnlyList<Vector3> history)
    {
        var target = step.Position;
        if (step.Kind == OperationStepKind.Access && step.Object is KeycardDoor card
            && card.DoorState == EDoorState.Locked && card.Proxies?.Length > 0)
            target = card.GetInteractionParameters(actor.Position).InteractionPosition; // Reader standing point, not the distant door.
        else if (step.Kind == OperationStepKind.Switch)
            target = step.SwitchApproach ?? OperationSwitchReach.TargetPosition(step.Object);
        else if (step.Kind == OperationStepKind.Access)
            target = step.Object.GetInteractionParameters(actor.Position).InteractionPosition;
        // Stop on the public mesh before the private 11SR walk or D2 bunker approach.
        // Reaching this anchor must never activate the distant switch.
        var entering = step.SaferoomLever || step.Underground && !OperationRoutePolicy.InD2Bunker(actor.Position);
        if (entering) target = step.Entry;
        var found = search.Find(actor.Position, target, out point, out final, expansion, history, floorAware: true,
            allowedPoint: step.Underground && !entering ? OperationRoutePolicy.D2 : null,
            finalPoint: step.Kind is OperationStepKind.Switch or OperationStepKind.Access && !entering ? step.InteractionCheck : null,
            localAccess: step.Kind is OperationStepKind.Switch or OperationStepKind.Access && !entering,
            groundedTarget: step.Kind == OperationStepKind.Switch && step.SwitchApproach.HasValue && !entering);
        if (entering) final = false;
        return found;
    }

    internal Door OperationAccessDoor(Agent actor, OperationStep step, ISet<Door> attempted = null)
    {
        if (step.Kind != OperationStepKind.Switch || _rushDoors == null) return null;
        Door nearest = null;
        var gap = 16f;
        foreach (var door in _rushDoors.Values)
        {
            if (door == null || attempted?.Contains(door) == true || door.GetType() != typeof(Door) || !door.Operatable
                || door.DoorState != EDoorState.Shut || door.InteractingPlayer != null
                || !MultiStepAccess.CanForceUnlock(door)
                || (door.transform.position - step.Position).sqrMagnitude > 144f) continue;
            var distance = (actor.Position - door.transform.position).sqrMagnitude;
            if (distance >= gap || !OperationSwitchReach.CanReach(actor.Position, door)) continue;
            nearest = door; gap = distance;
        }
        return nearest;
    }

}}