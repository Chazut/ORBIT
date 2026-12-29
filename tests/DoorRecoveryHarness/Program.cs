using Comfort.Common;
using EFT;
using EFT.Interactive;
using Orbit;
using Orbit.Core;
using Orbit.Entities;
using Orbit.Patches;
using Orbit.Systems;
using UnityEngine;

var checks=0;
void Check(bool ok,string name){checks++;if(!ok)throw new Exception(name);}
Door MakeDoor(EDoorState state,Vector3 p=default){var d=new Door{DoorState=state};d.transform.position=p;d.Collider.bounds=new(){center=p+Vector3.up,extents=new(.5f,1f,.1f)};return d;}
DoorSystem Scene(params Door[] doors){UnityEngine.Object.Scene=doors;var s=new DoorSystem();Singleton<OrbitManager>.Instance=new(){DoorSystem=s};return s;}
void Pair(Player p,Door d,bool ignored,string context){Check(Physics.GetIgnoreCollision(p.CharacterController.Collider,d.Collider)==ignored,context+" body");Check(Physics.GetIgnoreCollision(p.POM.Collider,d.Collider)==ignored,context+" POM");Check(PhysicsExtensions.GetIgnoreCollision(p.CharacterController.Collider,d.Collider)==ignored,context+" native cache");}
void Register(DoorSystem s,Player p)=>s.RegisterBot(p.CharacterController.Collider,p.POM.Collider);

// On SPT 5 the shootable doors at Customs have an extra, stationary copy of their shut leaf.
foreach (var (id, model, centre) in new[] {
    ("door_custom_Pump_Station_00001", "Outside_Door_Metal_17_R_210-100", new Vector3(604.71f, 2.26f, -120.94f)),
    ("door_custom_AZS_old_00003", "Outside_Door_Metal_20_R_210-100", new Vector3(285.435f, 4.9f, -172.05f))
})
{
    var linked = MakeDoor(EDoorState.Locked, centre);
    linked.Id = id;
    var parent = linked.transform.parent = new Transform { name = model };
    parent.Children.Add(linked.transform);
    Collider Sibling(string suffix, Vector3 location)
    {
        var sibling = new Collider {bounds=new Bounds {center=location, extents=new Vector3(.5f, 1.05f, .1f)}};
        parent.Children.Add(new Transform { name=model+suffix, collider=sibling, parent=parent });
        return sibling;
    }
    var shell = Sibling("_COLLIDER", centre);
    var ballistic = Sibling("_BALLISTIC_metalthin", centre);
    var frame = Sibling("_frame_COLLIDER", centre);
    var misplaced = Sibling("_COLLIDER", centre + new Vector3(1,0,0));
    var trigger = Sibling("_COLLIDER", centre);
    trigger.isTrigger = true;
    var inactive = Sibling("_COLLIDER", centre);
    inactive.enabled = false;
    var scene = Scene(linked);
    linked.DoorState = EDoorState.Shut;
    linked.DoorState = EDoorState.Interacting;
    Check(shell.enabled && ballistic.enabled, "shooting the padlock cannot bypass a closed door");
    linked.DoorState = EDoorState.Open;
#if SPT5
    Check(!shell.enabled && !ballistic.enabled, "a fully open shootable door clears its duplicate shut leaf");
#else
    Check(shell.enabled && ballistic.enabled, "4.1 keeps its normal door colliders");
#endif
    Check(frame.enabled && misplaced.enabled && trigger.enabled && linked.Collider.enabled,
        "unrelated siblings, triggers and the swinging leaf remain intact");
    linked.DoorState = EDoorState.Shut;
    Check(shell.enabled && ballistic.enabled && !inactive.enabled, "reclosing restores only the originally active copies");
    linked.DoorState = EDoorState.Open;
    scene.Dispose();
    Check(shell.enabled && ballistic.enabled && !inactive.enabled, "raid cleanup restores the scene");
}

var leaf=MakeDoor(EDoorState.Shut);
var retryWorld=Scene(leaf);
var retryMovement=new MovementSystem(retryWorld);
var retryBot=new Agent {Id=3};
Time.time=250;Door.PermitOpen=false;int countBefore=Door.NativeCalls;
for(int j=0;j<30;j++){Time.time=250+j/60f;Check(!retryMovement.Open(retryBot,leaf),"native refusal");}
Check(Door.NativeCalls==countBefore+1,"one native request across 30 unchanged frames");
Door.PermitOpen=true;
leaf.DoorState=EDoorState.Interacting;leaf.DoorState=EDoorState.Shut;
Check(retryMovement.Open(retryBot,leaf),"changed leaf retries before timer");
Check(Door.NativeCalls==countBefore+2,"exactly one new native interaction");
retryWorld.Dispose();
// First reproduce the actual contract failure with the native stub and production DoorSystem.
var door=MakeDoor(EDoorState.Interacting);var system=Scene(door);var player=new Player();Register(system,player);
player.MovementContext.IgnoreInteractionCollision(door.Collider,true);
player.MovementContext.IgnoreInteractionCollision(null,false);
var routine=player.MovementContext.Pending;routine.MoveNext();door.DoorState=EDoorState.Open;routine.MoveNext();
Pair(player,door,false,"baseline: native end undoes open-door policy");system.Dispose();
TestModulePatch.OnEnable = HarmonyAdapter.Install;
new DoorInteractionCollisionPatch().Enable();
#if !SPT5
new DoorInteractionCollisionEndPatch().Enable();
#endif
void TickCleanup(float seconds = .56f)
{
    Time.time += seconds;
#if SPT5
    DoorCollisionCleanup.Tick();
#endif
}

foreach(var state in Enum.GetValues<EDoorState>()){
 door=MakeDoor(EDoorState.Interacting);system=Scene(door);player=new();Register(system,player);
 var furniture=new Collider();player.MovementContext.IgnoreInteractionCollision(door.Collider,true);player.MovementContext.IgnoreInteractionCollision(furniture,true);
 player.MovementContext.IgnoreInteractionCollision(null,false);routine=player.MovementContext.Pending;
 Check(routine.MoveNext()&&Equals(routine.Current,"half second"),"original coroutine yield preserved");
 door.DoorState=state;Check(!routine.MoveNext(),"original coroutine completes");
#if SPT5
 TickCleanup(.5f);
 Pair(player,door,false,"no reconcile ahead of native cleanup "+state);
 TickCleanup(.06f);
#endif
 Pair(player,door,state is EDoorState.Interacting or EDoorState.Open,"current state after native end "+state);
 Check(!Physics.GetIgnoreCollision(player.CharacterController.Collider,furniture)&&!Physics.GetIgnoreCollision(player.POM.Collider,furniture),"other colliders remain native");
#if SPT5
 Physics.IgnoreCollision(player.POM.Collider,door.Collider,false);
 TickCleanup(.26f);
 Pair(player,door,state is EDoorState.Interacting or EDoorState.Open,"second scheduled pass "+state);
#endif
 system.Dispose();Check(door.Subscribers==0,"raid disposal removes subscriptions");
}

// Overlap: synchronous cleanup restores the old array; deferred cleanup reads the new array.
var d1=MakeDoor(EDoorState.Open);var d2=MakeDoor(EDoorState.Open,new(4,0,0));system=Scene(d1,d2);player=new();Register(system,player);
player.MovementContext.IgnoreInteractionCollision(d1.Collider,true);player.MovementContext.IgnoreInteractionCollision(null,false);var first=player.MovementContext.Pending;first.MoveNext();
player.MovementContext.IgnoreInteractionCollision(d2.Collider,true);player.MovementContext.IgnoreInteractionCollision(null,false);var second=player.MovementContext.Pending;
Pair(player,d1,true,"synchronous previous-array cleanup repaired");second.MoveNext();first.MoveNext();TickCleanup();Pair(player,d2,true,"older routine repairs the actual current array");
d2.DoorState=EDoorState.Shut;second.MoveNext();TickCleanup(.26f);Pair(player,d2,false,"closed during overlapped wait stays solid");

// Do not reclaim excluded/dead/remote/unregistered bodies, even with a pending coroutine.
player.MovementContext.IgnoreInteractionCollision(d1.Collider,true);player.MovementContext.IgnoreInteractionCollision(null,false);routine=player.MovementContext.Pending;routine.MoveNext();
system.UnregisterBot(player.CharacterController.Collider);routine.MoveNext();TickCleanup();Pair(player,d1,false,"unregistered during wait remains native");
var human=new Player();human.MovementContext.IgnoreInteractionCollision(d1.Collider,true);human.MovementContext.IgnoreInteractionCollision(null,false);routine=human.MovementContext.Pending;routine.MoveNext();routine.MoveNext();TickCleanup();Pair(human,d1,false,"human unaffected");
Register(system,player);Register(system,player);Log.Lines.Clear();Physics.IgnoreCollision(player.POM.Collider,d1.Collider,false);system.ReconcileInteraction(player.CharacterController.Collider,[d1.Collider],"test");Check(Log.Lines.Count==1,"duplicate registration yields one repair");
var writes=Physics.Writes;system.ReconcileInteraction(player.CharacterController.Collider,[d1.Collider],"test");Check(Physics.Writes==writes,"already correct pair has no physics writes");
player.MovementContext.IgnoreInteractionCollision(d1.Collider,true);player.MovementContext.IgnoreInteractionCollision(null,false);routine=player.MovementContext.Pending;routine.MoveNext();system.Dispose();Singleton<OrbitManager>.Instance=null;routine.MoveNext();TickCleanup();Pair(player,d1,false,"raid ended during cleanup");

// The normal ORBIT open no longer adds a door to native temporary cleanup.
door=MakeDoor(EDoorState.Shut);system=Scene(door);var agent=new Agent();Register(system,agent.Player);var movement=new MovementSystem(system);Time.time=0;
Check(movement.Open(agent,door),"owned open starts");Pair(agent.Player,door,true,"opening state policy");Check(agent.Player.MovementContext.Added==0,"owned open uses only DoorSystem collision owner");
agent.Player.MovementContext.IgnoreInteractionCollision(null,false);routine=agent.Player.MovementContext.Pending;routine.MoveNext();door.DoorState=EDoorState.Open;routine.MoveNext();TickCleanup();Pair(agent.Player,door,true,"owned animation cleanup cannot undo policy");

// Holds protect every recovery family but have one bounded continuous lifetime.
foreach(var state in new[]{EPlayerState.DoorInteraction,EPlayerState.BreachDoor}){
 system=Scene();agent=new();agent.Player.CurrentManagedState.Name=state;movement=new(system);Time.time=10;
 agent.Stuck.Soft.Timer=4;agent.Stuck.Hard.Timer=9;agent.Stuck.IdleRescueSince=0;agent.Stuck.SpawnIslandDisconnectedSince=0;
 Check(movement.Guard(agent),"guard "+state);Check(agent.Stuck.Soft.Timer==0&&agent.Stuck.Hard.Timer==0&&agent.Stuck.IdleRescueSince<0&&agent.Stuck.SpawnIslandDisconnectedSince<0,"all counters reset");
 Time.time=15.99f;Check(movement.Guard(agent),"wait has not expired");Time.time=16;Check(!movement.Guard(agent),"bounded timeout resumes recovery");
 Time.time=50;agent.Movement.DoorInteractHoldUntil=100;Check(!movement.Guard(agent),"renewed native/hold request cannot renew exhausted lease");
#if SPT5
 Check(agent.Player.MovementContext.Stops==1,"one native interaction cancellation per timeout");
#else
 Check(agent.Player.MovementContext.Stops==0,"managed recovery does not cancel native interactions");
#endif
 agent.Player.CurrentManagedState.Name=EPlayerState.None;agent.Movement.DoorInteractHoldUntil=-1;Time.time=51;Check(!movement.Guard(agent),"clear once");
 Time.time=51.1f;agent.Player.CurrentManagedState.Name=state;Check(!movement.Guard(agent),"one transient clear does not rearm stalled state");
 agent.Player.CurrentManagedState.Name=EPlayerState.None;Time.time=52;movement.Guard(agent);Time.time=52.6f;movement.Guard(agent);agent.Player.CurrentManagedState.Name=state;Time.time=53;Check(movement.Guard(agent),"later separate interaction rearms");
 agent.IsActive=false;Check(!movement.Guard(agent)&&!agent.Movement.DoorRecovery.Expired,"combat handoff clears lease");
 agent.IsActive=true;agent.IsDormant=true;Check(!movement.Guard(agent),"Ghost is not held by body recovery");
}
door=MakeDoor(EDoorState.Interacting);system=Scene(door);agent=new();movement=new(system);Time.time=0;Check(movement.Guard(agent),"near interacting door pauses without body state");
door.DoorState=EDoorState.Open;Time.time=.1f;Check(!movement.Guard(agent),"cached reference sees open immediately");
door.DoorState=EDoorState.Interacting;agent.Player.Position=new(0,3,0);Time.time=.2f;Check(!movement.Guard(agent),"different floor never pauses");
agent.Player.Position=new(8,0,0);Time.time=.3f;Check(!movement.Guard(agent),"far animation never pauses");

// Real production close method, including its includeNear hard-recovery path.
foreach(var near in new[]{false,true}){
 door=MakeDoor(EDoorState.Open);system=Scene(door);agent=new();agent.RecentOpenedDoors.Add(door);movement=new(system);Time.time=100;
 movement.CloseRecentDoorsBehindAgent(agent,near);Check(door.DoorState==EDoorState.Open&&agent.RecentOpenedDoors.Contains(door),"self in doorway protected "+near);
 agent.Player.Position=new(5,0,0);movement.CloseRecentDoorsBehindAgent(agent,near);Check(door.DoorState==EDoorState.Shut&&!agent.RecentOpenedDoors.Contains(door),"door closes after occupant leaves "+near);
}
foreach(var kind in new[]{"bot","player"}){
 door=MakeDoor(EDoorState.Open);system=Scene(door);agent=new();agent.Player.Position=new(5,0,0);agent.RecentOpenedDoors.Add(door);var other=new Agent();human=new();
 movement=new(system,kind=="bot"?[agent,other]:[agent],kind=="player"?[human]:[]);movement.CloseRecentDoorsBehindAgent(agent,true);
 Check(door.DoorState==EDoorState.Open,"other occupant protected "+kind);other.Player.Position=new(0,3,0);human.Position=new(0,3,0);movement.CloseRecentDoorsBehindAgent(agent,true);Check(door.DoorState==EDoorState.Shut,"other floor does not block "+kind);
}
foreach(var state in new[]{EDoorState.Locked,EDoorState.Shut,EDoorState.Interacting}){
 door=MakeDoor(state);system=Scene(door);agent=new();agent.Player.Position=new(5,0,0);agent.RecentOpenedDoors.Add(door);movement=new(system);var events=Orbit.Api.OrbitDoorEvents.Count;movement.CloseRecentDoorsBehindAgent(agent,true);Check(door.DoorState==state&&events==Orbit.Api.OrbitDoorEvents.Count,"never reopens or forces non-open state "+state);
}
door=MakeDoor(EDoorState.Open);system=Scene(door);agent=new();agent.Player.Position=new(3,0,0);agent.RecentOpenedDoors.Add(door);movement=new(system);movement.CloseRecentDoorsBehindAgent(agent,false);Check(door.DoorState==EDoorState.Open,"normal 4m min preserved");movement.CloseRecentDoorsBehindAgent(agent,true);Check(door.DoorState==EDoorState.Shut,"hard recovery can still close unoccupied near door");
Check(Log.Lines.Any(x=>x.Contains("action=timeout")),"timeout diagnostic exists");Check(Log.Lines.Any(x=>x.Contains("action=deferred")),"occupied diagnostic exists");
Console.WriteLine($"PASS {checks} issue22 production collision, Harmony, bounded recovery and occupied-door checks");

#if SPT5
const string version="5.0", clientPath="BepInEx/interop/Assembly-CSharp.dll";
#else
const string version="4.1", clientPath="EscapeFromTarkov_Data/Managed/Assembly-CSharp.dll";
#endif
var root = Environment.GetEnvironmentVariable("ORBIT_SPT_ROOT")
    ?? Environment.GetEnvironmentVariable("SPT_ROOT") ?? Environment.GetEnvironmentVariable("SPTPath")
    ?? AppContext.GetData("Orbit.TestRoot") as string ?? OrbitTestPaths.Spt("");
var live = Path.Combine(root,clientPath);
var frozen = OrbitTestPaths.Repo("refs/" + version + "/" + clientPath);
int contractStart = checks;
void CheckClientHooks(string file)
{
    using var stream = File.OpenRead(file);
    using var pe = new System.Reflection.PortableExecutable.PEReader(stream);
    var metadata = System.Reflection.Metadata.PEReaderExtensions.GetMetadataReader(pe);
    var type = metadata.TypeDefinitions.Select(h => metadata.GetTypeDefinition(h)).Single(t =>
        metadata.GetString(t.Name) == "MovementContext" && metadata.GetString(t.Namespace) == "EFT");
#if SPT5
    var colliders = type.GetProperties().Select(h => metadata.GetPropertyDefinition(h))
        .Single(p => metadata.GetString(p.Name) == "_coroutineColliders");
    Check(!colliders.GetAccessors().Getter.IsNil, "readable IL2CPP collider array: " + file);
#else
    Check(type.GetFields().Any(h => metadata.GetString(metadata.GetFieldDefinition(h).Name) == "_coroutineColliders"),
        "managed collider field: " + file);
#endif
    var methods = type.GetMethods().Select(h => metadata.GetMethodDefinition(h)).ToArray();
    var cleanup = methods.Single(m => metadata.GetString(m.Name) == "IgnoreInteractionCollision");
    Check(cleanup.GetParameters().Select(h => metadata.GetString(metadata.GetParameter(h).Name)).Contains("ignore"),
        "actual Harmony named parameter matches: " + file);
#if SPT5
    Check(methods.Any(m => metadata.GetString(m.Name) == "StopAnyInteractions" && m.GetParameters().Count == 0),
        "native timeout cancellation available: " + file);
#else
    Check(methods.Any(m => metadata.GetString(m.Name) == "UnignoreCollision"),
        "managed cleanup coroutine available: " + file);
#endif
}
CheckClientHooks(live);
if (File.Exists(frozen) && Path.GetFullPath(live) != Path.GetFullPath(frozen)) CheckClientHooks(frozen);
Console.WriteLine($"PASS {checks-contractStart} SPT {version} client hook contract checks");
