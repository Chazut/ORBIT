using BepInEx.Bootstrap;
using Comfort.Common;
using EFT;
using Fika.Core.Main.Components;
using Fika.Core.Main.Players;
using Fika.Core.Main.Utils;
using Fika.Core.Networking;
#if SPT5
using System.Text.Json;
#else
using JsonSerializer = ManagedSerializer;
#endif
using Orbit.Entities;
using Orbit.Helpers;
using Orbit.Systems;

var checks=0;
void Check(bool b, string label) { if (!b) throw new Exception(label); checks++; }
void Reset()
{
    Chainloader.PluginInfos.Clear(); Singleton<IFikaNetworkManager>.Instance=null;
    FikaBackendUtils.IsHeadless=false; Log.Lines.Clear();
}
GameWorld World(params Player[] players) => new() { MainPlayer=players.FirstOrDefault(p=>p.IsYourPlayer), AllAlivePlayersList=players.ToList() };
Network Fika(bool headless)
{
    Chainloader.PluginInfos["com.fika.core"] = new() { Instance = new Network() };
    FikaBackendUtils.IsHeadless=headless;
    var n=new Network(); Singleton<IFikaNetworkManager>.Instance=n; return n;
}
Check(JsonSerializer.Deserialize<ServerConfig.GhostModeSection>("{}").WakeForSpectators,"Old client config default enabled");
Check(!JsonSerializer.Deserialize<ServerConfig.GhostModeSection>("{\"wake_for_spectators\":false}").WakeForSpectators,"Client honors false");
var legacyGhost = JsonSerializer.Deserialize<ServerConfig.GhostModeSection>("""{"dormant_goons":false}""");
Check(!legacyGhost.DormantGoons && legacyGhost.AllowGhostByType.Values.All(allowed => allowed),
    "Old distance choices do not opt any type out of Ghost Mode");
var permissions = JsonSerializer.Deserialize<ServerConfig.GhostModeSection>("""{"allow_ghost_by_type":{"Goons":false,"PlayerScav":false}}""");
Check(!permissions.AllowGhostByType["Goons"] && !permissions.AllowGhostByType["PlayerScav"] &&
    permissions.AllowGhostByType["Scav"] && permissions.DormantGoons, "Client applies partial permissions independently");
var mapCopy = JsonSerializer.Deserialize<ServerConfig.GhostModeSection>(JsonSerializer.Serialize(permissions));
Check(!mapCopy.AllowGhostByType["Goons"] && mapCopy.AllowGhostByType["PMC"], "Per-map config clone retains permissions");
Reset();
var player=new Player { IsYourPlayer=true };
var bot=new Player { IsAI=true };
var world=World(player, bot);
var reader=new GhostSpectatorPlayers();
Check(reader.TryRead(world,out var observed,out var active) && observed && active,"Solo live");
player.HealthController.IsAlive=false;
Check(reader.TryRead(world,out observed,out active) && observed && !active,"Solo dead");
player.HealthController.IsAlive=true; world.AllAlivePlayersList.Remove(player);
Check(reader.TryRead(world,out observed,out active) && observed && !active,"Solo extracted unregistered player");
Check(!reader.TryRead(null,out _,out _),"Disposed world unknown");
Check(reader.TryRead(World(bot),out observed,out active) && !observed && !active,"AI is not a human");
world.AllAlivePlayersList.Add(player); player.HealthController=null;
Check(!reader.TryRead(world,out _,out _),"Incomplete health unknown"); player.HealthController=new();

// Real feature partial and actual Update entry point; body wake methods are test doubles.
var system=new DormancySystem { _gameWorld=world };
system.Tick(0); player.HealthController.IsAlive=false; system.Tick(.5f); system.Tick(1);
Check(!system.Suspended,"One second debounce");
var a=new Agent(); var b=new BotOwner(); system._dormantAgents.Add(a); system._vanillaDormant.Add(b);
var squad=new Squad { GhostFightUntil=1000 };
var fight=new ActiveGhostFight(); fight.Winner.Squad=squad; fight.Loser.VanillaBots.Add(b);
system._activeFights.Add(fight); system._unitFightingUntil["fight"]=999; system._pendingShots.Add(1); system._noises.Add(1);
var wakePumps=system.WakePumps; var polls=system.Polls; var moves=system._nativeGhosts.Moves;
system.Tick(1.5f);
Check(system.WakePumps==wakePumps && system.QueueClears==1,"Spectator transition clears queue without pumping staged wakes");
Check(system.Suspended && !a.IsDormant && !b.Sleeping,"Wakes ORBIT and native bots");
Check(system._dormantAgents.Count==0 && system._vanillaDormant.Count==0,"Clears dormant memberships");
Check(system._activeFights.Count==0 && system._unitFightingUntil.Count==0 && system._pendingShots.Count==0 && system._noises.Count==0,"Cancels pending fights, shots, noises");
Check(squad.GhostFightUntil<0 && system._nativeGhosts.Pins==1,"Releases both fight pins");
Check(system.ShotsPumped==0 && system.FightsPumped==0 && system.Polls==polls && system._nativeGhosts.Moves==moves,"Gate precedes shots, kills, movement, sleep scan");
system.Tick(1.6f); system.Tick(2);
Check(system.Polls==polls && Log.Lines.Count(s=>s.Contains("suspended;"))==1,"Stays suspended without repeated transition log");
// A temporarily unavailable player list must not allow re-sleep after it recovers.
world.AllAlivePlayersList=null; system.Tick(2.5f); world.AllAlivePlayersList=new() { player, bot }; system.Tick(3);
Check(system.Suspended && system.Polls==polls,"Unknown sample and debounce preserve suspension");
player.HealthController.IsAlive=true; system.Tick(3.5f);
Check(!system.Suspended && system.Polls==polls+1,"A living player resumes normal operation");
Check(Log.Lines.Count(s=>s.Contains("resumed"))==1,"Resume logged once");

Reset();
var disabled=new DormancySystem { _gameWorld=World(new Player { IsYourPlayer=true,HealthController=new() {IsAlive=false} }) };
disabled._cfg.WakeForSpectators=false; disabled._dormantAgents.Add(new()); disabled.Tick(0); disabled.Tick(5);
Check(!disabled.Suspended && disabled._dormantAgents.Count==1 && disabled.Polls==2,"Disabled option preserves normal Ghost behavior");
var loading=new DormancySystem { _gameWorld=World(bot) }; loading.Tick(0); loading.Tick(500);
Check(!loading.Suspended,"No players seen does not suspend during loading");
var deadFirst=new DormancySystem { _gameWorld=World(new Player { IsYourPlayer=true,HealthController=new() {IsAlive=false} }) };
deadFirst.Tick(0); deadFirst.Tick(1);
Check(deadFirst.Suspended,"Death before first poll still wakes map");

Reset();
var n=Fika(true);
var host=new FikaPlayer { NetId=0,IsYourPlayer=true };
var first=new FikaPlayer {NetId=1}; var second=new FikaPlayer {NetId=2};
world=World(host,first,second,bot); n.CoopHandler.HumanPlayers.Add(host);
reader=new GhostSpectatorPlayers();
Check(reader.TryRead(world,out observed,out active) && !observed && !active,"Headless placeholder excluded even alive");
system=new DormancySystem {_gameWorld=world}; system.Tick(0);system.Tick(2);
Check(!system.Suspended,"Empty headless lobby stays dormant");
n.CoopHandler.HumanPlayers.AddRange([first,second]); system.Tick(2.5f);
first.HealthController.IsAlive=false; system.Tick(3);system.Tick(5);
Check(!system.Suspended,"One surviving remote keeps Ghost active");
n.CoopHandler.ExtractedPlayers.Add(second.NetId); system.Tick(5.5f);system.Tick(6.5f);
Check(system.Suspended,"Remote extraction plus dead teammate suspends despite headless host");
n.CoopHandler.ExtractedPlayers.Clear(); system.Tick(7);
Check(!system.Suspended,"Returning human resumes headless raid");
// Hosted co-op: the extracted host can remain alive in HumanPlayers while spectating.
FikaBackendUtils.IsHeadless=false; n.CoopHandler.ExtractedPlayers.AddRange([host.NetId,second.NetId]);
Check(reader.TryRead(world,out observed,out active) && observed && !active,"Extracted alive local host is not an active player");
n.CoopHandler.ExtractedPlayers.Remove(second.NetId);
Check(reader.TryRead(world,out observed,out active) && active,"Surviving teammate after host extracts remains active");
Singleton<IFikaNetworkManager>.Instance=null;
Check(!reader.TryRead(world,out _,out _),"Missing Fika network remains unknown");
Singleton<IFikaNetworkManager>.Instance=n; var handler=n.CoopHandler; n.CoopHandler=null;
Check(!reader.TryRead(world,out _,out _),"Missing Fika handler remains unknown");
n.CoopHandler=handler; var humans=handler.HumanPlayers; handler.HumanPlayers=null;
Check(!reader.TryRead(world,out _,out _),"Missing Fika players remains unknown"); handler.HumanPlayers=humans;
var extracted=handler.ExtractedPlayers; handler.ExtractedPlayers=null;
Check(!reader.TryRead(world,out _,out _),"Missing Fika extraction state remains unknown"); handler.ExtractedPlayers=extracted;
for(var i=0;i<100;i++) reader.TryRead(world,out _,out _);
var allocated=GC.GetAllocatedBytesForCurrentThread();
for(var i=0;i<10000;i++) reader.TryRead(world,out _,out _);
Check(GC.GetAllocatedBytesForCurrentThread()==allocated,"No allocation during Fika polls");

Reset();
Chainloader.PluginInfos["com.fika.core"]=new() {Instance=new object()};
reader=new GhostSpectatorPlayers();
Check(!reader.TryRead(world,out _,out _) && Log.Lines.Count==1,"Incompatible Fika bridge warns and fails safe");
reader.TryRead(world,out _,out _); Check(Log.Lines.Count==1,"Bridge failure log is bounded");
Reset();
system=new DormancySystem {_gameWorld=World(new Player {IsYourPlayer=true,HealthController=new() {IsAlive=false}})};
a=new Agent {ThrowOnce=true}; b=new BotOwner(); system._dormantAgents.Add(a);system._vanillaDormant.Add(b);
fight=new(); fight.Winner.VanillaBots.Add(b);fight.Loser.Squad=new() {GhostFightUntil=999};system._activeFights.Add(fight);system._pendingShots.Add(1);system._nativeGhosts.ThrowPinOnce=true;
system.Tick(0); system.ShotsPumped=system.FightsPumped=0;system.Tick(1);
Check(system.Suspended && !b.Sleeping && system._activeFights.Count==0 && system._pendingShots.Count==0 && system.FightsPumped==0,"One failed pin/wake does not stop cancellation or other wakes");
Check(fight.Loser.Squad.GhostFightUntil<0,"Disposed native pin cannot keep opponent squad frozen");
system.Tick(1.5f); Check(!a.IsDormant,"Failed retained wake retries on next poll");
Reset();
var batch = new DormancySystem { _gameWorld=World(new Player {IsYourPlayer=true,HealthController=new() {IsAlive=false}}) };
for (int i=0; i<5; i++) batch._dormantAgents.Add(new());
batch._vanillaDormant.Add(new()); batch._vanillaDormant.Add(new());
batch.Tick(0); batch.Tick(1);
Check(batch.Suspended && batch._dormantAgents.Count==3 && batch._vanillaDormant.Count==2,"Only two of seven bodies wake on transition");
batch.Tick(1.02f); batch.Tick(1.04f);
Check(batch._dormantAgents.Count==0 && batch._vanillaDormant.Count==1,"Wake budget spans both populations between polls");
batch.Tick(1.06f);
Check(batch._vanillaDormant.Count==0 && batch.Suspended,"Last body wakes without a half-second pause");
Console.WriteLine($"PASS: {checks} Ghost spectator checks (actual sampler, transition handler, Update and pin release; engine doubles).");

#if !SPT5
internal static class ManagedSerializer
{
    internal static T Deserialize<T>(string text) => Newtonsoft.Json.JsonConvert.DeserializeObject<T>(text);
    internal static string Serialize(object value) => Newtonsoft.Json.JsonConvert.SerializeObject(value);
}
#endif
