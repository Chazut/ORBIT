using System;
using System.Collections.Generic;
using EFT;
using EFT.Interactive;
using Orbit.Navigation;
using UnityEngine;
#if SPT5
using Orbit.Helpers;
#endif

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
    internal bool SaferoomLever;
    internal bool BestEffort;
    internal Vector3 Entry;
    internal Vector3? SwitchApproach;
    private Func<Vector3, bool> _interactionCheck;
    private OperationSwitchReach.Result _lastReach;
    private OperationSwitchReach.Result _candidateRejection;
    private Vector3 _rejectedFeet;
    internal Func<Vector3, bool> InteractionCheck => _interactionCheck ??= CanStand;
    internal string ReachDiagnostics => _lastReach.Diagnostics;
    internal Vector3 InteractionPoint => _lastReach.Point;
    internal string CandidateDiagnostics => $"feet={_rejectedFeet} {_candidateRejection.Diagnostics}";
#if SPT5
    /// <summary>When above 0, a route standing point must also be within this flat distance of the interaction
    /// surface (set for an awake operator, OperationPlan.AwakeReach). Only route candidates use it: an operator
    /// that cannot find such a spot still interacts from where it stands.</summary>
    internal float MaxFlatReach;
#endif
    private bool CanStand(Vector3 feet)
    {
        var reach = Evaluate(feet);
#if SPT5
        if (reach.Reachable && MaxFlatReach > 0f)
        {
            var gap = reach.Point - feet;
            gap.y = 0f;
            if (gap.sqrMagnitude > MaxFlatReach * MaxFlatReach)
                reach = new(false, "awake-reach", reach.Point);
        }
#endif
        if (!reach.Reachable) { _candidateRejection = reach; _rejectedFeet = feet; }
        return reach.Reachable;
    }
    internal bool CanInteract(Vector3 feet)
    {
        _lastReach = Evaluate(feet);
        return _lastReach.Reachable;
    }
    private OperationSwitchReach.Result Evaluate(Vector3 feet)
    {
        if (SaferoomLever && !InterchangeExitWalk.Entered(feet))
            return new(false, "outside-saferoom", Position);
        if (Kind == OperationStepKind.Access && Object != null)
        {
            var standing = Object.GetInteractionParameters(feet).InteractionPosition;
#if SPT5
            // SPT 5.0 [2026-12-08, Interchange KIBA outer door Shopping_Mall_DesignStuff_00050]: the nearest floor a
            // bot can reach is 2.25 m from the door's native standing point on both sides, so the old 2 m rule refused
            // all 17 complete local routes and the operation ended "no advancing route". 2.5 m; the physical reach
            // check that follows (within 4 m of the door surface, correct side, line of sight) still applies, and a
            // keyless unlock does not depend on the standing point.
            if ((feet - standing).sqrMagnitude > AccessStandingRadius * AccessStandingRadius || Mathf.Abs(feet.y - standing.y) > 1.5f)
#else
            if ((feet - standing).sqrMagnitude > 4f || Mathf.Abs(feet.y - standing.y) > 1.5f)
#endif
                return new(false, "interaction-position", standing);
        }
        return OperationSwitchReach.Evaluate(feet, Object);
    }
#if SPT5
    private const float AccessStandingRadius = 2.5f;
#endif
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

/// <summary>Operations bound to scene IDs, with optional ground approaches for confined switches.</summary>
internal sealed class MultiStepCatalog
{
    internal readonly List<OperationDefinition> Operations = new();
    private readonly Dictionary<string, WorldInteractiveObject> _objects = new(StringComparer.Ordinal);
    private readonly List<Waypoint> _exits;
    private readonly string _mapKey;
#if SPT5
    private readonly List<string> _missing = new();
#endif
    internal const string Mall = "Shopping_Mall_DesignStuff_";

#if SPT5
    internal MultiStepCatalog(string map, List<Waypoint> exits)
#else
    internal MultiStepCatalog(string map, List<Waypoint> exits, string mapKey = null)
#endif
    {
        _exits = exits;
#if SPT5
        _mapKey = map;
#else
        _mapKey = mapKey ?? map;
#endif
        MultiStepAccess.Reset();
        OperationSwitchReach.Reset();
        map = map.ToLowerInvariant();
#if SPT5
        if (map != "interchange" && map != "rezervbase" && map != "bigmap" && map != "laboratory") return;
#else
        if (map != "interchange" && map != "rezervbase" && map != "bigmap") return;
#endif
        foreach (var obj in UnityEngine.Object.FindObjectsOfType<WorldInteractiveObject>(true))
            if (!string.IsNullOrEmpty(obj.Id)) _objects[obj.Id] = obj;
        if (map == "interchange")
        {
            // SPT 5.0 port: in 1.3.5 KIBA's inner door is door_Shopping_Mall_DesignMain_00000 (a DoorSwitch, was
            // Mall 00049), and KIBA has its own alarm (00057) with its own console (00059, Node_Alarm_Kiba_Console).
            Add("kiba", "KIBA", false, Mall + "00055",
#if SPT5
                Step("Mall power", Mall + "00055"),
                Step("Disable KIBA alarm", Mall + "00059", alarm: true) ?? Step("Disable mall alarm", Mall + "00058", alarm: true),
                Step("Unlock outer door", Mall + "00050"),
                Step("Unlock inner door", KibaInner) ?? Step("Unlock inner door", Mall + "00049"),
                Loot(KibaInner) ?? Loot(Mall + "00049"));
#else
                Step("Mall power", Mall + "00055"), Step("Disable mall alarm", Mall + "00058", alarm: true),
                Step("Unlock outer door", Mall + "00050"), Step("Unlock inner door", Mall + "00049"), Loot(Mall + "00049"));
#endif
            Add("ultra", "ULTRA Medical", false, Mall + "00055",
                Step("Mall power", Mall + "00055"), Step("Unlock medical room", Mall + "00052"), Loot(Mall + "00052"));
            Add("object21ws", "Object 21WS", false, Mall + "00055",
                Step("Mall power", Mall + "00055"), Step("21WS card reader", Mall + "00063"), Loot(Mall + "00063"));
            Add("saferoom-loot", "Saferoom loot", false, Mall + "00055",
                Step("Mall power", Mall + "00055"), Step("Disable mall alarm", Mall + "00058", alarm: true),
                Step("Move urinal", Mall + "00064"),
                Step("11SR card reader", Mall + "00051"), Loot(Mall + "00051"));
            Add("object14", "Object 14", false, Mall + "00055",
                Step("Mall power", Mall + "00055"), Step("Disable mall alarm", Mall + "00058", alarm: true),
                Step("Move urinal", Mall + "00064"),
                Step("11SR card reader", Mall + "00051"), Step("Object 14 lever", Mall + "00061"),
                Wait("Wait for Object 14 door", Mall + "00048", Mall + "00048"), Loot(Mall + "00048"));
            Add("saferoom-extract", "Saferoom extraction", true, Mall + "00055",
                Step("Mall power", Mall + "00055"), Step("Disable mall alarm", Mall + "00058", alarm: true),
                Step("Move urinal", Mall + "00064"),
                Step("11SR card reader", Mall + "00051"), Loot(Mall + "00051"),
#if SPT5
                ExitStep("Regroup inside Saferoom", SaferoomExit, OperationStepKind.Regroup),
#else
                ExitStep("Regroup inside Saferoom", "Saferoom Exfil", OperationStepKind.Regroup),
#endif
                Step("Close Saferoom", Mall + "00060", bestEffort: true) ?? new OperationStep
                {
                    Label = "Close Saferoom", Kind = OperationStepKind.Switch, BestEffort = true,
                    WaitAt = _objects.TryGetValue(Mall + "00051", out var saferoomDoor) ? saferoomDoor : null
                },
#if SPT5
                ExitStep("Extract", SaferoomExit, OperationStepKind.Extract));
#else
                ExitStep("Extract", "Saferoom Exfil", OperationStepKind.Extract));
#endif
        }
        else if (map == "rezervbase")
        {
            Add("d2", "D-2", true, "autoId_00000_D2_LEVER",
                Step("Bunker power", "autoId_00000_D2_LEVER"),
                Step("D-2 gate button", "00453", approach: new Vector3(-116.3f, -18.4f, 169.3f)),
                Wait("Wait for D-2 gate", "00454", "00453"),
                ExitStep("Wait for gate and extract", "EXFIL_Bunker_D2", OperationStepKind.Extract));
            Add("hermetic", "Bunker Hermetic Door", true, "autoId_00632_EXFIL",
                Step("Hermetic lever", "autoId_00632_EXFIL", approach: new Vector3(-60.083f, -7.042f, 76.826f)),
                ExitStep("Reach active exit", "EXFIL_Bunker", OperationStepKind.Extract));
        }
#if SPT5
        else if (map == "laboratory")
        {
            // Labs on game 1.3.5 (switch survey 2026-12-15): no map-wide power. Each elevator has its own chain on the
            // bottom level: power button -> call button -> the car arrives (elevator_move opens, unlocks the floor
            // button) -> floor button starts the exit's countdown. The hangar console opens its gate directly.
            // The cargo elevator is a scav exit, so it is not offered here.
            // Hangar and parking gates appear in 60 % of raids (SPT exit chance); the others always.
            Add("labs-main", "Main elevator", true, "00404",
                Step("Main elevator power", "00404"),
                Step("Call main elevator", "00405"),
                Wait("Wait for main elevator", "00406", "00405"),
                Step("Main elevator floor button", "00408"),
                ExitStep("Extract", LabsMainExit, OperationStepKind.Extract));
            Add("labs-med", "Med elevator", true, "00409",
                Step("Med elevator power", "00409"),
                Step("Call med elevator", "00410"),
                Wait("Wait for med elevator", "00411", "00410"),
                Step("Med elevator floor button", "00412"),
                ExitStep("Extract", LabsMedExit, OperationStepKind.Extract));
            Add("labs-hangar", "Hangar gate", true, "autoId_00632_EXFIL",
                Step("Hangar gate console", "autoId_00632_EXFIL"),
                ExitStep("Extract", LabsHangarExit, OperationStepKind.Extract));
            // Parking gate: the console opens the gate and starts an alarm; 00418 (usable once the console is used)
            // silences it. Silencing is optional, as on Interchange.
            Add("labs-parking", "Parking gate", true, "autoId_00014_EXFIL",
                Step("Parking gate console", "autoId_00014_EXFIL"),
                Step("Disable parking alarm", "00418", alarm: true),
                ExitStep("Extract", LabsParkingExit, OperationStepKind.Extract));
            // Water collector (technical level, by the sewers): the pump button opens the exit after 2 s (Water_plane 00414).
            Add("labs-collector", "Water collector", true, "00415",
                Step("Water pump button", "00415"),
                ExitStep("Extract", LabsCollectorExit, OperationStepKind.Extract));
            // Blackout: the technical-level lights switch (the game's own toggle_light trigger turns the main lamp
            // group off and the emergency groups on). Offered in a share of raids only, rolled once per raid.
            var blackoutChance = ServerConfig.MultiStep.LabsBlackoutChance;
            if (blackoutChance > 0 && UnityEngine.Random.value < blackoutChance)
            {
                Add("labs-lights", "Labs lights off", false, LabsLightsSwitch, Step("Lights switch", LabsLightsSwitch));
                Log.Info($"MULTISTEP: Labs blackout offered this raid (chance {blackoutChance:P0})");
            }
        }
#endif
        else
        {
            Add("zb013", "ZB-013", true, "custom_DesignStuff_00034",
                Step("Warehouse power", "custom_DesignStuff_00034", approach: new Vector3(352.395f, 1.231f, -39.127f)),
                Step("Unlock Factory door", "door_Custom_Construction_Factory_00000"),
#if SPT5
                ExitStep("Extract", Zb013Exit, OperationStepKind.Extract));
#else
                ExitStep("Extract", "EXFIL_ZB013", OperationStepKind.Extract));
#endif
        }
        Log.Info($"MULTISTEP: catalog map={map} operations={Operations.Count}");
    }

#if SPT5
    // SPT 5.0 port: game 1.3.5 renamed these exits (Customs uses ex_customs_pmc_*). Old names are kept for older builds.
    private static readonly string[] SaferoomExit = { "Saferoom Exfil", "ex_interchange_pmc_saferoom" };
    private const string KibaInner = "door_Shopping_Mall_DesignMain_00000";
    private static readonly string[] Zb013Exit = { "EXFIL_ZB013", "ex_customs_pmc_zb1013" };
    private static readonly string[] LabsMainExit = { "lab_Elevator_Main" };
    private static readonly string[] LabsMedExit = { "lab_Elevator_Med" };
    private static readonly string[] LabsHangarExit = { "lab_Hangar_Gate" };
    private static readonly string[] LabsCollectorExit = { "lab_Under_Storage_Collector" };
    private static readonly string[] LabsParkingExit = { "lab_Parking_Gate" };
    internal static readonly string[] LabsExtractionIds = { "labs-main", "labs-med", "labs-hangar", "labs-collector", "labs-parking" };
    private const string LabsLightsSwitch = "switch_develop_00000";

    private bool Has(string id, out WorldInteractiveObject obj)
    {
        if (_objects.TryGetValue(id, out obj)) return true;
        _missing.Add(id);
        return false;
    }

#endif
    private OperationStep Step(string label, string id, bool alarm = false, Vector3? approach = null, bool bestEffort = false)
#if SPT5
        => Has(id, out var obj) ? new OperationStep
#else
        => _objects.TryGetValue(id, out var obj) ? new OperationStep
#endif
        {
            Label = label, Object = obj, Kind = obj is Switch ? OperationStepKind.Switch : OperationStepKind.Access,
            OptionalAlarm = alarm,
            BestEffort = bestEffort,
            RetryNavigation = id == Mall + "00064" || id == Mall + "00058" || id == Mall + "00051",
            // A map variant may relocate this object. Keep the generic search in that case.
            SwitchApproach = obj is Switch && (RecordedRouteLibrary.Interaction(_mapKey, id) ?? approach) is { } point
                && (point - obj.transform.position).sqrMagnitude <= 16f
                && Mathf.Abs(point.y - obj.transform.position.y) <= 2f ? point : null
        } : null;

#if SPT5
    private OperationStep Loot(string id) => Has(id, out var obj)
#else
    private OperationStep Loot(string id) => _objects.TryGetValue(id, out var obj)
#endif
        ? new OperationStep { Label = "Loot area", Object = obj, Kind = OperationStepKind.Loot } : null;

    private OperationStep Wait(string label, string id, string near)
#if SPT5
        => Has(id, out var obj) && Has(near, out var anchor)
#else
        => _objects.TryGetValue(id, out var obj) && _objects.TryGetValue(near, out var anchor)
#endif
            ? new OperationStep { Label = label, Object = obj, WaitAt = anchor, Kind = OperationStepKind.Wait } : null;

#if SPT5
    private OperationStep ExitStep(string label, string[] names, OperationStepKind kind)
#else
    private OperationStep ExitStep(string label, string name, OperationStepKind kind)
#endif
    {
        foreach (var point in _exits)
#if SPT5
            if (point.Target is ExfiltrationPoint exit
                && (Array.IndexOf(names, exit.name) >= 0 || Array.IndexOf(names, exit.Settings?.Name) >= 0))
#else
            if (point.Target is ExfiltrationPoint exit && (exit.name == name || exit.Settings?.Name == name))
#endif
                return new OperationStep { Label = label, Exit = point, Kind = kind };
#if SPT5
        _missing.Add("exit:" + names[names.Length - 1]);
#endif
        return null;
    }

#if SPT5
    private OperationStep ExitStep(string label, string name, OperationStepKind kind) => ExitStep(label, new[] { name }, kind);

#endif
    private void Add(string id, string name, bool extraction, string power, params OperationStep[] steps)
    {
#if SPT5
        var missing = string.Join(",", _missing);
        _missing.Clear();
        if (!_objects.TryGetValue(power, out var source) || source is not Switch sw)
        {
            Log.Warning($"MULTISTEP: unavailable operation={id}: power switch {power} missing");
            return;
        }
#else
        if (!_objects.TryGetValue(power, out var source) || source is not Switch sw) return;
#endif
        foreach (var step in steps)
#if SPT5
            if (step == null)
            {
                Log.Warning($"MULTISTEP: unavailable operation={id}: required scene object missing ({missing})");
                LogDoorsNear(id, sw.transform.position);
                return;
            }
#else
            if (step == null) { Log.Warning($"MULTISTEP: unavailable operation={id}: required scene object missing"); return; }
#endif
        var definition = new OperationDefinition { Id = id, Name = name, MapKey = _mapKey, Extraction = extraction, Power = sw,
            RequiresCredential = id is "kiba" or "ultra" or "object21ws" or "saferoom-loot"
                or "object14" or "saferoom-extract" or "zb013" };
        definition.Steps.AddRange(steps);
        if (id == "zb013") steps[2].Exit.ExfilGate = steps[1].Object as Door;
        if (id == "d2")
            for (var i = 1; i < steps.Length; i++)
            { steps[i].Underground = true; steps[i].Entry = sw.transform.position; }
        Operations.Add(definition);
        foreach (var step in steps)
        {
            if (step.Object is Door door) MultiStepAccess.Protect(door, sw);
            if (step.Exit?.Target is ExfiltrationPoint exit) MultiStepAccess.Protect(exit);
#if SPT5
        }
    }
    // SPT 5.0 port diagnostic: when an operation's door is missing, list the doors the scene does have, so the 1.3.5
    // IDs can be found. Kiba's doors sit by its alarm, ZB-013's near the warehouse power lever.
    private void LogDoorsNear(string id, Vector3 power)
    {
        Vector3 centre = power;
        if (id == "kiba" && _objects.TryGetValue(Mall + "00050", out var kibaDoor)) centre = kibaDoor.transform.position;
        foreach (var obj in _objects.Values)
        {
            var at = obj.transform.position;
            if ((at - centre).sqrMagnitude > 40f * 40f) continue;
            var key = obj is Door door ? door.KeyId : "";
            Log.Warning($"MULTISTEP: object near {id}: {obj.Id} name={obj.name} type={obj.GetType().Name} state={obj.DoorState} key={key} at={at}");
#endif
        }
    }
}

internal static class MultiStepAccess
{
    private static readonly Dictionary<Door, Switch> Protected = new();
    private static readonly HashSet<ExfiltrationPoint> Exits = new();
    internal static void Reset() { Protected.Clear(); Exits.Clear(); }
    internal static void Protect(Door door, Switch power) => Protected[door] = power;
    internal static void Protect(ExfiltrationPoint exit) => Exits.Add(exit);
    internal static bool IsConditional(ExfiltrationPoint exit) => Exits.Contains(exit);
    internal static bool ExitActive(ExfiltrationPoint exit, Orbit.Entities.Agent agent = null)
        => exit != null && (exit.Status is EExfiltrationStatus.RegularMode or EExfiltrationStatus.Countdown
            || agent?.Squad?.Operation?.CanExtractOpenSaferoom(agent, exit) == true);
    // Generic key bypass must never skip a powered room's actual access sequence.
#if SPT5
    // SPT 5.0 port: a padlocked door (Pathing Fixes) opens only from its padlock side, so ORBIT never force-unlocks one.
    internal static bool CanForceUnlock(Door door) => !Protected.ContainsKey(door) && !Orbit.Helpers.PadlockBridge.IsPadlocked(door);
#else
    internal static bool CanForceUnlock(Door door) => !Protected.ContainsKey(door);
#endif
    internal static bool HasPower(Door door) => !Protected.TryGetValue(door, out var power) || power != null && power.DoorState == EDoorState.Open;
}
