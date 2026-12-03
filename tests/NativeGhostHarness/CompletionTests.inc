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
    typeof(BotUnderbarrelLauncherController), typeof(BotDoorOpener), typeof(BotFirstAid), typeof(BotSurgicalKit), typeof(BotStimulators) })
foreach (var operation in operationType.GetMethods(global::System.Reflection.BindingFlags.Public | global::System.Reflection.BindingFlags.Instance | global::System.Reflection.BindingFlags.DeclaredOnly))
{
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
