using System;
using System.Linq;
using Orbit;
using Orbit.Core;
using Orbit.Entities;
using Orbit.Navigation;
using Orbit.Systems;
using Orbit.Tasks;
using Orbit.Tasks.Actions;
using UnityEngine;
using UnityEngine.AI;
using EFT.Interactive;

var checks = 0;
void Check(bool pass,string message) { if(!pass)throw new Exception(message);checks++; }
foreach (var moving in new[] { false, true })
foreach (var shared in new[] { false, true })
{
    var stale = new Scenario(false, WaypointCategory.ContainerLoot, 1f);
    var agent = stale.Bot;
    var mate = new Agent();
    var squad = agent.Squad;
    var point = agent.Objective.Location;
    squad.Objective.Location = point;
    squad.Members.Add(agent);
    squad.Members.Add(mate);
    if (moving) stale.Run(1, false);
    agent.ValueSkippedPoiIds.Add(point.Id);
    if (shared) mate.ValueSkippedPoiIds.Add(point.Id);
    stale.Run(1, false);
    Check(agent.Objective.Location == null && !agent.Movement.HasPath
        && !stale.Waypoints.Claim && stale.Movement.Orders == (moving ? 1 : 0), "obsolete suitcase move retired");
    Check(squad.Objective.RepickRequested == shared && !squad.CompletedPoiIds.Contains(point.Id),
        "a personal exclusion preserves the other member's loot");
}
if(args.Contains("--airdrop"))
{
    AirdropArrivalTests.Run(Check);
    Console.WriteLine($"Airdrop arrival: {checks} checks passed (production sight and arrival with engine doubles).");
    return;
}
if(args.Contains("--corpse-escort"))
{
    foreach(var ghost in new[]{true,false})
    {
        var escort=new Scenario(ghost,WaypointCategory.Synthetic,1f);
        for(var leg=0;leg<6;leg++)
        {
            var pos=new Vector3(leg*12,0,0);
            var target=new Waypoint(4000+leg,WaypointCategory.Synthetic,"CorpseEscort",pos,1,new(),new(),null);
            escort.Bot.Squad.CorpseEscort.Target=target;
            escort.Bot.Objective.Location=target;escort.Bot.Objective.Status=ObjectiveStatus.None;
            escort.Bot.Guard.CoverPoint=new CoverPoint(pos,Vector3.up,CoverCategory.None,CoverLevel.Stay);
            escort.Run(80,true);
            Check(escort.Bot.Objective.Status==ObjectiveStatus.Finished,"escort reaches new guard point");
            Check(escort.Bot.TaskAssignment.Task is GuardAction,"guard owns arrived escort");
            Check(!escort.Bot.Squad.RecentlyVisitedPoiCooldowns.ContainsKey(target.Id),"escort waypoint never pollutes visit cooldowns");
        }
        Check(escort.Movement.Orders==12,"six stable legs cause exactly six goto and six guard orders");
    }
    Console.WriteLine($"Escort navigation: {checks} checks passed (real Goto, Guard and action manager).");return;
}
LootAccessTests.Run(Check);
WoodsBunkerTests.Run(Check);
var baseline = args.Contains("--baseline");
if(baseline)
{
    var before = new Scenario(true);
    before.Run(300,true);
    Check(before.Bot.Objective.Status != ObjectiveStatus.Finished,"baseline must reproduce unvalidated arrival");
    Check(before.Movement.Orders > 100,"baseline must reproduce repeated move/cover orders");
    Check(!before.Bot.Squad.CompletedPoiIds.Contains(1123),"baseline watchdog is repeatedly reset");
    Console.WriteLine($"Baseline reproduced: {before.Movement.Orders} orders in 60s, arrival unvalidated, no blacklist.");
    return;
}

foreach(var ghost in new[]{false,true})
foreach(var distance in new[]{0f,4.1f,6f})
{
    var fixedCase = new Scenario(ghost);
    fixedCase.Bot.Position=new(distance,0,0);
    fixedCase.Run(600,true);
    Check(fixedCase.Bot.Objective.Status==ObjectiveStatus.Finished,$"arrival validated ({ghost}, {distance})");
    Check(fixedCase.Bot.TaskAssignment.Task is GuardAction,$"guard holds completed point ({ghost}, {distance})");
    Check(fixedCase.Movement.Orders==2,$"only one objective order and one cover order ({ghost}, {distance})");
    Check(!fixedCase.Bot.Squad.CompletedPoiIds.Contains(1123),"valid arrival not blacklisted");
    Check(fixedCase.Bot.Objective.SplinterParent!=null,"splinter identity survives arrival");
}

foreach(var asleep in new[]{false,true})
{
    var camp = new Scenario(asleep);
    camp.Bot.Squad.Camp.Enabled=true;
    camp.Bot.Squad.Camp.Site.Kind=Orbit.Settings.CampSiteKind.Hotspot;
    camp.Bot.Squad.Camp.Site.Position=new(50,0,0);
    camp.Bot.Guard.CoverPoint=new CoverPoint(default,Vector3.up,CoverCategory.None,CoverLevel.Stay);
    LookSystem.Calls=0;
    camp.Bot.Position=new(16f,0,0);
    camp.Run(4,false);
    Check(camp.Bot.Movement.Pose==1f,"approaching hotspot stays upright");
    camp.Run(100,true);
    Check(camp.Bot.TaskAssignment.Task is GuardAction,"camp remains in Guard after arrival");
    Check(camp.Bot.Movement.Pose==0f && !camp.Bot.Movement.Sprint,"hotspot arrival crouches even at standing cover");
    Check(asleep ? LookSystem.Calls==0 : LookSystem.Calls>0 && LookSystem.LastDirection.x>0,"awake camp watches target; Ghost avoids gaze work");
    camp.Bot.IsDormant=false;
    camp.Run(10,true);
    Check(camp.Bot.Movement.Pose==0f,"desired crouch survives wake and watch");
    camp.Bot.Squad.Camp.Enabled=false;
    camp.Bot.Objective.Location=new Waypoint(801,WaypointCategory.Synthetic,"next",new(60f,0,0),4f,new(),new(),null);
    camp.Bot.Objective.Status=ObjectiveStatus.None;
    camp.Run(4,false);
    Check(camp.Bot.Movement.Pose==1f,"next objective travels upright");
}

foreach (var kind in new[]{Orbit.Settings.CampSiteKind.Extract,Orbit.Settings.CampSiteKind.Airdrop,Orbit.Settings.CampSiteKind.Hotspot})
{
    var guard = new Scenario(false);
    guard.Bot.Squad.Camp.Enabled = kind != Orbit.Settings.CampSiteKind.Hotspot;
    guard.Bot.Squad.Camp.Site.Kind=kind;
    guard.Bot.Guard.CoverPoint=new CoverPoint(default,Vector3.up,CoverCategory.None,CoverLevel.Stay);
    NavMesh.Sampler=(p,_)=>p;
    guard.Run(60,true);
    Check(guard.Bot.Movement.Pose==(guard.Bot.Squad.Camp.Enabled?0f:1f),"ambush crouches and unassigned guard retains standing-cover choice");
    NavMesh.Sampler=null;
}

var floor = new Scenario(true);
floor.Waypoints.FloorReached=false;
floor.Bot.Position=default;
floor.Run(10,false);
Check(floor.Bot.Objective.Status==ObjectiveStatus.Moving && floor.Bot.TaskAssignment.Task is GotoObjectiveAction,"same XZ wrong floor cannot hand over to guard");
floor.Waypoints.FloorReached=true;
floor.Run(2,false);
Check(floor.Bot.Objective.Status==ObjectiveStatus.Finished,"arrival completes once requested floor is reached");

var wall = new Scenario(false,WaypointCategory.Quest,1f);
wall.Bot.Position=new(0.5f,0,0);
Physics.Blocked=true;
wall.Run(80,false);
Check(wall.Bot.Objective.Status==ObjectiveStatus.Moving && wall.Bot.TaskAssignment.Task is GotoObjectiveAction,"blocked line of sight cannot give guard an unvalidated quest");
wall.Run(35,false);
Check(wall.Bot.Squad.CompletedPoiIds.Contains(1123),"blocked quest still reaches existing LoS timeout");

var ghostWall = new Scenario(true,WaypointCategory.Quest,1f);
ghostWall.Bot.Position=new(0.5f,0,0);
Physics.Blocked=true;
ghostWall.Run(2,false);
Check(ghostWall.Bot.Objective.Status==ObjectiveStatus.Moving,"dormant quest still requires physical arrival clearance");
Physics.Blocked=false;
ghostWall.Run(2,false);
Check(ghostWall.Bot.Objective.Status==ObjectiveStatus.Finished,"dormant quest arrives after path clearance");

var loot = new Scenario(false,WaypointCategory.LooseLoot,1f,new LootItem());
loot.Bot.Position=new(1.5f,0,0);
loot.Bot.Objective.Status=ObjectiveStatus.Moving;
loot.Bot.Movement.Status=MovementStatus.Stopped;
loot.Run(1,false);
Check(loot.Bot.Objective.Status==ObjectiveStatus.Looting,"nav-snap arrival still hands off to loot");
loot.Goto.UpdateScore(0);loot.Guard.UpdateScore(1);
Check(loot.Bot.TaskScores[0]==0 && loot.Bot.TaskScores[1]==0,"navigation and guard release a loot session");

var exit = new ExfiltrationPoint();
exit.gameObject.Components[typeof(Collider)]=new Collider { bounds = new Bounds { Inside=false } };
var exfil = new Scenario(false,WaypointCategory.Exfil,225f,exit);
exfil.Run(180,false);
Check(exfil.Bot.Objective.Status==ObjectiveStatus.Extracting,"outside-trigger exfil timer continues without guard interception");

var internalSwitch = new Scenario(true);
internalSwitch.Bot.Position=new(20,0,0);
internalSwitch.Run(100,false);
internalSwitch.Hold.Enabled=true;
internalSwitch.Run(100,false);
internalSwitch.Hold.Enabled=false;
internalSwitch.Run(115,false);
Check(internalSwitch.Bot.Squad.CompletedPoiIds.Contains(1123),"internal action handover cannot reset the same objective's 30s watchdog");

var sain = new Scenario(false);
sain.Bot.Position=new(20,0,0);
sain.Run(90,false);
sain.Bot.IsActive=false;
sain.Run(600,false);
sain.Bot.IsActive=true;
sain.Run(220,false);
Check(!sain.Bot.Squad.CompletedPoiIds.Contains(1123),"time controlled by SAIN does not count toward ORBIT stall");
sain.Run(100,false);
Check(sain.Bot.Squad.CompletedPoiIds.Contains(1123),"watchdog resumes normally after SAIN returns control");

var viaOther = new Scenario(false);
viaOther.Bot.Position=new(20,0,0);
viaOther.Run(50,false);
viaOther.Hold.Enabled=true;
viaOther.Run(10,false);
viaOther.Bot.IsActive=false;
viaOther.Run(600,false);
viaOther.Hold.Enabled=false;viaOther.Bot.IsActive=true;
viaOther.Run(100,false);
Check(!viaOther.Bot.Squad.CompletedPoiIds.Contains(1123),"SAIN clears watchdog even when Goto was already displaced internally");

var changed = new Scenario(true);
changed.Bot.Position=new(20,0,0);
changed.Run(200,false);
changed.Bot.Objective.Location=new Waypoint(2000,WaypointCategory.Synthetic,"other",default,25,new(),new(),null);
changed.Bot.Objective.Status=ObjectiveStatus.None;
changed.Run(200,false);
Check(changed.Bot.Squad.CompletedPoiIds.Count==0,"a different target gets its own stall window");
changed.Run(115,false);
Check(changed.Bot.Squad.CompletedPoiIds.Contains(2000) && !changed.Bot.Squad.CompletedPoiIds.Contains(1123),"only current stalled target is blacklisted");

var recycled = new Scenario(true);
recycled.Bot.Position=new(20,0,0);
recycled.Run(200,false);
recycled.Hold.Enabled=true;recycled.Run(1,false);
recycled.Data.Entities.Values.Remove(recycled.Bot);
recycled.Manager.RemoveEntity(recycled.Bot);
var replacement = new Agent { Position=new(20,0,0), IsDormant=true };
replacement.Objective.Location=recycled.Bot.Objective.Location;
recycled.Data.Entities.Values.Add(replacement);
recycled.Hold.Enabled=false;
recycled.Run(150,false);
Check(!replacement.Squad.CompletedPoiIds.Contains(1123),"recycled agent ID does not inherit the previous bot's watchdog");

var mine = new Minefield();
var mineBox = new BoxCollider { size = new(10,20,30), center = new(1,2,3), transform = new Transform { lossyScale=new(2,3,4) } };
mine.gameObject.Components[typeof(BoxCollider)]=mineBox;
var sniper = new SniperFiringZone();
sniper.gameObject.Components[typeof(BoxCollider)]=new BoxCollider { size = new(10,10,10), enabled=false };
UnityEngine.Object.Found[typeof(Minefield)]=new[]{mine};
UnityEngine.Object.Found[typeof(SniperFiringZone)]=new[]{sniper};
DangerZoneCarver.AddNavmeshCutter();
var cut = mine.gameObject.GetComponent<NavMeshObstacle>();
var actual = Vector3.Scale(cut.size,mineBox.transform.lossyScale)-Vector3.Scale(mineBox.size,mineBox.transform.lossyScale);
Check(Math.Abs(actual.x-1)<0.001 && Math.Abs(actual.y-1)<0.001 && Math.Abs(actual.z-1)<0.001,"carver adds 1m world size on all axes under nonuniform scale");
Check(cut.carving && cut.enabled && cut.center.Equals(mineBox.center),"mine carver retains collider center and activation");
Check(!sniper.gameObject.GetComponent<NavMeshObstacle>().enabled,"disabled danger zone remains disabled");
var repeated=new Scenario(true);
var fail=typeof(GotoObjectiveAction).GetMethod("TrackArrivalFailure",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);
var prokill=new Waypoint(2369,WaypointCategory.LooseLoot,"Prokill",new(1,0,0),1,new(),new(),null);
var glock=new Waypoint(2414,WaypointCategory.LooseLoot,"Glock",new(1.3f,0,0),1,new(),new(),null);
for(int i=0;i<3;i++) {Time.time=i*2;fail.Invoke(repeated.Goto,new object[]{repeated.Bot,prokill});Time.time++;fail.Invoke(repeated.Goto,new object[]{repeated.Bot,glock});}
Check(repeated.Bot.Squad.CompletedPoiIds.Contains(2369) && repeated.Bot.Squad.CompletedPoiIds.Contains(2414),"actual action blacklists both alternating unreachable POIs");
foreach(var reason in new[]{"floor","line-of-sight","distance"})
{
 var miss=new Scenario(false,WaypointCategory.LooseLoot,1,new LootItem());
 miss.Bot.Position=reason=="distance"?new(10,0,0):new(1.2f,0,0);
 miss.Bot.Objective.Status=ObjectiveStatus.Moving;miss.Bot.Movement.Status=MovementStatus.Stopped;
 miss.Bot.Objective.DispatchTime=0;Time.time=10;Physics.Blocked=reason=="line-of-sight";miss.Waypoints.FloorReached=reason!="floor";
 Physics.FirstHit = Physics.Blocked ? new Collider { name = "wall" } : null;
 miss.Goto.Activate(miss.Bot);miss.Goto.Update();
 Check(Log.Messages.Any(m=>m.Contains("reason="+reason+" ")),"actual arrival action logs precise refusal: "+reason);
}
Physics.Blocked=false;
Console.WriteLine($"Navigation: {checks} checks passed (real action manager, Goto, Guard and carver with engine doubles).");

sealed class Scenario
{
    public readonly Agent Bot = new();
    public readonly MovementSystem Movement = new();
    public readonly WaypointSystem Waypoints = new();
    public readonly HoldAction Hold = new();
    public readonly AgentData Data = new();
    public readonly GotoObjectiveAction Goto;
    public readonly GuardAction Guard;
    public readonly ActionManager Manager;
    public Scenario(bool ghost,WaypointCategory category=WaypointCategory.Synthetic,float radiusSqr=25f,MonoBehaviour target=null)
    {
        Time.time=0;Physics.Blocked=false;Log.Messages.Clear();
        Bot.IsDormant=ghost;Bot.Position=new(4.1f,0,0);
        Bot.Objective.Location=new Waypoint(1123,category,"Synthetic_1123",default,radiusSqr,new(),new(),target);
        Bot.Objective.SplinterParent=new Waypoint(741,WaypointCategory.LooseLoot,"parent",new(20,0,0),1,new(),new(),null);
        Bot.Guard.CoverPoint=new CoverPoint(new(8,0,0),Vector3.up,CoverCategory.None,CoverLevel.Stay);
        var data=Data;data.Entities.Values.Add(Bot);Hold.Data=data;
        Goto=new(data,Movement,Waypoints,0.15f);Guard=new(data,Movement,0.1f);
        Manager=new(data,new Task<Agent>[]{Goto,Guard,Hold});
    }
    public void Run(int steps,bool move)
    {
        for(int i=0;i<steps;i++)
        {
            Time.time+=move ? 0.2f : 0.1f;Manager.Update();
            if(move && Bot.IsActive)Movement.Step(Bot,0.8f);
        }
    }
}
sealed class HoldAction() : Task<Agent>(0)
{
    public bool Enabled;public AgentData Data;
    public override void UpdateScore(int ordinal) { foreach(var a in Data.Entities.Values)a.TaskScores[ordinal]=Enabled?0.95f:0; }
    public override void Update() { }
}
