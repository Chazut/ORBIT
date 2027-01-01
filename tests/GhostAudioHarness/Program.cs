using System;
using Random = UnityEngine.Random;
using Orbit.Api;
using Orbit.Fika;
using Orbit.Systems;
using UnityEngine;
using Comfort.Common;
using EFT;
using Fika.Core.Networking.LiteNetLib.Utils;
using System.Reflection;

int checks=0;
void Check(bool good,string why){checks++;if(!good)throw new Exception(why);}
List<float> Plan(GhostWeaponProfile p,int seed,int budget=90,float duration=120){Random.InitState(seed);return GhostShotScheduler.Schedule(p,budget,duration);}
var bolt=new GhostWeaponProfile {Mode=GhostWeaponProfile.Kind.Bolt,CyclicRpm=30,SemiRpm=240,EngagementDistance=300,MagazineCapacity=5,LoadedRounds=5};
var counts=new List<int>();var maxGaps=new List<float>();var signatures=new HashSet<string>();
for(int seed=0;seed<300;seed++){
 var times=Plan(bolt,seed);counts.Add(times.Count);maxGaps.Add(times.Zip(times.Skip(1),(a,b)=>b-a).DefaultIfEmpty(0).Max());signatures.Add(string.Join(',',times));
 Check(times.Count>0&&times.Count<45,"long bolt duel has silence rather than continuous mechanical fire");
 Check(maxGaps[^1]>6,"long bolt duel includes a real observation pause");
 Check(times.Zip(times.Skip(1),(a,b)=>b-a).All(x=>x>=2),"bolt cannot fire faster than physical cycle");
 Check(times.All(x=>x>=0&&x<120),"all bolt shots stay inside fight");
}
Check(counts.Max()-counts.Min()>=5&&signatures.Count==300,"different fights have materially different activity and timings");
Check(maxGaps.Max()>25,"some fights include extended quiet observation");
Console.WriteLine($"Bolt120s over300seeds: {counts.Min()}..{counts.Max()} shots, mean{counts.Average():F2}; longest pauses {maxGaps.Min():F2}..{maxGaps.Max():F2}s");
foreach(var kind in Enum.GetValues<GhostWeaponProfile.Kind>())foreach(var dist in new[]{20f,150f,350f})foreach(var duration in new[]{.1f,5f,30f,120f})for(int seed=0;seed<30;seed++){
 var p=bolt;p.Mode=kind;p.CyclicRpm=kind==GhostWeaponProfile.Kind.Bolt?30:600;p.SemiRpm=240;p.BurstShare=GhostWeaponProfile.BurstShareAt(dist);p.EngagementDistance=dist;p.MagazineCapacity=30;p.LoadedRounds=30;
 var times=Plan(p,seed,37,duration);
 Check(times.Count<=37&&times.All(x=>float.IsFinite(x)&&x>=0&&x<duration),"budget and time bounds for "+kind);
 var min=kind==GhostWeaponProfile.Kind.Bolt?2:kind==GhostWeaponProfile.Kind.Semi?.25f:.1f;
 Check(times.Zip(times.Skip(1),(a,b)=>b-a).All(x=>x>=min-.0001),"physical rate for "+kind);
 var grouped=GhostShotPlayback.GroupTriggerPulls(times,p,kind==GhostWeaponProfile.Kind.Auto||kind==GhostWeaponProfile.Kind.Burst);
 Check(grouped.Sum(x=>x.Rounds)==times.Count&&grouped.All(x=>x.Rounds>=1&&x.Rounds<=16),"playback preserves exact round count");
}
var single=bolt;single.MagazineCapacity=1;single.LoadedRounds=1;
for(int seed=0;seed<40;seed++){
 var times=Plan(single,seed);Check(times.Zip(times.Skip(1),(a,b)=>b-a).All(x=>x>=5*.75+2),"single-shot reload cannot be omitted");
}
var empty=single;empty.LoadedRounds=0;Check(Plan(empty,5)[0]>=5*.75,"empty chamber waits for reload");
Check(Plan(bolt,1,0).Count==0&&Plan(bolt,1,-10).Count==0,"empty budget silent");
foreach(var d in new[]{0,-1,float.NaN,float.PositiveInfinity})Check(Plan(bolt,1,10,d).Count==0,"invalid duration silent");
var malformed=bolt;malformed.CyclicRpm=0;malformed.SemiRpm=float.NaN;malformed.EngagementDistance=float.NaN;Check(Plan(malformed,2).All(float.IsFinite),"bad mod template rates bounded");
var real=new EFT.InventoryLogic.Weapon();real.Template.BoltAction=true;var profile=GhostWeaponProfile.From(real,new(),300);
Check(profile.MagazineCapacity==6&&profile.LoadedRounds==6&&profile.EngagementDistance==300,"profile reads actual loaded magazine and chamber");
Plan(profile,1);Check(real.Magazine.Count==5&&real.ChamberAmmoCount==1,"audio never consumes inventory rounds");
real.Chambers=null;Check(GhostWeaponProfile.From(real,new(),100).MagazineCapacity==5,"missing chamber list safe");

var world=new GameWorld();Singleton<GameWorld>.Instance=world;var audio=new BetterAudio();Singleton<BetterAudio>.Instance=audio;
foreach(var name in new[]{"p","q"}){world.Players[name]=new(){ProfileId=name};world.Bridges[name]=new();DormancySystem.Dormant.Add(name);}
#if SPT5
// Using PlayerId would give p the wrong gun and leave q silent.
world.Players["p"].RaidId=101;
world.Players["q"].RaidId=world.Players["p"].PlayerId;
#endif
Time.time=0;var host=new DormancySystem();var stops=new List<OrbitEvents.GhostFightSoundStop>();OrbitEvents.GhostFightSoundsStopped+=stops.Add;
host.Add("one","p",new(),bolt,1,10);host.Add("one","q",new(),bolt,2,11);host.Add("two","p",new(),bolt,3,12);
host.Cancel("one","p");Check(host.Count==4&&stops[^1].FightId=="one"&&stops[^1].ProfileId=="p","cancel only specified shooter/fight");
Time.time=2.1f;host.Tick();Check(host.Played==1,"other shooter continues");host.Cancel("one");Check(host.Count==2,"cancel entire fight preserves another");
world.Players["p"].HealthController.IsAlive=false;Time.time=20;host.Tick();Check(host.Count==0&&host.Played==1,"due dead shooter cancels remaining future audio");
world.Players["p"].HealthController.IsAlive=true;Time.time=30;host.Add("wake","p",new(),bolt,1,10);DormancySystem.Dormant.Remove("p");Time.time=32;host.Tick();Check(host.Count==0&&host.Played==1,"awake shooter cannot play ghost audio");DormancySystem.Dormant.Add("p");
Time.time=40;var auto=GhostWeaponProfile.Default(true);host.Add("loop","p",new(){IsAutoWeapon=true},auto,0,.1f,.2f);host.Tick();var loop=audio.Played[^1].source;Check(loop.End>40&&host.Count==1,"auto uses one loop plus tail");host.Removed("p");Check(loop.Stops==1&&host.Count==0,"removal stops active loop without a new tail");

var plugin=new OrbitFikaPlugin();var type=typeof(OrbitFikaPlugin);
object Invoke(string n,params object[] args)=>type.GetMethod(n,BindingFlags.NonPublic|BindingFlags.Static|BindingFlags.Instance)!.Invoke(plugin,args);
foreach(var id in new[]{"p","q","missing"}){
 var expected=world.Bridges.GetValueOrDefault(id)?.WeaponSoundPlayer;
 var local=ReferenceEquals(host.Sound(id),expected);
 var remote=ReferenceEquals(Invoke("WeaponSoundFromProfile",world,id),expected);
 Check(local&&remote,$"shooter {id} resolves its own sound player (ORBIT={local}, Fika={remote})");
}
int Pending()=>((System.Collections.ICollection)type.GetField("_pending",BindingFlags.NonPublic|BindingFlags.Static)!.GetValue(null)).Count;
plugin.Initialize(new BepInEx.Logging.ManualLogSource());var server=new Fika.Core.Networking.FikaServer();Invoke("OnNetworkManagerCreated",new Fika.Core.Modding.Events.FikaNetworkManagerCreatedEvent{Manager=server});
var packet=new OrbitGhostFightPacket{FightId="wire",Shots=6,Duration=20,ProfileA="p",ProfileB="q",Shooters=new(){new(){ProfileId="p",Shots=3,ShotTimes=new(){1,4,9}},new(){ProfileId="q",Shots=3,ShotTimes=new(){2,5,10}}}};
var writer=new NetDataWriter();packet.Serialize(writer);var copy=new OrbitGhostFightPacket();copy.Deserialize(new(writer.CopyData()));
Check(copy.FightId=="wire"&&copy.Shooters[0].ShotTimes.SequenceEqual(packet.Shooters[0].ShotTimes),"wire preserves host timings");
Time.time=50;audio.Played.Clear();Invoke("OnGhostFightPacket",copy);Check(Pending()==6,"client uses received times");Time.time=51;plugin.Update();Check(audio.Played.Count==1,"first host-authored shot");
Invoke("OnGhostFightPacket",new OrbitGhostFightPacket{FightId="wire",Shots=-1,ProfileA="p"});Check(Pending()==3,"remote shooter stop preserves other side");
Time.time=55;plugin.Update();Check(audio.Played.Count==3,"other side still fires");Invoke("OnGhostFightPacket",new OrbitGhostFightPacket{FightId="wire",Shots=-1});Check(Pending()==0,"remote fight stop removes remaining sounds");
OrbitEvents.StopGhostFightSounds("wire","q");Check(((OrbitGhostFightPacket)server.Sent[^1]).Shots==-1&&server.Methods[^1]==Fika.Core.Networking.LiteNetLib.DeliveryMethod.ReliableOrdered,"stop transmitted on ordered fight channel");
Time.time=60;Invoke("OnGhostFightPacket",copy);world.Players["p"].HealthController.IsAlive=false;Time.time=61;var before=audio.Played.Count;plugin.Update();Check(audio.Played.Count==before,"observed dead player cannot emit a scheduled shot");
Invoke("OnNetworkManagerDestroyed",new Fika.Core.Modding.Events.FikaNetworkManagerDestroyedEvent{Manager=server});Check(Pending()==0,"network teardown clears sounds");
world.Players["p"].HealthController.IsAlive=true;world.Bridges["p"].WeaponSoundPlayer.IsAutoWeapon=true;
Time.time=70;var loopPacket=new OrbitGhostFightPacket {FightId="loop",Shots=3,Duration=10,Shooters=new(){new(){ProfileId="p",Shots=3,ShotTimes=new(){0,.1f,.2f}}}};
Invoke("OnGhostFightPacket",loopPacket);plugin.Update();var remoteLoop=audio.Played[^1].source;Invoke("OnGhostFightPacket",new OrbitGhostFightPacket{FightId="loop",Shots=-1});Check(remoteLoop.Stops==1&&Pending()==0,"remote cancellation cuts playing automatic loop");
plugin.Dispose();
Console.WriteLine($"PASS {checks} Ghost audio scheduler, lifecycle, bridge and packet checks");
