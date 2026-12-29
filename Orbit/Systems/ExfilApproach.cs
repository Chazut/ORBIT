using System.Collections.Generic;
using EFT.Interactive;
using Orbit.Entities;
using Orbit.Helpers;
using Orbit.Navigation;
using UnityEngine;

namespace Orbit.Systems;

// Keep the actual exit pinned while walking connected approach legs. Reaching a
// leg never completes the objective or starts extraction away from the exit.
internal sealed class ExfilApproach(Agent agent, MovementSystem movement, WaypointSystem waypoints) : IObjectiveWork
{
    private readonly OperationRouteSearch _route = new();
    private readonly OperationProgress _progress = new();
    private WoodsLakeRoute _lake;
    private OldGasApproach _oldGas;
    private bool _isOldGas, _gasEntranceReached;
    private readonly List<Vector3> _history = new();
    private readonly List<Vector3> _aheadHistory = new();
    private const float ArrivalSqr = 2f * 2f;
    private const float LookaheadSqr = 12f * 12f;
    private bool _aheadStarted, _aheadFinal;
    private Vector3 _aheadLeg;
    private Vector3? _lastStall;
    private Vector3[] _walkedPath;
    private Waypoint _exit;
    private Vector3 _leg, _searchOrigin;
    private float _nextSearch, _nextEligibility, _lastTick, _elapsed, _issuedAt;
    private int _failures;
    private bool _enabled, _walking, _sprint;
    private enum BunkerStage { None, Gate, Room }
    private BunkerStage _stage;
    private OperationStep _gateStep;
    private Collider _volume;
    private bool _holdingGate, _finalLeg;
    private float _nextGateCheck, _lastAdvance;
    private int _bunkerRetries;
    private bool _basementWalking;
    private float _basementDeadline;
#if SPT5
    private bool _carWalking;
    private float _carDeadline;
#endif

    public void ResumeObjectiveWork()
    {
        // A queued search can outlive an action switch, death or reassignment.
        if (_enabled && agent.Objective.Location == _exit
            && agent.Objective.Status is ObjectiveStatus.None or ObjectiveStatus.Moving)
            Tick(_sprint);
        else Pause();
    }

    internal void Pause()
    {
        waypoints.CancelOperationWork(this);
        _enabled = _walking = _holdingGate = _basementWalking = false;
#if SPT5
        _carWalking = false;
#endif
        _lastTick = 0;
        _lastStall = null;
        ClearSearch();
    }

    internal bool Tick(bool sprint)
    {
        var objective = agent.Objective;
        var exit = objective.Location;
        if (exit?.Category != WaypointCategory.Exfil || agent.Bot.IsDead
            || objective.Status is not (ObjectiveStatus.None or ObjectiveStatus.Moving))
        { Pause(); return false; }
        if (!agent.IsActive || MovementSystem.IsTravelPaused(agent)
            || Time.time < agent.Movement.DoorInteractHoldUntil
            || agent.IsDormant && agent.Squad != null && Time.time < agent.Squad.GhostFightUntil)
        { Pause(); return true; }
        if (_exit != exit)
        {
            Pause(); _exit = exit; _history.Clear(); _progress.Reset();
            _elapsed = _nextSearch = _nextEligibility = 0; _failures = 0;
            _stage = BunkerStage.None;
            _oldGas = default;
            _gasEntranceReached = false;
            _isOldGas = OldGasApproach.IsExit(waypoints.RecordedMap, KeyedExfilAccess.Destination(exit));
        }
        if (Time.time >= _nextEligibility)
        {
            _nextEligibility = Time.time + 1f;
            if (!waypoints.CanUseExfil(agent, exit))
            {
                if (KeyedExfilAccess.Applies(exit))
                { AbandonBunker("spawn, faction or exit requirements changed"); return true; }
                Report("unavailable", "spawn, faction or exit requirements changed");
                Pause(); MovementSystem.StopExfilApproach(agent);
                ExfilArrival.Abandon(agent, exit);
                return true;
            }
        }
        if (Zb013Walk.Matches(exit.Name) && !exit.ExfilInteriorPosition.HasValue
            && (_basementWalking || Zb013Walk.CanStart(agent.Position, exit)))
        {
            if (ExfilArrival.IsInside(agent, exit))
            {
                Pause();
                MovementSystem.StopExfilApproach(agent);
                objective.ExfilOutsideTriggerSince = -1f;
                objective.Status = ObjectiveStatus.Extracting;
                Report("inside", "ZB-013 basement trigger");
                return true;
            }
            if (_basementWalking)
            {
                if (Time.time < _basementDeadline && agent.Movement.Status == MovementStatus.Moving
                    && exit.ExfilGate != null && exit.ExfilGate.DoorState == EDoorState.Open) return true;
            }
            else
            {
                Pause();
                MovementSystem.StopExfilApproach(agent);
                if (Zb013Walk.TryWalk(agent.Position, exit, out var path) && movement.TryWalkPhysical(agent, path))
                {
                    objective.Status = ObjectiveStatus.Moving;
                    _basementWalking = true;
                    _basementDeadline = Time.time + 15f;
                    Log.Info($"EXFIL WALK: {agent} {exit.Name} from={agent.Position} to={path[path.Length-1]}");
                    return true;
                }
            }
            Report("unavailable", $"ZB-013 basement walk blocked at {agent.Position}");
            Pause();
            MovementSystem.StopExfilApproach(agent);
            ExfilArrival.Abandon(agent, exit);
            return true;
        }
#if SPT5
        if (exit.InterchangeWalk)
        {
            if (ExfilArrival.IsInside(agent, exit))
            {
                Pause();
                objective.Status = ObjectiveStatus.Moving;
                return false;
            }
            if (_carWalking)
            {
                if (Time.time < _carDeadline && agent.Movement.Status == MovementStatus.Moving) return true;
                Report("unavailable", "car approach interrupted outside trigger");
                Pause(); MovementSystem.StopExfilApproach(agent);
                ExfilArrival.Abandon(agent, exit);
                return true;
            }
            if ((agent.Position - exit.Position).sqrMagnitude <= 4f)
            {
                // Recheck the complete walk from the bot's real feet. A parked
                // vehicle or a newly blocked lane can invalidate the load-time route.
                Pause();
                MovementSystem.StopExfilApproach(agent);
                if (InterchangeExitWalk.TryCarWalk(agent.Position,
                        ExfilArrival.BunkerVolume((ExfiltrationPoint)exit.Target), out var path)
                    && movement.TryWalkInterchange(agent, path))
                {
                    objective.Status = ObjectiveStatus.Moving;
                    _carWalking = true;
                    _carDeadline = Time.time + 45f;
                    Log.Info($"EXFIL WALK: {agent} {exit.Name} from={agent.Position} to={path[path.Length-1]}");
                }
                else ExfilArrival.Abandon(agent, exit);
                return true;
            }
        }
#endif
        var bunker = KeyedExfilAccess.Applies(exit);
        if (bunker && UpdateBunkerStage(exit)) return true;
        var target = KeyedExfilAccess.Destination(exit);
        // A keyed exit owns its final approach all the way into the trigger, including inside the loose 25m radius.
        var distanceToLegSqr = (agent.Position - _leg).sqrMagnitude;
        if (_isOldGas && !_oldGas.Active)
        {
            if (_gasEntranceReached && (agent.Position - target).sqrMagnitude > 625f)
                _gasEntranceReached = false;
            if (!_gasEntranceReached) _oldGas = OldGasApproach.From(agent.Position);
        }
        var approachingWaypoint = _walking && !_finalLeg && distanceToLegSqr > ArrivalSqr;
        if (!bunker && ((!approachingWaypoint && (target - agent.Position).sqrMagnitude <= (_oldGas.Active ? ArrivalSqr : 625f)) || ExfilArrival.IsInside(agent, exit)))
        {
            if (_enabled) { Pause(); objective.Status = ObjectiveStatus.None; Report("final", "local exit approach"); }
            return false;
        }
        if (!_enabled)
        {
            _enabled = true;
            _lake = WoodsLakeRoute.Between(waypoints.RecordedMap, agent.Position, target);
            MovementSystem.StopExfilApproach(agent);
            objective.Status = ObjectiveStatus.Moving;
        }
        _sprint = sprint;
        var now = Time.time;
        _elapsed += _lastTick > 0 ? Mathf.Clamp(now - _lastTick, 0, 1) : 0;
        _lastTick = now;
        if (_progress.Observe(agent.Position, _lake.Current ?? _oldGas.Current ?? target, _elapsed)) { _lastAdvance = _elapsed; _bunkerRetries = 0; }
        if (_stage == BunkerStage.Gate && OperateGate(exit.ExfilGate, now)) return true;
        if (_walking)
        {
            if (agent.Movement.Status == MovementStatus.Moving && agent.Movement.Path is { Length: > 1 } actual
                && (agent.Movement.Target - _leg).sqrMagnitude <= 1f)
                _walkedPath = actual;
            _progress.ObserveLeg(agent.Position, _elapsed);
            if (!(bunker && _finalLeg) && distanceToLegSqr <= ArrivalSqr)
            {
                OperationRouteSearch.Remember(_history, _leg);
                _lastStall = null;
                _progress.ReachedLeg(); _walking = false;
                if (_lake.Advance(_leg)) _progress.Reset();
                if (_oldGas.Advance(_leg)) { _gasEntranceReached = !_oldGas.Active; _progress.Reset(); }
                _failures = _progress.Stalled(_elapsed) ? Mathf.Min(2, _failures + 1) : 0;
                Report("reached", $"point={_leg}");
            }
            else if (_elapsed - _issuedAt > 2f
                && (agent.Movement.Status is MovementStatus.Failed or MovementStatus.Stopped
                    || _elapsed - _issuedAt >= 30f && !_progress.AdvancingAlongLeg(_elapsed)))
            {
                OperationRouteSearch.Remember(_history, _leg);
                var feet = agent.Position;
                if (_lastStall is { } previous && (previous - feet).sqrMagnitude <= 25f
                    && _progress.TryBlockedStep(feet, out var blocked, _walkedPath))
                {
                    agent.Stuck.Recovery.Avoid.AddHint(blocked);
                    Report("detour", $"repeated physical stall feet={feet} avoid={blocked}");
                }
                _lastStall = feet;
                Retry("leg stopped advancing");
                return true;
            }
            else
            {
                if (!_finalLeg && distanceToLegSqr <= LookaheadSqr && agent.Movement.HasPath
                    && agent.Movement.Status == MovementStatus.Moving)
                    PrepareNextLeg(target);
                return true;
            }
        }
        if (_aheadStarted)
        {
            if (_failures == 0 && distanceToLegSqr <= ArrivalSqr)
            {
                if (_route.Pending)
                {
                    PrepareNextLeg(target);
                    if (_route.Pending) return true;
                }
                if (_route.RouteCorners != null && movement.TryFollowPreparedPath(agent, _aheadLeg, _route.RouteCorners, _sprint))
                {
                    BeginLeg(_aheadLeg, _aheadFinal, target, true);
                    return true;
                }
            }
            // A speculative miss never penalizes the exit. Search from the actual arrival
            // position with the normal history, expansion and shared work budget.
            ClearSearch();
            waypoints.ContinueOperationWork(this);
            return true;
        }
        if (now < _nextSearch || !waypoints.TryOperationWork(this)) return true;
        if (!_route.Pending || (agent.Position - _searchOrigin).sqrMagnitude > 9f)
        { _route.Reset(); _searchOrigin = agent.Position; }
        if (!FindLeg(agent.Position, target, _history, _failures, out var point, out var final))
        {
            if (_route.Pending) { waypoints.ContinueOperationWork(this); return true; }
            Retry("no connected approach; " + _route.Diagnostics);
            return true;
        }
        // Old Gas can have a second floor or the fence within the movement job's
        // sampling radius. Keep the route just verified from these feet when safe.
        var useCorners = _oldGas.Active && movement.TryFollowPreparedPath(agent, point, _route.RouteCorners, _sprint);
        if (!useCorners) movement.MoveToByPath(agent, point, sprint: _sprint);
        BeginLeg(point, final, target, useCorners);
        return true;
    }

    private void PrepareNextLeg(Vector3 target)
    {
        if ((_aheadStarted && !_route.Pending) || !waypoints.TryOperationWork(this)) return;
        if (!_aheadStarted)
        {
            _aheadStarted = true;
            _aheadHistory.Clear();
            _aheadHistory.AddRange(_history);
            OperationRouteSearch.Remember(_aheadHistory, _leg);
        }
        if (!FindLeg(_leg, target, _aheadHistory, 0, out _aheadLeg, out _aheadFinal, preview: _walking) && _route.Pending)
            waypoints.ContinueOperationWork(this);
    }

    private bool FindLeg(Vector3 origin, Vector3 target, List<Vector3> history, int failures, out Vector3 point, out bool final, bool preview = false)
    {
        var lake = _lake;
        if (preview) lake.Advance(origin); // Look ahead without consuming a checkpoint before arrival.
        var gas = _oldGas;
        if (preview) gas.Advance(origin);
        var guide = lake.Current ?? gas.Current;
        return _route.Find(origin, guide ?? target, out point, out final, failures, history, floorAware: true, allowedPoint: AllowedPoint,
            finalPoint: _stage == BunkerStage.Gate ? _gateStep.InteractionCheck : _stage == BunkerStage.Room ? InsideRoom : null,
            localAccess: _stage != BunkerStage.None && !guide.HasValue, onwardDestination: guide.HasValue ? target : null,
            entranceShortcut: gas.Shortcut, avoidRetracing: _stage == BunkerStage.None && failures < 2);
    }

    private void ClearSearch()
    {
        _aheadStarted = false;
        _route.Reset();
    }

    private void BeginLeg(Vector3 point, bool final, Vector3 target, bool prepared)
    {
        _walkedPath = null;
        _leg = point;
        _progress.BeginLeg(_route.RouteCorners, _elapsed);
        ClearSearch();
        _walking = true; _finalLeg = final; _issuedAt = _elapsed;
        agent.Objective.DispatchTime = Time.time; agent.Objective.ArrivalPath = null;
        var entrance = !final && _oldGas.Current is { } approach ? $" oldGasApproach={approach}" : "";
        var shore = !final && _lake.Current is { } guide ? $" shoreTarget={guide}" : "";
        Report("leg", $"point={_leg} final={final} remaining={Vector3.Distance(agent.Position, target):F1}m prepared={prepared}{shore}{entrance}");
    }

    private bool UpdateBunkerStage(Waypoint exit)
    {
        // The live state may change between eligibility checks or while another bot operates the gate.
        if (!KeyedExfilAccess.Available(exit))
        { AbandonBunker("gate missing or extraction inactive"); return true; }
        if (ExfilArrival.IsInside(agent, exit))
        {
            Pause(); MovementSystem.StopExfilApproach(agent);
            agent.Objective.ExfilOutsideTriggerSince = -1f;
            agent.Objective.Status = ObjectiveStatus.Extracting;
            Report("inside", $"gate open and feet inside {exit.Name} trigger");
            return true;
        }
        var stage = exit.ExfilGate.DoorState == EDoorState.Open ? BunkerStage.Room : BunkerStage.Gate;
        if (stage != _stage)
        {
            Pause(); _history.Clear(); _progress.Reset();
            _stage = stage; _failures = _bunkerRetries = 0; _lastAdvance = _elapsed;
            _nextSearch = _nextGateCheck = 0;
            _gateStep = new OperationStep { Kind = OperationStepKind.Access, Object = exit.ExfilGate };
            _volume = ExfilArrival.BunkerVolume((ExfiltrationPoint)exit.Target);
            Report(stage == BunkerStage.Gate ? "gate" : "room", $"door={exit.ExfilGate.Id} state={exit.ExfilGate.DoorState}");
        }
        return false;
    }

    private bool OperateGate(Door gate, float now)
    {
        if ((gate.transform.position - agent.Position).sqrMagnitude > 16f)
        { _holdingGate = false; return false; }
        if (now < _nextGateCheck) return _holdingGate;
        _nextGateCheck = now + .25f;
        if (!_gateStep.CanInteract(agent.Position))
        { _holdingGate = false; return false; }
        if (!_holdingGate)
        {
            MovementSystem.StopExfilApproach(agent);
            ClearSearch(); _walking = false; _lastAdvance = _elapsed;
            _holdingGate = true;
        }
        if (_elapsed - _lastAdvance > 45f) AbandonBunker("native door interaction did not complete");
        else movement.UseObjectiveGate(agent, gate, _exit.FactoryKeyedExit ? "FACTORY EXFIL" : "WOODS BUNKER");
        return true;
    }

    private static bool AllowedPoint(Vector3 point) => !DangerZones.IsInside(point);

    private bool InsideRoom(Vector3 point) => ExfilArrival.BunkerContains(_volume, point);

    private void AbandonBunker(string reason)
    {
        Report("unavailable", reason);
        Pause(); MovementSystem.StopExfilApproach(agent);
        if (agent.SoloExtractRequested) agent.SoloKeyedExfilChoice = false;
        ExfilArrival.Abandon(agent, _exit, squadWide: !agent.SoloExtractRequested);
    }

    private void Retry(string reason)
    {
        if (_stage != BunkerStage.None && ++_bunkerRetries >= 3 && _elapsed - _lastAdvance >= 45f)
        { AbandonBunker(reason); return; }
        _walking = false; ClearSearch(); MovementSystem.StopExfilApproach(agent);
        _failures = Mathf.Min(2, _failures + 1);
        _nextSearch = Time.time + (_failures < 2 ? 3f : 10f);
        Report("retry", reason);
        // Keep the authorized exit and extraction intent. No wrong-side fallback or remote despawn.
    }

    private void Report(string state, string reason)
    {
        var detail = $"exit={_exit.Name} state={state} reason={reason}";
        Log.Info($"EXFIL ROUTE: {agent} {detail}");
        PerformanceJournal.Event("exfil-route", agent.Bot.Profile?.Id, detail, agent.Squad?.Id ?? -1);
    }
}

// Old Gas has an underground trigger beside a fenced yard. Use the surface entrance
// before staging toward the basement. When the yard is cut off, the northern road
// reconnects the two sides on the Customs mesh. Every leg still needs a live path.
internal struct OldGasApproach
{
    private static readonly Vector3 Exit = new(309.65f, -2f, -174.86f);
    private static readonly Vector3[] Route =
    {
        new(285.13f, 1.49f, -103.65f), new(297.43f, 1.61f, -72.25f),
        new(314.53f, 3.87f, -47.47f), new(318.00f, 1.58f, -95.82f),
        new(352.20f, -.15f, -120.75f), new(340.50f, 1.15f, -154.10f),
        new(314.10f, 1.46f, -186.60f)
    };
    private int _next;
    internal bool Active => _next > 0;
    internal Vector3? Current => Active ? Route[_next - 1] : null;
    internal Vector3? Shortcut => Active && _next < Route.Length ? Route[Route.Length - 1] : null;

    internal static bool IsExit(string map, Vector3 target) =>
        (target - Exit).sqrMagnitude <= 9f && (string.Equals(map, "Customs", System.StringComparison.OrdinalIgnoreCase)
            || string.Equals(map, "bigmap", System.StringComparison.OrdinalIgnoreCase));

    internal static OldGasApproach From(Vector3 feet)
    {
        if ((feet - Exit).sqrMagnitude > 80f * 80f
            || (feet - Route[Route.Length - 1]).sqrMagnitude < 16f || feet.y < -.9f && (feet - Exit).sqrMagnitude < 144f)
            return default;
        return new OldGasApproach { _next = feet.x < 298f ? 1 : Route.Length };
    }

    internal bool Advance(Vector3 point)
    {
        if (!Active) return false;
        if ((point - Route[Route.Length - 1]).sqrMagnitude < 16f) { _next = 0; return true; }
        if ((point - Route[_next - 1]).sqrMagnitude >= 16f) return false;
        _next++;
        return true;
    }
}
