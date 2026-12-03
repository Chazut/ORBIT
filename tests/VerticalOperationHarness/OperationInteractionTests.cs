using System.Collections;
using EFT;
using EFT.Interactive;
using Orbit.Api;
using Orbit.Entities;
using Orbit.Helpers;
using Orbit.Systems;
using UnityEngine;
using UnityEngine.AI;

static class OperationInteractionTests
{
    static int checks;
    static void Check(bool value, string label) { checks++; if (!value) throw new Exception(label); }
    sealed class DelayedDoor : Door
    {
        public bool Fail;
        public override IEnumerator UnlockCoroutine()
        {
            yield return null;
            Check(InteractingPlayer != null, "native delayed unlock retains actor for trigger");
            if (Fail) throw new NullReferenceException("test native trigger");
            Unlock();
        }
    }
    sealed class ReleaseFailure : Door
    {
        public override void SetUser(Player actor)
        { if (actor == null) throw new Exception("test setter failure"); base.SetUser(actor); }
    }
    public static void Run()
    {
        Time.time = 1;
        var actor = new Player();
        var lease = new OperationInteraction();
        var delayed = new DelayedDoor { DoorState = EDoorState.Locked };
        lease.Begin(delayed, actor); lease.Unlock(delayed);
        Time.time++;
        Check(lease.Check(delayed) == OperationInteraction.Result.Waiting && delayed.InteractingPlayer == actor,
            "Locked while unlock coroutine is running is not considered settled");
        delayed.RunCoroutines(); lease.Poll();
        Check(delayed.DoorState == EDoorState.Shut && delayed.InteractingPlayer == null, "finished unlock releases actor");
        Time.time += 5;
        Check(lease.Check(delayed) == OperationInteraction.Result.Ready, "open follows successful native unlock");
        lease.Begin(delayed, actor); delayed.LockForInteraction();
        delayed.BeforeInteract = () => Check(delayed.InteractingPlayer == actor, "native open trigger sees actor");
        delayed.Interact(new(EInteractionType.Open)); lease.Poll();
        Check(delayed.DoorState == EDoorState.Open && delayed.InteractingPlayer == null, "open is preserved on completion");

        foreach (var failAsync in new[] { false, true })
        {
            lease = new();
            delayed = new() { DoorState = EDoorState.Locked, Fail = failAsync };
            lease.Begin(delayed, actor); lease.Unlock(delayed);
            if (failAsync) delayed.RunCoroutines(); else lease.Reset();
            delayed.RunCoroutines();
            Check(delayed.DoorState == EDoorState.Locked && delayed.InteractingPlayer == null,
                "cancel or async exception stops owned unlock before releasing actor");
        }
        foreach (var timeout in new[] { false, true })
        {
            lease = new(); var door = new Door { CurrentAngle = 0 };
            for (var i = 0; i < 3; i++)
            {
                Check(lease.Check(door) == OperationInteraction.Result.Ready, "retry remains available within budget");
                lease.Begin(door, actor); door.LockForInteraction();
                if (timeout) { Time.time += 12; lease.Poll(); } else lease.Fault();
                Check(door.DoorState == EDoorState.Shut && door.CurrentAngle == 0 && door.InteractingPlayer == null,
                    "failed native open restores owned state without forcing success");
                Time.time += 2;
            }
            Check(lease.Check(door) == OperationInteraction.Result.Failed, "third failed interaction abandons");
        }
        foreach (var revisionOnly in new[] { false, true })
        {
            lease = new(); var door = new Door();
            lease.Begin(door, actor); door.LockForInteraction();
            var other = revisionOnly ? actor : new Player();
            if (revisionOnly) OrbitDoorEvents.Revisions[door] = 1; else door.SetUser(other);
            lease.Poll(); lease.Reset();
            Check(door.InteractingPlayer == other && door.DoorState == EDoorState.Interacting,
                "new actor or external revision is never reverted");
        }
        lease = new(); var busy = new Door { InteractingPlayer = new Player(), DoorState = EDoorState.Interacting };
        foreach (var foreign in new[] { false, true })
        {
            var stalled = new Door { CurrentAngle = 0 };
            var opening = new OperationInteraction(); opening.Begin(stalled, actor);
            stalled.DoorState = EDoorState.Open; stalled.CurrentAngle = 40;
            Check(!OperationInteraction.OpenPoseSettled(stalled), "Open state alone does not prove arrival at the open angle");
            if (foreign) OrbitDoorEvents.Revisions[stalled] = 1;
            Time.time += 12; opening.Poll();
            Check(foreign ? stalled.DoorState == EDoorState.Open && stalled.CurrentAngle == 40
                : stalled.DoorState == EDoorState.Shut && stalled.CurrentAngle == 0,
                "stalled Open animation restores only the owned transition");
        }
        var breached = new Door { DoorState = EDoorState.Open, CurrentAngle = 180, IsBroken = true };
        Check(OperationInteraction.OpenPoseSettled(breached), "breached door accepts its actual breach pose");
        breached.IsBroken = false;
        Check(!OperationInteraction.OpenPoseSettled(breached), "ordinary door cannot borrow the breach angle");
        breached.CurrentAngle = 450;
        Check(OperationInteraction.OpenPoseSettled(breached), "equivalent wrapped open angle is valid");
        CheckUltraSwing(actor);
        Check(lease.Check(busy) == OperationInteraction.Result.Waiting, "foreign interaction gets grace period");
        Time.time += 15;
        Check(lease.Check(busy) == OperationInteraction.Result.Failed && lease.Attempts == 0
            && busy.InteractingPlayer != null && busy.DoorState == EDoorState.Interacting,
            "foreign stuck state fails without mutation or 600s wait");
        lease = new(); var nativeSwitch = new Switch();
        lease.Begin(nativeSwitch, actor); nativeSwitch.LockForInteraction(); lease.Reset();
        Check(nativeSwitch.DoorState == EDoorState.Interacting && nativeSwitch.InteractingPlayer == null,
            "cancelling operation does not rewrite switch animation with delayed native chain effects");
        lease = new(); var broken = new ReleaseFailure();
        lease.Begin(broken, actor); broken.LockForInteraction(); lease.Fault();
        Check(lease.Check(broken) == OperationInteraction.Result.Failed, "cleanup exception is logged and terminal");
        lease.Reset(); // Must not throw or retain a reference into the ended plan.

        // Actual OperationPlan, including reach, retries, main completion and ownership cleanup.
        foreach (var failCount in new[] { 0, 1, 99 })
        {
            ServerConfig.MultiStep = new(); Time.time = 1; Time.frameCount = 0;
            NavMesh.SampleQuery = (p, r) => (true, p);
            NavMesh.PathQuery = (a, b, p) => { p.status = NavMeshPathStatus.PathComplete; p.corners = [a, b]; return true; };
            var door = new Door { Id = "Shopping_Mall_DesignStuff_00052", transform = new() { position = new(2, 0, 0) } };
            door.BeforeInteract = () =>
            {
                Check(door.InteractingPlayer != null, "ULTRA native call has actor");
                if (door.Interactions <= failCount) throw new NullReferenceException("test ULTRA trigger after LockForInteraction");
            };
            var def = new OperationDefinition { Id = "ultra", Power = new Switch { DoorState = EDoorState.Open } };
            def.Steps.Add(new() { Label = "Unlock Ultra Medical", Kind = OperationStepKind.Access, Object = door });
            var squad = new Squad(); squad.Members.Add(new() { Squad = squad, IsDormant = true });
            var ws = new WaypointSystem(); var plan = new OperationPlan(def, false) { Main = new() };
            plan.Begin(squad);
            for (int i = 0; i < 800 && plan.Active; i++)
            {
                Time.time += .1f; Time.frameCount++;
                plan.Tick(squad, ws, false); ws.PumpWork();
                if (squad.Leader.Objective.Location is { } order) squad.Leader.Position = order.Position;
            }
            Check(!plan.Active && plan.Main.Completed && door.InteractingPlayer == null, "ULTRA completes or abandons and cleans up");
            Check(failCount < 3 ? plan.Status == "completed" : plan.Status == "interaction failed",
                "ULTRA native success or bounded retries produce correct outcome: " + plan.Status);
            Check(door.Interactions == Math.Min(failCount + 1, 3), "ULTRA retry count");
            Check(Time.time < 30, "ULTRA no nine-minute interaction stall");
        }
        File.WriteAllLines(OrbitTestPaths.Output("work/raid316-fixes/operation-events.log"), Orbit.Log.Messages);
        Console.WriteLine($"PASS {checks} raid316 native interaction recovery checks");
    }

    private static void CheckUltraSwing(Player actor)
    {
        var door = new Door { OpenAngle = -108, CurrentAngle = 0 };
        var swing = OrbitDoorPose.Interaction(door);
        swing.ResultState = EDoorState.Open;
        swing.ResultAngle = 108;
        swing.Duration = 2f;
        var interaction = new OperationInteraction();
        interaction.Begin(door, actor);
        door.DoorState = EDoorState.Open;
        foreach (var angle in new[] { 0f, 40f, -108f })
        {
            door.CurrentAngle = angle;
            interaction.Poll();
            Check(door.InteractingPlayer == actor && !OperationInteraction.OpenPoseSettled(door),
                $"wait for the requested +108 swing at {angle}");
        }
        var openedLogs = Orbit.Log.Messages.Count(s => s.Contains("result=opened "));
        door.CurrentAngle = 108;
        Time.time += 12;
        interaction.Poll();
        Check(door.InteractingPlayer == null && door.DoorState == EDoorState.Open && door.CurrentAngle == 108,
            "ULTRA stays open even when first polled at the timeout");
        interaction.Reset();
        Check(Orbit.Log.Messages.Count(s => s.Contains("result=opened ")) == openedLogs + 1,
            "one success log per settled interaction, even when polled at timeout");
        Check(OperationInteraction.OpenPoseSettled(door), "the next objective sees the released door open");
        door.DoorState = EDoorState.Shut; door.CurrentAngle = 0;
        interaction.Begin(door, actor);
        door.DoorState = EDoorState.Open; door.CurrentAngle = 45;
        Time.time += 12; interaction.Poll();
        Check(door.DoorState == EDoorState.Shut && door.CurrentAngle == 0 && swing.Break,
            "a stalled reversed swing still times out and restores its owned door");
        foreach (var invalid in new[] { "aborted", "uninitialized", "closing", "shut endpoint" })
        {
            swing.Break = invalid == "aborted";
            swing.Duration = invalid == "uninitialized" ? 0 : 2;
            swing.ResultState = invalid == "closing" ? EDoorState.Shut : EDoorState.Open;
            swing.ResultAngle = invalid == "shut endpoint" ? 0 : 108;
            Check(OrbitDoorPose.TargetAngle(door) == -108, $"ignore {invalid} native swing");
        }

        // A fresh, locked ULTRA objective must progress through access to the loot step.
        foreach (float end in new[] { 108f, -108f })
        {
            Time.time = 1; Time.frameCount = 0; ServerConfig.MultiStep = new();
            NavMesh.SampleQuery = (p, r) => (true, p);
            NavMesh.PathQuery = (a,b,p) => { p.status = NavMeshPathStatus.PathComplete; p.corners = [a,b]; return true; };
            var medical = new Door { Id = "Shopping_Mall_DesignStuff_00052", OpenAngle = -108,
                DoorState = EDoorState.Locked, CurrentAngle = 0, transform = new() { position = new(2, 0, 0) } };
            medical.BeforeInteract = () => {
                var motion = OrbitDoorPose.Interaction(medical);
                motion.ResultState = EDoorState.Open; motion.ResultAngle = end; motion.Duration = 2;
                medical.CurrentAngle = end;
            };
            var definition = new OperationDefinition { Id = "ultra", Power = new Switch { DoorState = EDoorState.Open } };
            definition.Steps.Add(new() { Label = "Unlock medical room", Kind = OperationStepKind.Access, Object = medical });
            definition.Steps.Add(new() { Label = "Loot medical room", Kind = OperationStepKind.Loot, Object = medical });
            var squad = new Squad(); squad.Members.Add(new() { Squad = squad });
            var plan = new OperationPlan(definition, false) { Main = new() };
            var ws = new WaypointSystem(); plan.Begin(squad);
            for (int i = 0; i < 800 && plan.Active && plan.Index == 0; i++)
            {
                Time.time += .1f; Time.frameCount++;
                plan.Tick(squad, ws, false); ws.PumpWork();
                if (squad.Leader.Objective.Location is { } order) squad.Leader.Position = order.Position;
            }
            Check(plan.Current?.Kind == OperationStepKind.Loot && medical.DoorState == EDoorState.Open
                && medical.InteractingPlayer == null && medical.UnlockCalls == 1 && medical.Interactions == 1,
                $"ULTRA reaches loot with one unlock and one open at {end}: index={plan.Index} status={plan.Status}");
        }
    }
}
