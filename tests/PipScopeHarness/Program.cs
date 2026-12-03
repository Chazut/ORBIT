using BepInEx.Bootstrap;
using BepInEx.Logging;
using EFT;
using EFT.CameraControl;
using EFT.InventoryLogic;
using Fika.Core.Modding;
using Fika.Core.Modding.Events;
using Fika.Core.Networking;
using Fika.Core.Networking.LiteNetLib;
using Fika.Core.Networking.LiteNetLib.Utils;
using Orbit.Api;
using Orbit.Fika;
using Orbit.Interop;
using PiPDisabler;
using UnityEngine;

int checks=0;
void Check(bool pass,string label){checks++;if(!pass)throw new Exception(label);}
bool Near(float a,float b)=>Math.Abs(a-b)<.0002;
Player Player(bool local=true,string id="p1") {
 var p=new Player{IsYourPlayer=local,ProfileId=id};
 ((Player.FirearmController)p.HandsController).Item.Sights.Add(p.ProceduralWeaponAnimation.CurrentScope.Mod);
 return p;
}
void Bind(Player p) {
 Chainloader.PluginInfos[PipDisablerCompat.PluginGuid]=new(){Instance=new FakePlugin()};
 ScopeLifecycle.Enabled=ScopeLifecycle.Scoped=true;ScopeLifecycle.Bypassed=ScopeLifecycle.Throws=false;
 ScopeLifecycle.ActiveOptic=p.ProceduralWeaponAnimation.CurrentScope.ScopePrefabCache.CurrentModOpticSight;
 FovController.Zoom=4;FreelookTracker.IsFreelooking=false;PipDisablerCompat.Initialize();
}
GameWorld World(Player p)=>new(){MainPlayer=p,AllAlivePlayersList=new(){p}};
void Compare(GameWorld world,string label) {
 var current=new Current{_gameWorld=world};var legacy=new Legacy{_gameWorld=world};
 current.Tick();legacy.Tick();
 Check(current._unscopedFovDeg==legacy._unscopedFovDeg&&current._scopeSources.Count==legacy._scopeSources.Count,label+" cache/count");
 for(int i=0;i<legacy._scopeSources.Count;i++) {
  var a=current._scopeSources[i];var b=legacy._scopeSources[i];
  Check(a.Pos.Equals(b.Pos)&&a.Fwd.Equals(b.Fwd)&&a.DistSqr==b.DistSqr&&a.ConeCos==b.ConeCos,label+" exact source");
 }
}

var local=Player();var world=World(local);CameraManager.Instance=new();
// Compare the actual previous and current production methods, including remote fallback branches.
foreach(string state in new[]{"absent","disabled","bypassed","unscoped","freelook","secondary","broken-api","invalid-zoom"}) {
 Bind(local);
 switch(state) {
  case "absent":Chainloader.PluginInfos.Clear();PipDisablerCompat.Initialize();break;
  case "disabled":ScopeLifecycle.Enabled=false;break;
  case "bypassed":ScopeLifecycle.Bypassed=true;break;
  case "unscoped":ScopeLifecycle.Scoped=false;break;
  case "freelook":FreelookTracker.IsFreelooking=true;break;
  case "secondary":ScopeLifecycle.ActiveOptic=new();break;
  case "broken-api":ScopeLifecycle.Throws=true;break;
  case "invalid-zoom":FovController.Zoom=float.NaN;break;
 }
 foreach(var rendering in new[]{false,true})foreach(var enabled in new[]{false,true})foreach(float fov in new[]{6f,35f,65f,75f})foreach(float zoom in new[]{1f,2f,6f}) {
  CameraManager.Instance.OpticCameraManager.IsAnyOpticCameraRendering=rendering;
  CameraManager.Instance.OpticCameraManager.Camera.enabled=enabled;
  CameraManager.Instance.Camera.fieldOfView=fov;
  CameraManager.Instance.OpticCameraManager.Camera.fieldOfView=10;
  local.ProceduralWeaponAnimation.CurrentScope.Mod.Zoom=zoom;
  Compare(world,state);
 }
}
Bind(local);CameraManager.Instance.OpticCameraManager.IsAnyOpticCameraRendering=false;
CameraManager.Instance.OpticCameraManager.Camera.enabled=false;CameraManager.Instance.Camera.fieldOfView=9;
local.ProceduralWeaponAnimation.CurrentScope.Mod.Zoom=1;
FovController.Zoom=4.5f;
var fixedScope=new Current{_gameWorld=world};fixedScope.Tick();
var old=new Legacy{_gameWorld=world};old.Tick();
Check(fixedScope._unscopedFovDeg==65&&old._unscopedFovDeg==9,"PiP cannot overwrite base FOV; old regression reproduced");
Check(Near(MathF.Sqrt(fixedScope._scopeSources.Single().DistSqr),450),"continuous4.5x changes actual wake range");
Check(Near(fixedScope._scopeSources[0].ConeCos,MathF.Cos(19.5f*MathF.PI/180)),"cone uses main camera view without applying zoom twice");
Check(old._scopeSources[0].DistSqr==360000,"old fallback incorrectly chose maximum6x");
foreach(float zoom in new[]{1f,1.49f,1.5f,2.75f,6.25f,20f}) {
 FovController.Zoom=zoom;fixedScope.Tick();
 Check(fixedScope._scopeSources.Count==(zoom<1.5?0:1),"one PiP source or only normal wake at1x");
 if(zoom>=1.5)Check(Near(MathF.Sqrt(fixedScope._scopeSources[0].DistSqr),Math.Min(1500,100*zoom)),"zoom and configured maximum respected");
}
// Changing sight or disabling PiP immediately restores the complete legacy path.
ScopeLifecycle.Enabled=false;Compare(world,"toggle off");
Bind(local);ScopeLifecycle.Bypassed=true;Compare(world,"blacklist restores normal optic");
Bind(local);world.MainPlayer=null;Compare(world,"headless has no local PiP source");world.MainPlayer=local;
Bind(local);local.HealthController.IsAlive=false;Check(!OrbitScopeViews.TryReadLocal(local,out _),"dead local ignored");local.HealthController.IsAlive=true;
((Player.FirearmController)local.HandsController).IsAiming=false;Check(!OrbitScopeViews.TryReadLocal(local,out _),"stale PiP state after ADS exit ignored");((Player.FirearmController)local.HandsController).IsAiming=true;
foreach(float bad in new[]{float.NaN,float.PositiveInfinity,0,180}) {
 CameraManager.Instance.Camera.fieldOfView=bad;Check(!OrbitScopeViews.TryReadLocal(local,out _),"invalid camera FOV rejected");
}
CameraManager.Instance.Camera.fieldOfView=12;
Check(OrbitScopeViews.TryReadLocal(local,out var localView),"valid local adapter");
for(int i=0;i<1000;i++)OrbitScopeViews.TryReadLocal(local,out _);
long allocated=GC.GetAllocatedBytesForCurrentThread();
for(int i=0;i<10000;i++)OrbitScopeViews.TryReadLocal(local,out _);
Check(GC.GetAllocatedBytesForCurrentThread()==allocated,"warm adapter allocates no memory per read");

// Real bridges and capability negotiation with deterministic transports for two machines.
void Event(object bridge,FikaEvent e)=>FikaEventDispatcher.DispatchTo(bridge,e);
var host=new FikaServer();var client=new FakeNetwork();var peer=new NetPeer{Id=1,Tag="test"};
var remote=Player(false);var headless=new GameWorld{AllAlivePlayersList=new(){remote}};
var log=new ManualLogSource();Time.time=0;
using(var hostScopes=new ScopeSyncBridge(log))using(var hostDoors=new DoorSyncBridge(log,hostScopes))
using(var clientScopes=new ScopeSyncBridge(log))using(var clientDoors=new DoorSyncBridge(log,clientScopes)) {
 foreach(var bridge in new object[]{hostScopes,hostDoors}){Event(bridge,new FikaNetworkManagerCreatedEvent(host));Event(bridge,new GameWorldStartedEvent(headless));}
 foreach(var bridge in new object[]{clientScopes,clientDoors}){Event(bridge,new FikaNetworkManagerCreatedEvent(client));Event(bridge,new GameWorldStartedEvent(world));}
 clientScopes.Tick();Check(client.Sent.Count==0,"no scope packet before negotiation");
 clientDoors.Tick();var hello=(OrbitDoorPacket)client.Sent.Single().packet;client.Sent.Clear();
 Check((hello.Token&ScopeSyncBridge.Capability)!=0,"new client advertises capability in existing wire format");
 host.Receive(hello,peer);var welcome=(OrbitDoorPacket)host.Sent.Single().packet;host.Sent.Clear();
 Check(welcome.Token==1,"updated host acknowledges capability");client.Receive(welcome);
 clientScopes.Tick();var first=(OrbitScopePacket)client.Sent.Single().packet;client.Sent.Clear();
 Check(first.Active&&first.Zoom==4&&first.FieldOfView==12,"wire contains actual active PiP values");
 host.Receive(first,peer);var serverScope=new Current{_gameWorld=headless};serverScope.Tick();
 Check(serverScope._scopeSources.Count==1&&serverScope._scopeSources[0].DistSqr==160000,"headless uses client PiP view");
 Check(Near(serverScope._scopeSources[0].ConeCos,MathF.Cos(21*MathF.PI/180)),"headless cone comes from client FOV");
 Check(serverScope._scopeSources[0].Fwd.Equals(remote.LookDirection),"server keeps native replicated aim direction");
 var wire=new NetDataWriter();first.Serialize(wire);var decoded=new OrbitScopePacket();decoded.Deserialize(new NetDataReader(wire.Data));
 Check(decoded.Session==first.Session&&decoded.ProfileId==first.ProfileId&&decoded.SightId==first.SightId&&decoded.Sequence==first.Sequence&&decoded.Zoom==first.Zoom&&decoded.FieldOfView==first.FieldOfView&&decoded.Active,"scope wire round trip");
 // Invalid and out-of-order reports never replace the last valid state.
 foreach(string bad in new[]{"old-sequence","old-session","other-peer","other-player","bad-zoom","bad-fov","protocol"}) {
  var packet=first;packet.Sequence+=10;packet.Zoom=7;
  switch(bad){case "old-sequence":packet.Sequence=first.Sequence;break;case "old-session":packet.Session="old";break;case "other-player":packet.ProfileId="other";break;case "bad-zoom":packet.Zoom=float.NaN;break;case "bad-fov":packet.FieldOfView=float.PositiveInfinity;break;case "protocol":packet.Protocol=2;break;}
  host.Receive(packet,bad=="other-peer"?new NetPeer{Id=2,Tag="other"}:peer);
  Check(OrbitScopeViews.TryReadRemote(remote,out var v)&&v.Zoom==4,bad+" ignored");
 }
 // Expiry also covers a lost stop packet.
 Time.time=1.6f;Check(!OrbitScopeViews.TryReadRemote(remote,out _),"lost reports expire without a network packet");
 FovController.Zoom=2.5f;clientScopes.Tick();var next=(OrbitScopePacket)client.Sent.Single().packet;client.Sent.Clear();host.Receive(next,peer);
 Check(OrbitScopeViews.TryReadRemote(remote,out var fresh)&&fresh.Zoom==2.5f,"continuous update accepted after expiry");
 clientScopes.Tick();Check(client.Sent.Count==0,"at most4Hz");
 remote.ProceduralWeaponAnimation.CurrentScope.Mod.Item.Id="other-scope";Check(!OrbitScopeViews.TryReadRemote(remote,out _),"weapon/sight swap cannot reuse old report");remote.ProceduralWeaponAnimation.CurrentScope.Mod.Item.Id="scope-1";
 remote.ProceduralWeaponAnimation.CurrentScope.IsOptic=false;Check(!OrbitScopeViews.TryReadRemote(remote,out _),"secondary sight ignores report");remote.ProceduralWeaponAnimation.CurrentScope.IsOptic=true;
 ((Player.FirearmController)remote.HandsController).IsAiming=false;Check(!OrbitScopeViews.TryReadRemote(remote,out _),"remote ADS exit immediately ignores report");((Player.FirearmController)remote.HandsController).IsAiming=true;
 remote.HealthController.IsAlive=false;Check(!OrbitScopeViews.TryReadRemote(remote,out _),"dead remote ignored");remote.HealthController.IsAlive=true;
 Time.time=2;ScopeLifecycle.Enabled=false;clientScopes.Tick();var stop=(OrbitScopePacket)client.Sent.Single().packet;
 Check(!stop.Active&&client.Sent[0].method==DeliveryMethod.ReliableOrdered,"leaving PiP sends reliable clear");client.Sent.Clear();host.Receive(stop,peer);host.Receive(next,peer);
 Check(!OrbitScopeViews.TryReadRemote(remote,out _),"late active packet cannot undo stop");Compare(headless,"remote after PiP off");
 Time.time=2.5f;clientScopes.Tick();Check(client.Sent.Count==0,"disabled PiP has no scope traffic");
 ScopeLifecycle.Enabled=true;Time.time=3;clientScopes.Tick();next=(OrbitScopePacket)client.Sent.Single().packet;client.Sent.Clear();host.Receive(next,peer);
 Check(OrbitScopeViews.TryReadRemote(remote,out _),"re-enter scope");Event(hostScopes,new PeerDisconnectedEvent(peer,host));
 Check(!OrbitScopeViews.TryReadRemote(remote,out _),"disconnect immediately clears scope");host.Receive(next,peer);Check(!OrbitScopeViews.TryReadRemote(remote,out _),"disconnected peer cannot refresh");
 Event(clientScopes,new PeerDisconnectedEvent(peer,client));Time.time=4;clientScopes.Tick();Check(client.Sent.Count==0,"client disconnect stops traffic");
 // Older host answers with no capability. New client keeps the legacy path and sends no new type.
 clientScopes.ClientReady("old-host",false);Time.time=5;clientScopes.Tick();Check(client.Sent.Count==0,"old host gets no new packet type");
 var oldHello=hello;oldHello.Token=0;host.Receive(oldHello,peer);var oldWelcome=(OrbitDoorPacket)host.Sent.Single().packet;
 Check(oldWelcome.Token==0,"old client door handshake preserved");
}
Check(FikaEventDispatcher.Subscribers==0,"all bridge event hooks removed");
Check(!OrbitScopeViews.TryReadRemote(remote,out _),"teardown clears registry");
Console.WriteLine($"PASS: {checks} PiP compatibility checks (production adapters, scoped selection, network bridges and previous-code comparison; engine/transport doubles)");
