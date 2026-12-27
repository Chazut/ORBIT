using BepInEx.Logging;
using EFT;
using EFT.Interactive;
using Fika.Core.Main.Players;
using Fika.Core.Modding;
using Fika.Core.Modding.Events;
using Fika.Core.Networking;
using Fika.Core.Networking.LiteNetLib;
using Fika.Core.Networking.LiteNetLib.Utils;
using Orbit.Api;
using Orbit.Fika;
using UnityEngine;
using Op=Orbit.Api.OrbitDoorEvents.Operation;

int checks=0;
void Check(bool condition,string name) {checks++;if(!condition)throw new Exception("FAIL: "+name);}
void Tick(DoorSyncBridge bridge,float time) {Time.time=time;bridge.Tick();}
OrbitDoorPacket State(string session,string id,ulong rev,EDoorState state,float angle)=>new() {
 Protocol=1,Kind=DoorMessage.State,Session=session,DoorId=id,Revision=rev,State=(byte)state,Angle=angle};

// Terminal state reconciliation uses production receiver, including equal-state geometry mismatch.
Check(DoorStateReceiver.Supported,"engine interaction contract found");
foreach(var state in new[]{EDoorState.Open,EDoorState.Shut,EDoorState.Locked}) {
 var d=new Door {DoorState=EDoorState.Locked,CurrentAngle=27,PendingUnlock=true,PendingSwing=true};
 var packet=State("s",d.Id,1,state,state==EDoorState.Open?-90:0);
 Check(DoorStateReceiver.Apply(d,packet),"apply "+state);
 d.RunOldCoroutines();
 Check(d.DoorState==state&&d.CurrentAngle==packet.Angle,"survives old coroutine "+state);
 Check(!d.IsBroken&&d.BrokenInteraction,"normal sync never breaches "+state);
 Check(d.Stops==1,"only door coroutines cancelled "+state);
}
var same=new Door {DoorState=EDoorState.Open,CurrentAngle=0};
Check(DoorStateReceiver.Apply(same,State("s",same.Id,2,EDoorState.Open,90))&&same.CurrentAngle==90,"equal logical state repairs closed leaf");
same.PendingUnlock=true;
Check(DoorStateReceiver.Apply(same,State("s",same.Id,3,EDoorState.Open,90)),"identical snapshot still cancels old unlock");
same.RunOldCoroutines();Check(same.CurrentAngle==90&&same.DoorState==EDoorState.Open,"identical state not overwritten by unlock");
#if SPT5
Check(!DoorStateReceiver.Apply(null,State("s","missing",1,EDoorState.Open,90)),"ignore missing network door");
#else
var special=new Door {ForceLocalInteraction=true};
Check(!DoorStateReceiver.Apply(special,State("s",special.Id,1,EDoorState.Open,90))&&special.Stops==0,"local-only doors untouched");
#endif
foreach(float bad in new[]{float.NaN,float.PositiveInfinity,4000})
 Check(!DoorStateReceiver.Apply(new Door(),State("s","door",1,EDoorState.Open,bad)),"reject bad angle "+bad);
Check(!DoorStateReceiver.Apply(new Door(),State("s","door",1,EDoorState.Interacting,0)),"transitional state is not a snapshot");
var broken=State("s","door",1,EDoorState.Open,90);broken.Broken=true;
var brokenDoor=new Door();Check(DoorStateReceiver.Apply(brokenDoor,broken)&&brokenDoor.IsBroken,"real host breach retained");

// Ordering, duplicates and overlapping local actions.
var order=new DoorSyncOrder();
Check(order.Receive("a",10)&&!order.Receive("a",10)&&!order.Receive("a",9),"duplicates and stale revisions ignored");
Check(order.Receive("b",1),"revision scope per door");
var first=order.Fence("a");var second=order.Fence("a");
Check(!order.Receive("a",11),"in-flight old state blocked by human action");
order.Acknowledge("a",12,first);Check(!order.Receive("a",13),"old ack cannot clear newer human action");
order.Acknowledge("a",14,second);Check(order.Receive("a",15),"matching ack releases fence");
Check(!order.IsCurrent("a",11)&&order.IsCurrent("a",15),"deferred stale snapshot rejected");
order.Clear();Check(order.Receive("a",1),"new raid resets order");

// Wire fields round trip, using an isolated serializer double; real assembly build checks API types.
var wire=State(new string('a',32),"door-1",ulong.MaxValue-3,EDoorState.Open,-87.25f);wire.Token=234;wire.Broken=true;
var writer=new NetDataWriter();wire.Serialize(writer);var restored=new OrbitDoorPacket();restored.Deserialize(new NetDataReader(writer.Data));
Check(restored.Session==wire.Session&&restored.Revision==wire.Revision&&restored.Angle==wire.Angle&&restored.Token==234&&restored.Broken,"all protocol fields preserved");

// Host behavior, actual bridge with simulated transport and scene.
var log=new ManualLogSource();var host=new FikaServer();var world=new GameWorld();var peer=new NetPeer{Id=1};var other=new NetPeer{Id=2};
string session;
using(var bridge=new DoorSyncBridge(log)) {
 Time.time=0;FikaEventDispatcher.Dispatch(new FikaNetworkManagerCreatedEvent(host));FikaEventDispatcher.Dispatch(new GameWorldStartedEvent(world));
 var door=new Door{Id="host-door",DoorState=EDoorState.Interacting};world.Doors[door.Id]=door;
 OrbitDoorEvents.Raise(door,Op.Unlock);Tick(bridge,0);Tick(bridge,.2f);
 Check(host.Sent.Count==0,"no state to peers without addon handshake");
 host.Receive(new(){Protocol=2,Kind=DoorMessage.Hello,Session=new string('x',32)},peer);
 Check(host.Sent.Count==0,"protocol mismatch ignored");
 host.Receive(new(){Protocol=1,Kind=DoorMessage.Hello,Session=new string('x',32)},peer);
 session=host.Sent.Single().packet.Session;Check(host.Sent[0].packet.Kind==DoorMessage.Welcome,"welcome precedes snapshots");host.Sent.Clear();
 door.DoorState=EDoorState.Shut;door.CurrentAngle=0;OrbitDoorEvents.Raise(door,Op.Open);
 door.DoorState=EDoorState.Interacting;Tick(bridge,.4f);Check(host.Sent.Count==0,"unlock/open sequence does not force terminal state");
 door.DoorState=EDoorState.Open;door.CurrentAngle=0;Tick(bridge,.6f);Tick(bridge,.8f);
 Check(host.Sent.Count==0,"Open with closed leaf not published as settled");
 var swing=OrbitDoorPose.Interaction(door);
 swing.ResultState=EDoorState.Open;swing.Duration=2;swing.ResultAngle=-108;
 door.CurrentAngle=-108;Tick(bridge,1);Tick(bridge,1.2f);
 Check(host.Sent.Count==1&&host.Sent[0].packet.Kind==DoorMessage.State&&host.Sent[0].packet.State==(byte)EDoorState.Open,"unlock then open produces final Open without breach");
 Check(host.Sent[0].peer==peer,"state targeted to negotiated client only");
 Check(host.Sent[0].packet.Angle==-108,"host publishes the actual reversed angle");
 host.Sent.Clear();Tick(bridge,1.4f);Check(host.Sent.Count==0,"no steady-state polling packets");
 // Native interaction cancels the old ORBIT completion, including the Start phase.
 OrbitDoorEvents.Raise(door,Op.Open);new ObservedPlayer().StartInteraction(door,new(),null);
 Check(host.Sent.Count==1&&host.Sent[0].packet.Kind==DoorMessage.Barrier,"native Start invalidates old operation");host.Sent.Clear();
 OrbitDoorEvents.Raise(door,Op.Finalize);door.DoorState=EDoorState.Open;door.CurrentAngle=90;Tick(bridge,2);Tick(bridge,2.2f);
 Check(host.Sent.Count==0,"stale ORBIT finalization cannot resurrect cancelled watcher");
 door.DoorState=EDoorState.Shut;door.CurrentAngle=0;
 host.Receive(new(){Protocol=1,Kind=DoorMessage.Hello,Session=new string('y',32)},other);
 Check(host.Sent.Count==2&&host.Sent[1].packet.State==(byte)EDoorState.Shut,"reconnect reads current closed door, not cached Open");host.Sent.Clear();
 host.Receive(State(session,door.Id,100,EDoorState.Open,90),peer);Check(door.DoorState==EDoorState.Shut,"host rejects client-authored state");
 host.Receive(new(){Protocol=1,Kind=DoorMessage.Fence,Session=session,DoorId=door.Id,Token=88},peer);
 Check(host.Sent.Single().packet.Kind==DoorMessage.Acknowledge&&host.Sent[0].packet.Token==88,"ack ordered after native input");host.Sent.Clear();
 FikaEventDispatcher.Dispatch(new PeerDisconnectedEvent(other,host));
 OrbitDoorEvents.Raise(door,Op.Close);Tick(bridge,3);Tick(bridge,3.2f);
 Check(host.Sent.Count==1&&host.Sent[0].peer==peer,"disconnected peer removed");host.Sent.Clear();
 door.DoorState=EDoorState.Interacting;OrbitDoorEvents.Raise(door,Op.Open);Tick(bridge,25);
 Check(host.Sent.Count==0&&log.Lines.Any(x=>x.Contains("did not settle")),"bounded host wait diagnoses failure without fabricating state");
 Tick(bridge,26);var beforeBytes=GC.GetAllocatedBytesForCurrentThread();
 for(var i=0;i<10000;i++)Tick(bridge,27+i);
 Check(GC.GetAllocatedBytesForCurrentThread()==beforeBytes,"idle door sync tick allocates zero bytes over 10000 updates");
 foreach(var state in new[]{EDoorState.Open,EDoorState.Shut}){
   door.DoorState=state;door.CurrentAngle=state==EDoorState.Open?-108:0;
   OrbitDoorEvents.Raise(door,Op.Repair);Tick(bridge,Time.time+1);Tick(bridge,Time.time+.2f);
   Check(host.Sent.Count==1&&host.Sent[0].packet.State==(byte)state,"orphan repair replicates actual terminal state without an existing watch");
   host.Sent.Clear();
 }
 FikaEventDispatcher.Dispatch(new FikaNetworkManagerDestroyedEvent(host));
 OrbitDoorEvents.Raise(door,Op.Open);Tick(bridge,26);Check(host.Sent.Count==0&&host.Receiver==null,"teardown clears subscriptions and sends");
}
Check(FikaEventDispatcher.Subscribers==0,"event teardown detaches actual dispatcher delegate");

// Client receives real production packet logic, with native interaction hooks installed by Harmony.
var client=new FakeNetwork();world=new GameWorld();log=new ManualLogSource();
using(var bridge=new DoorSyncBridge(log)) {
 Time.time=0;FikaEventDispatcher.Dispatch(new FikaNetworkManagerCreatedEvent(client));Tick(bridge,0);
 Check(client.Sent.Count==0,"handshake waits for scene readiness");FikaEventDispatcher.Dispatch(new GameWorldStartedEvent(world));Tick(bridge,.2f);
 var hello=client.Sent.Single().packet;Check(hello.Kind==DoorMessage.Hello,"one capability request");
 client.Receive(new(){Protocol=1,Kind=DoorMessage.Welcome,DoorId="wrong",Session=session});
 var door=new Door {Id="client-door",DoorState=EDoorState.Locked};world.Doors[door.Id]=door;
 client.Receive(State(session,door.Id,1,EDoorState.Open,90));Check(door.DoorState==EDoorState.Locked,"wrong welcome does not enable sync");
 client.Receive(new(){Protocol=1,Kind=DoorMessage.Welcome,DoorId=hello.Session,Session=session});
 client.Receive(State(session,door.Id,2,EDoorState.Open,90));Check(door.DoorState==EDoorState.Open&&!door.IsBroken,"locked client door opens without breach");
 var stops=door.Stops;client.Receive(State(session,door.Id,2,EDoorState.Open,90));client.Receive(State("old-raid",door.Id,3,EDoorState.Shut,0));
 Check(door.Stops==stops&&door.DoorState==EDoorState.Open,"duplicate and previous raid packets ignored");
 client.Sent.Clear();new FikaPlayer().StartInteraction(door,new(),null);
 var fence1=client.Sent.Single().packet;
 client.Receive(State(session,door.Id,4,EDoorState.Open,90));Check(door.DoorState==EDoorState.Interacting,"old host snapshot cannot undo local human Start");
 new FikaPlayer().ExecuteInteraction(door,new());var fence2=client.Sent.Last().packet;
 client.Receive(new(){Protocol=1,Kind=DoorMessage.Acknowledge,Session=session,DoorId=door.Id,Token=fence1.Token,Revision=5});
 client.Receive(State(session,door.Id,6,EDoorState.Open,90));Check(door.DoorState==EDoorState.Interacting,"Start ack cannot undo pending Execute");
 client.Receive(new(){Protocol=1,Kind=DoorMessage.Acknowledge,Session=session,DoorId=door.Id,Token=fence2.Token,Revision=7});
 client.Receive(State(session,door.Id,8,EDoorState.Shut,0));Check(door.DoorState==EDoorState.Shut,"post-ack authoritative close applied");
 client.Receive(State(session,"late",9,EDoorState.Open,90));world.Doors["late"]=new Door{Id="late"};Tick(bridge,.4f);
 Check(world.Doors["late"].DoorState==EDoorState.Open,"bounded deferred delivery when scene door arrives");
 client.Receive(State(session,"barrier",10,EDoorState.Open,90));
 client.Receive(new(){Protocol=1,Kind=DoorMessage.Barrier,Session=session,DoorId="barrier",Revision=11});world.Doors["barrier"]=new Door{Id="barrier"};Tick(bridge,.6f);
 Check(world.Doors["barrier"].DoorState==EDoorState.Shut,"barrier discards delayed old correction");
 client.Receive(State(session,"missing",12,EDoorState.Open,90));Tick(bridge,4);
 Check(log.Lines.Any(x=>x.Contains("client door unavailable")),"missing door expires with diagnosis");world.Doors["missing"]=new Door{Id="missing"};Tick(bridge,5);
 Check(world.Doors["missing"].DoorState==EDoorState.Shut,"expired packet never reappears");
 client.Sent.Clear();new ObservedPlayer().ExecuteInteraction(door,new());Check(client.Sent.Count==0,"received native interaction never rebroadcast");
 FikaEventDispatcher.Dispatch(new PeerDisconnectedEvent(peer,client));Tick(bridge,6);
 Check(client.Sent.Count==0,"disconnected client sends nothing");
 FikaEventDispatcher.Dispatch(new PeerConnectedEvent(peer,client));Tick(bridge,7);
 var newHello=client.Sent.Single().packet;
 Check(newHello.Kind==DoorMessage.Hello&&newHello.Session!=hello.Session,"same-manager reconnect renegotiates with a new nonce");
 client.Receive(new(){Protocol=1,Kind=DoorMessage.Welcome,DoorId=newHello.Session,Session=session});
 client.Receive(State(session,door.Id,25,EDoorState.Open,90));Check(door.DoorState==EDoorState.Open,"same-manager reconnect resumes state replication");
 FikaEventDispatcher.Dispatch(new FikaNetworkManagerDestroyedEvent(client));
 Check(client.Receiver==null,"client network callback removed");
}
Check(FikaEventDispatcher.Subscribers==0,"client dispose cleans event hooks");
var soloDoor=new Door();OrbitDoorEvents.Raise(soloDoor,Op.Open);Check(soloDoor.DoorState==EDoorState.Shut,"optional core notification has no solo side effect");
Action<Door,Op> brokenSubscriber=(_,_)=>throw new Exception("test");OrbitDoorEvents.Changed+=brokenSubscriber;OrbitDoorEvents.Raise(soloDoor,Op.Open);OrbitDoorEvents.Changed-=brokenSubscriber;
Check(soloDoor.DoorState==EDoorState.Shut,"subscriber exception isolated");
// Exercise the actual extracted ORBIT finalizers, not a rewritten model.
foreach(var ghost in new[]{false,true}) {
 Time.time=0;var d=new Door{DoorState=EDoorState.Interacting};var core=new MovementDoorProbe();
 if(ghost)core.Ghost(d);else core.Watch(d);
 Time.time=5;core.Tick();Check(d.DoorState==EDoorState.Open&&d.CurrentAngle==90,"normal core finalization preserved "+ghost);
 Time.time=0;d=new Door{DoorState=EDoorState.Interacting};core=new MovementDoorProbe();
 var activeSwing=OrbitDoorPose.Interaction(d);
 activeSwing.ResultState=EDoorState.Open;activeSwing.ResultAngle=-108;activeSwing.Duration=2;
 if(ghost)core.Ghost(d);else core.Watch(d);
 Time.time=5;core.Tick();Check(d.DoorState==EDoorState.Open&&d.CurrentAngle==-108,"finalization keeps requested swing "+ghost);
 Time.time=0;d=new Door{DoorState=EDoorState.Interacting};core=new MovementDoorProbe();
 if(ghost)core.Ghost(d);else core.Watch(d);
 OrbitDoorEvents.NotifyExternalInteraction(d);Time.time=5;core.Tick();
 Check(d.DoorState==EDoorState.Interacting&&core.Pending==0,"external interaction cancels actual core finalizer "+ghost);
}
Time.time=0;var unlockDoor=new Door{DoorState=EDoorState.Shut};var unlockCore=new MovementDoorProbe();unlockCore.Ghost(unlockDoor,true);
OrbitDoorEvents.NotifyExternalInteraction(unlockDoor);unlockCore.Tick();Check(unlockCore.Opens==0&&unlockCore.Pending==0,"superseded ghost unlock cannot start a stale open");
// Multi-step switches use the same negotiated host authority and revision rules.
var switchHost=new FikaServer();var switchWorld=new GameWorld();OrbitDoorPacket switchPacket=default;
OrbitDoorPacket safeUnlock=default;
var power=new Switch{Id="power"};switchWorld.Doors[power.Id]=power;
using(var bridge=new DoorSyncBridge(new ManualLogSource())) {
 Time.time=0;FikaEventDispatcher.Dispatch(new FikaNetworkManagerCreatedEvent(switchHost));FikaEventDispatcher.Dispatch(new GameWorldStartedEvent(switchWorld));
 OrbitInteractionEvents.Raise(power,EInteractionType.Open);Check(switchHost.Sent.Count==0,"switch waits for negotiated peer");
 switchHost.Receive(new(){Protocol=1,Kind=DoorMessage.Hello,Session=new string('s',32)},peer);switchHost.Sent.Clear();
 OrbitInteractionEvents.Raise(power,EInteractionType.Open);switchPacket=switchHost.Sent.Single().packet;
 Check(switchPacket.Kind==DoorMessage.SwitchInteraction&&switchPacket.DoorId==power.Id&&switchPacket.State==(byte)EInteractionType.Open,"host publishes switch activation");
 Check(switchHost.Sent.Single().peer==peer,"switch sent only to compatible peer");switchHost.Sent.Clear();
 OrbitInteractionEvents.Raise(power,EInteractionType.Close);
#if !SPT5
 OrbitInteractionEvents.Raise(new Switch{ForceLocalInteraction=true},EInteractionType.Open);
 Check(switchHost.Sent.Count==0,"local-only switch ignored");
#endif
 OrbitInteractionEvents.Raise(new Door(),EInteractionType.Open);
 Check(switchHost.Sent.Count==0,"non-switch and unsupported interactions ignored");
 switchHost.Receive(switchPacket,peer);Check(power.Interactions==0,"clients cannot command host switches");
 OrbitInteractionEvents.Raise(new LootableContainer{Id="Lootable_00004"},EInteractionType.Unlock);
 safeUnlock=switchHost.Sent.Single().packet;
 Check(safeUnlock.Kind==DoorMessage.ContainerUnlock && safeUnlock.DoorId=="Lootable_00004","host sends container unlock to negotiated peer");
}
var switchClient=new FakeNetwork();var clientPower=new Switch{Id="power"};switchWorld=new GameWorld();switchWorld.Doors[clientPower.Id]=clientPower;
using(var bridge=new DoorSyncBridge(new ManualLogSource())) {
 Time.time=0;FikaEventDispatcher.Dispatch(new FikaNetworkManagerCreatedEvent(switchClient));FikaEventDispatcher.Dispatch(new GameWorldStartedEvent(switchWorld));Tick(bridge,.2f);
 var hello=switchClient.Sent.Single().packet;
 switchClient.Receive(switchPacket);Check(clientPower.Interactions==0,"switch ignored before welcome");
 switchClient.Receive(new(){Protocol=1,Kind=DoorMessage.Welcome,DoorId=hello.Session,Session=switchPacket.Session});
 var safe=new LootableContainer{Id=safeUnlock.DoorId,DoorState=EDoorState.Locked};
 switchWorld.Doors[safe.Id]=safe;
 switchClient.Receive(safeUnlock);
 Check(safe.Restores==1 && safe.DoorState==EDoorState.Shut,"safe unlocked before native Open");
 safe.DoorState=EDoorState.Open;
 switchClient.Receive(safeUnlock);
 Check(safe.Restores==1 && safe.DoorState==EDoorState.Open,"duplicate unlock cannot shut an open safe");
 var stale=switchPacket;stale.Session="old-session";switchClient.Receive(stale);Check(clientPower.Interactions==0,"prior-session switch ignored");
 switchClient.Receive(switchPacket);Check(clientPower.Locks==1&&clientPower.Interactions==1&&clientPower.DoorState==EDoorState.Open,"client activates native switch exactly once");
 clientPower.DoorState=EDoorState.Shut;switchClient.Receive(switchPacket);Check(clientPower.Interactions==1,"duplicate switch packet ignored even after native reset");
 var invalid=switchPacket;invalid.Revision++;invalid.State=(byte)EInteractionType.Close;switchClient.Receive(invalid);Check(clientPower.Interactions==1,"unsupported switch state ignored");
 var again=switchPacket;again.Revision+=2;clientPower.DoorState=EDoorState.Open;switchClient.Receive(again);Check(clientPower.Interactions==1,"already open switch is not reactivated");
 switchClient.Sent.Clear();OrbitInteractionEvents.Raise(clientPower,EInteractionType.Open);Check(switchClient.Sent.Count==0,"client interaction is not rebroadcast as authority");
}
Check(FikaEventDispatcher.Subscribers==0,"switch bridge disposal cleans event hooks");
CompletionTests.Run(Check);
Console.WriteLine($"PASS: {checks} door and switch sync checks");
var capabilityHost=new FakeNetwork();var negotiatedWorld=new WorldSyncBridge();
using(var bridge=new DoorSyncBridge(new ManualLogSource(),new ScopeSyncBridge(),negotiatedWorld)) {
 Time.time=0;FikaEventDispatcher.Dispatch(new FikaNetworkManagerCreatedEvent(capabilityHost));FikaEventDispatcher.Dispatch(new GameWorldStartedEvent(new GameWorld()));Tick(bridge,.2f);
 var hello=capabilityHost.Sent.Single().packet;Check(hello.Token==3,"scope and world advertised as independent capability bits");
 capabilityHost.Receive(new(){Protocol=1,Kind=DoorMessage.Welcome,DoorId=hello.Session,Session=new string('z',32),Token=2});
 Check(negotiatedWorld.ClientSupported,"client world capability negotiated without requiring scope capability");
}
var capableHost=new FikaServer();negotiatedWorld=new WorldSyncBridge();
using(var bridge=new DoorSyncBridge(new ManualLogSource(),new ScopeSyncBridge(),negotiatedWorld)) {
 Time.time=0;FikaEventDispatcher.Dispatch(new FikaNetworkManagerCreatedEvent(capableHost));FikaEventDispatcher.Dispatch(new GameWorldStartedEvent(new GameWorld()));
 capableHost.Receive(new(){Protocol=1,Kind=DoorMessage.Hello,Session=new string('y',32),Token=1},peer);
 Check(capableHost.Sent.Single().packet.Token==1&&!negotiatedWorld.HostSupported,"old scope-only client receives old capabilities");capableHost.Sent.Clear();
 capableHost.Receive(new(){Protocol=1,Kind=DoorMessage.Hello,Session=new string('x',32),Token=3},peer);
 Check(capableHost.Sent.Single().packet.Token==3&&negotiatedWorld.HostSupported,"new client receives world capability welcome");
}
Console.WriteLine($"PASS: {checks} including mixed-version world negotiation");
