using BepInEx.Logging;
using CommonAssets.Scripts.Game;
using Comfort.Common;
using EFT;
using EFT.Interactive;
using Fika.Core.Main.GameMode;
using Fika.Core.Main.Players;
using Fika.Core.Modding;
using Fika.Core.Modding.Events;
using Fika.Core.Networking;
using Fika.Core.Networking.LiteNetLib;
using Fika.Core.Networking.LiteNetLib.Utils;
using Fika.Core.Networking.Packets.Generic.SubPackets;
using Fika.Core.Networking.Packets.World;
using Orbit.Api;
using Orbit.Fika;
using UnityEngine;

int checks=0;
void Check(bool b,string s){checks++;if(!b)throw new Exception("FAIL: "+s);}
void Tick(WorldSyncBridge b,float t){Time.time=t;b.Tick();}
const string session="01234567890123456789012345678901";
OrbitWorldPacket Exit(string id,ulong rev,EExfiltrationStatus status,float elapsed=0)=>new(){Protocol=1,Session=session,Id=id,Revision=rev,Kind=WorldMessage.Exit,Status=(byte)status,Elapsed=elapsed};
OrbitWorldPacket Pose(string id,ulong rev,int net=7)=>new(){Protocol=1,Session=session,Id=id,Revision=rev,Kind=WorldMessage.DeathPose,NetId=net,Position=new(123,4,-87),Rotation=new(0,1,0,0)};
Singleton<IFikaGame>.Instance=new TestGame();Clock.PastTime=100;
var car=new ExfiltrationPoint();ExfiltrationController.Instance=new(){ExfiltrationPoints=new[]{car}};
var log=new ManualLogSource();
var registrationError = new InvalidOperationException("injected registration failure");
FikaEventDispatcher.SubscribeError = registrationError;
try
{
    using var unexpected = new WorldSyncBridge(log);
    throw new Exception("expected initialization to fail");
}
catch (InvalidOperationException error)
{
    Check(ReferenceEquals(error, registrationError), "constructor preserves the original exception");
}
finally { FikaEventDispatcher.SubscribeError = null; }
Check(!HarmonyLib.Harmony.HasAnyPatches("com.chazut.orbit.fika.world") && FikaEventDispatcher.Subscribers == 0,
    "failed startup rolls back every installed world patch and subscription");
// No transport installed: the API is inert and failures never interrupt native extraction.
OrbitExtractionEvents.Raise(car);Check(car.Transitions==0&&car.Payments==1,"solo exit untouched");
Action<ExfiltrationPoint> broken=_=>throw new Exception("test");OrbitExtractionEvents.Used+=broken;OrbitExtractionEvents.Raise(car);OrbitExtractionEvents.Used-=broken;
Check(Orbit.Log.Warnings==1,"optional observer cannot break local extraction");

var host=new FikaServer();var peer=new NetPeer{Id=1};var legacy=new NetPeer{Id=2};var newcomer=new NetPeer{Id=3};
using(var bridge=new WorldSyncBridge(log)){
 FikaEventDispatcher.Dispatch(new FikaNetworkManagerCreatedEvent(host));
 OrbitExtractionEvents.Raise(car);car.Status=EExfiltrationStatus.Countdown;
 Tick(bridge,1);Check(host.Sent.Count==0,"no new packets before capability handshake");
 bridge.HostReady(legacy,session,false);Tick(bridge,2);Check(host.Sent.Count==0,"old addon gets no unknown packet");
 bridge.HostReady(peer,session,true);Tick(bridge,3);
 Check(host.Sent.Count==1&&host.Sent[0].packet.Status==(byte)EExfiltrationStatus.Countdown&&host.Sent[0].peer==peer,"existing host countdown synchronized after handshake");
 host.Sent.Clear();Tick(bridge,4);Check(host.Sent.Count==0,"idle produces no network traffic");
 car.Status=EExfiltrationStatus.UncompleteRequirements;
 Check(host.Sent.Count==1&&host.Sent[0].packet.Status==(byte)EExfiltrationStatus.UncompleteRequirements,"last payer death/cancellation propagated");
 host.Sent.Clear();Clock.PastTime=125;car.Status=EExfiltrationStatus.Countdown;
 Check(host.Sent.Count==1&&host.Sent[0].packet.Elapsed==0,"restart after cancellation propagates new timer");
 host.Sent.Clear();host.Receive(Exit("car",999,EExfiltrationStatus.NotPresent),peer);Tick(bridge,5);
 Check(car.Status==EExfiltrationStatus.Countdown&&host.Sent.Count==0,"clients cannot supply authoritative exits");
 host.Throw=true;car.Status=EExfiltrationStatus.NotPresent;host.Throw=false;Tick(bridge,6);
 Check(host.Sent.Count==1&&host.Sent[0].packet.Status==(byte)EExfiltrationStatus.NotPresent,"send failure retries departure without blocking local state");
 host.Sent.Clear();bridge.HostReady(newcomer,session,true);
 var request=new OrbitWorldPacket{Protocol=1,Session=session,Kind=WorldMessage.Request};host.Receive(request,legacy);Tick(bridge,7);Check(host.Sent.Count==0,"unnegotiated snapshot request ignored");
 host.Receive(request,newcomer);Tick(bridge,8);
 Check(host.Sent.Count==1&&host.Sent[0].peer==newcomer&&host.Sent[0].packet.Status==(byte)EExfiltrationStatus.NotPresent,"late join gets consumed car state");
 var ordinary=new ExfiltrationPoint{Settings=new(){Name="road",ExfiltrationType=EExfiltrationType.Individual}};
 host.Sent.Clear();OrbitExtractionEvents.Raise(ordinary);ordinary.Status=EExfiltrationStatus.NotPresent;Tick(bridge,9);Check(host.Sent.Count==0,"ordinary exits untouched");
 var bot=new FikaBot();bot.Transform.position=new(500,6,20);
 host.Order.Clear();FikaPlayer.NativeDeath=()=>host.Order.Add("NativeDeath");bot.SetupCorpseSyncPacket(null);
 Check(host.Order.Last()=="NativeDeath"&&host.Order.Count==3&&host.Order.Take(2).All(x=>x=="DeathPose"),"final pose to each compatible peer precedes native death synchronously");
 Check(host.Sent.All(x=>x.packet.Position.x==500)&&host.Sent.All(x=>x.peer!=legacy),"pose from current sleeping bot location only to supported peers");
 host.Order.Clear();new FikaPlayer().SetupCorpseSyncPacket(null);Check(host.Order.SequenceEqual(new[]{"NativeDeath"}),"human native death untouched");
 FikaEventDispatcher.Dispatch(new PeerDisconnectedEvent(peer,host));host.Sent.Clear();bot.SetupCorpseSyncPacket(null);Check(host.Sent.Count==1&&host.Sent[0].peer==newcomer,"disconnected peers removed");
 FikaEventDispatcher.Dispatch(new FikaNetworkManagerDestroyedEvent(host));host.Sent.Clear();car.Status=EExfiltrationStatus.Countdown;bot.SetupCorpseSyncPacket(null);
 Check(host.Receiver==null&&host.Sent.Count==0,"host teardown removes exit watchers and receiver");
}
Check(FikaEventDispatcher.Subscribers==0,"disposed host removes lifecycle subscription");
FikaPlayer.NativeDeath=null;

var client=new FakeNetwork();car=new ExfiltrationPoint();ExfiltrationController.Instance.ExfiltrationPoints=new[]{car};
using(var bridge=new WorldSyncBridge(log)){
 FikaEventDispatcher.Dispatch(new FikaNetworkManagerCreatedEvent(client));bridge.ClientReady(session,true);Tick(bridge,10);
 Check(client.Sent.Count==1&&client.Sent[0].packet.Kind==WorldMessage.Request,"client asks for current exits once ready");Tick(bridge,11);Check(client.Sent.Count==1,"no repeated requests in steady state");
 Clock.PastTime=100;client.Receive(Exit("car",1,EExfiltrationStatus.Countdown,20));
 Check(car.Status==EExfiltrationStatus.Countdown&&car.ExfiltrationStartTime==80&&car.NativeBroadcasts==0,"countdown uses elapsed time without rebroadcast");
 var transitions=car.Transitions;client.Receive(Exit("car",1,EExfiltrationStatus.UncompleteRequirements));Check(car.Transitions==transitions,"duplicate revision ignored");
 client.Receive(Exit("car",2,EExfiltrationStatus.UncompleteRequirements));Check(!car.Counting&&car.Payments==1,"cancel clears native timer without editing payment");
 Clock.PastTime=5;client.Receive(Exit("car",3,EExfiltrationStatus.Countdown,20));Check(car.ExfiltrationStartTime==-15&&car.NativeBroadcasts==0,"different reconnect clock origin preserved without broadcast loop");
 client.Receive(Exit("car",4,EExfiltrationStatus.NotPresent));
 new ExfilCountdown{ExfilName="car"}.Execute();Check(car.Status==EExfiltrationStatus.NotPresent,"delayed native start cannot reopen departed car");
 client.Receive(Exit("car",8,EExfiltrationStatus.Countdown));Check(car.Status==EExfiltrationStatus.NotPresent,"departed car stays terminal even with later start");
 var wrongSession=Exit("car",10,EExfiltrationStatus.Countdown);wrongSession.Session=new string('z',32);client.Receive(wrongSession);Check(car.Status==EExfiltrationStatus.NotPresent,"old raid packet ignored");
 client.Receive(Exit("late",9,EExfiltrationStatus.Countdown,10));Time.time=13;Clock.PastTime=120;
 var late=new ExfiltrationPoint{Settings=new(){Name="late"}};ExfiltrationController.Instance.ExfiltrationPoints=new[]{car,late};bridge.Tick();
 Check(late.ExfiltrationStartTime==108,"scene loading delay deducted from countdown");
 // Native reconnect has a float/int read bug. Repair it, then reconcile authoritative terminal state.
 var writer=new NetDataWriter();writer.Put(2);writer.Put("late");writer.Put((byte)EExfiltrationStatus.Countdown);writer.Put(0);writer.Put(45.25f);writer.Put("car");writer.Put((byte)EExfiltrationStatus.Countdown);writer.Put(0);writer.Put(40f);
 new RequestSubPackets.ExfiltrationRequest{Data=writer.Data}.HandleResponse();Check(late.ExfiltrationStartTime==45.25f,"native reconnect Single timestamp repaired");Tick(bridge,14);
 Check(car.Status==EExfiltrationStatus.NotPresent,"native snapshot cannot permanently reopen consumed car");
 Check(late.ExfiltrationStartTime==107,"reconciliation preserves original packet age");
 var stale=new ObservedPlayer();stale.Transform.position=new(1,0,0);client.Receive(Pose("bot",20));
 stale.Transform.position=new(9,0,0);stale.gameObject.activeSelf=false;stale.OnDead(EDamageType.Bullet);
 Check(stale.BodyPosition.x==123&&stale.BodyPosition.z==-87&&stale.Bodies==1,"native corpse created at final host pose despite stale interpolation");
 Check(stale.gameObject.activeSelf&&stale.Snapshotter.Cleared&&stale.Transform.rotation.y==1,"sleeping observed bot activated and stale snapshots cleared");
 stale.Teleport(new(6,0,0));client.Receive(Pose("bot",20));stale.OnDead(EDamageType.Undefined);Check(stale.BodyPosition.x==6,"duplicate pose does not relocate corpse twice");
 var other=new ObservedPlayer{ProfileId="other",NetId=8};client.Receive(Pose("other",21));other.OnDead(EDamageType.Bullet);Check(other.BodyPosition.x==0,"network identity mismatch never relocates wrong bot");
 var spawned=new ObservedPlayer{ProfileId="other"};spawned.OnDead(EDamageType.Bullet);Check(spawned.BodyPosition.x==123,"pose received before bot spawn retained until matching death");
 var invalid=Pose("invalid",22);invalid.Position.x=float.NaN;client.Receive(invalid);var invalidBot=new ObservedPlayer{ProfileId="invalid"};invalidBot.OnDead(EDamageType.Bullet);Check(invalidBot.BodyPosition.x==0,"invalid coordinates rejected");
 FikaEventDispatcher.Dispatch(new PeerDisconnectedEvent(peer,client));client.Receive(Pose("disconnected",23));Check(client.Sent.Count>0,"disconnect handled");
 bridge.ClientReady(new string('n',32),true);client.Receive(Pose("old",24));var old=new ObservedPlayer{ProfileId="old"};old.OnDead(EDamageType.Bullet);Check(old.BodyPosition.x==0,"old-session poses rejected after reconnect");
 FikaEventDispatcher.Dispatch(new FikaNetworkManagerDestroyedEvent(client));Check(client.Receiver==null,"client teardown unregisters packet");
}
Check(FikaEventDispatcher.Subscribers==0,"client disposal clears all subscriptions");
var unpatched=new ObservedPlayer();unpatched.Transform.position=new(8,0,0);unpatched.OnDead(EDamageType.Bullet);Check(unpatched.BodyPosition.x==8,"without transport native death uses stale local location (regression baseline)");
var baselineWriter=new NetDataWriter();baselineWriter.Put(1);baselineWriter.Put("late");baselineWriter.Put((byte)EExfiltrationStatus.Countdown);baselineWriter.Put(0);baselineWriter.Put(45.25f);
new RequestSubPackets.ExfiltrationRequest{Data=baselineWriter.Data}.HandleResponse();Check(ExfiltrationController.Instance.ExfiltrationPoints[1].ExfiltrationStartTime>1000000,"unpatched reconnect reproduces float/int corruption");
Check(log.Lines.Any(x=>x.Contains("death pose applied"))&&log.Lines.Any(x=>x.Contains("exit applied"))&&log.Lines.Any(x=>x.Contains("lacks world sync")),"useful bounded lifecycle diagnostics present");
Console.WriteLine($"PASS: {checks} world synchronization checks with production bridge and real Harmony patches; engine/network doubles, no Unity multiplayer execution.");
// Core hooks must precede payment/removal, not fire only after the participant disappeared.
var corePath=Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"../../../../../Orbit/Tasks/Actions"));
var go=File.ReadAllText(Path.Combine(corePath,"GotoObjectiveAction.cs"));
var ex=File.ReadAllText(Path.Combine(corePath,"ExtractAction.cs"));
Check(go.IndexOf("Orbit.Api.OrbitExtractionEvents.Raise(exfil)")<go.IndexOf("exfil.OnItemTransferred(agent.Bot.GetPlayer.ProfileId)"),"watch attached before payment");
var depart=ex[ex.IndexOf("private static void DepartCar(")..];
Check(depart.IndexOf("Orbit.Api.OrbitExtractionEvents.Raise(exfil)")<depart.IndexOf("exfil.SetStatusLogged(EExfiltrationStatus.NotPresent"),"watch attached before departure");
Console.WriteLine($"PASS: {checks} including core hook integration");
// Zero is a valid host start at raid launch, not the negative uninitialized sentinel.
using(var bridge=new WorldSyncBridge(log)) {
 var net=new FakeNetwork();FikaEventDispatcher.Dispatch(new FikaNetworkManagerCreatedEvent(net));
 var w=new NetDataWriter();w.Put(1);w.Put("late");w.Put((byte)EExfiltrationStatus.Countdown);w.Put(0);w.Put(0f);
 new RequestSubPackets.ExfiltrationRequest{Data=w.Data}.HandleResponse();
 Check(ExfiltrationController.Instance.ExfiltrationPoints[1].ExfiltrationStartTime==0,"zero host start timestamp preserved");
}
Console.WriteLine($"PASS: {checks} total world checks");
