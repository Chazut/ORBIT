using EFT;using EFT.Interactive;
using UnityEngine;
using Orbit.Api;
// Generated from the current MovementSystem methods by generate_movement.py.
internal sealed class MovementDoorProbe {
    private enum GhostDoorStage { AwaitUnlock, AwaitOpen }
    internal sealed class Agent {public int Id=1;public Vector3 Position=default;public bool IsActive=true,IsDormant;public DoorBot Bot=new();public DoorPlayer Player=new();}
    private readonly Dictionary<long,DoorOpenWatch> _pendingDoorOpens=new();
    private readonly List<long> _doorWatchRemoveBuffer=new();
    private readonly List<GhostPendingDoor> _ghostPendingDoors=new();
    private static long DoorWatchKey(int agentId,int doorId)=>((long)agentId<<32)|(uint)doorId;
    private void GhostOpenDoor(Agent agent,Door door,string why,bool respectCooldown){ Opens++;door.DoorState=EDoorState.Open;door.CurrentAngle=90; }
    public int Opens;
    private static void AlignAfterOpening(Agent agent, Door door) { }
    private static void QueueGhostDoorCarveCheck(Agent agent, Door door) { }
    public int Pending=>_pendingDoorOpens.Count+_ghostPendingDoors.Count;
    public void Watch(Door door)=>StartDoorWatch(new Agent(),door,"Open");
    public void Watch(Agent a,Door d)=>StartDoorWatch(a,d,"Open");
    public void Ghost(Door door,bool unlock=false)=>_ghostPendingDoors.Add(new GhostPendingDoor {Door=door,Agent=new Agent(),Deadline=UnityEngine.Time.time+3,Stage=unlock?GhostDoorStage.AwaitUnlock:GhostDoorStage.AwaitOpen,StartAngle=door.CurrentAngle,DoorRevision=OrbitDoorEvents.Revision(door)});
    public void Tick(){TickDoorOpenWatches();TickGhostPendingDoors();}
    static class Log {public static void Info(string s){} public static void Debug(string s){} public static void Warning(string s){} }
    private const float GhostUnlockTimeoutSeconds = 4f;
    private const float GhostOpenTimeoutSeconds = 3f;      // swing never started (leaf angle unchanged)
    private const float GhostSwingTimeoutSeconds = 10f;    // swing started but never settled to Open
    private const float GhostSwingAngleEpsilon = 1f;       // degrees: leaf moved => BSG's coroutine is running
    private const float DoorWatchTimeoutSeconds = 3f;
    private const float DoorWatchMinPhaseDistance = 2f;
    private struct GhostPendingDoor
    {
        public Door Door;
        public Agent Agent;
        public float Deadline;
        public GhostDoorStage Stage;
        public float StartAngle;
        public ulong DoorRevision;
    }
    private struct DoorOpenWatch
    {
        public Agent Agent;
        public Door Door;
        public float RequestedAtTime;
        public Vector3 DoorPos;
        public float InitDistance;
        public string Kind;
        public ulong DoorRevision;
    }
    private void StartDoorWatch(Agent agent, Door door, string kind)
    {
        var key = DoorWatchKey(agent.Id, door.GetInstanceID());
        var doorPos = door.transform.position;
        var initDist = Vector3.Distance(agent.Position, doorPos);
        _pendingDoorOpens[key] = new DoorOpenWatch
        {
            Agent = agent,
            Door = door,
            RequestedAtTime = Time.time,
            DoorPos = doorPos,
            InitDistance = initDist,
            Kind = kind,
            DoorRevision = Orbit.Api.OrbitDoorEvents.Revision(door),
        };
        Log.Info($"DoorWatch: {agent} initiated {kind} on door Id={door.Id} (state={door.DoorState}, dist={initDist:F1}m)");
    }
    private static void SnapDoorOpen(Door door)
    {
        try
        {
            var targetAngle = Orbit.Api.OrbitDoorPose.TargetAngle(door);
            door.DoorState = EDoorState.Open;
            door.CurrentAngle = targetAngle;
            EFT.GlobalEvents.GlobalEventsController.CreateEvent<EFT.GlobalEvents.InteractiveObjectInteractionResultEvent>()
                .Invoke(door, EDoorState.Open);
            Orbit.Api.OrbitDoorEvents.Raise(door, Orbit.Api.OrbitDoorEvents.Operation.Finalize);
        }
        catch (Exception e)
        {
            Log.Debug($"ghost door snap-open on {door.Id} failed: {e.Message}");
        }
    }
    private void TickDoorOpenWatches()
    {
        if (_pendingDoorOpens.Count == 0) return;
        var now = Time.time;
        _doorWatchRemoveBuffer.Clear();
        foreach (var kv in _pendingDoorOpens)
        {
            var watch = kv.Value;
            if (watch.Door == null || watch.Agent == null
                || watch.DoorRevision != Orbit.Api.OrbitDoorEvents.Revision(watch.Door))
            {
                _doorWatchRemoveBuffer.Add(kv.Key);
                continue;
            }

            var state = watch.Door.DoorState;
            var elapsed = now - watch.RequestedAtTime;
            if (elapsed < DoorWatchTimeoutSeconds) continue;

            var currentDist = Vector3.Distance(watch.Agent.Position, watch.DoorPos);
            // Only a genuine phase-through: the bot moved past the door AND it's still CLOSED. Without the
            // state gate this false-fired every raid on legitimate opens (door reached Open/Interacting and the
            // bot simply walked through it).
            if (currentDist > watch.InitDistance && currentDist >= DoorWatchMinPhaseDistance
                && state != EDoorState.Open && state != EDoorState.Interacting)
            {
                Log.Warning($"DoorWatch: {watch.Agent} PHANTOM-WALKED through door Id={watch.Door.Id} — requested {watch.Kind} {elapsed:F1}s ago, state still={state}, agent moved from {watch.InitDistance:F1}m → {currentDist:F1}m (past the door)");
            }
            else
            {
                Log.Debug($"DoorWatch: {watch.Agent} watch timeout on door Id={watch.Door.Id} after {elapsed:F1}s, state={state}, dist {watch.InitDistance:F1}m → {currentDist:F1}m — interaction may have failed but bot didn't pass through");
            }

            // Bot-driven interactions never finalize the BSG door state: the animation plays and the door is
            // visually open, but DoorState stays Interacting forever (the completion callback is tied to
            // player-side animation events bots don't emit). Finalize it to Open so the leaf STAYS open instead
            // of snapping shut 3 s after the bot walked through. We used to settle it to Shut to re-arm
            // HandleDoors against phase-through through an Interacting-skipped door, but per-door collision now
            // blocks that regardless of state, so leaving it open is both safe and what a just-opened door
            // should do.
            if (state == EDoorState.Interacting)
            {
                try
                {
                    SnapDoorState(watch.Door, EDoorState.Open);
                    Log.Debug($"DoorWatch: finalized door Id={watch.Door.Id} Interacting → Open after {watch.Kind} window (bot interactions never finalize door state) — leaf snapped open");
                }
                catch (System.Exception e)
                {
                    Log.Debug($"DoorWatch: failed to finalize door Id={watch.Door.Id}: {e.Message}");
                }
            }
            FinishWatchedDoorInteraction(watch.Agent, watch.Door);
#if SPT5
            AlignAfterOpening(watch.Agent, watch.Door);
#endif
            _doorWatchRemoveBuffer.Add(kv.Key);
        }
        for (var i = 0; i < _doorWatchRemoveBuffer.Count; i++) _pendingDoorOpens.Remove(_doorWatchRemoveBuffer[i]);
    }
    private void TickGhostPendingDoors()
    {
        if (_ghostPendingDoors.Count == 0) return;
        var now = Time.time;
        for (var i = _ghostPendingDoors.Count - 1; i >= 0; i--)
        {
            var pending = _ghostPendingDoors[i];
            var door = pending.Door;
            if (door == null || pending.DoorRevision != Orbit.Api.OrbitDoorEvents.Revision(door))
            {
                _ghostPendingDoors.RemoveAt(i);
                continue;
            }
            var state = door.DoorState;
            switch (pending.Stage)
            {
                case GhostDoorStage.AwaitUnlock:
                    if (state == EDoorState.Shut)
                    {
                        // Latch released: swing it open right away (no cooldown, this is our own sequence).
                        _ghostPendingDoors.RemoveAt(i);
                        GhostOpenDoor(pending.Agent, door, "after unlocking it", respectCooldown: false);
                    }
                    else if (state == EDoorState.Open || (state == EDoorState.Interacting && now > pending.Deadline))
                    {
                        _ghostPendingDoors.RemoveAt(i); // someone else opened it, or a swing is already running
                    }
                    else if (now > pending.Deadline)
                    {
                        Log.Debug($"{pending.Agent} ghost unlock on door {door.Id}: still {state} after {GhostUnlockTimeoutSeconds:F0}s, giving up");
                        _ghostPendingDoors.RemoveAt(i);
                    }
                    break;
                case GhostDoorStage.AwaitOpen:
                    if (state == EDoorState.Open)
                    {
                        Log.Debug($"{pending.Agent} ghost door {door.Id} swung open (BSG animation settled)");
                        _ghostPendingDoors.RemoveAt(i);
#if SPT5
                        QueueGhostDoorCarveCheck(pending.Agent, door);
#endif
                    }
                    else if (Mathf.Abs(Mathf.DeltaAngle(door.CurrentAngle, pending.StartAngle)) > GhostSwingAngleEpsilon)
                    {
                        // Leaf is moving: BSG's swing coroutine owns the door (DoorState flips to Open only at its
                        // end). Wait for it, snap only if it hangs.
                        if (now > pending.Deadline + GhostSwingTimeoutSeconds)
                        {
                            Log.Debug($"{pending.Agent} ghost open on door {door.Id}: swing started but state still {state} after {GhostOpenTimeoutSeconds + GhostSwingTimeoutSeconds:F0}s, snapping open");
                            SnapDoorOpen(door);
                            _ghostPendingDoors.RemoveAt(i);
#if SPT5
                            QueueGhostDoorCarveCheck(pending.Agent, door);
#endif
                        }
                    }
                    else if (now > pending.Deadline)
                    {
                        // Leaf never moved: Open() was refused by BSG's interaction gate. Settle it by hand.
                        Log.Debug($"{pending.Agent} ghost open on door {door.Id}: swing never started, state {state} after {GhostOpenTimeoutSeconds:F0}s, snapping open");
                        SnapDoorOpen(door);
                        _ghostPendingDoors.RemoveAt(i);
#if SPT5
                        QueueGhostDoorCarveCheck(pending.Agent, door);
#endif
                    }
                    break;
            }
        }
    }
    private static void SnapDoorState(Door door, EDoorState state,
        Orbit.Api.OrbitDoorEvents.Operation operation = Orbit.Api.OrbitDoorEvents.Operation.Finalize)
    {
        // The open pose is the swing's result angle when the interaction set one (OrbitDoorPose), else the door's open angle.
        var angle = state == EDoorState.Open ? Orbit.Api.OrbitDoorPose.TargetAngle(door) : door.GetAngle(state);
        door.DoorState = state;
        door.CurrentAngle = angle;
        EFT.GlobalEvents.GlobalEventsController.CreateEvent<EFT.GlobalEvents.InteractiveObjectInteractionResultEvent>()
            .Invoke(door, state);
        Orbit.Api.OrbitDoorEvents.Raise(door, operation);
    }
    private static void FinishWatchedDoorInteraction(Agent agent, Door door)
    {
        var player = agent?.Player;
        var context = player?.MovementContext;
        // The watch has already waited for the animation and verified its door
        // revision. Never stop a newer interaction, loot, medicine or SAIN work.
        if (context == null || player.CurrentState?.Name != EPlayerState.DoorInteraction
            || door.DoorState is not (EDoorState.Open or EDoorState.Breaching)) return;
        var refusal = agent.IsActive != true || agent.IsDormant || agent.Bot == null || agent.Bot.IsDead ? "not-awake-orbit"
            : agent.Bot.Memory.IsUnderFire || agent.Bot.Memory.GoalEnemy != null ? "combat"
            : agent.Bot.Medecine.Using ? "medicine"
#if SPT5
            : !Orbit.Helpers.Same.Ref(context.InteractionInfo.WorldInteractiveObject, door) ? "interaction-changed" : null;
#else
            : !ReferenceEquals(context.InteractionInfo.WorldInteractiveObject, door) ? "interaction-changed" : null;
#endif
        if (refusal != null)
        {
            Log.Debug($"DOOR COMPLETION: {agent} door={door.Id} action=release-skipped reason={refusal}");
            return;
        }
        try
        {
            context.StopAnyInteractions();
            Log.Info($"DOOR COMPLETION: {agent} door={door.Id} action=release-owned-animation state={door.DoorState}");
        }
        catch (System.Exception ex)
        {
            Log.Warning($"DOOR COMPLETION: {agent} door={door.Id} action=release-failed error={ex.Message}");
        }
    }

}