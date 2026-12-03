using System;
using System.Collections.Generic;
using EFT;
using EFT.Interactive;
using Orbit.Navigation;
using UnityEngine;

namespace Orbit.Systems;

internal enum OperationStepKind { Switch, Access, Wait, Loot, Regroup, Extract }

internal sealed class OperationStep
{
    internal string Label;
    internal OperationStepKind Kind;
    internal WorldInteractiveObject Object;
    internal WorldInteractiveObject WaitAt;
    internal Waypoint Exit;
    internal bool OptionalAlarm;
    internal bool Underground;
    internal bool RetryNavigation;
    internal Vector3 Entry;
    internal Vector3? SwitchApproach;
    private Func<Vector3, bool> _interactionCheck;
    private OperationSwitchReach.Result _lastReach;
    private OperationSwitchReach.Result _candidateRejection;
    private Vector3 _rejectedFeet;
    internal Func<Vector3, bool> InteractionCheck => _interactionCheck ??= CanStand;
    internal string ReachDiagnostics => _lastReach.Diagnostics;
    internal string CandidateDiagnostics => $"feet={_rejectedFeet} {_candidateRejection.Diagnostics}";
    private bool CanStand(Vector3 feet)
    {
        var reach = OperationSwitchReach.Evaluate(feet, Object);
        if (!reach.Reachable) { _candidateRejection = reach; _rejectedFeet = feet; }
        return reach.Reachable;
    }
    internal bool CanInteract(Vector3 feet)
    {
        _lastReach = OperationSwitchReach.Evaluate(feet, Object);
        return _lastReach.Reachable;
    }
    internal Vector3 Position => WaitAt?.transform.position ?? Exit?.ExfilInteriorPosition ?? Exit?.Position
        ?? (Kind == OperationStepKind.Access && Object is KeycardDoor card && card.DoorState == EDoorState.Locked
            && card.Proxies?.Length > 0 ? card.Proxies[0].transform.position : Object.transform.position);
}

internal sealed class OperationDefinition
{
    internal string Id, Name, MapKey;
    internal bool Extraction;
    internal bool RequiresCredential;
    internal bool AllowsCategory(string category) => category != "PlayerScav" || !RequiresCredential;
    internal Switch Power;
    internal readonly List<OperationStep> Steps = new();
}
