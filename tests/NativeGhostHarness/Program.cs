using EFT;
using MoreBotsAPI.Components;
using Orbit.Systems;
using UnityEngine;
using UnityEngine.AI;
using System.Text.Json;
using Orbit.Server.Config;

var checks = 0;
Orbit.Patches.NativeGhostBodyPatches.Enable();
if (!Orbit.Patches.NativeGhostBodyPatches.Ready) throw new Exception("Body patch initialization failed");
void Check(bool condition, string name)
{
    if (!condition) throw new Exception(name);
    checks++;
}

BotOwner Bot(BotLogicDecision action = BotLogicDecision.simplePatrol, int role = 1)
{
    var bot = new BotOwner();
    bot.Profile.Info.Settings.Role = (WildSpawnType)role;
    bot.Brain.LastDecision = action;
    bot.Brain.Agent._strategy = new BaseBrain { _owner = bot };
    return bot;
}

NativeGhostSystem System()
{
    NativeGhostSystem.Clear();
    NativeGhostSystem.DecisionGuardReady = NativeGhostSystem.BrainBridgeReady = true;
    NativeGhostSystem.SainCleanupScopeReady = NativeGhostSystem.SainStopGuardReady = true;
    NativeGhostSystem.MoveOrderReady = NativeGhostSystem.PointOrderReady = NativeGhostSystem.WayOrderReady = true;
    NativeGhostSystem.ReachOrderReady = true;
    NativeGhostSystem.GoalOrderReady = true;
    Time.time = 0f;
    Time.deltaTime = 0.1f;
    Physics.SweepTest = null;
    NavMesh.Passable = true;
    NavMesh.Planner = null;
    NavMesh.Sampler = null;
    NavMesh.Edge = null;
    NavMesh.Queries = 0;
    BotRun.BeforeWay = null;
    Physics.CapsuleBlocked = Physics.SweepBlocked = false;
    Physics.Occluded = (a, b) => true;
    Comfort.Common.Singleton<GameWorld>.Instance = new();
    Orbit.Navigation.DangerZones.Inside = false;
    Orbit.Systems.Log.Messages.Clear();
    return new NativeGhostSystem(new DoorSystem());
}

void Sleep(NativeGhostSystem system, BotOwner bot)
{
    Check(system.CanSleep(bot), "known behaviour can sleep");
    system.Add(bot);
    bot.gameObject.activeSelf = false;
}

if(args.Contains("--corpse")){new Orbit.Patches.NativeGhostMoveOrderPatch().Enable();new Orbit.Patches.NativeGhostPointOrderPatch().Enable();new Orbit.Patches.NativeGhostWayOrderPatch().Enable();CorpseTests.Run(Check,System);Console.WriteLine($"Corpse Ghost: {checks} checks passed.");return;}
if(args.Contains("--reload-recovery")) { ReloadRecoveryTests.Run(Check,System); Console.WriteLine($"PASS {checks} native reload recovery checks"); return; }

void Step(NativeGhostSystem system, BotOwner bot, int count = 1)
{
    for (var i = 0; i < count; i++)
    {
        Time.time += Time.deltaTime;
        Time.frameCount++;
        system.Move(bot);
    }
}

if(args.Contains("--ruaf")){RuafCoverTests.Run(Check,System);Console.WriteLine($"RUAF cover: {checks} checks passed.");return;}
if(args.Contains("--hunt-progress")){HuntProgressTests.Run(Check,System);Console.WriteLine($"Hunt progress: {checks} checks passed.");return;}
if(args.Contains("--corner-continuation")){CornerContinuationTests.Run(Check,System);Console.WriteLine($"Corner continuation: {checks} checks passed.");return;}
if(args.Contains("--warning")){WarningTests.Run(Check,System);Console.WriteLine($"Native warning: {checks} checks passed.");return;}
if(args.Contains("--healing")){GhostHealingTests.Run(Check,System);Console.WriteLine($"Ghost healing: {checks} checks passed.");return;}
var system = System();
var patrol = Bot();
NativeGhostSystem.DecisionGuardReady = false;
Check(!system.CanSleep(patrol), "failed guard patch leaves native bots awake");
NativeGhostSystem.DecisionGuardReady = true;
NativeGhostSystem.BrainBridgeReady = false;
Check(!system.CanSleep(patrol), "failed brain patch leaves native bots awake");
NativeGhostSystem.BrainBridgeReady = true;
Check(!system.CanSleep(Bot(BotLogicDecision.shootFromPlace)), "combat is not executed asleep");
Check(!system.CanSleep(Bot(role: 1170)), "unrecognised faction behaviour is not frozen");
patrol.Inventory.Events.Add(new EFT.InventoryLogic.ItemEventArgs());
Check(!system.CanSleep(patrol), "inventory operation prevents sleep");
patrol.Inventory.Events.Clear();
Sleep(system, patrol);
Check(!patrol.StandBy.CanDoStandBy, "native standby cannot stop ghost decisions");
Step(system, patrol, 10);
Check(patrol.Position.sqrMagnitude == 0, "no destination is invented for an idle bot");

patrol.Mover.ActualPathController.SetPath(patrol, new(0, 0, 0), new(1, 0, 0), new(1, 0, 1));
Step(system, patrol, 30);
Check(Vector3.Distance(patrol.Position, new(1, 0, 1)) < 0.11f, "native corners followed to arrival");
Check(!patrol.Mover.HasPathAndNoComplete, "native path completion visible to original behaviour");
Check(patrol.Mover.ActualPathController.Completions == 1, "arrival is signalled once");
Check(system.WakeReason(patrol) == null, "supported arrival stays asleep");

// The next destination is supplied by the original behaviour, after observing path completion.
patrol.Mover.ActualPathController.SetPath(patrol, patrol.Position, new(2, 0, 1));
Step(system, patrol, 20);
Check(Vector3.Distance(patrol.Position, new(2, 0, 1)) < 0.11f, "successive native order is followed");
Check(patrol.Mover.ActualPathController.Completions == 2, "successive arrival delivered");

patrol.Mover.ActualPathController.SetPath(patrol, patrol.Position, new(8, 0, 1));
patrol.Mover.Pause = true;
patrol.Mover.RemainPause = 3f;
var before = patrol.Position;
Step(system, patrol, 5);
Check(patrol.Position == before, "author movement pause is preserved");
patrol.Mover.RemainPause = 0f;
Step(system, patrol);
Check(patrol.Position != before, "expired native pause resumes movement");

system.Pin(patrol, Time.time + 5f);
Check(system.InFight(patrol), "fight membership follows the bot even if the group leader changes");
before = patrol.Position;
Step(system, patrol, 20);
Check(patrol.Position == before, "simulated fight pins native movement");
Check(NativeGhostSystem.ScheduleBrain(patrol.Brain.Agent, out var skip) && skip, "simulated fight pins decisions");
system.Pin(patrol, 0f);
Check(!system.InFight(patrol), "fight pin is released");
Step(system, patrol);
Check(patrol.Position != before, "fight release resumes original route");

AICoreActionResult<BotLogicDecision, CoreActionResultParams>? result = new() { Action = BotLogicDecision.shootFromPlace };
NativeGhostSystem.GuardDecision(patrol.Brain.Agent._strategy, ref result);
Check(result == null && system.WakeReason(patrol) != null, "unsafe next action is blocked before execution");
before = patrol.Position;
Step(system, patrol, 5);
Check(patrol.Position == before, "pending fallback stops stale movement");
Check(system.Remove(patrol), "wake removes sleeper");
Check(patrol.StandBy.CanDoStandBy, "wake restores standby preference");
Check(!NativeGhostSystem.ScheduleBrain(patrol.Brain.Agent, out _), "awake brain no longer intercepted");
Check(!system.Remove(patrol), "death or despawn cleanup is idempotent");

system = System();
var hunter = Bot((BotLogicDecision)9001, 1170);
hunter.Hunt = new BotHuntManager { active = true };
Sleep(system, hunter);
Time.time = 1f;
Check(NativeGhostSystem.ScheduleBrain(hunter.Brain.Agent, out skip) && !skip, "hunt decision scheduled while body inactive");
Check(hunter.Hunt.Updates == 1, "original hunt component updated");
NativeGhostSystem.ScheduleBrain(hunter.Brain.Agent, out skip);
Check(skip && hunter.Hunt.Updates == 1, "hunt updates are throttled");
foreach (var action in new[] { 9001, 9002, 9003 })
{
    result = new() { Action = (BotLogicDecision)action };
    NativeGhostSystem.GuardDecision(hunter.Brain.Agent._strategy, ref result);
    Check(result.HasValue, "hunt regroup and search remain original decisions");
}
result = new() { Action = (BotLogicDecision)9004 };
NativeGhostSystem.GuardDecision(hunter.Brain.Agent._strategy, ref result);
Check(result == null, "unknown custom action cannot run on a sleeping body");

system = System();
var blocked = Bot();
Sleep(system, blocked);
blocked.Mover.ActualPathController.SetPath(blocked, new(0, 0, 0), new(2, 0, 0));
NavMesh.Passable = false;
Step(system, blocked);
Check(blocked.Position.sqrMagnitude == 0 && system.WakeReason(blocked) != null, "off-mesh segment wakes without teleporting through it");

system = System();
var doorBot = Bot();
var doors = new DoorSystem { Doors = [new EFT.Interactive.Door { DoorState = EFT.Interactive.EDoorState.Shut }] };
system = new NativeGhostSystem(doors);
Sleep(system, doorBot);
doorBot.Mover.ActualPathController.SetPath(doorBot, new(0, 0, 0), new(3, 0, 0));
Step(system, doorBot);
Check(doorBot.Position.sqrMagnitude == 0 && system.WakeReason(doorBot) == null && doors.Doors[0].Opens == 1, "ordinary door opens without waking or crossing");

system = System();
// Regression cases below use the real BSG last-corner target representation.

system = System();
var failed = Bot();
Sleep(system, failed);
Check(NativeGhostSystem.HandleBrainException(failed.Brain.Agent, new InvalidOperationException("test")), "native brain failure contained");
Check(system.WakeReason(failed) != null, "native brain failure requests wake");
Exception TraceFailure()
{
    try { throw new NullReferenceException("guard follower regression"); }
    catch (Exception exception) { return exception; }
}
var failureTrace = TraceFailure();
system.Remove(failed);
Sleep(system, failed);
NativeGhostSystem.HandleBrainException(failed.Brain.Agent, failureTrace);
Check(Log.Messages.Count(x => x.Contains("NATIVE GHOST BRAIN FAILURE:")) == 1, "repeated sleep and failure logs only one full trace per bot per raid");
for (var i = 0; i < 12; i++)
{
    var guard = Bot(BotLogicDecision.followerPatrol);
    guard.BotFollower = new() { BossToFollow = new() { IsAlive = false }, PatrolDataFollower = new() { followerAIBase = new object() } };
    Sleep(system, guard);
    NativeGhostSystem.HandleBrainException(guard.Brain.Agent, failureTrace);
    Check(system.WakeReason(guard) != null, "trace cap never disables safe wake fallback");
}
Check(Log.Messages.Count(x => x.Contains("NATIVE GHOST BRAIN FAILURE:")) == 8, "full exception traces capped at eight per raid");
Check(Log.Messages.Any(x => x.Contains("guard follower regression") && x.Contains("TraceFailure")), "caught exception retains actual call stack");
Check(Log.Messages.Any(x => x.Contains("leaderAlive=False")), "dead leader context captured without changing follower behaviour");
var oldBrain = failed.Brain.Agent;
NativeGhostSystem.Clear();
Check(!NativeGhostSystem.ScheduleBrain(oldBrain, out _), "raid teardown removes old brain references");
Check(failed.StandBy.CanDoStandBy, "raid teardown restores saved state");
Check(!NativeGhostSystem.HandleBrainException(oldBrain, failureTrace), "exceptions on an unregistered brain are not suppressed");
Sleep(system, failed);
NativeGhostSystem.HandleBrainException(failed.Brain.Agent, failureTrace);
Check(Log.Messages.Count(x => x.Contains("NATIVE GHOST BRAIN FAILURE:")) == 9, "new raid resets diagnostic quota");

// Reproduce the Killa pattern: BSG refreshes a native patrol every 2.5s; SAIN's manager
// keeps cleaning up the inactive bot between refreshes. No ORBIT destination is assigned.
float WalkWithSainCleanup()
{
    var native = System();
    var bot = Bot();
    var sain = new SAIN.SAINComponent.Classes.SAINActivationClass(bot);
    Sleep(native, bot);
    sain.SetActive(false); // Initial OnDisable cleanup, outside the protected check.
    Time.deltaTime = 0.05f;
    for (var i = 0; i < 600; i++)
    {
        if (i % 50 == 0)
            bot.Mover.ActualPathController.SetPath(bot, bot.Position, new(100, 0, 0));
        Step(native, bot);
        sain.ManualUpdate();
    }
    Check(sain.PathCancellations == 601 && sain.AdsResets == 601, "SAIN side effects keep running");
    return bot.Position.x;
}

var brokenDistance = WalkWithSainCleanup();
Check(brokenDistance > 0f && brokenDistance < 1f, "unpatched SAIN reproduces tiny patrol steps");
new Orbit.Patches.NativeGhostSainCleanupPatch().Enable();
new Orbit.Patches.NativeGhostSainStopPatch().Enable();
var fixedDistance = WalkWithSainCleanup();
Check(Math.Abs(fixedDistance - 45.6f) < 0.05f, "patched native patrol moves continuously for 30 seconds");
Check(Orbit.Systems.Log.Messages.Count(x => x.Contains("preserved native route")) == 1, "protection diagnostic emitted once per sleep");
Console.WriteLine($"SAIN cleanup reproduction: {brokenDistance:F3}m before, {fixedDistance:F3}m after in 30s.");

system = System();
var guarded = Bot();
var cleanup = new SAIN.SAINComponent.Classes.SAINActivationClass(guarded);
Sleep(system, guarded);
void Route() => guarded.Mover.ActualPathController.SetPath(guarded, guarded.Position, new(100, 0, 0));
Route();
cleanup.ManualUpdate();
Check(!guarded.Mover.HasPathAndNoComplete, "initial deactivation cleanup is allowed");
Route();
cleanup.ManualUpdate();
Check(guarded.Mover.HasPathAndNoComplete, "repeated inactive cleanup preserves the native path");
guarded.Mover.Stop();
Check(!guarded.Mover.HasPathAndNoComplete, "native brain Stop outside SAIN cleanup remains effective");
Route();
cleanup.SetActive(false);
Check(!guarded.Mover.HasPathAndNoComplete, "explicit SAIN stop or disposal outside CheckBotActive remains effective");

Route();
system.Pin(guarded, Time.time + 5f);
before = guarded.Position;
cleanup.ManualUpdate();
Step(system, guarded, 20);
Check(guarded.Mover.HasPathAndNoComplete && guarded.Position == before, "simulated fights preserve the route while pinning movement");
system.Pin(guarded, 0f);
Step(system, guarded);
Check(guarded.Position != before, "native patrol resumes after simulated fight");

var other = Bot();
other.Mover.ActualPathController.SetPath(other, new Vector3(5, 0, 0));
cleanup.DuringCleanup = () => other.Mover.Stop();
cleanup.ManualUpdate();
Check(!other.Mover.HasPathAndNoComplete, "cleanup protection only applies to the matching bot");

// A nested inactive check must restore the outer scope, even if the inner bot is not a Ghost.
var otherCleanup = new SAIN.SAINComponent.Classes.SAINActivationClass(other);
cleanup.DuringCleanup = () => { otherCleanup.ManualUpdate(); guarded.Mover.Stop(); };
Route();
cleanup.ManualUpdate();
Check(guarded.Mover.HasPathAndNoComplete, "nested checks restore the outer cleanup scope");

var expected = new InvalidOperationException("cleanup test");
cleanup.DuringCleanup = () => throw expected;
Exception caught = null;
try { cleanup.ManualUpdate(); } catch (Exception e) { caught = e; }
Check(ReferenceEquals(caught, expected), "SAIN exception is preserved");
guarded.Mover.Stop();
Check(!guarded.Mover.HasPathAndNoComplete, "finalizer clears cleanup scope on exception");
cleanup.DuringCleanup = null;

Route();
cleanup.GameEnding = true;
cleanup.ManualUpdate();
Check(!guarded.Mover.HasPathAndNoComplete, "end-of-raid cleanup still clears paths");
cleanup.GameEnding = false;
Route();
guarded.IsDead = true;
cleanup.ManualUpdate();
Check(!guarded.Mover.HasPathAndNoComplete, "dead bots keep normal cleanup");
guarded.IsDead = false;
Route();
NativeGhostSystem.HandleBrainException(guarded.Brain.Agent, new Exception("wake"));
cleanup.ManualUpdate();
Check(!guarded.Mover.HasPathAndNoComplete, "pending wake does not retain a stale route");
system.Remove(guarded);
Route();
cleanup.ManualUpdate();
Check(!guarded.Mover.HasPathAndNoComplete, "unmanaged dormant bots retain original SAIN cleanup");

system = System();
var awake = Bot();
Sleep(system, awake);
awake.gameObject.activeSelf = true;
Check(!NativeGhostSystem.PreservePathDuringSainCleanup(awake, awake.Mover), "awake body is never protected");
awake.gameObject.activeSelf = false;
awake.Brain.Agent = new();
Check(!NativeGhostSystem.PreservePathDuringSainCleanup(awake, awake.Mover), "replacement brain is never protected");
NativeGhostSystem.SainStopGuardReady = false;
Check(!system.CanSleep(Bot()), "missing Stop patch keeps native bots awake");
NativeGhostSystem.SainStopGuardReady = true;
NativeGhostSystem.SainCleanupScopeReady = false;
Check(!system.CanSleep(Bot()), "missing cleanup scope keeps native bots awake");
system = System();
var bridgeFailed = Bot();
Sleep(system, bridgeFailed);
NativeGhostSystem.FailSainCleanupBridge(new MissingMemberException("SAIN"));
Check(system.WakeReason(bridgeFailed)?.Contains("SAIN cleanup bridge failed") == true, "bridge failure wakes existing native sleepers");
Check(!system.CanSleep(Bot()), "bridge failure prevents further native sleeps");
NativeGhostSystem.Clear();

var jsonOptions = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };
var existingConfig = JsonSerializer.Deserialize<OrbitServerConfig>("{\"ai_limiter\":{\"ghost_movement\":true,\"ghost_fights_mode\":\"simulated\"}}", jsonOptions);
Check(existingConfig.GhostMode.NativeGhostMovement, "existing configs enable native movement by default");
existingConfig.GhostMode.NativeGhostMovement = false;
var json = JsonSerializer.Serialize(existingConfig, jsonOptions);
Check(json.Contains("\"native_ghost_movement\":false"), "native toggle uses matching snake case wire key");
var restoredConfig = JsonSerializer.Deserialize<OrbitServerConfig>(json, jsonOptions);
Check(!restoredConfig.GhostMode.NativeGhostMovement, "explicit opt-out survives round trip");
Check(restoredConfig.GhostMode.GhostFightsMode == "simulated", "native toggle does not replace simulated fights");
system = System();
var diagnosticBot = Bot();
diagnosticBot.PatrollingData.CurPatrolPoint = new() { TargetPoint = new() };
diagnosticBot.Mover.ActualPathController.SetPath(diagnosticBot, new(0, 0, 0), new(20, 0, 0));
var diagnosticPath = diagnosticBot.Mover.ActualPathController;
NativePatrolDiagnostics.BeforeSleep(diagnosticBot);
Check(Log.Messages.Any(x => x.Contains("NATIVE PATROL:") && x.Contains("reason=before-sleep") && x.Contains("point=123:KillaPoint")), "sleep snapshot includes native patrol point");
Check(diagnosticPath.HavePath && diagnosticPath.CurIndex == 0 && diagnosticPath.Completions == 0 && diagnosticBot.StandBy.CanDoStandBy, "diagnostic snapshot never consumes path or changes standby");
var initialCount = Log.Messages.Count;
for (int t = 1; t < 60; t++) { Time.time = t; NativePatrolDiagnostics.Observe(diagnosticBot, false, false); }
Check(Log.Messages.Count == initialCount, "stationary reports are throttled between transitions");
Time.time = 60;
NativePatrolDiagnostics.Observe(diagnosticBot, false, false);
Check(Log.Messages.Last().Contains("reason=stationary ghost=False") && Log.Messages.Last().Contains("stillFor=60"), "stationary native bot is observed while awake");
Time.time = 61;
NativePatrolDiagnostics.AfterWake(diagnosticBot);
Check(Log.Messages.Last().Contains("reason=after-wake"), "wake snapshot is immediate");
diagnosticBot.GetPlayer.Transform.position = new(3, 0, 0);
Time.time = 120;
NativePatrolDiagnostics.Observe(diagnosticBot, true, true);
var movedCount = Log.Messages.Count;
Time.time = 121;
NativePatrolDiagnostics.Observe(diagnosticBot, true, true);
Check(Log.Messages.Count == movedCount, "real movement restarts stationary timer");
Time.time = 151;
NativePatrolDiagnostics.Observe(diagnosticBot, true, true);
Check(Log.Messages.Last().Contains("ghost=True") && Log.Messages.Last().Contains("fight=True"), "stationary ghost report identifies simulated fight");
diagnosticBot.PatrollingData.PointControl = null;
NativePatrolDiagnostics.AfterWake(diagnosticBot);
Check(Log.Messages.Last().Contains("target=none"), "missing patrol point is reported without throwing");
NativePatrolDiagnostics.Forget(diagnosticBot);
var forgottenCount = Log.Messages.Count;
Time.time = 999;
NativePatrolDiagnostics.Observe(diagnosticBot, false, false);
Check(Log.Messages.Count == forgottenCount, "removed native bots release diagnostic state");
NativePatrolDiagnostics.BeforeSleep(diagnosticBot);
NativeGhostSystem.Clear();
var clearedCount = Log.Messages.Count;
Time.time = 2000;
NativePatrolDiagnostics.Observe(diagnosticBot, false, false);
Check(Log.Messages.Count == clearedCount, "raid cleanup clears diagnostic state");
new Orbit.Patches.NativeGhostMoveOrderPatch().Enable();
new Orbit.Patches.NativeGhostPointOrderPatch().Enable();
new Orbit.Patches.NativeGhostWayOrderPatch().Enable();

system = System();
var orderCleanup = Bot(); Sleep(system, orderCleanup);
var orderActivation = new SAIN.SAINComponent.Classes.SAINActivationClass(orderCleanup);
orderActivation.SetActive(false);
NavMesh.Planner = (from, to) => Time.time < 4f
    ? (NavMeshPathStatus.PathPartial, [from, from]) : (NavMeshPathStatus.PathComplete, [from, to]);
orderCleanup.Mover.GoToPoint(new Vector3(10, 0, 0), true, 0.5f);
for (int i = 0; i < 150; i++) { Step(system, orderCleanup); orderActivation.ManualUpdate(); }
Check(Vector3.Distance(orderCleanup.Position, new(10, 0, 0)) <= 0.51f, "SAIN repeated cleanup preserves pending destination even when path is absent");

system = System();
var seam = Bot(); Sleep(system, seam);
seam.Mover.GoToPoint(new Vector3(10, 0, 0), true, 0.5f);
NavMesh.Passable = false;
Step(system, seam);
Check(seam.Position.sqrMagnitude == 0 && system.WakeReason(seam) == null, "known native order blocked on navmesh stays asleep for repair");
NavMesh.Passable = true;
Step(system, seam, 100);
Check(Vector3.Distance(seam.Position, new(10, 0, 0)) <= 0.51f, "blocked segment resumes original order after recalculation");

system = System();
var invalidOrder = Bot(); Sleep(system, invalidOrder);
invalidOrder.Mover.GoToPoint(new Vector3(float.NaN, 0, 0), true, 0.5f);
Step(system, invalidOrder, 10);
Check(NavMesh.Queries == 0 && invalidOrder.Position.sqrMagnitude == 0, "invalid native coordinates do not reach NavMesh or movement");

system = System();
var regroup = Bot((BotLogicDecision)9002, 1170);
regroup.Hunt = new() { active = true };
Sleep(system, regroup);
// Waypoints used to accept this partial path as success. BSG then consumed its near last corner.
NavMesh.Planner = (from, to) => Time.time < 5f
    ? (NavMeshPathStatus.PathPartial, [from, from + new Vector3(0.2f, 0, 0)])
    : (NavMeshPathStatus.PathComplete, [from, to]);
var orderedStatus = regroup.Mover.GoToPoint(new Vector3(20, 0, 0), true, 0.5f);
Check(orderedStatus == NavMeshPathStatus.PathPartial && regroup.Mover.OriginalRequests == 0, "Ghost adapter retains actual partial status and bypasses unsafe native path fallback");
Step(system, regroup, 45);
Check(regroup.Position.sqrMagnitude == 0 && system.WakeReason(regroup) == null, "near partial endpoint neither completes distant order nor wakes group");
Check(NavMesh.Queries <= 3, "partial retries are throttled");
Step(system, regroup, 200);
Check(Vector3.Distance(regroup.Position, new(20, 0, 0)) <= 0.51f && !regroup.gameObject.activeSelf, "regroup order reaches original goal after route becomes complete while asleep");
Check(Log.Messages.Any(x => x.Contains("repath in Ghost")), "replanning diagnostic emitted");

system = System();
var replaceOrder = Bot();
Sleep(system, replaceOrder);
replaceOrder.Mover.GoToPoint(new Vector3(50, 0, 0), true, 0.5f);
Step(system, replaceOrder, 10);
replaceOrder.Mover.GoToPoint(new Vector3(0, 0, 10), true, 0.5f);
Step(system, replaceOrder, 90);
Check(Vector3.Distance(replaceOrder.Position, new(0, 0, 10)) <= 0.51f, "new native point order replaces old destination");
replaceOrder.Mover.GoToPoint(new Vector3(50, 0, 0), true, 0.5f);
replaceOrder.Mover.Stop();
before = replaceOrder.Position;
var queryCount = NavMesh.Queries;
Step(system, replaceOrder, 150);
Check(replaceOrder.Position == before && NavMesh.Queries == queryCount, "explicit author Stop cancels navigation retries");
replaceOrder.Mover.GoToPoint(new Vector3(50, 0, 0), true, 0.5f);
replaceOrder.Mover.GoToByWay([replaceOrder.Position, new Vector3(0, 0, 5)], 0.5f);
Step(system, replaceOrder, 100);
Check(Vector3.Distance(replaceOrder.Position, new(0, 0, 5)) <= 0.51f, "raw native path replaces outstanding point order");
replaceOrder.Mover.GoToPoint(new CustomNavigationPoint { Position = new(0, 0, 15) });
Step(system, replaceOrder, 90);
Check(Vector3.Distance(replaceOrder.Position, new(0, 0, 15)) <= 0.51f, "cover point overload preserves its destination");
replaceOrder.Mover.GoToPoint(new Vector3(50, 0, 0), true, 0.5f);
result = new() { Action = BotLogicDecision.holdPosition };
NativeGhostSystem.GuardDecision(replaceOrder.Brain.Agent._strategy, ref result);
before = replaceOrder.Position;
Step(system, replaceOrder, 150);
Check(replaceOrder.Position == before, "changing to holdPosition drops previous route and retries");

system = System();
var pauseOrder = Bot();
Sleep(system, pauseOrder);
pauseOrder.Mover.Pause = true; pauseOrder.Mover.RemainPause = 30f;
pauseOrder.Mover.GoToPoint(new Vector3(50, 0, 0), true, 0.5f);
Step(system, pauseOrder, 140);
Check(NavMesh.Queries == 0 && pauseOrder.Position.sqrMagnitude == 0, "author pause prevents both route queries and relocation");
pauseOrder.Mover.RemainPause = 0f;
Step(system, pauseOrder, 10);
Check(pauseOrder.Position.x > 0f, "pending native order resumes after pause");

system = System();
var fighting = Bot();
Sleep(system, fighting);
NavMesh.Planner = (from, to) => (NavMeshPathStatus.PathPartial, [from, from]);
fighting.Mover.GoToPoint(new Vector3(50, 0, 0), true, 0.5f);
system.Pin(fighting, 60f);
queryCount = NavMesh.Queries;
Step(system, fighting, 200);
Check(NavMesh.Queries == queryCount && fighting.Position.sqrMagnitude == 0, "simulated fight prevents route repair and teleport");
system.Pin(fighting, 0f);
NavMesh.Planner = (from, to) => (NavMeshPathStatus.PathComplete, [from, to]);
Step(system, fighting, 10);
Check(fighting.Position.x > 0f && !fighting.gameObject.activeSelf, "fight ends with original movement resumed asleep");

system = System();
var rescued = Bot();
Sleep(system, rescued);
NavMesh.Planner = (from, to) => from.x >= 0.9f
    ? (NavMeshPathStatus.PathComplete, [from, to])
    : (NavMeshPathStatus.PathPartial, [from, from]);
rescued.Mover.GoToPoint(new Vector3(30, 0, 0), true, 0.5f);
Step(system, rescued, 140);
Check(Log.Messages.Any(x => x.Contains("relocated in Ghost: 1")), "disconnected start repaired by bounded relocation to connected point");
Check(!rescued.gameObject.activeSelf && system.WakeReason(rescued) == null && rescued.Position.x > 1f, "repaired bot walks without group wake");
Step(system, rescued, 240);
Check(Vector3.Distance(rescued.Position, new(30, 0, 0)) <= 0.51f, "relocation retains native destination through arrival");

system = System();
var noRescue = Bot();
Sleep(system, noRescue);
NavMesh.Planner = (from, to) => (NavMeshPathStatus.PathPartial, [from, from]);
noRescue.Mover.GoToPoint(new Vector3(117, 0, 0), true, 0.5f);
Step(system, noRescue, 500);
Check(noRescue.Position.sqrMagnitude == 0 && system.WakeReason(noRescue) == null, "unreachable target never causes blind jump or automatic group wake");
Check(NavMesh.Queries < 100, "unresolved route and relocation searches stay bounded");

// Test real relocation safety code independently of geometry doubles used by the planner.
system = System();
var safeBot = Bot();
var safetyDoors = new DoorSystem();
var human = new Player();
human.Transform.position = new(200, 0, 0);
human.PlayerBones.Head.Original.position = new(200, 1.6f, 0);
Comfort.Common.Singleton<GameWorld>.Instance.AllAlivePlayersList.Add(human);
Check(NativeGhostRelocation.IsSafe(safeBot, new(0, 0, 0), new(1, 0, 0), safetyDoors), "hidden empty landing allowed");
Physics.Occluded = (a, b) => b.x < 0.5f;
Check(!NativeGhostRelocation.IsSafe(safeBot, new(0, 0, 0), new(1, 0, 0), safetyDoors), "visible landing is rejected even if origin is hidden");
Physics.Occluded = (a, b) => b.x >= 0.5f;
Check(!NativeGhostRelocation.IsSafe(safeBot, new(0, 0, 0), new(1, 0, 0), safetyDoors), "visible origin is rejected even if landing is hidden");
Physics.Occluded = (a, b) => true;
human.Transform.position = new(50, 0, 0);
Check(!NativeGhostRelocation.IsSafe(safeBot, new(0, 0, 0), new(1, 0, 0), safetyDoors), "nearby human blocks rescue");
human.Transform.position = new(200, 0, 0);
Physics.SweepBlocked = true;
Check(!NativeGhostRelocation.IsSafe(safeBot, new(0, 0, 0), new(1, 0, 0), safetyDoors), "solid wall on correction blocks rescue");
Physics.SweepBlocked = false; Physics.CapsuleBlocked = true;
Check(!NativeGhostRelocation.IsSafe(safeBot, new(0, 0, 0), new(1, 0, 0), safetyDoors), "occupied landing volume blocks rescue");
Physics.CapsuleBlocked = false;
safetyDoors.Doors = [new() { DoorState = EFT.Interactive.EDoorState.Locked }];
Check(!NativeGhostRelocation.IsSafe(safeBot, new(0, 0, 0), new(1, 0, 0), safetyDoors), "closed door cannot be bypassed by rescue");
safetyDoors.Doors = [];
Orbit.Navigation.DangerZones.Inside = true;
Check(!NativeGhostRelocation.IsSafe(safeBot, new(0, 0, 0), new(1, 0, 0), safetyDoors), "danger volume cannot be crossed by rescue");
Orbit.Navigation.DangerZones.Inside = false;
var nearby = new Player { IsAI = true }; nearby.Transform.position = new(20, 0, 0);
Comfort.Common.Singleton<GameWorld>.Instance.AllAlivePlayersList.Add(nearby);
Check(!NativeGhostRelocation.IsSafe(safeBot, new(0, 0, 0), new(1, 0, 0), safetyDoors), "awake nearby bot blocks rescue");
nearby.gameObject.activeSelf = false; nearby.Transform.position = new(2, 0, 0);
Check(!NativeGhostRelocation.IsSafe(safeBot, new(0, 0, 0), new(1, 0, 0), safetyDoors), "sleeping bot at landing blocks rescue");
nearby.Transform.position = new(-1, 0, 0);
Check(NativeGhostRelocation.IsSafe(safeBot, new(0, 0, 0), new(4, 0, 0), safetyDoors), "nearby sleeping squadmate does not prevent moving to a clear landing");
Comfort.Common.Singleton<GameWorld>.Instance = null;
Check(!NativeGhostRelocation.IsSafe(safeBot, new(0, 0, 0), new(1, 0, 0), safetyDoors), "missing world fails closed");

system = System();
var floorGuard = Bot(); Sleep(system, floorGuard);
NavMesh.Planner = (from, to) => from.y > 1f ? (NavMeshPathStatus.PathComplete, [from, to]) : (NavMeshPathStatus.PathPartial, [from, from]);
NavMesh.Sampler = p => p + new Vector3(0, 3, 0);
floorGuard.Mover.GoToPoint(new Vector3(20, 0, 0), true, 0.5f);
Step(system, floorGuard, 250);
Check(floorGuard.Position.sqrMagnitude == 0, "rescue cannot snap to a different floor");
NavMesh.Sampler = p => new Vector3(30, 0, 0);
NavMesh.Planner = (from, to) => from.x > 8f ? (NavMeshPathStatus.PathComplete, [from, to]) : (NavMeshPathStatus.PathPartial, [from, from]);
Step(system, floorGuard, 400);
Check(floorGuard.Position.sqrMagnitude == 0, "rescue cannot exceed 8m even if sampler reports a distant point");

system = System();
var crowd = Enumerable.Range(0, 12).Select(_ => Bot()).ToArray();
foreach (var b in crowd) { Sleep(system, b); b.Mover.GoToPoint(new Vector3(20, 0, 0), true, 0.5f); }
Check(NavMesh.Queries == 4, "shared query budget bounds simultaneous requests");
for (int frame = 0; frame < 5; frame++)
{
    Time.frameCount++; Time.time += 0.1f;
    foreach (var b in crowd) system.Move(b);
}
Check(crowd.All(b => b.Position.x > 0f), "budget-deferred orders eventually run");
var live = Bot();
live.Mover.GoToPoint(new Vector3(10, 0, 0), true, 0.5f);
Check(live.Mover.OriginalRequests == 1, "awake bot pathfinding remains untouched");
NativeGhostSystem.Clear();
crowd[0].Mover.GoToPoint(new Vector3(10, 0, 0), true, 0.5f);
Check(crowd[0].Mover.OriginalRequests == 1, "teardown releases navigation patch ownership");
system = System();
NativeGhostSystem.MoveOrderReady = false; Check(!system.CanSleep(Bot()), "missing vector patch prevents native sleep");
NativeGhostSystem.MoveOrderReady = true; NativeGhostSystem.PointOrderReady = false;
Check(!system.CanSleep(Bot()), "missing point patch prevents native sleep");
NativeGhostSystem.PointOrderReady = true; NativeGhostSystem.WayOrderReady = false;
Check(!system.CanSleep(Bot()), "missing raw path patch prevents native sleep");

system = System();
var huntSnapshot = Bot(); huntSnapshot.Hunt = new() { active = true };
huntSnapshot.BotFollower.BossToFollow = new() { Position = new(117, 0, 0) };
NativePatrolDiagnostics.BeforeSleep(huntSnapshot);
Check(Log.Messages.Last().Contains("huntActive=True") && Log.Messages.Last().Contains("leaderDistance=117"), "faction snapshot includes hunt adapter and leader distance without changing behaviour");
// The legacy UNTAR hunt marker must obey its faction toggle even with raider exclusions enabled.
var exclusions = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "untar", "ruaf", "remnant", "blackDiv" };
Check(Orbit.Helpers.HuntFactionPolicy.IsExcluded("hunt", true, exclusions), "legacy UNTAR hunt respects takeover OFF");
exclusions.Remove("untar");
Check(!Orbit.Helpers.HuntFactionPolicy.IsExcluded("hunt", true, exclusions), "explicit UNTAR takeover ON can drive its legacy hunts");
Check(Orbit.Helpers.HuntFactionPolicy.IsExcluded("hunt", false, exclusions), "generic hunt without UNTAR stays native");
Check(Orbit.Helpers.HuntFactionPolicy.IsExcluded("unknown_hunt", true, exclusions), "unknown hunt cannot bypass exclusion");
Check(Orbit.Helpers.HuntFactionPolicy.IsExcluded("ruaf_hunt", true, exclusions), "RUAF hunt follows RUAF toggle");
Check(Orbit.Helpers.HuntFactionPolicy.IsExcluded("remnant_hunt", true, exclusions), "Remnant hunt follows its existing exclusion");
Check(Orbit.Helpers.HuntFactionPolicy.Owner("HUNT", true) == "untar", "legacy hunt marker is case insensitive");
Check(Orbit.Helpers.HuntFactionPolicy.Owner("other_hunt", true) == null, "generic substring does not classify all hunts as UNTAR");

void NativeTick(NativeGhostSystem sys, BotOwner bot, int action, Action original)
{
    Time.time += 0.1f; Time.frameCount++;
    if (NativeGhostSystem.ScheduleBrain(bot.Brain.Agent, out var deferred) && !deferred)
    {
        AICoreActionResult<BotLogicDecision, CoreActionResultParams>? next = new() { Action = (BotLogicDecision)action };
        NativeGhostSystem.GuardDecision(bot.Brain.Agent._strategy, ref next);
        if (next.HasValue) { bot.Brain.LastDecision = next.Value.Action; original(); }
    }
    sys.Move(bot);
}

foreach (var faction in new[] { "UNTAR", "RUAF" })
{
    system = System();
    var action = faction == "UNTAR" ? 9010 : 9020;
    var checkpointBot = Bot((BotLogicDecision)action, faction == "UNTAR" ? 1170 : 2001);
    object manager = faction == "UNTAR" ? new TacticalToasterUNTARGH.Components.BotUntarManager()
        : new RUAFComeHome.Components.BotRuafManager();
    checkpointBot.Components[manager.GetType()] = manager;
    var field = manager.GetType().GetField("guardPoint");
    var point = (CustomNavigationPoint)field.GetValue(manager);
    Sleep(system, checkpointBot);
    for (var i = 0; i < 70; i++)
        NativeTick(system, checkpointBot, action, () => checkpointBot.Mover.GoToPoint(point));
    Check(Vector3.Distance(checkpointBot.Position, point.Position) < 0.7f, faction + " native cover order arrives asleep");
    Check(system.WakeReason(checkpointBot) == null, faction + " checkpoint movement does not cause fallback");
    var waitAt = checkpointBot.Position;
    var until = Time.time + 12f;
    while (Time.time < until)
        NativeTick(system, checkpointBot, action + 1, () => checkpointBot.Mover.Stop());
    Check(checkpointBot.Position == waitAt, faction + " author checkpoint wait preserved");
    point = new CustomNavigationPoint { Position = new(6, 0, 7) };
    field.SetValue(manager, point);
    for (var i = 0; i < 75; i++)
        NativeTick(system, checkpointBot, action + 2, () => checkpointBot.Mover.GoToPoint(point));
    Check(Vector3.Distance(checkpointBot.Position, point.Position) < 0.5f, faction + " author cover change reaches new point");
    Check(system.WakeReason(checkpointBot) == null, faction + " complete move wait move cycle stays Ghost");
    system.Pin(checkpointBot, Time.time + 5f);
    before = checkpointBot.Position;
    var decisions = 0;
    for (var i = 0; i < 20; i++) NativeTick(system, checkpointBot, action, () => decisions++);
    Check(decisions == 0 && before == checkpointBot.Position, faction + " simulated fight suspends author actions and movement");
    system.Pin(checkpointBot, 0f);
    manager.GetType().GetField("Assigned").SetValue(manager, false);
    for (var i = 0; i < 4; i++) NativeTick(system, checkpointBot, action, () => decisions++);
    Check(system.WakeReason(checkpointBot)?.Contains("adapter state") == true, faction + " removed checkpoint safely ends bridge");
    Check(decisions == 0, faction + " lost checkpoint action never ticks on inactive body");
}

system = System();
var mismatched = Bot((BotLogicDecision)9020, 1170);
var untarManager = new TacticalToasterUNTARGH.Components.BotUntarManager();
mismatched.Components[untarManager.GetType()] = untarManager;
Check(!system.CanSleep(mismatched), "UNTAR adapter cannot authorize RUAF action");
mismatched.Brain.LastDecision = (BotLogicDecision)9010;
untarManager.guardPoint = null;
Check(!system.CanSleep(mismatched), "missing cover point does not freeze checkpoint bot");
untarManager.guardPoint = new(); mismatched.Brain.LastDecision = (BotLogicDecision)9004;
Check(!system.CanSleep(mismatched), "checkpoint does not authorize unknown custom actions");
mismatched.Brain.LastDecision = BotLogicDecision.holdPosition;
Check(system.CanSleep(mismatched), "supported checkpoint manager allows native idle transition without Hunt");

system = System();
var lateWarband = Bot(BotLogicDecision.simplePatrol, 32);
lateWarband.BotsGroup = new();
Sleep(system, lateWarband);
var lateBoard = new RoguesVRaiders.Objective.SquadBlackboard();
RoguesVRaiders.Objective.RvRObjectiveController.Boards[lateWarband.BotsGroup] = lateBoard;
lateBoard.LastOrderTarget[lateWarband] = lateBoard.Target;
RoguesVRaiders.SquadRegistry.Members.Add(lateWarband);
for (var i = 0; i < 35; i++) NativeTick(system, lateWarband, 9030, () => lateBoard.OriginalOrder(lateWarband));
Check(system.WakeReason(lateWarband) == null, "late RvR registration retains Ghost");
Check(lateWarband.Position.x > 2f && lateBoard.Orders > 0, "late adapter reissues original cached order and moves");
Check(lateBoard.Target == new Vector3(12,0,0), "late binding preserves author target");
Check(Log.Messages.Count(x => x.Contains("ready after registration")) == 1, "late adapter binds once");
RoguesVRaiders.SquadRegistry.Members.Remove(lateWarband);
for (var i = 0; i < 10; i++) NativeTick(system, lateWarband, 9030, () => lateBoard.OriginalOrder(lateWarband));
Check(system.WakeReason(lateWarband) != null, "removed RvR registration still wakes");

system = System();
var unregistered = Bot(BotLogicDecision.simplePatrol, 32);
Sleep(system, unregistered);
for (var i = 0; i < 10; i++) NativeTick(system, unregistered, 9030, () => { });
Check(system.WakeReason(unregistered) != null, "unregistered late RvR action still wakes");
TransitionTests.Run(Check);

system = System();
var warbandBot = Bot((BotLogicDecision)9030, 32);
warbandBot.BotsGroup = new();
var board = new RoguesVRaiders.Objective.SquadBlackboard();
RoguesVRaiders.Objective.RvRObjectiveController.Boards[warbandBot.BotsGroup] = board;
Check(!system.CanSleep(warbandBot), "RVR action requires registered native squad");
RoguesVRaiders.SquadRegistry.Members.Add(warbandBot);
board.OriginalOrder(warbandBot);
var awakeOrderCount = board.Orders;
Sleep(system, warbandBot);
Check(!board.LastOrderTarget.ContainsKey(warbandBot), "sleep invalidates stale RVR order cache");
warbandBot.Mover.Stop(); // Initial body/SAIN deactivation loses the awake path.
for (var i = 0; i < 30; i++) NativeTick(system, warbandBot, 9030, () => board.OriginalOrder(warbandBot));
Check(board.Orders > awakeOrderCount && warbandBot.Position.x > 2f, "RVR reissues its own target after initial path loss");
Check(board.Target == new Vector3(12, 0, 0), "bridge never changes RVR target");
warbandBot.Mover.Stop(); // A delayed activation cleanup also must not leave the deduplication cache stuck.
var beforeRetry = warbandBot.Position;
for (var i = 0; i < 30; i++) NativeTick(system, warbandBot, 9030, () => board.OriginalOrder(warbandBot));
Check(warbandBot.Position.x > beforeRetry.x + 2f, "late initial path loss can reissue without waking");
for (var i = 0; i < 50; i++) NativeTick(system, warbandBot, 9030, () => board.OriginalOrder(warbandBot));
Check(Vector3.Distance(warbandBot.Position, board.Target) < 0.6f, "RVR travel reaches original target");
board.Target = new(20, 0, 0); board.DwellUntil = Time.time + 4f;
before = warbandBot.Position;
for (var i = 0; i < 30; i++) NativeTick(system, warbandBot, 9031, () => board.OriginalOrder(warbandBot));
Check(warbandBot.Position == before, "RVR patrol dwell remains authoritative despite order refresh");
for (var i = 0; i < 90; i++) NativeTick(system, warbandBot, 9031, () => board.OriginalOrder(warbandBot));
Check(Vector3.Distance(warbandBot.Position, board.Target) < 0.6f, "RVR patrol resumes after author dwell");
foreach (var action in new[] { 9032, 9033 })
{
    board.Target += new Vector3(0, 0, 6);
    for (var i = 0; i < 65; i++) NativeTick(system, warbandBot, action, () => board.OriginalOrder(warbandBot));
    Check(Vector3.Distance(warbandBot.Position, board.Target) < 0.6f, "RVR lockdown and hunt retain original destinations");
    Check(system.WakeReason(warbandBot) == null, "RVR phase transition stays asleep");
    if (action == 9032)
    {
        before = warbandBot.Position;
        var guardTarget = board.Target;
        for (var i = 0; i < 1200; i++) NativeTick(system, warbandBot, action, () => board.OriginalOrder(warbandBot));
        Check(warbandBot.Position == before && board.Target == guardTarget, "arrived RVR Lockdown guard keeps native post after two minutes");
    }
}
board.Target += new Vector3(0, 0, 6);
system.Pin(warbandBot, Time.time + 5f);
before = warbandBot.Position; var beforeDecisions = board.Decisions;
for (var i = 0; i < 30; i++) NativeTick(system, warbandBot, 9033, () => board.OriginalOrder(warbandBot));
Check(warbandBot.Position == before && board.Decisions == beforeDecisions, "simulated fight does not tick RVR action");
system.Pin(warbandBot, 0f);
for (var i = 0; i < 65; i++) NativeTick(system, warbandBot, 9033, () => board.OriginalOrder(warbandBot));
Check(Vector3.Distance(warbandBot.Position, board.Target) < 0.6f, "RVR native goal resumes after simulated fight");
var companion = Bot(); board.LastOrderTarget[companion] = new(100, 0, 0);
system.Remove(warbandBot);
Check(!board.LastOrderTarget.ContainsKey(warbandBot) && board.LastOrderTarget.ContainsKey(companion), "wake refreshes only this bot's native cache");
Check(!NativeGhostSystem.ScheduleBrain(warbandBot.Brain.Agent, out _), "awake RVR action no longer intercepted");
warbandBot.gameObject.activeSelf = true;
Sleep(system, warbandBot);
RoguesVRaiders.SquadRegistry.Members.Remove(warbandBot);
for (var i = 0; i < 4; i++) NativeTick(system, warbandBot, 9033, () => board.OriginalOrder(warbandBot));
Check(system.WakeReason(warbandBot)?.Contains("adapter state") == true, "RVR squad release safely exits bridge");
NativeGhostSystem.Clear();
Check(!NativeGhostSystem.ScheduleBrain(warbandBot.Brain.Agent, out _), "raid teardown removes optional adapter ownership");
BotOwner Partisan(BotLogicDecision action = BotLogicDecision.goToPointTactical)
{
    var bot = Bot(action, (int)WildSpawnType.bossPartisan);
    bot.Boss.BossLogic = new BossPartisan();
    bot.Brain.BaseBrain.CurLayerInfo = new PartisanPlantingTargetManyLayer();
    return bot;
}

system = System();
var partisan = Partisan();
NativeGhostSystem.ReachOrderReady = false;
Check(!system.CanSleep(partisan), "failed precision patch keeps Partizan awake");
NativeGhostSystem.ReachOrderReady = true;
Check(system.CanSleep(partisan), "PartMineAll tactical mine approach can sleep");
partisan.Brain.BaseBrain.CurLayerInfo = new PartisanPlantingTargetLayer();
Check(system.CanSleep(partisan), "targeted mine approach can sleep");
partisan.Brain.BaseBrain.CurLayerInfo = new PartisanFightLayer();
Check(!system.CanSleep(partisan), "Partizan combat layer cannot borrow tactical permission");
partisan.Brain.BaseBrain.CurLayerInfo = new PartisanPlantingTargetManyLayer();
partisan.Profile.Info.Settings.Role = WildSpawnType.assault;
Check(!system.CanSleep(partisan), "tactical travel permission is restricted to Partizan role");
partisan.Profile.Info.Settings.Role = WildSpawnType.bossPartisan;
partisan.Boss.BossLogic = null;
Check(!system.CanSleep(partisan), "missing Partizan controller leaves body active");
partisan.Boss.BossLogic = new BossPartisan();
partisan.MinesData.Planting = true;
Check(!system.CanSleep(partisan), "in-flight trap blocks sleep");
partisan.MinesData.Planting = false;
var partisanBoss = (BossPartisan)partisan.Boss.BossLogic;
partisanBoss._listOfPrewarms.Add(new());
Check(!system.CanSleep(partisan), "prewarm inventory work blocks sleep");
partisanBoss._listOfPrewarms.Clear();
partisan.WeaponManager.Reload.BulletCount = 2;
Check(!system.CanSleep(partisan), "native reload requirement keeps Partizan awake");
partisan.WeaponManager.Reload.BulletCount = 30;
partisan.WeaponManager.IsMelee = true;
Check(!system.CanSleep(partisan), "native change from melee requires its body");
partisan.WeaponManager.IsMelee = false;
partisan.WeaponManager.UnderbarrelLauncherController.NeedsReload = true;
Check(!system.CanSleep(partisan), "underbarrel reload cannot start asleep");
partisan.WeaponManager.UnderbarrelLauncherController.NeedsReload = false;

var quarry = new EnemyInfo { CurrPosition = new(500, 0, 0) };
quarry.Person.Transform.position = quarry.CurrPosition;
partisan.Memory.GoalEnemy = quarry;
Check(NativeGhostPartisan.CanRetainEnemy(partisan) && system.CanSleep(partisan), "distant remembered quarry can be retained during mine preparation");
quarry.IsVisible = true;
Check(!NativeGhostPartisan.CanRetainEnemy(partisan) && !system.CanSleep(partisan), "visible enemy still blocks sleep");
quarry.IsVisible = false; quarry.CanShoot = true;
Check(!system.CanSleep(partisan), "shootable enemy still blocks sleep");
quarry.CanShoot = false; partisan.Memory.IsUnderFire = true;
Check(!system.CanSleep(partisan), "incoming fire blocks Partizan exception");
partisan.Memory.IsUnderFire = false; quarry.PersonalLastSeenTime = Time.time - 29f;
Check(!system.CanSleep(partisan), "recent personal contact blocks exception");
quarry.PersonalLastSeenTime = -1000; quarry.TimeLastSeenReal = Time.time - 29f;
Check(!system.CanSleep(partisan), "recent shared contact blocks exception");
quarry.TimeLastSeenReal = -1000; quarry.Person.Transform.position = new(150, 0, 0);
Check(!system.CanSleep(partisan), "near live quarry blocks exception even with old memory");
quarry.Person.Transform.position = new(500, 0, 0); quarry.CurrPosition = new(150, 0, 0);
Check(!system.CanSleep(partisan), "near remembered position blocks exception even with distant quarry");
quarry.CurrPosition = new(500, 0, 0);
var ordinary = Bot(); ordinary.Memory.GoalEnemy = quarry;
Check(!system.CanSleep(ordinary), "distant memories of other native bots retain combat guard");
Sleep(system, partisan);
partisan.Mover.GoToPoint(new(8, 0, 0), false, 0.2f);
for (var i = 0; i < 80; i++)
{
    Time.time += 0.1f; Time.frameCount++;
    NativeGhostSystem.ScheduleBrain(partisan.Brain.Agent, out _);
    system.Move(partisan);
}
Check(partisan.Position.x > 7.5f && system.WakeReason(partisan) == null, "Partizan follows original tactical destination while inactive");
Check(ReferenceEquals(partisan.Memory.GoalEnemy, quarry), "original enemy memory is never cleared or replaced");
Check(partisanBoss._period.Updates > 1 && partisanBoss._period.Updates < 40, "original tracking timer receives bounded Ghost ticks");
Check(partisan.VoxelesPersonalData.Refreshes > 1 && partisan.VoxelesPersonalData.Position.x > 7f, "cover voxel follows Ghost position");
var trackingTicks = partisanBoss._period.Updates;
system.Pin(partisan, Time.time + 10f);
Time.time += 1f;
Check(NativeGhostSystem.ScheduleBrain(partisan.Brain.Agent, out skip) && skip, "simulated fight freezes Partizan brain");
Check(partisanBoss._period.Updates == trackingTicks, "simulated fight does not advance tracking or planting");
system.Pin(partisan, 0f);
result = new() { Action = BotLogicDecision.goToCoverPointTactical };
NativeGhostSystem.GuardDecision(partisan.Brain.Agent._strategy, ref result);
Check(result.HasValue, "original cover detour stays available during mine approach");
result = new() { Action = BotLogicDecision.plantMine };
NativeGhostSystem.GuardDecision(partisan.Brain.Agent._strategy, ref result);
Check(result == null && system.WakeReason(partisan)?.Contains("plantMine") == true, "plant action blocked before execution and requests body");

system = System(); partisan = Partisan(); Sleep(system, partisan);
partisanBoss = (BossPartisan)partisan.Boss.BossLogic;
partisanBoss._period.OnUpdate = () => partisanBoss._listOfPrewarms.Add(new());
Time.time = 1f;
NativeGhostSystem.ScheduleBrain(partisan.Brain.Agent, out skip);
Check(skip && system.WakeReason(partisan) != null && partisanBoss._listOfPrewarms.Count == 1, "tracking-produced prewarm wakes before consuming an inventory operation");

system = System(); partisan = Partisan(); Sleep(system, partisan);
partisanBoss = (BossPartisan)partisan.Boss.BossLogic;
partisanBoss._period.OnUpdate = () => partisan.Memory.GoalEnemy = new EnemyInfo { IsVisible = true };
Time.time = 1f; NativeGhostSystem.ScheduleBrain(partisan.Brain.Agent, out skip);
Check(skip && system.WakeReason(partisan) != null, "tracking-produced combat wakes before native action");

system = System(); partisan = Partisan(); Sleep(system, partisan);
partisan.Memory.GoalEnemy = quarry;
partisan.Brain.BaseBrain.CurLayerInfo = new PartisanFightLayer();
result = new() { Action = BotLogicDecision.holdPosition };
NativeGhostSystem.GuardDecision(partisan.Brain.Agent._strategy, ref result);
Check(result == null, "layer transition cannot retain distant-enemy exception in combat layer");

system = System(); partisan = Partisan();
NativeGhostDiagnostics.Refuse(partisan, "goal-enemy", 565f, 3);
for (var i = 0; i < 100; i++) NativeGhostDiagnostics.Refuse(partisan, "off-navmesh");
Check(Log.Messages.Count == 1 && Log.Messages[0].Contains("layer=PartisanPlantingTargetManyLayer") && Log.Messages[0].Contains("human=565"), "never-slept bot receives contextual refusal without spam");
Time.time = 60f; NativeGhostDiagnostics.Refuse(partisan, "off-navmesh");
Check(Log.Messages.Count == 2, "refusal snapshot refreshes after one minute");
NativeGhostDiagnostics.Forget(partisan); NativeGhostDiagnostics.Refuse(partisan, "bot-state");
Check(Log.Messages.Count == 3, "death removes diagnostic throttle state");
new Orbit.Patches.NativeGhostReachDistancePatch().Enable();
system = System(); partisan = Partisan(); Sleep(system, partisan);
partisan.Mover.GoToPoint(new(1.2f, 0, 0), false, 0.5f);
partisan.Mover.SetReachDist(0.1f);
Step(system, partisan, 9);
Check(partisan.Position.x >= 1.1f, "tactical late arrival radius reaches cover instead of stopping at old radius");
Check(system.WakeReason(partisan) == null, "precise native arrival remains Ghost");
partisan.Mover.GoToPoint(new(10, 0, 0), false, 0.1f);
partisan.Mover.SetReachDist(2f);
Step(system, partisan, 70);
Check(partisan.Position.x >= 8f && partisan.Position.x < 8.3f, "relaxed native arrival radius is also retained");
// Cover routes are allowed by the current native layer, never by the action name alone.
foreach (var layer in new object[] { new BirdEyePatrolLayer(), new PatrolStayAtPositionLayer(), new PatrolStayAtPositionLayerWithIndoor(),
    new BoarClosePatrolLayer(), new BoarPatrolLayer(), new BossBoarPatrolLayer(), new HoldNearBossLayer(),
    new KolontayHoldNearBossLayer(), new PatrolAssaultLayer(), new FullMapPatrolLayer(), new FollowerPatrolLayer() })
{
    system = System();
    var coverBot = Bot(BotLogicDecision.goToCoverPoint);
    coverBot.Brain.BaseBrain.CurLayerInfo = layer;
    Check(system.CanSleep(coverBot), layer.GetType().Name + " cover eligible");
    coverBot.Brain.LastDecision = BotLogicDecision.runToCover;
    Sleep(system, coverBot);
    coverBot.Mover.GoToPoint(new CustomNavigationPoint { Position = new(6, 0, 0) });
    Step(system, coverBot, 40);
    Check(coverBot.Position.x > 5f, "native cover order moves in " + layer.GetType().Name);
    var coverBefore = coverBot.Position;
    system.Pin(coverBot, Time.time + 5f);
    Step(system, coverBot, 5);
    Check(coverBot.Position == coverBefore, "cover action remains pinned by simulated combat");
    system.Pin(coverBot, 0f);
    coverBot.Brain.BaseBrain.CurLayerInfo = new CombatCoverLayer();
    result = new() { Action = BotLogicDecision.runToCover };
    NativeGhostSystem.GuardDecision(coverBot.Brain.Agent._strategy, ref result);
    Check(result == null && system.WakeReason(coverBot) != null, "identical cover action in combat layer wakes");
}
system = System();
var coverMissing = Bot(BotLogicDecision.runToCover);
coverMissing.Brain.BaseBrain.CurLayerInfo = new BirdEyePatrolLayer();
coverMissing.VoxelesPersonalData.CurVoxel = null;
Check(!system.CanSleep(coverMissing), "cover context must be present");
coverMissing.VoxelesPersonalData.CurVoxel = new();
coverMissing.WeaponManager.Reload.Reloading = true;
Check(!system.CanSleep(coverMissing), "already running reload blocks sleep for all native roles");
coverMissing.WeaponManager.Reload.Reloading = false;
NativeGhostSystem.ReachOrderReady = false;
Check(!system.CanSleep(coverMissing), "missing reach bridge blocks cover travel");

// Execute every guarded method through Harmony, including a derived weapon selector.
foreach (var operationType in new[] { typeof(BotReload), typeof(BotWeaponSelector), typeof(SpecializedSelector),
    typeof(BotUnderbarrelLauncherController), typeof(BotLay), typeof(BotFirstAid), typeof(BotSurgicalKit), typeof(BotStimulators), typeof(BotGrenadeController) })
foreach (var operation in operationType.GetMethods(global::System.Reflection.BindingFlags.Public | global::System.Reflection.BindingFlags.Instance | global::System.Reflection.BindingFlags.DeclaredOnly))
{
    // Sanitar preparation and BHF completion helpers are not guarded operation entry points.
    if (operation.Name is "SetRandomPartToHeal" or "CheckReloadLongTime" or "TakePrevWeapon" or "FirstAidApplied" || operation.IsSpecialName) continue;
    system = System();
    var operationBot = Bot();
    Sleep(system, operationBot);
    var instance = Activator.CreateInstance(operationType);
    operationType.GetField("_owner").SetValue(instance, operationBot);
    var argsForCall = operation.GetParameters().Select(p => p.ParameterType.IsValueType ? Activator.CreateInstance(p.ParameterType) : null).ToArray();
    var returned = operation.Invoke(instance, argsForCall);
    Check((int)operationType.GetField("Calls").GetValue(instance) == 0, operation.Name + " deferred before side effects");
    Check(system.WakeReason(operationBot)?.Contains("body operation deferred") == true, operation.Name + " requests wake");
    if (operation.ReturnType == typeof(bool)) Check(returned is false, operation.Name + " never reports fake completion");
    result = new() { Action = BotLogicDecision.holdPosition };
    NativeGhostSystem.GuardDecision(operationBot.Brain.Agent._strategy, ref result);
    Check(result == null, "operation inside decision selection blocks subsequent action");
    operation.Invoke(instance, argsForCall);
    Check((int)operationType.GetField("Calls").GetValue(instance) == 0, "pending wake still guards operations");
    var originalMoves = operationBot.Mover.OriginalRequests;
    Check(operationBot.Mover.GoToPoint(new(10, 0, 0), false, 0.5f) == NavMeshPathStatus.PathInvalid
        && operationBot.Mover.OriginalRequests == originalMoves, "remaining action cannot call inactive physical mover after body deferral");
    system.Remove(operationBot); operationBot.gameObject.activeSelf = true;
    operation.Invoke(instance, argsForCall);
    Check((int)operationType.GetField("Calls").GetValue(instance) == 1, operation.Name + " executes normally after wake");
}

// ISB actual lifecycle patch contracts are exercised against synthetic MonoBehaviours.
system = System();
var isbBot = Bot((BotLogicDecision)9050, 3001);
isbBot.BotsGroup = new();
var isbManager = new ISBSpecialForces.Components.BotISBManager { Assigned = false };
isbBot.Components[typeof(ISBSpecialForces.Components.BotISBManager)] = isbManager;
var isbAgent = new ISBSpecialForces.Behavior.BlackDivision.ISBTacticalAgent
    { Bot = isbBot, gameObject = isbBot.gameObject, HasDestination = true, Destination = new(12, 0, 0), _running = true };
isbBot.Components[isbAgent.GetType()] = isbAgent;
Check(NativeGhostIsb.Ready && isbAgent.Alive, "ISB optional bridge and original active state");
Check(ISBSpecialForces.Components.ISBCameraHuntController.EligibleHunter(isbBot), "ISB original camera eligibility");
Sleep(system, isbBot);
isbAgent.OnDisable();
Check(isbAgent.Disables == 0 && isbAgent.Registered && isbAgent._running, "sleep retains ISB squad registration and ongoing move");
Check(isbAgent.Alive && ISBSpecialForces.Components.ISBCameraHuntController.EligibleHunter(isbBot), "external tactics and camera controllers keep sleeping participant");
Time.time = 1f;
NativeGhostSystem.ScheduleBrain(isbBot.Brain.Agent, out skip);
Check(!skip && isbBot.Mover.ActualPathController.HavePath && isbAgent.MoveUntil == 4.5f, "ISB route restored without extending author deadline");
Step(system, isbBot, 10);
Check(isbBot.Position.x > 1f && system.WakeReason(isbBot) == null, "ISB tactical destination moves asleep");
before = isbBot.Position;
system.Pin(isbBot, Time.time + 5f);
Step(system, isbBot, 20);
NativeGhostSystem.ScheduleBrain(isbBot.Brain.Agent, out skip);
Check(skip && isbBot.Position == before && isbAgent.Alive, "ISB simulated fight pins motion and brain while preserving membership");
isbManager.Assigned = true;
Check(!ISBSpecialForces.Components.ISBCameraHuntController.EligibleHunter(isbBot), "camera checkpoint exclusion preserved while asleep");
isbManager.Assigned = false; isbBot.Profile.Info.Settings.Role = (WildSpawnType)1;
Check(!ISBSpecialForces.Components.ISBCameraHuntController.EligibleHunter(isbBot), "camera original role filter preserved");
isbBot.Profile.Info.Settings.Role = (WildSpawnType)3001;
isbBot.BotsGroup = null;
Check(!ISBSpecialForces.Components.ISBCameraHuntController.EligibleHunter(isbBot), "camera original group filter preserved");
isbBot.BotsGroup = new();
NativeGhostSystem.DeferBodyOperation(isbBot, "test");
Check(isbAgent.Alive, "pending wake does not prematurely unregister ISB state");
isbAgent.enabled = false; isbAgent.OnDisable();
Check(isbAgent.Disables == 1 && !isbAgent.Alive, "real component disable still calls original cleanup");
isbAgent.enabled = true; isbBot.GetPlayer.HealthController.IsAlive = false;
Check(!isbAgent.Alive && !ISBSpecialForces.Components.ISBCameraHuntController.EligibleHunter(isbBot), "dead ghost never remains an ISB participant");
isbBot.GetPlayer.HealthController.IsAlive = true;
isbAgent.OnDestroy();
Check(isbAgent.Destroys == 1 && !isbAgent.Registered, "destroy cleanup is never intercepted");
system.Remove(isbBot);
Check(!isbAgent.Alive, "unregistered inactive bot not treated as live ghost");
isbBot.gameObject.activeSelf = true;
Check(isbAgent.Alive, "ordinary alive state restored on wake");

system = System();
isbBot = Bot((BotLogicDecision)9001, 3001); isbBot.Hunt = new() { active = true };
isbAgent = new() { Bot = isbBot, gameObject = isbBot.gameObject };
isbBot.Components[isbAgent.GetType()] = isbAgent;
isbBot.Memory.GoalEnemy = new() { CurrPosition = new(500, 0, 0) };
isbBot.Memory.GoalEnemy.Person.Transform.position = new(500, 0, 0);
Check(system.CanSleep(isbBot), "ISB distant quiet memory with author mission approval eligible");
isbAgent.MissionAllowed = false;
Check(!system.CanSleep(isbBot), "ISB author combat veto remains authoritative");
isbAgent.MissionAllowed = true; isbBot.Memory.GoalEnemy.IsVisible = true;
Check(!system.CanSleep(isbBot), "ISB visible memory blocks ghost");
isbBot.Memory.GoalEnemy.IsVisible = false; isbBot.Memory.GoalEnemy.TimeLastSeenReal = -1f;
Check(!system.CanSleep(isbBot), "ISB recent memory blocks ghost");
isbBot.Memory.GoalEnemy.TimeLastSeenReal = -1000f;
Sleep(system, isbBot);
Time.time = 1f; NativeGhostSystem.ScheduleBrain(isbBot.Brain.Agent, out skip);
Check(!skip && isbBot.Hunt.Updates == 1 && isbAgent.Alive, "ISB Hunt retains native manager updates while asleep");
isbAgent.MissionAllowed = false;
Time.time = 2f; NativeGhostSystem.ScheduleBrain(isbBot.Brain.Agent, out skip);
Check(skip && system.WakeReason(isbBot) != null, "ISB combat transition wakes before actions");

// ISB checkpoint works for either ISB or Black Division role, via its actual manager.
foreach (var checkpointRole in new[] { 3001, 4001 })
{
    system = System();
    var eventBot = Bot((BotLogicDecision)9040, checkpointRole);
    var eventManager = new ISBSpecialForces.Components.BotISBManager();
    eventBot.Components[eventManager.GetType()] = eventManager;
    Sleep(system, eventBot);
    for (var i = 0; i < 40; i++) NativeTick(system, eventBot, 9040, () => eventBot.Mover.GoToPoint(eventManager.guardPoint));
    Check(eventBot.Position.x > 5f, "ISB native checkpoint moves for event role " + checkpointRole);
    before = eventBot.Position;
    for (var i = 0; i < 50; i++) NativeTick(system, eventBot, 9041, () => eventBot.Mover.Stop());
    Check(eventBot.Position == before && eventManager.Searches == 0, "ISB checkpoint waits preserved without cover retry");
    eventManager.Assigned = false;
    Time.time += 1f; NativeGhostSystem.ScheduleBrain(eventBot.Brain.Agent, out skip);
    Check(skip && system.WakeReason(eventBot) != null, "ISB checkpoint removal invalidates adapter");
}

// Reproduce the repeated 1m rescue loop, without counting oscillation as progress.
foreach (var managerObject in new object[] { new TacticalToasterUNTARGH.Components.BotUntarManager(),
    new RUAFComeHome.Components.BotRuafManager(), new ISBSpecialForces.Components.BotISBManager() })
{
    system = System();
    var managerType = managerObject.GetType();
    var retryBot = Bot(role: managerType.Name == "BotUntarManager" ? 1170 : managerType.Name == "BotRuafManager" ? 2001 : 4001);
    retryBot.Components[managerType] = managerObject;
    var adapter = NativeGhostAdapters.Resolve(retryBot);
    var oldPoint = (CustomNavigationPoint)managerType.GetField("guardPoint").GetValue(managerObject);
    var newPoint = new CustomNavigationPoint { Position = new(0, 0, 9) };
    managerType.GetField("NextCover").SetValue(managerObject, newPoint);
    var prefix = adapter.Checkpoint == "UNTAR" ? "TacticalToasterUNTARGH" : adapter.Checkpoint == "RUAF" ? "RUAFComeHome" : "ISBSpecialForces";
    var movementName = prefix + ".Behavior.Actions.SwitchCheckpointCover";
    for (var second = 0; second < 45; second++)
    {
        Time.time = second; Time.frameCount++;
        retryBot.GetPlayer.Transform.position = new(second % 2, 0, 0);
        Check(!adapter.RefreshStalledCheckpoint(retryBot, movementName, oldPoint.Position), "checkpoint repair does not run early");
    }
    Time.time = 45; Time.frameCount++;
    Check(adapter.RefreshStalledCheckpoint(retryBot, movementName, oldPoint.Position), "checkpoint reselects author cover after repeated local oscillation");
    Check(ReferenceEquals(managerType.GetField("guardPoint").GetValue(managerObject), newPoint), "cover comes from original faction selector");
    Check((int)managerType.GetField("Searches").GetValue(managerObject) == 1, "cover search bounded to one attempt");
    Time.time = 200; Time.frameCount++;
    Check(!adapter.RefreshStalledCheckpoint(retryBot, prefix + ".Behavior.Actions.SitAtCheckpoint", newPoint.Position), "waiting action never triggers repair");
    Check((int)managerType.GetField("Searches").GetValue(managerObject) == 1, "waiting keeps original timer and cover");
    adapter.RefreshStalledCheckpoint(retryBot, movementName, newPoint.Position);
    Time.time = 230; adapter.SuspendProgress();
    Time.time = 300; Time.frameCount++;
    Check(!adapter.RefreshStalledCheckpoint(retryBot, movementName, newPoint.Position), "fight or pause restarts progress timer");
    managerType.GetField("NextCover").SetValue(managerObject, null);
    Time.time = 346; Time.frameCount++;
    Check(!adapter.RefreshStalledCheckpoint(retryBot, movementName, newPoint.Position), "missing alternative keeps old cover and stays asleep");
    Check(ReferenceEquals(managerType.GetField("guardPoint").GetValue(managerObject), newPoint), "failed retry never clears existing cover");
    managerType.GetField("NextCover").SetValue(managerObject, oldPoint);
    NavMesh.Planner = (a, b) => (NavMeshPathStatus.PathPartial, new[] { a, b });
    Time.time = 392; Time.frameCount++;
    Check(!adapter.RefreshStalledCheckpoint(retryBot, movementName, newPoint.Position), "unreachable replacement rejected");
    NavMesh.Planner = null;
    for (var i = 1; i <= 20; i++)
    {
        Time.time += 10f; Time.frameCount++;
        retryBot.GetPlayer.Transform.position = new(i * 4, 0, 0);
        Check(!adapter.RefreshStalledCheckpoint(retryBot, movementName, newPoint.Position), "long native detour with real movement is not retargeted");
    }
}

system = System();
var pendingBody = Bot();
pendingBody.WeaponManager.Selector.IsWeaponReady = false;
Check(!system.CanSleep(pendingBody), "in-flight weapon switch remains awake");
pendingBody.WeaponManager.Selector.IsWeaponReady = true;
pendingBody.WeaponManager.Grenades.ThrowindNow = true;
Check(!system.CanSleep(pendingBody), "in-flight grenade throw remains awake");

// Exercise retry through Move and the next original faction action, not just adapter selection.
system = System();
var seamBot = Bot((BotLogicDecision)9012, 1170);
var seamManager = new TacticalToasterUNTARGH.Components.BotUntarManager { NextCover = new() { Position = new(0, 0, 9) } };
seamBot.Components[seamManager.GetType()] = seamManager;
Sleep(system, seamBot);
// Projection toward the broken eastbound route returns the same point. The northbound cover is reachable.
NavMesh.Sampler = p => p.x > 0.05f ? seamBot.Position : p;
for (var i = 0; i < 620; i++) NativeTick(system, seamBot, 9012, () => seamBot.Mover.GoToPoint(seamManager.guardPoint));
Check(seamManager.Searches == 1 && ReferenceEquals(seamManager.guardPoint, seamManager.NextCover), "Move requests one original replacement for an unusable cover route");
Check(seamBot.Position.z > 8f && system.WakeReason(seamBot) == null, "next original action reaches replacement cover without waking");
Check(Log.Messages.Any(m => m.Contains("reason=no-navmesh-progress")) && Log.Messages.Any(m => m.Contains("native cover refreshed")), "block reason and repair distinguishable in raid logs");
var isbTranspiler = HarmonyLib.AccessTools.Method(typeof(NativeGhostIsb), "PreserveActiveChecks");
var cameraMethod = HarmonyLib.AccessTools.Method(typeof(ISBSpecialForces.Components.ISBCameraHuntController), "EligibleHunter");
bool rejectedShape = false;
try { isbTranspiler.Invoke(null, new object[] { Array.Empty<HarmonyLib.CodeInstruction>(), cameraMethod }); }
catch (global::System.Reflection.TargetInvocationException ex) { rejectedShape = ex.InnerException is InvalidOperationException; }
Check(rejectedShape, "ISB changed IL shape fails closed instead of removing eligibility guards");
var bodyReadySetter = HarmonyLib.AccessTools.PropertySetter(typeof(Orbit.Patches.NativeGhostBodyPatches), "Ready");
system = System();
bodyReadySetter.Invoke(null, new object[] { false });
Check(!system.CanSleep(Bot()), "failed body bridge blocks all native sleep");
bodyReadySetter.Invoke(null, new object[] { true });
// Lighthouse rogue regression: preserve authored paths and repair them while still asleep.
foreach (var startsAwake in new[] { false, true })
{
    system = System();
    var rogue = Bot(role: (int)WildSpawnType.exUsec);
    if (!startsAwake) Sleep(system, rogue);
    rogue.Mover.GoToByWay([new(0, 0, 0), new(0, 0, 4), new(8, 0, 4)], 0.2f);
    var authoredPath = rogue.Mover.ActualPathController.CurPath;
    if (startsAwake) Sleep(system, rogue);
    Check(ReferenceEquals(authoredPath, rogue.Mover.ActualPathController.CurPath) && NavMesh.Queries == 0,
        "retaining native waypoint route does not replace or recalculate it");
    Step(system, rogue, 10);
    Check(rogue.Position.x == 0 && rogue.Position.z > 0, "original first leg is followed, not a shortcut to its final destination");
    NavMesh.Passable = false;
    Step(system, rogue);
    Check(system.WakeReason(rogue) == null, "waypoint route blocked at seam remains Ghost");
    NavMesh.Passable = true;
    Step(system, rogue, 120);
    Check(Vector3.Distance(rogue.Position, new(8, 0, 4)) <= 0.21f && !rogue.gameObject.activeSelf,
        "pre-sleep and sleeping waypoint routes reach original destination after seam recovery");
    Check(Log.Messages.Any(x => x.Contains("retained native order:") && x.Contains(startsAwake ? "source=sleep-go-to-way" : "source=go-to-way")),
        "retained waypoint provenance is logged");
}

system = System();
var prePartial = Bot();
prePartial.Mover.AwakeRoute = [new(0, 0, 0), new(1, 0, 0)];
prePartial.Mover.AwakeStatus = NavMeshPathStatus.PathPartial;
prePartial.Mover.GoToPoint(new Vector3(12, 0, 0), false, 0.1f);
prePartial.Mover.SetReachDist(0.2f);
Sleep(system, prePartial);
Step(system, prePartial, 160);
Check(Vector3.Distance(prePartial.Position, new(12, 0, 0)) <= 0.21f,
    "pre-sleep partial endpoint is not mistaken for requested goal; late arrival radius retained");
Check(Log.Messages.Any(x => x.Contains("source=sleep-go-to-point") && x.Contains("nav=PathPartial") && x.Contains($"reach={0.2f:F2}")),
    "pre-sleep point order logs actual partial status and effective reach");

system = System();
var replacedAwake = Bot();
replacedAwake.Mover.GoToPoint(new Vector3(100, 0, 0), false, 0.5f);
// A mod replaces the controller route directly, bypassing BotMover. Its current leg wins.
replacedAwake.Mover.ActualPathController.GoToByWay([new(0, 0, 0), new(0, 0, 6)], 0.3f);
Sleep(system, replacedAwake);
NavMesh.Passable = false;
Step(system, replacedAwake);
NavMesh.Passable = true;
Step(system, replacedAwake, 100);
Check(Vector3.Distance(replacedAwake.Position, new(0, 0, 6)) <= 0.31f,
    "route identity mismatch cannot resurrect an old destination");
Check(Log.Messages.Any(x => x.Contains("source=sleep-path-end")), "unknown pre-sleep route endpoint has distinct provenance");

system = System();
var stoppedAwake = Bot();
stoppedAwake.Mover.GoToPoint(new Vector3(30, 0, 0), false, 0.5f);
stoppedAwake.Mover.Stop();
Sleep(system, stoppedAwake);
Step(system, stoppedAwake, 100);
Check(stoppedAwake.Position.sqrMagnitude == 0 && NavMesh.Queries == 0, "awake explicit stop is not undone at sleep");

system = System();
var rawFight = Bot(); Sleep(system, rawFight);
rawFight.Mover.GoToByWay([rawFight.Position, new(0, 0, 9)], 0.2f);
system.Pin(rawFight, Time.time + 5f);
NavMesh.Passable = false;
Step(system, rawFight, 40);
Check(rawFight.Position.sqrMagnitude == 0 && NavMesh.Queries == 0 && system.WakeReason(rawFight) == null,
    "simulated fight suspends waypoint movement and recovery");
NavMesh.Passable = true;
Step(system, rawFight, 100);
Check(rawFight.Position.z > 8.7f, "waypoint route resumes after simulated fight");
rawFight.Mover.GoToByWay([rawFight.Position, new(20, 0, 9)], 0.1f);
rawFight.Mover.Stop();
before = rawFight.Position;
Step(system, rawFight, 100);
Check(rawFight.Position == before, "explicit stop cancels retained raw waypoint destination");
rawFight.Mover.GoToByWay([rawFight.Position, new(20, 0, 9)], 0.1f);
result = new() { Action = BotLogicDecision.holdPosition };
NativeGhostSystem.GuardDecision(rawFight.Brain.Agent._strategy, ref result);
Step(system, rawFight, 100);
Check(rawFight.Position == before, "decision change cancels retained waypoint destination");

system = System();
var rawPause = Bot(); Sleep(system, rawPause);
rawPause.Mover.GoToByWay([rawPause.Position, new(8, 0, 0)], 0.1f);
rawPause.Mover.Pause = true; rawPause.Mover.RemainPause = 10f;
NavMesh.Passable = false;
Step(system, rawPause, 50);
Check(rawPause.Position.sqrMagnitude == 0 && NavMesh.Queries == 0, "author pause suspends retained way and recovery");
rawPause.Mover.RemainPause = 0;
Step(system, rawPause);
Check(system.WakeReason(rawPause) == null, "blocked paused waypoint resumes with repair instead of wake");
NavMesh.Passable = true;
Step(system, rawPause, 100);
Check(rawPause.Position.x > 7.8f, "paused native waypoint reaches its destination");
foreach (var invalidWay in new Vector3[][] { null, [], [new(float.NaN, 0, 0)], [new(0, 0, 0), new(float.PositiveInfinity, 0, 0)] })
{
    rawPause.Mover.GoToByWay([rawPause.Position, new(30, 0, 0)], 0.1f);
    rawPause.Mover.GoToByWay(invalidWay, 0.1f);
    before = rawPause.Position;
    Step(system, rawPause, 10);
    Check(rawPause.Position == before && !rawPause.Mover.ActualPathController.HavePath, "invalid waypoint order cancels old destination safely");
}
rawPause.Mover.GoToByWay([rawPause.Position, new(40, 0, 0)], 0.1f);
NativeGhostSystem.DeferBodyOperation(rawPause, "test");
var deferredPath = rawPause.Mover.ActualPathController.CurPath;
rawPause.Mover.GoToByWay([rawPause.Position, new(0, 0, 90)], 0.1f);
Check(ReferenceEquals(deferredPath, rawPause.Mover.ActualPathController.CurPath), "body deferral suppresses remaining physical waypoint calls");

new Orbit.Patches.NativePatrolArrivalDiagnosticPatch().Enable();
new Orbit.Patches.NativeGlukharChoiceDiagnosticPatch().Enable();
system = System();
var glukhar = Bot(role: (int)WildSpawnType.bossGluhar);
glukhar.PatrollingData.CurPatrolPoint = new() { TargetPoint = new() };
glukhar.PatrollingData.CurTargetPoint = new(0.3f, 0, 0);
var glukharMove = new PatrolMoveSimple(glukhar) { Arrived = true };
var glukharChooser = new PatrolPointChooserBossGluhar(glukhar) { Next = new() { TargetPoint = glukhar.PatrollingData.CurPatrolPoint.TargetPoint } };
NativePatrolDiagnostics.BeforeSleep(glukhar);
var arrivalsUnchanged = true;
var choicesUnchanged = true;
for (var i = 0; i < 200; i++)
{
    arrivalsUnchanged &= glukharMove.IsCome();
    choicesUnchanged &= ReferenceEquals(glukharChooser.FindNextPoint(false, false), glukharChooser.Next);
}
Check(arrivalsUnchanged, "diagnostic preserves original arrival result");
Check(choicesUnchanged, "diagnostic preserves original chosen point");
Check(glukharMove.Calls == 200 && glukharChooser.Calls == 200, "diagnostics never call native arrival or selection a second time");
Check(Log.Messages.Count(x => x.StartsWith("NATIVE PATROL ARRIVAL:")) == 1 && Log.Messages.Count(x => x.StartsWith("NATIVE PATROL CHOICE:")) == 1,
    "Glukhar callbacks are limited to one report per minute per kind");
Check(Log.Messages.Any(x => x.Contains("samePoint=True")) && Log.Messages.Any(x => x.Contains("arrived=True")), "Glukhar same-point arrival is distinguishable from a missing arrival");
glukharMove.Arrived = false;
glukharChooser.Next = new() { TargetPoint = new() { Id = 456, name = "OtherPoint" } };
glukhar.PatrollingData.Way = new() { name = "OtherWay" };
Time.time = 61;
glukhar.gameObject.activeSelf = false;
Check(!glukharMove.IsCome(), "false arrival result unchanged");
glukharChooser.FindNextPoint(false, false);
Check(Log.Messages.Any(x => x.Contains("arrived=False") && x.Contains("ghost=True") && x.Contains("arrivals=199")), "arrival counters expose repeated true results between reports");
Check(Log.Messages.Last().Contains("samePoint=False") && Log.Messages.Last().Contains("sameChoices=199") && Log.Messages.Last().Contains("wayChanges=1"), "choice counters capture repeated points and way changes");
Check(glukhar.Position.sqrMagnitude == 0 && glukhar.PatrollingData.CurPatrolPoint.TargetPoint.Id == 123, "diagnostics never move Glukhar or assign a point");
NativePatrolDiagnostics.Forget(glukhar);
var diagnosticCount = Log.Messages.Count;
Time.time = 122;
glukharMove.IsCome(); glukharChooser.FindNextPoint(false, false);
Check(Log.Messages.Count == diagnosticCount, "forgotten Glukhar diagnostics stop");
var otherBoss = Bot(); NativePatrolDiagnostics.BeforeSleep(otherBoss);
diagnosticCount = Log.Messages.Count;
new PatrolMoveSimple(otherBoss).IsCome();
Check(Log.Messages.Count == diagnosticCount, "arrival callback does not trace unrelated bot types");
NativeRecoveryTests.Run(Check, System);
NativePartisanRecoveryTests.Run(Check, System);
NativeEdgeRecoveryTests.Run(Check, System);
HuntProgressTests.Run(Check, System);
CornerContinuationTests.Run(Check, System);
NativeOverlapTests.Run(Check, System);
NativeArrivalTests.Run(Check, System);
NativeDoorTests.Run(Check, System);
SniperTests.Run(Check, System);
SniperCycleTests.Run(Check, System);
PatrolTests.Run(Check, System);
NativeLootTests.Run(Check, System);
CorpseTests.Run(Check, System);
WarningTests.Run(Check, System);
GhostHealingTests.Run(Check, System);
GrenadeDiagnosticTests.Run(Check, System);
NativeOrderControllerTests.Run(Check, System);
MedicalDiagnosticTests.Run(Check, System);
HearingTests.Run(Check, System);
BlackDivisionTests.Run(Check, System);
RuafCoverTests.Run(Check, System);
FollowerSuccessionTests.Run(Check, System);
StalePatrolTests.Run(Check, System);
BotExclusionTests.Run(Check, System);
Console.WriteLine($"Native Ghost: {checks} checks passed (engine API doubles; raid validation still required).");
