using Comfort.Common;
using Orbit.Core;
using Orbit.Entities;
using Orbit.Patches;
using Orbit.Systems;
using UnityEngine;
using UnityEngine.AI;
TestModulePatch.OnEnable = HarmonyAdapter.Install;
int checks=0;
if(args.Contains("--woods")){WoodsPatrolTests.Run(Check);Console.WriteLine($"Woods patrol: {checks} checks passed.");return;}
if(args.Contains("--customs-navigation")){CustomsNavigationTests.Run(Check);Console.WriteLine($"Customs navigation: {checks} checks passed.");return;}
if(args.Contains("--raid401")){RetryTests.Run(Check);Console.WriteLine($"Raid401 retry: {checks} checks passed.");return;}
if(args.Contains("--raid399")){TravelProgressTests.Run(Check);Console.WriteLine($"Raid399 travel progress: {checks} checks passed.");return;}
if(args.Contains("--jump")){JumpDiagnosticsTests.Run(Check);Console.WriteLine($"Passive jump diagnostics: {checks} checks passed.");return;}
if(args.Contains("--raid299")){Raid299Tests.Run(Check);Console.WriteLine($"Raid299 rescue verification: {checks} checks passed.");return;}
if(args.Contains("--sniper-shift")){SniperShiftMovementTests.Run(Check);Console.WriteLine($"PASS {checks} actual movement queue/recovery sniper checks");return;}
void Check(bool yes,string why){if(!yes)throw new Exception(why);checks++;}
#if SPT5
DoorwayAlignmentTests.Run(Check);
#endif
if(args.Contains("--stutter")){StutterTests.Run(Check);Console.WriteLine($"Sprint stutter protection: {checks} checks passed.");return;}
if(args.Contains("--airborne")){AirborneTests.Run(Check,args.Contains("--baseline"));Console.WriteLine($"Airborne sprint: {checks} checks passed.");return;}
if(args.Contains("--sprint")){SprintTests.Run(Check,args.Contains("--baseline"));Console.WriteLine($"Sprint movement: {checks} checks passed.");return;}
if(args.Contains("--raid246")){Raid246Tests.Run(Check);Console.WriteLine($"Raid246 spawn recovery: {checks} checks passed.");return;}
if(args.Contains("--raid233")){Raid233Tests.Run(Check);Console.WriteLine($"Raid233 movement regression: {checks} checks passed.");return;}
if(args.Contains("--raid156")){Raid156Tests.Run(Check);Console.WriteLine($"Raid156 recovery: {checks} checks passed.");return;}
if(args.Contains("--upstairs")){Raid156Tests.Run(Check,true);Console.WriteLine($"Raid156 upstairs: {checks} checks passed.");return;}
foreach (var mode in new[] { "abandoned", "contact", "detour", "squad", "extracting", "patrol" })
{
    var solo = new Agent { Bot = new EFT.BotOwner() };
    solo.Squad.Members.Add(solo);
    solo.Squad.Objective.Location = new() { Category = mode == "patrol" ? Orbit.Navigation.WaypointCategory.Synthetic : Orbit.Navigation.WaypointCategory.ContainerLoot };
    solo.Guard.CoverPoint = new object();
    solo.Objective.Location = null;
    solo.Objective.Status = ObjectiveStatus.None;
    if (mode == "contact") solo.Bot.Memory.GoalEnemy = new object();
    if (mode == "detour") solo.UnlockedRooms = new object();
    if (mode == "squad") solo.Squad.Members.Add(new Agent());
    if (mode == "extracting") solo.Squad.ExtractRequested = true;
    MovementSystem.ReplanOrphanedLoot(solo);
    Check(solo.Squad.Objective.RepickRequested == (mode == "abandoned"), "Solo loot replan: " + mode);
    Check((solo.Guard.CoverPoint == null) == (mode == "abandoned"), "Guard destination release: " + mode);
}
var owner=new EFT.BotOwner{Position=new(10,5,10)};
var mover=new BotMoverImpostor{_owner=owner};
for(int frame=0;frame<100;frame++)
{
    mover._prevSuccessLinkedFrom=owner.Position;
    mover.OnMotionApplied();
}
Check(owner.Position.y>42 && mover.Calls==100,"baseline reproduces the ascending anchor feedback");
Console.WriteLine($"Baseline: {owner.Position.y:F2}m vertical after 100 native repair callbacks.");
new OrbitMoverMotionPatch().Enable();
var agent=new Agent{Bot=owner,IsActive=true};
Singleton<BotRoster>.Instance=new();Singleton<BotRoster>.Instance.Agents[owner.Id]=agent;
var recovery=new OrbitMovementRecovery();
Time.time=0; owner.Position=new(10,.25f,10);recovery.Observe(owner.Position,mover);Time.time=.6f;recovery.Observe(owner.Position,mover);
Check(recovery.HasAnchor && recovery.Anchor.y==0,"anchor is the sampled surface, not airborne body position");
Time.time=1;owner.Position=new(10,5,10);
var originalCalls=mover.Calls;
for(int frame=0;frame<100;frame++)
{
    Time.time=1+frame/60f;
    recovery.Observe(owner.Position,mover);
    mover.OnMotionApplied();
}
Check(owner.Position.y==5 && mover.Calls==originalCalls,"real Harmony prefix blocks competing native callbacks");
#if SPT5
ref bool impostorWorks = ref mover._isWorks;
#else
ref bool impostorWorks = ref mover._isImpostorWorks;
#endif
impostorWorks=true;mover.OnMotionApplied(CollisionFlags.Sides);
Check(!impostorWorks && mover._lastFlags==CollisionFlags.Sides,"ORBIT callback retains collision bookkeeping without native path ownership");
Check(mover._prevSuccessLinkedFrom.y==0 && mover._lastGoodCastPointTime==.6f,"offmesh observations never contaminate the last validated anchor");
Check(!recovery.StandingOffMesh,"short jump does not trigger a return");
Time.time=3.1f;
Check(recovery.StandingOffMesh && recovery.TryReturnPoint(out var point) == null && point.y==0,"prolonged offmesh state can return to a recent validated point");
Time.time=31;
Check(recovery.TryReturnPoint(out _) != null,"stale spawn cannot be reused as a recovery target");
agent.IsActive=false;mover.OnMotionApplied();
Check(mover.Calls==originalCalls+1,"SAIN/native handoff retains native movement");
agent.IsActive=true;agent.Bot=new(){Id=owner.Id};mover.OnMotionApplied();
Check(mover.Calls==originalCalls+2,"recycled ID never grants ownership of another bot");
Singleton<BotRoster>.Instance=null;mover.OnMotionApplied();
Check(mover.Calls==originalCalls+3,"native bot without an ORBIT roster remains untouched");

foreach(var bad in new[]{new Vector3(0,2,0),new(float.NaN,0,0),new(float.PositiveInfinity,0,0)})
    Check(!OrbitMovementRecovery.TrySample(bad,out _),"reject offmesh/nonfinite position");
NavMesh.Sample=(p,r)=>new(p.x,10,p.z);
Check(!OrbitMovementRecovery.TrySample(new(0,0,0),out _),"sample from a different floor cannot become an anchor");
NavMesh.Sample=(p,r)=>new(p.x,0,p.z);
recovery=new();NavMesh.Calls=0;
for(int frame=0;frame<60;frame++){Time.time=frame/60f;recovery.Observe(new(1,0,1),mover);}
Check(NavMesh.Calls<=4,"anchor validation is capped at four samples per second");
recovery.Suspend();
Check(!recovery.HasAnchor && recovery.OffMeshSince<0,"combat/Ghost suspends old body anchor");
recovery=new();var probes=0;
for(int tick=0;tick<1200;tick++)
{
    Time.time=tick*.5f;
    if(!recovery.BeginProbe(new(10,132,10)))continue;
    probes++;recovery.ProbeFailed();
    Check(!recovery.BeginProbe(new(10,132,10)),"multiple failure callers share one probe budget");
}
Check(probes<=13 && probes>=10,"persistent offmesh state stays bounded but retries after world changes");
Check(recovery.BeginProbe(new(14,132,10)),"meaningful physical movement permits a fresh rescue probe");
{
 var (system,bot)=SprintTests.Create(new Vector3(0,0,30));
 SquadTravel.Override = new Vector3(1,0,0);
 BotGroundPlacement.Supported=p=>p.x<.1f;
 MovementSystem.SourceSafe=true;
 var before=bot.Movement.PathRevision;
 system.Awake(bot);
 Check(BotGroundPlacement.LastProbe.x>.9f && bot.Movement.PathRevision!=before,"ledge veto checks squad-steered direction");
 SquadTravel.Override=null;BotGroundPlacement.Supported=p=>true;
}
{
    var start = new Vector3(0,0,0);
    var target = new Vector3(0,0,25);
    var ledge = new Vector3(0,0,10);
    var (_,bot) = SprintTests.Create(target);
    bot.Squad.Rush = new();
    bot.GrenadeInterruptions = new(){ Active=true };
    var avoid = new AvoidPoints();
    avoid.Add(ledge);
    NavMesh.Sample = (p,r)=>p;
    var path = new[]{ start,target };
    var job = new Orbit.Navigation.NavJob(start,target){ Path=path, Status=NavMeshPathStatus.PathComplete };
    bot.Squad.Rush.Sniper.Allow=false;
    Check(!MovementSystem.ChooseDetour(bot,job,avoid,ledge) && job.Path==path, "sniper cannot leave approved roof on a replacement route");
    bot.Squad.Rush.Sniper.Allow=true;
    Orbit.Navigation.GrenadeDetourPlan.Accept = route=>false;
    Check(!MovementSystem.ChooseDetour(bot,job,avoid,ledge) && job.Path==path, "replacement route keeps grenade exclusion");
    Orbit.Navigation.GrenadeDetourPlan.Accept = route=>true;
    DirectionalMineSafety.Block = route=>true;
    Check(!MovementSystem.ChooseDetour(bot,job,avoid,ledge) && job.Path==path, "mines veto replacement route");
    var candidates = 0;
    DirectionalMineSafety.Block = route=>++candidates==1;
    Check(MovementSystem.ChooseDetour(bot,job,avoid,ledge) && candidates>1 && job.Path!=path && !avoid.Touches(job.Path,out _), "a later safe route wins when the first candidate is unsafe");
    DirectionalMineSafety.Block = route=>false;
    NavMesh.Sample=(p,r)=>new(p.x,0,p.z);
}
{
    var stop = new BtrStopWatch();
    var native = new BotBewareBTR();
    var vehicle = new EFT.Vehicle.BTRVehicle { BtrState = EBtrState.StopPaid };
    EFT.Vehicle.BtrController.Instance = new() { BtrVehicle = vehicle };
    var before = Time.time;
    Check(native.ShallRunAway(), "unpatched game votes solely by radius");
    new ParkedBtrPatch().Enable();
    // Umov, Streets. The parked vehicle drifted about 20 cm during the two-minute stop.
    for (int i = 0; i <= 120; i++)
    {
        var btr = new Vector3(126.22f - i / 600f, -2.72f, 35.47f);
        Time.time = 1150 + i;
        vehicle.transform.position = btr;
        native._owner.Position = btr + Vector3.forward * 31;
        Check(native.ShallRunAway() == (i < 4), "Harmony applies the stop check to the native proximity vote");
        Check(stop.Parked(btr, 1150 + i, true, 31 * 31) == (i >= 4), "parked BTR releases distant traffic");
        Check(stop.Parked(btr, 1150 + i, true, 6 * 6) == (i >= 10), "close bots have time to clear the vehicle");
    }
    for (int pass = 0; pass < 3; pass++)
    {
        native._owner.Position = vehicle.transform.position + Vector3.forward * 43;
        for (int j = 0; j < 9; j++)
        {
            Time.time += 1;
            ParkedBtrPatch.ObserveVehicle();
        }
        native._owner.Position = vehicle.transform.position + Vector3.forward * 39;
        Check(!native.ShallRunAway(), "crossing the radius does not reset a stationary BTR");
    }
    native._owner.Memory.IsUnderFire = true;
    Check(native.ShallRunAway(), "do not suppress an under-fire reaction");
    native._owner.Memory.IsUnderFire = false;
    native._owner.Brain = null;
    Check(native.ShallRunAway(), "unmanaged bot retains the original result");
    native._owner.Brain = new();
    vehicle.BtrState = EBtrState.Running;
    Check(native.ShallRunAway(), "protection returns before actual displacement");
    native._owner.Position += Vector3.forward * 30;
    Check(!native.ShallRunAway(), "outside the radius the patch never creates a danger");
    EFT.Vehicle.BtrController.Instance = null;
    Check(!native.ShallRunAway(), "vehicle teardown");
    Time.time = before;
    var departure = new Vector3(126.02f, -2.72f, 35.47f);
    Check(!stop.Parked(departure, 1270.1f, false, 900), "departure immediately re-arms protection");
    for (int i = 1; i < 25; i++)
        Check(!stop.Parked(departure + Vector3.forward * i, 1271 + i, false, 900), "moving vehicle remains dangerous");
    for (int i = 0; i <= 10; i++)
        Check(stop.Parked(departure, 1300 + i, false, 900) == (i >= 8), "stuck running vehicle also releases");
    Check(!stop.Parked(departure, 1400, false, 900), "no stale samples after a gap");
    Check(!stop.Parked(departure, 0, true, 900), "a new raid starts guarded");
}
{
    float previous = Time.time;
    Time.time = 721;
    var warnings = new AvoidPoints();
    var sill = new Vector3(103.77f, .61f, -15.03f);
    var route = new[] { new Vector3(104f,.61f,-15.16f), new Vector3(101.73f,-.09f,-13.56f) };
    warnings.AddHint(sill);
    Check(warnings.Touches(route, out _), "Umov: try a detour around a refused sill first");
    Time.time = 730;
    warnings.AddHint(new Vector3(103.77f,.62f,-15.02f));
    Time.time = 732;
    Check(!warnings.Active && !warnings.Touches(route, out _), "blocked extraction cannot renew a provisional step");
    warnings.AddHint(sill);
    var away = new[] { sill, sill + new Vector3(.9f,.6f,0) };
    Check(!warnings.Touches(away, out _), "allow a route leaving the warning along a rising step");
    warnings.Add(sill);
    for (int i = 0; i < 16; i++) warnings.AddHint(new Vector3(i*3,0,0));
    Time.time = 900;
    warnings.AddHint(sill);
    Check(warnings.Touches(away, out _), "a fall upgrades the hint for 180s and cannot be displaced by hints");
    Time.time = 913;
    Check(!warnings.Active, "a hint cannot renew a real fall either");
    Time.time = previous;
}
StairArrivalTests.Run(Check);
ReturnTests.Run(Check);
IdleTests.Run(Check, args.Contains("--baseline-idle"));
Raid150Tests.Run(Check);
Raid154Tests.Run(Check);
Raid156Tests.Run(Check);
CustomsNavigationTests.Run(Check);
WoodsPatrolTests.Run(Check);
Console.WriteLine($"Movement recovery: {checks} checks passed; {probes} failed probes over ten simulated minutes.");
