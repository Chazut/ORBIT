using Orbit.Entities;
using Orbit.Helpers;
using Orbit.Navigation;
using Orbit.Sain;
using Orbit.Settings;
using Orbit.Systems;
using UnityEngine;
using UnityEngine.AI;

var checks = 0;
void Check(bool ok, string message) { if (!ok) throw new Exception(message); checks++; }
var waiting=ServerConfig.Decode("{\"cautious\":{\"squad_loot_wait\":{\"cover_chance\":0.23,\"stay_behind_chance\":0.81}}}");
Check(waiting.Cautious.SquadLootWait.CoverChance==.23f && waiting.Cautious.SquadLootWait.StayBehindChance==.81f,"client receives waiting probabilities");
Check(ServerConfig.Decode("{}").Cautious.SquadLootWait.CoverChance==.9f,"client legacy defaults preserve cautious style");
NavJob Job(string archetype = "Cautious", int squad = 1, Vector3? origin = null)
    => new(origin ?? new Vector3(0, 0, 0), new(120, 0, 0))
    {
        Status = NavMeshPathStatus.PathComplete,
        Travel = new() { Style = TravelStyle.For(archetype), Archetype = archetype, SquadId = squad,
            Current = () => true, LeaderRoute = true }
    };
void Run(TravelRoutePlanner planner, World world, params NavJob[] jobs)
{
    for (var frame = 0; planner.PendingCount > 0 && frame < 1000; frame++)
    {
        var before = world.Paths;
        planner.Update(frame / 120f, 1000);
        Check(world.Paths - before <= 1, "At most one extra path query per frame across all squads");
    }
    Check(planner.PendingCount == 0 && jobs.All(j => j.Path != null), "All requests terminate");
}
foreach (var name in Enum.GetNames<PersonalityArchetype>())
{
    var style = TravelStyle.For(name); style.Validate();
    Check(style.MaxDetourRatio >= 1 && style.Enabled, name + " enabled with finite bounds");
    Check(style.Copy() != style, name + " request owns a config snapshot");
}
var decoded=ServerConfig.Decode("{\"cautious\":{\"travel\":{\"cover_preference\":0.7,\"max_detour_ratio\":1.9,\"pause_chance\":0.6,\"pause_duration_min\":2.1,\"pause_duration_max\":4.8,\"pause_interval\":17,\"exposed_sprint_chance\":0.4,\"enabled\":false}}}");
Check(decoded.Cautious.Travel.CoverPreference==.7f && decoded.Cautious.Travel.MaxDetourRatio==1.9f,
    "Production client deserializes route snake-case fields");
Check(decoded.Cautious.Travel.PauseChance==.6f && decoded.Cautious.Travel.PauseDurationMin==2.1f
    && decoded.Cautious.Travel.PauseDurationMax==4.8f && decoded.Cautious.Travel.PauseInterval==17,
    "Production client deserializes observation snake-case fields");
Check(decoded.Cautious.Travel.ExposedSprintChance==.4f && !decoded.Cautious.Travel.Enabled,
    "Production client deserializes sprint and enable toggle");
Check(ServerConfig.Decode("{}").Timmy.Travel.PauseChance==TravelStyle.For("Timmy").PauseChance
    && ServerConfig.Decode("{}").VeryAggressive.Travel.CoverPreference==0,"Client defaults match server archetype defaults");
Check(TravelStyle.For("Cautious").CoverPreference > TravelStyle.For("Timmy").CoverPreference,
    "Cautious prioritizes cover most");
Check(TravelStyle.For("Timmy").PauseChance > TravelStyle.For("Average").PauseChance, "Timmy observes more");
Check(TravelStyle.For("VeryAggressive").PauseChance == 0 && TravelStyle.For("VeryAggressive").MaxDetourRatio == 1,
    "VeryAggressive does not add detours or pauses");

var world = new World(); var planner = new TravelRoutePlanner(world); var cautious = Job();
planner.Submit(cautious, [cautious.Origin,cautious.Target], 0); Run(planner, world, cautious);
Check(cautious.Travel.Detours > 0, "Cautious takes useful cover detour");
Check(cautious.Travel.Result.ExposedDistance < cautious.Travel.BaselineExposure, "Whole polyline exposure improves");
Check(cautious.Travel.Result.Length <= 120 * 1.6f, "Chained detours obey original total cap");
Check(cautious.Path[0] == cautious.Origin && cautious.Path[^1] == cautious.Target, "Detours retain both endpoints");
var follower = Job(origin:new Vector3(2,0,0)); follower.Travel.LeaderRoute=false;
var probes = world.Probes;
planner.Submit(follower,[follower.Origin,follower.Target],0); Run(planner,world,follower);
Check(follower.Travel.CacheHit && world.Probes == probes, "Follower reuses validated leader route");
Check(follower.Path[0] == follower.Origin && follower.Path[^1] == follower.Target, "Follower connector preserves own origin");
world.Connection=false;
var blocked = Job(origin:new Vector3(2,0,0));planner.Submit(blocked,[blocked.Origin,blocked.Target],0);Run(planner,world,blocked);
Check(!blocked.Travel.CacheHit, "Wall blocks cached route connector");

world = new World(); planner = new(world);var fast=Job("VeryAggressive");
planner.Submit(fast,[fast.Origin,fast.Target],0);Run(planner,world,fast);
Check(world.Paths == 0 && fast.Travel.Result.Length == 120 && fast.Travel.Result.ExposedDistance > 100,
    "Direct style still evaluates exposed segments for sprint");
world = new World { Unreachable=true }; planner=new(world);var invalid=Job();
planner.Submit(invalid,[invalid.Origin,invalid.Target],0);Run(planner,world,invalid);
Check(invalid.Travel.Detours == 0 && invalid.Path.Length == 2, "Unreachable cover preserves ordinary path");
world = new World { ExtraLong=true }; planner=new(world);var longRoute=Job();
planner.Submit(longRoute,[longRoute.Origin,longRoute.Target],0);Run(planner,world,longRoute);
Check(longRoute.Travel.Detours == 0, "Excessive detours rejected even with sheltered destination");
world = new World { EndpointShelter=true }; planner=new(world);var endpoints=Job("VeryAggressive");
planner.Submit(endpoints,[endpoints.Origin,endpoints.Target],0);Run(planner,world,endpoints);
Check(endpoints.Travel.Result.ExposedDistance > 100, "Sheltered endpoints do not conceal exposed middle");

world = new World();planner=new(world);var deadline=Job();
planner.Submit(deadline,[deadline.Origin,deadline.Target],0);planner.Update(1.01f,1000);
Check(deadline.Path.Length == 2 && world.Probes == 0, "Deadline returns ordinary path without deferred work");
var cancelled=Job();cancelled.Travel.Current=()=>false;
planner.Submit(cancelled,[cancelled.Origin,cancelled.Target],2);planner.Update(2,1000);
Check(cancelled.Travel.Result == null && world.Probes == 0, "Combat or superseded request cancels expensive work");
world=new World { Throws=true };planner=new(world);var failure=Job();
planner.Submit(failure,[failure.Origin,failure.Target],0);Run(planner,world,failure);
Check(failure.Path.Length == 2 && failure.Travel.Error == "InvalidOperationException", "Native query exception degrades to initial path");
world=new World();planner=new(world);
var many=Enumerable.Range(0,25).Select(i=>Job(squad:i)).ToArray();
foreach(var job in many) planner.Submit(job,[job.Origin,job.Target],0);
Check(many[^1].Path != null && planner.PendingCount == 24, "Queue bounded with immediate overflow fallback");
Run(planner,world,many);

var movement = new MovementSystem(); var leader=new Agent { IsLeader=true,Id=1 };
var squadState=new Squad { Leader=leader };leader.Squad=squadState;
foreach(var name in Enum.GetValues<PersonalityArchetype>())
{
    squadState.Personality.Archetype=name;
    var request=movement.Request(leader,new(120,0,0));
    Check(request != null && request.Archetype == name.ToString(),name+" wired to squad style");
}
leader.BotCategory="PlayerScav"; Check(movement.Request(leader,new(120,0,0))==null,"PlayerScavs excluded");leader.BotCategory="PMC";
ServerConfig.Personalities.Enabled=false;Check(movement.Request(leader,new(120,0,0))==null,"Global personalities off respected");ServerConfig.Personalities.Enabled=true;
leader.SoloExtractIsEmergency=true;Check(movement.Request(leader,new(120,0,0))==null,"Emergency has no travel detour");leader.SoloExtractIsEmergency=false;
squadState.Personality.Archetype=PersonalityArchetype.Timmy;
var motion=movement.Request(leader,new(120,0,0));
motion.Result=new TravelRoute { Corners=[new(0,0,0),new(120,0,0)],Samples=[new(20,0,0)],Exposure=[1] };
leader.Movement.Travel=new(){Request=motion,ExposedSprint=true};leader.Position=new(20,0,0);
Time.time=0;Check(MovementSystem.Sprint(leader,false),"Exposed sprint may override ordinary walking");
leader.Position=new(198,0,0);Check(!MovementSystem.Sprint(leader,false),"Final approach remains walking");leader.Position=new(20,0,0);
Check(!movement.Pause(leader),"No observation immediately at dispatch");
Time.time=30;Time.frameCount++;leader.Position=new(40,0,0);
Check(movement.Pause(leader) && MovementSystem.IsTravelPaused(leader),"Leader pauses after progress and interval at cover");
Check(leader.Look.Target != null && !leader.Player.Sprint && leader.Bot.Mover.Speed==0,"Awake observation stops movement and scans");
Time.time=30.5f;leader.IsDormant=true;Check(movement.Pause(leader),"Ghost holds same squad observation timer");
Time.time=40;Check(!movement.Pause(leader) && leader.Look.Target==null,"Pause ends and releases owned look");

void ForceHold() { squadState.TravelHold.Until=Time.time+2;squadState.TravelHold.LeaderId=leader.Id;squadState.TravelHold.Revision=leader.Movement.PathRevision; squadState.TravelHold.Position=leader.Position; }
ForceHold();squadState.Size=3;Check(!movement.Pause(leader) && squadState.TravelHold.Until==0 && leader.Look.Target==null,
    "Multi-member squads watch while moving instead of sharing observation stops");squadState.Size=1;
ForceHold();squadState.ExtractRequested=true;Check(!movement.Pause(leader),"Extraction cancels hold");squadState.ExtractRequested=false;
ForceHold();squadState.Rush=new();Check(!movement.Pause(leader),"Active rush excludes observations");squadState.Rush=null;
ForceHold();leader.IsActive=false;Check(!movement.Pause(leader),"SAIN ownership cancels hold");leader.IsActive=true;
ForceHold();leader.Movement.PathRevision++;Check(!movement.Pause(leader),"Repath cancels old shared hold");
ForceHold();leader.Objective.Location.Category=WaypointCategory.Exfil;Check(!movement.Pause(leader),"Final exfil navigation excludes observations");
leader.Objective.Location.Category=WaypointCategory.Synthetic;
Time.time=100;Time.frameCount++;leader.Position=new(70,0,0);movement.Exposure(1);
Check(!movement.Pause(leader),"No observation stops in open ground");
var waypoints=new WaypointSystem();var geometry=new TravelRouteWorld(waypoints);
Time.time=0;Physics.Covered=false;
Check(geometry.Exposure(new(0,0,0))==1,"No hard geometry means fully exposed");
var rays=Physics.Calls;geometry.Exposure(new(.3f,0,.3f));
Check(Physics.Calls==rays && geometry.CacheHits==1,"Nearby route samples share cached geometry");
Physics.Covered=true;Check(geometry.Exposure(new(0,4,0))<.4f,"Different floors have independent exposure cells");
Time.time=31;Check(geometry.Exposure(new(0,0,0))<.4f,"Cached exposure expires for changed geometry");
var voxel=new Voxel { Points=[
    new(){Position=new(4,0,0),CoverType=CoverType.Foliage},
    new(){Position=new(6,0,0),CoverType=CoverType.Wall},
    new(){Position=new(3,5,0),CoverType=CoverType.Wall} ] };
waypoints._botsController.CoversData.Voxels.Add(voxel);
var candidates=new List<Vector3>();geometry.Covers(new(0,0,0),candidates);
Check(candidates.Count==1 && candidates[0]==new Vector3(6,0,0),"Hard cover preferred to nearer foliage; other floor rejected");
NavMesh.Offset=4;geometry.Covers(new(0,0,0),candidates);
Check(candidates.Count==0,"NavMesh snap onto another floor rejected");NavMesh.Offset=0;
voxel.Points=Enumerable.Range(0,500).Select(i=>new Point { Position=new(4,0,0),CoverType=CoverType.Wall }).ToList();
var raw=new List<CoverPoint>();waypoints.CollectTravelCover(new(0,0,0),raw);
Check(raw.Count==32,"Native cover candidate list is bounded");
NavMesh.Blocked=true;Check(!geometry.Connects(new(0,0,0),new(5,0,0)),"Navigation obstruction rejects shared connector");NavMesh.Blocked=false;
var executor=new NavJobExecutor { TravelPlanner=new TravelRoutePlanner(new World()) };
var normal=executor.Submit(new(0,0,0),new(10,0,0));var styled=Job();executor.Submit(styled);
Time.time=0;executor.Update();Check(normal.IsReady,"Unstyled navigation remains immediate after ordinary job executes");
for(var i=0;!styled.IsReady && i<150;i++){Time.time=i/120f;executor.Update();}
Check(styled.IsReady && styled.Travel.Result!=null,"Real executor publishes refined route only when complete");
Console.WriteLine($"{checks} travel checks passed (production planner, geometry adapter and movement policy; simulated engine)");

sealed class World : ITravelWorld
{
    public int Paths,Probes; public bool Connection=true,Unreachable,ExtraLong,EndpointShelter,Throws;
    public float Exposure(Vector3 p)
    {
        Probes++;if(Throws)throw new InvalidOperationException();
        return EndpointShelter ? p.x<4 || p.x>116 ? 0:1 : p.z>=5 ? 0:1;
    }
    public void Covers(Vector3 p,List<Vector3> result){result.Clear();if(!EndpointShelter)result.Add(new(p.x,0,8));}
    public Vector3[] Path(Vector3 a,Vector3 b)
    { Paths++;return Unreachable ? null : ExtraLong ? [a,new(500,0,500),b] : [a,new(a.x,0,b.z),b]; }
    public bool Connects(Vector3 a,Vector3 b)=>Connection;
}
