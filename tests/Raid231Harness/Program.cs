using EFT.Interactive;
using Orbit;
using Orbit.Entities;
using Orbit.Navigation;
using Orbit.Systems;
using UnityEngine;
using UnityEngine.AI;
var checks=0;
void Check(bool ok,string message){checks++;if(!ok)throw new Exception(message);}
var exit=new ExfiltrationPoint();var a=new Agent();var b=new Agent();
Activation.ActivateExfilForBot(exit,a);exit.Despawn(a.Bot.GetPlayer.ExitKey);
Check(exit.Status==EExfiltrationStatus.RegularMode,"first ordinary exit leaves trigger open");
Activation.ActivateExfilForBot(exit,b);exit.Despawn(b.Bot.GetPlayer.ExitKey);
Check(exit.Status==EExfiltrationStatus.RegularMode&&exit.Queue.Count==0,"second ordinary extraction does not close trigger");
exit.Settings.ExfiltrationType=EExfiltrationType.SharedTimer;exit.Status=EExfiltrationStatus.UncompleteRequirements;
Activation.ActivateExfilForBot(exit,a);
Check(exit.Queue.Contains(a.Bot.GetPlayer.ExitKey)&&exit.Status==EExfiltrationStatus.Countdown,"car payment and countdown preserved");
Activation.DepartCar(exit);
Check(exit.Status==EExfiltrationStatus.NotPresent,"actual car departure closes the exit");
Activation.ActivateExfilForBot(exit,b);
Check(exit.Status==EExfiltrationStatus.NotPresent,"another bot cannot reopen departed car");
exit=new(){Conditional=true};Activation.ActivateExfilForBot(exit,a);Check(exit.Queue.Count==0,"conditional extraction retains own access logic");
exit=new(){NoBackpack=true};Activation.ActivateExfilForBot(exit,a);Check(exit.Queue.Count==0,"no-backpack logic not bypassed");
foreach(var kind in new[]{EExfiltrationType.Individual,EExfiltrationType.Manual})
{
    var gated=new ExfiltrationPoint{Requirements=[new object()]};gated.Settings.ExfiltrationType=kind;
    Activation.ActivateExfilForBot(gated,a);gated.Despawn(a.Bot.GetPlayer.ExitKey);
    Activation.ActivateExfilForBot(gated,b);gated.Despawn(b.Bot.GetPlayer.ExitKey);
    Check(gated.Status==EExfiltrationStatus.RegularMode&&gated.Queue.Count==0,"non-car with requirements remains reusable: "+kind);
    gated.Status=EExfiltrationStatus.UncompleteRequirements;Activation.ActivateExfilForBot(gated,a);
    Check(gated.Status==EExfiltrationStatus.UncompleteRequirements&&gated.Queue.Count==0,"non-car conditions never forced or queued: "+kind);
    if(kind==EExfiltrationType.Manual)Check(a.Objective.Status==ObjectiveStatus.Failed,"unsupported manual condition still fails the approach");
}
NavMesh.Sampler=(p,r)=>new Vector3(12,0,0);NavMesh.Queries=0;
Check(ExfilNavigation.TryApproachPoint(exit,out var point)&&point.x==12,"mesh outside volume supplies approach");
Check(NavMesh.Queries==25,"approach probe count bounded at loading");
NavMesh.Sampler=(p,r)=>new Vector3(0,8,0);Check(!ExfilNavigation.TryApproachPoint(exit,out _),"roof rejected");
NavMesh.Sampler=(p,r)=>new Vector3(100,0,0);Check(!ExfilNavigation.TryApproachPoint(exit,out _),"distant mesh rejected");
NavMesh.Sampler=(p,r)=>new Vector3(12,0,0);DangerZones.Dangerous=true;Check(!ExfilNavigation.TryApproachPoint(exit,out _),"minefield rejected");DangerZones.Dangerous=false;
exit.Collider=null;var before=NavMesh.Queries;Check(!ExfilNavigation.TryApproachPoint(exit,out _)&&before==NavMesh.Queries,"missing collider does no probe");
// Every path costs `legs` queries (a chained long route); dispatch runs one query per queue step.
var frames=0;WaypointSystem wp;Squad squad;
foreach(var legs in new[]{1,4})
{
wp=new WaypointSystem{Legs=legs};squad=new Squad();
for(int x=0,id=1;x<3;x++)for(int y=0;y<3;y++)for(int n=0;n<12;n++)wp.Add(id++,new(x,y));
frames=0;
do {
 Time.frameCount++;Time.time+=.02f;var previous=wp.Queries;
 var result=wp.RequestForInvestigation(squad,new(1,0,1));
 // Other callers pump in the same frame, sharing the original budget.
 wp.PumpFrameSearches();wp.PumpFrameSearches();
 Check(wp.Queries-previous<=4,$"at most four path queries per frame, including repeated pumps (legs={legs})");
 Check(result==null,"unreachable investigation has no false result");
 if(++frames>800)throw new Exception("investigation did not finish");
} while(wp.DispatchPending(squad));
Check(wp.Queries==108*legs&&frames>27*legs-1,$"all 108 paths spread across frames (legs={legs})");
}
wp=new(){Reachable=true};wp.Add(1,new(1,1));squad=new();
Time.frameCount++;wp.RequestForInvestigation(squad,new(1,0,1));
wp.Claim(1);Waypoint picked=null;
for(int i=0;i<10;i++){Time.frameCount++;picked=wp.RequestForInvestigation(squad,new(1,0,1));if(!wp.DispatchPending(squad))break;}
Check(picked==null,"live claim prevents returning stale async result");

Waypoint Dispatch(WaypointSystem system, Squad group)
{
    for (var i = 0; i < 30; i++)
    {
        Time.frameCount++;
        Time.time += .02f;
        var target = system.RequestNear(group, group.Leader.Position, null);
        if (!system.DispatchPending(group)) return target;
    }
    throw new Exception("Stranded Scav dispatch did not finish");
}

foreach (bool dormant in new[] { false, true })
{
    var scav = new Squad { Leader = new Agent { IsActive = true, IsDormant = dormant } };
    var patrol = new Waypoint { Id = 900, Position = new(0, 0, 1) };
    var area = new WaypointSystem { StrandedScav = true, PatrolTarget = patrol, Reachable = true };
    area.Add(1, new(2, 2)); // Only a map-wide search could select this point.
    Check(Dispatch(area, scav) == patrol && area.PatrolRequests == 1 && area.Queries == 0,
        "A Scav restricted to its area may still patrol locally when nearby cells are empty");
    area.PatrolTarget = null;
    Check(Dispatch(area, scav) == null && area.Queries == 0,
        "A failed local patrol cannot grant a distant objective");
#if SPT5
    UnityEngine.Random.insideUnitCircle = new(1, 0);
    area.Add(2, new(1, 0));
    area.Reachable = false;
    area.PatrolTarget = patrol;
    Check(Dispatch(area, scav) == patrol && area.PatrolRequests == 3 && area.Queries == 1,
        "A rejected neighbour still allows recovery without a distant path query");
    area.ClearCache();
    area.Reachable = true;
    Check(Dispatch(area, scav)?.Id == 2 && area.PatrolRequests == 3,
        "A reachable neighbour takes priority over a private patrol");
    UnityEngine.Random.insideUnitCircle = default;
    var changedFloor = new WaypointSystem { StrandedScav = true, PatrolTarget = patrol, RecoveryFloorMatches = false };
    patrol.RecoveryPatrolFloor = "2nd-floor";
    Check(Dispatch(changedFloor, scav)==null, "A delayed recovery cannot start after crossing a floor boundary");
#endif
    area = new WaypointSystem { Reachable = true };
    area.Add(1, new(2, 2));
    Check(Dispatch(area, scav) == null && area.PatrolRequests == 0 && area.Queries == 0,
        "Normal local squads do not use recovery or search distant cells");
    area.LocalOnly = false;
    Check(Dispatch(area, scav)?.Id == 1, "Normal roaming squads still search distant cells");
}
// Interchange 2026-12-14: a local-only squad whose own and neighbouring cells hold nothing reachable looks
// outward once per pin cycle (the third consecutive failure), nearest ring first, instead of idling all raid.
Waypoint Near(WaypointSystem w,Squad s){Waypoint r=null;for(int i=0;i<40;i++){Time.frameCount++;r=w.RequestNear(s,new(0,0,0),null);if(!w.DispatchPending(s))break;}return r;}
foreach(var islanded in new[]{false,true})
{
    foreach(var failures in new[]{0,2,3,4})
    {
        wp=new(){Reachable=true,Islanded=islanded};wp.Add(7,new(2,2));squad=new(){ConsecutiveDispatchFailures=failures};
        Log.Messages.Clear();var far=Near(wp,squad);
        Check((far?.Id==7)==(failures==3),$"outward search only on the third failure (islanded={islanded}, failures={failures})");
        Check(Log.Messages.Any(m=>m.Contains("local area exhausted"))==(failures==3),"outward search is logged once");
    }
}
Console.WriteLine($"PASS {checks} raid231 extraction/navigation/dispatch checks; 108 paths took {frames} frames");
var observer=new EFT.BotOwner();var enemy=new EnemyInfo{Owner=observer,Person=new(){Position=new(0,0,1)}};observer.Memory.GoalEnemy=enemy;
var manager=new VisionManager();var sain=new VisionBot{BotOwner=observer};sain.EnemyController.Enemies["enemy"]=new VisionEnemy();manager.Bots["observer"]=sain;
Comfort.Common.Singleton<EFT.GameWorld>.Instance=new(){Manager=manager};
Log.Messages.Clear();Orbit.Helpers.PerformanceJournal.Events.Clear();Time.time=0;
AwakeVisionDiagnostics.Observe(observer);Time.time=10;AwakeVisionDiagnostics.Observe(observer);
Check(Log.Messages.Count==0,"diagnostic disabled without debug or perf");
Orbit.Helpers.PerformanceJournal.Enabled=true;Time.time=20;AwakeVisionDiagnostics.Observe(observer);
Time.time=24;AwakeVisionDiagnostics.Checked(enemy,"pass");AwakeVisionDiagnostics.Observe(observer);
Check(Log.Messages.Count==0,"no report before five seconds");
Time.time=25;AwakeVisionDiagnostics.Observe(observer);
Check(Log.Messages.Count==1&&Log.Messages[0].Contains("checkAgo=1.00 filter=pass"),"records native filter age");
Check(Log.Messages[0].Contains("sain=ready")&&Log.Messages[0].Contains("VisionAge=23.00 hit=LighthouseRework:wall"),"records existing SAIN ray age and collider without casting");
Check(Orbit.Helpers.PerformanceJournal.Events.Count==1,"perf-enabled capture works with debug off");
Time.time=30;AwakeVisionDiagnostics.Observe(observer);Check(Log.Messages.Count==1,"same observer throttled thirty seconds");
Time.time=55;AwakeVisionDiagnostics.Observe(observer);Check(Log.Messages.Count==2,"stale vision gets next bounded report");
enemy.IsVisible=true;Time.time=90;AwakeVisionDiagnostics.Observe(observer);Check(Log.Messages.Count==2,"visible enemy clears observation");
enemy.IsVisible=false;DormancySystem.Dormant.Add("enemy");AwakeVisionDiagnostics.Observe(observer);Time.time=100;AwakeVisionDiagnostics.Observe(observer);Check(Log.Messages.Count==2,"Ghost targets excluded");
DormancySystem.Dormant.Clear();Time.time=110;AwakeVisionDiagnostics.Observe(observer);AwakeVisionDiagnostics.Forget(observer);Time.time=116;AwakeVisionDiagnostics.Observe(observer);Check(Log.Messages.Count==2,"removed owner starts a fresh delay");
AwakeVisionDiagnostics.Clear();Time.time=120;AwakeVisionDiagnostics.Observe(observer);Time.time=125;AwakeVisionDiagnostics.Observe(observer);Check(Log.Messages.Count==3,"raid reset clears throttles and observations");
Check(!enemy.IsVisible&&!enemy.CanShoot,"diagnostics never force native visibility/shooting");
((VisionEnemy)sain.EnemyController.Enemies["enemy"]).Vision.EnemyParts.PartsArray=[new CompactPart()];
Time.time=155;AwakeVisionDiagnostics.Observe(observer);
Check(Log.Messages.Last().Contains("LineofSightAge=153.00")&&Log.Messages.Last().Contains("VisionAge=153.00"),"installed SAIN compact private array also exposes ray results");
Console.WriteLine($"PASS {checks} including bounded read-only awake vision diagnostics");

AwakeVisionDiagnostics.Clear();
var guard = new Agent { IsActive = true, Squad = new(), Objective = new() { Status = ObjectiveStatus.Finished } };
var camp = guard.Squad.Camp;
camp.Holding = true;
camp.Site.Kind = Orbit.Settings.CampSiteKind.Airdrop;
var contact = new EnemyInfo { Owner = guard.Bot, Person = new() { Position = new(0, 0, 20.2f) },
    IsVisible = true, HaveSeenPersonal = true, PersonalSeenTime = 200 };
guard.Bot.EnemiesController.EnemyInfos["enemy"] = contact;
sain.BotOwner = guard.Bot;
var tracked = (VisionEnemy)sain.EnemyController.Enemies["enemy"];
tracked.EnemyKnown = true;
sain.EnemyController.GoalEnemy = tracked;
var events = Orbit.Helpers.PerformanceJournal.Events;
events.Clear();
void Poll(float time)
{
    Time.time = time;
    AwakeVisionDiagnostics.PollAirdropGuards([guard]);
}
Orbit.Helpers.PerformanceJournal.Enabled = false;
Poll(202);
Check(events.Count == 0, "no data collected with diagnostics off");
Orbit.Helpers.PerformanceJournal.Enabled = true;
contact.PersonalSeenTime = 203;
Poll(203.5f);
Check(events.Count == 0, "allow a normal target handoff");
guard.Bot.Memory.GoalEnemy = contact;
Poll(204);
guard.Bot.Memory.GoalEnemy = null;
guard.IsDormant = true;
Poll(205);
guard.IsDormant = false;
DormancySystem.Dormant.Add("enemy");
Poll(206);
DormancySystem.Dormant.Clear();
camp.Site.Kind = Orbit.Settings.CampSiteKind.Extract;
Poll(207);
camp.Site.Kind = Orbit.Settings.CampSiteKind.Airdrop;
camp.Looter = guard;
Poll(208);
camp.Looter = null;
guard.IsActive = false;
Poll(209);
guard.IsActive = true;
Check(events.Count == 0, "exclude combat, sleeping agents, other camps and looters");
contact.IsVisible = false;
Poll(210);
Check(events.Count == 0, "an old lost contact expires");
contact.PersonalSeenTime = 209;
contact.Person.Position = new(0, 0, 61);
Poll(210.5f);
contact.Person.Position = new(0, 0, 20.2f);
contact.HaveSeenPersonal = false;
Poll(211);
Check(events.Count == 0, "exclude distant targets and contacts without personal sight");
contact.HaveSeenPersonal = true;
contact.PersonalSeenTime = 210.1f;
Poll(211.5f);
Check(events.Count == 1 && events[0].StartsWith("airdrop-vision") && events[0].Contains("nativeVisible=False")
    && events[0].Contains("nativeCanShoot=False") && events[0].Contains("sainGoal=True sainKnown=True")
    && events[0].Contains("sainVisible=False sainCanShoot=False") && events[0].Contains("VisionAge="),
    "short sighting without a native goal records actual native and SAIN status");
contact.IsVisible = contact.CanShoot = true;
contact.PersonalSeenTime = 212;
Poll(214);
Check(events.Count == 1, "throttle repeated sightings");
Poll(222);
Check(events.Count == 2 && events[1].Contains("nativeVisible=True") && events[1].Contains("nativeCanShoot=True"),
    "recheck sustained contacts during looting");
Check(guard.Bot.Memory.GoalEnemy == null && contact.IsVisible && contact.CanShoot && !tracked.Vision.IsVisible,
    "observing a mismatch cannot force detection or combat");
AwakeVisionDiagnostics.Forget(guard.Bot);
Poll(223);
Check(events.Count == 3, "forget clears airdrop throttle");
AwakeVisionDiagnostics.Clear();
Poll(223);
Check(events.Count == 4, "raid reset clears airdrop state");
Console.WriteLine($"PASS {checks} including unselected airdrop sightings");
