using Orbit;
using Orbit.Entities;
using Orbit.Helpers;
using Orbit.Systems;
using UnityEngine;
using UnityEngine.AI;

int checks = 0;
void Check(bool value, string reason)
{
    checks++;
    if (!value) throw new Exception(reason);
}
bool Near(Vector3 a, Vector3 b) => (a - b).sqrMagnitude < .00001f;
Agent[] Group(int count = 4)
{
    Time.frameCount++;
    Physics.Obstacle = false;
    NavMesh.Missing = NavMesh.Disconnected = false;
    NavMesh.Width = 99; NavMesh.Floor = 0;
    var squad = new Squad();
    var agents = Enumerable.Range(0, count).Select(i => new Agent { Id = i + 42, Squad = squad }).ToArray();
    squad.Members.AddRange(agents);
    return agents;
}
Vector3 Prepare(Agent agent, bool door = false, bool sprint = false)
{
    Time.frameCount++;
    SquadTravel.Steer(agent, Vector3.forward, door, sprint);
    agent.Movement.SquadTravel.NextProbe = Time.time;
    return SquadTravel.Steer(agent, Vector3.forward, door, sprint);
}

var group = Group();
var follower = group[1];
var direction = Prepare(follower);
Check(direction.x < -.1f && direction.z > .5f, "open ground gives the first follower a left lane and forward progress");
Check(follower.Movement.PathRevision == 0 && follower.Movement.Target.z == 100, "lane selection keeps route and objective intact");
Check(Prepare(group[2]).x > .1f, "the next follower takes the opposite side");
Check(MathF.Abs(Prepare(group[0]).x) < .2f, "point man retains a small forward lane");

foreach (float width in new[] { .1f, .6f, 1.7f })
{
    group = Group(); NavMesh.Width = width; follower = group[1]; direction = Prepare(follower);
    Check(!follower.Movement.SquadTravel.HasLane || MathF.Abs(follower.Movement.SquadTravel.LaneTarget.x) <= width,
        "narrow corridor accepts only lanes inside its boundaries");
    Check(direction.z > 0 && direction.sqrMagnitude > .99f, "narrow corridor falls back without stopping");
}

foreach (Action obstacle in new Action[] {
    () => Physics.Obstacle = true, () => NavMesh.Disconnected = true,
    () => NavMesh.Missing = true, () => NavMesh.Floor = 3f })
{
    group = Group(); obstacle(); follower = group[1];
    Check(Near(Prepare(follower), Vector3.forward), "walls, holes and wrong floors retain ordinary movement");
    Check(!follower.Movement.SquadTravel.HasLane, "invalid geometry cannot leave a cached lane");
}

foreach (Action<Agent> interrupt in new Action<Agent>[] {
    a => a.IsActive = false, a => a.IsDormant = true, a => a.SoloExtractRequested = true,
    a => a.SoloExtractIsEmergency = true, a => a.Movement.Prone = true,
    a => a.Movement.Status = MovementStatus.Stopped, a => a.Bot.Memory.GoalEnemy = new(),
    a => a.Bot.Memory.IsUnderFire = true, a => a.Bot.Medecine.Using = true,
    a => a.Bot.DoorOpener.Interacting = true, a => a.Movement.DoorInteractHoldUntil = Time.time + 2,
    a => a.Look.Target = new(4, 5, 6), a => a.TaskAssignment.Task = new(),
    a => a.Movement.Travel = new() { Paused = true }, a => a.Movement.Path = null })
{
    group = Group(); follower = group[1]; Prepare(follower); interrupt(follower);
    Check(Near(SquadTravel.Steer(follower, Vector3.forward, false, false), Vector3.forward), "handoff retains ordinary movement");
    Check(!SquadTravel.TryLook(follower, out _), "handoff releases watch direction immediately");
    Check(!follower.Movement.SquadTravel.HasLane, "handoff discards the optional lane");
}
group = Group(); follower = group[1]; Prepare(follower);
Check(Near(Prepare(follower, door: true), Vector3.forward), "approaching a door keeps the precise route");
group = Group(1); Check(Near(Prepare(group[0]), Vector3.forward), "solo travel is unchanged");
group = Group(); follower = group[1]; foreach (var a in group.Where(a => a != follower)) a.Position = new(500, 0, 500);
Check(Near(Prepare(follower), Vector3.forward), "separated squad members do not drift toward a formation");

group = Group(); follower = group[1]; Prepare(follower);
follower.Movement.PathRevision++; NavMesh.Disconnected = true;
Check(Near(Prepare(follower), Vector3.forward), "repath invalidates a previously usable lane");
group = Group(); follower = group[1]; follower.Position = new(0, 0, 98);
Check(Near(Prepare(follower), Vector3.forward) && !SquadTravel.TryLook(follower, out _), "final approach has no offset or rear watch");
group = Group(); follower = group[1]; follower.Movement.Path = [new(0, 0, 0), new(0, 0, 22), new(100, 0, 22)];
Check(Near(Prepare(follower), Vector3.forward) && !SquadTravel.TryLook(follower, out _), "tight corner converges on the native route");

group = Group(); follower = group[1]; Prepare(follower);
Time.time = follower.Movement.SquadTravel.NextScan + .01f; Prepare(follower); SquadTravel.TryLook(follower, out _);
Time.time += 1.5f; Prepare(follower);
follower.Player.Velocity = Vector3.up;
#if !SPT5
// Managed guards keep facing through the action's explicit look target.
follower.Look.Target = new(8, 2, 8);
#endif
LookSystem.Update([follower]);
Check(follower.Bot.Steering.Calls == 0, "stationary looter keeps its action facing even with vertical drift");
follower.Look.Target = null;
follower.Player.Velocity = Vector3.forward;
LookSystem.Update([follower]);
Check(follower.Bot.Steering.Direction.x < -.8f, "production look system faces the left watch sector");
Check(follower.Look.Target == null, "watching never claims a task's look override");
int calls = follower.Bot.Steering.Calls;
follower.IsActive = false; LookSystem.Update([follower]);
Check(follower.Bot.Steering.Calls == calls, "inactive bot receives no steering commands");
follower.IsActive = true; follower.Look.Target = new(8, 2, 8); LookSystem.Update([follower]);
Check(follower.Bot.Steering.Calls == calls && follower.Look.Target.Value.x == 8, "interaction look is not overwritten");

group = Group(); follower = group[1]; Prepare(follower, sprint: true);
Check(!SquadTravel.TryLook(follower, out _), "sprint request keeps forward vision");
Prepare(follower); follower.Player.Physical.Sprinting = true;
Check(!SquadTravel.TryLook(follower, out _), "actual sprint cancels a previously prepared scan");

// Execute the production input transform, including a body facing away from its travel vector.
for (int yaw = -180; yaw <= 180; yaw++)
{
    var world = new Vector3(.3f, 0, .95f).normalized;
    var local = NativeMovement.Calc(world, new Vector2(yaw, 0));
    var reconstructed = Quaternion.Euler(0, yaw, 0) * new Vector3(local.x, 0, local.y);
    Check(Near(world, reconstructed), "native local input preserves world movement while body rotates");
    Check(local.x * local.x + local.y * local.y > .999f, "watching does not issue a stop input");
}
Check(NativeMovement.Calc(Vector3.forward, new Vector2(160, 0)).y < -.9f, "rear watch uses native backwards walking input");

// Advance a body along a straight route and around a right angle, with real steering output.
group = Group(); follower = group[1];
follower.Movement.Path = [new(0, 0, 0), new(0, 0, 60), new(60, 0, 60)];
follower.Movement.Target = new(60, 0, 60);
float widest = 0;
bool finished = false;
for (int tick = 0; tick < 3000; tick++)
{
    Time.time = tick * .04f; Time.frameCount++;
    var end = follower.Movement.Path[follower.Movement.CurrentCorner];
    if ((end - follower.Position).magnitude < .35f)
    {
        if (follower.Movement.CurrentCorner == 2) { finished = true; break; }
        follower.Movement.CurrentCorner++;
        end = follower.Movement.Path[follower.Movement.CurrentCorner];
    }
    group[0].Position = follower.Position + new Vector3(0, 0, 5);
    var step = SquadTravel.Steer(follower, (end - follower.Position).normalized, false, false);
    if (follower.Movement.CurrentCorner == 1) widest = MathF.Max(widest, MathF.Abs(follower.Position.x));
    follower.Position += step * .08f;
    Check(step.sqrMagnitude > .99f, "route following does not pause for a lane or a corner");
}
Check(finished && widest > 1.4f, "body spreads in open ground, converges at the corner and reaches the objective");
Check((follower.Position - follower.Movement.Target).magnitude < .35f, "optional spread does not prevent precise arrival");

// Scheduling, geometry budget and diagnostic rate under many simultaneous moving squads.
group = Group(12);
Time.time = 0;
Log.InfoEnabled = PerformanceJournal.Enabled = true;
Log.Lines = PerformanceJournal.Events = 0;
var seenLeft = new bool[group.Length]; var seenRight = new bool[group.Length]; var seenRear = new bool[group.Length];
for (int tick = 0; tick < 6000; tick++)
{
    Time.time = tick * .02f; Time.frameCount++;
    int before = NavMesh.Samples, raysBefore = NavMesh.Rays;
    foreach (var a in group)
    {
        var move = SquadTravel.Steer(a, Vector3.forward, false, false);
        Check(move.z > 0 && move.sqrMagnitude > .99f, "long-running travel keeps forward motion");
        if (!SquadTravel.TryLook(a, out var look)) continue;
        int slot = a.Movement.SquadTravel.Slot;
        seenLeft[slot] |= look.x < -.7f; seenRight[slot] |= look.x > .7f; seenRear[slot] |= look.z < -.7f;
    }
#if SPT5
    Check(NavMesh.Rays - raysBefore <= 41 * (NavMesh.Samples - before), "bounded ray sampling per candidate");
#else
    Check(NavMesh.Rays - raysBefore <= NavMesh.Samples - before, "at most one native ray per candidate");
#endif
    Check(NavMesh.Samples - before <= 4, "at most two agents probe up to two widths per frame");
}
for (int i = 1; i < group.Length; i++)
    Check(seenLeft[i] && seenRight[i] && seenRear[i], "each follower eventually checks both flanks and rear");
Check(!seenRear[0] && !seenLeft[0] && !seenRight[0], "point man continues covering the front");
Check(Log.Lines > 0 && Log.Lines <= group.Length * 4 && Log.Lines == PerformanceJournal.Events, "watch reports are capped at one per body per 30 seconds");
Check(group.All(a => a.Movement.SquadTravel.HasLane), "geometry budget does not starve later members");

Log.InfoEnabled = PerformanceJournal.Enabled = false;
long allocated = GC.GetAllocatedBytesForCurrentThread();
for (int i = 0; i < 10000; i++)
{
    Time.frameCount++; Time.time += .01f;
    SquadTravel.Steer(group[1], Vector3.forward, false, false);
    SquadTravel.TryLook(group[1], out _);
}
Check(GC.GetAllocatedBytesForCurrentThread() == allocated, "normal movement and look updates allocate no managed memory");
// Recorded Customs positions at 16:30 (guards) and 19:52 (separate loot objectives).
foreach (bool moving in new[] { false, true })
{
    group = Group(2);
    NavMesh.Width = float.MaxValue; // Recorded coordinates are outside the mock corridor around x=0.
    var first = group[0]; var second = group[1];
    first.Position = moving ? new(-195.22f,.90f,-188.80f) : new(-194.13f,.92f,-189.66f);
    second.Position = moving ? new(-195.44f,.93f,-188.60f) : new(-194.14f,.94f,-189.66f);
    if (!moving) foreach (var a in group) { a.TaskAssignment.Task = new Orbit.Tasks.Actions.GuardAction(); a.Movement.Path = null; }
    var bodies = first.Squad.Members;
    var spacing = second.Movement.Spacing;
    Time.time = 100;
    Check(!first.Movement.Spacing.TryStep(first, bodies, Time.time, out _), "one body keeps the right of way");
    var path = second.Movement.Path;
    int steps = 0;
    for (int tick = 0; tick < 30; tick++, Time.time += .05f)
    {
        if (!spacing.TryStep(second, bodies, Time.time, out var step)) continue;
        second.Position += step * .09f; steps++;
    }
    Check(steps > 0 && (second.Position-first.Position).sqrMagnitude >= .8f*.8f, "recorded overlap resolves through walking");
    Check(second.Movement.Path == path && second.Movement.PathRevision == 0, "route and objective retained");
}
group = Group(2); follower = group[1]; Time.time += 2;
Physics.Obstacle = true;
Check(!follower.Movement.Spacing.TryStep(follower, follower.Squad.Members, Time.time, out _), "no sidestep through geometry");
Physics.Obstacle = false; Time.time += 2; group[0].Position += Vector3.up;
Check(!follower.Movement.Spacing.TryStep(follower, follower.Squad.Members, Time.time, out _), "a different floor is not an overlap");
group[0].Position = follower.Position; group[0].IsDormant = true; Time.time += 2;
Check(!follower.Movement.Spacing.TryStep(follower, follower.Squad.Members, Time.time, out _), "ghost has no physical body to avoid");
follower.Objective.Status = ObjectiveStatus.Looting;
Check(!BodySpacing.CanYield(follower), "active looter holds its interaction point");
Console.WriteLine($"PASS {checks} squad travel checks: production steering/look, corridor geometry, handoff, backwards input, probe budget and allocation/log limits. Unity animation remains a raid check.");
