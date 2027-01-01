using System;
using System.Runtime.InteropServices;
namespace UnityEngine {
 public struct Vector3(float x,float y,float z) {public float x=x,y=y,z=z; public float sqrMagnitude=>x*x+y*y+z*z; public static Vector3 operator+(Vector3 a,Vector3 b)=>new(a.x+b.x,a.y+b.y,a.z+b.z);public static Vector3 operator-(Vector3 a,Vector3 b)=>new(a.x-b.x,a.y-b.y,a.z-b.z);public static float Distance(Vector3 a,Vector3 b)=>MathF.Sqrt((a-b).sqrMagnitude);}
 public static class Mathf {public static float Min(float a,float b)=>MathF.Min(a,b);public static int Min(int a,int b)=>Math.Min(a,b);public static float Max(float a,float b)=>MathF.Max(a,b);public static int Max(int a,int b)=>Math.Max(a,b);public static float Clamp(float x,float a,float b)=>Math.Clamp(x,a,b);public static int Clamp(int x,int a,int b)=>Math.Clamp(x,a,b);public static float Sqrt(float x)=>MathF.Sqrt(x);public static float InverseLerp(float a,float b,float x)=>Clamp((x-a)/(b-a),0,1);public static float Lerp(float a,float b,float t)=>a+(b-a)*Clamp(t,0,1);}
 public static class Random {static System.Random r=new(1);public static void InitState(int seed)=>r=new(seed);public static float value=>(float)r.NextDouble();public static float Range(float a,float b)=>a+value*(b-a);public static int Range(int a,int b)=>r.Next(a,b);}
 public static class Time {public static float time;}
 public static class AudioSettings {public static double dspTime=>Time.time;}
 public class AudioSource {public float pitch=1;}
}
public class SoundBank {public float ClipLength=1.6f,Rolloff=1500;}
public class WeaponSoundPlayer {public bool IsAutoWeapon,IsSilenced;public SoundBank Body=new(),BodySilenced=new(),Tail=new(),TailSilenced=new();}
public class BetterSource {
#if SPT5
 public UnityEngine.AudioSource Source1=new();
#else
 public UnityEngine.AudioSource source1=new();
#endif
 public int Stops;public double End;public void Stop(float delay)=>Stops++;public void SetScheduledEndTime(double t)=>End=t;
}
#if SPT5
public struct PlayOptions { public static PlayOptions Default => new(); public float volume; }
#endif
public class BetterAudio {
 public List<(float time,UnityEngine.Vector3 pos,BetterSource source)> Played=new();
#if SPT5
 public BetterSource PlayAtPoint(UnityEngine.Vector3 pos,SoundBank bank,ref PlayOptions options) {
  var distance=UnityEngine.Vector3.Distance(pos,Comfort.Common.Singleton<EFT.GameWorld>.Instance.MainPlayer.Position);
#else
 public BetterSource PlayAtPoint(UnityEngine.Vector3 pos,SoundBank bank,float distance,float volume) {
#endif
  if(distance>bank.Rolloff)return null;
  var s=new BetterSource();Played.Add((UnityEngine.Time.time,pos,s));return s;
 }
}
namespace EFT.InventoryLogic {
 public class Weapon {public enum EFireMode {fullauto,burst,single} public TemplateData Template=new();public object[] Chambers=new object[1];public int ChamberAmmoCount=1;public Magazine Magazine=new();public Magazine GetCurrentMagazine()=>Magazine;}
 public class Magazine {public int Count=5,MaxCount=5;}
 public class TemplateData {public Weapon.EFireMode[] weapFireType=[Weapon.EFireMode.single];public bool BoltAction;public float bFirerate=30,SingleFireRate=240;}
}
namespace EFT {
 public class Health {public bool IsAlive=true;}
 public class Player {private static int nextId;public int PlayerId=++nextId;public string ProfileId;public UnityEngine.Vector3 Position;public Health HealthController=new();public Hands HandsController=new();
#if SPT5
  public int RaidId;
#endif
 }
 public class Hands {public object Item=new InventoryLogic.Weapon();}
 public class BotOwner {public Player GetPlayer;public bool IsDead;}
 public interface IObserverToPlayerBridge { WeaponSoundPlayer WeaponSoundPlayer { get; } }
 public class Bridge : IObserverToPlayerBridge { public WeaponSoundPlayer WeaponSoundPlayer { get; } = new(); }
 public class GameWorld {
  public Player MainPlayer=new(){ProfileId="human"};
  public Dictionary<string,Player> Players=new();
  public Dictionary<string,Bridge> Bridges=new();
  public Player GetAlivePlayerByProfileID(string p)=>p!=null&&Players.TryGetValue(p,out var x)?x:null;
#if SPT5
  public IObserverToPlayerBridge GetAlivePlayerBridgeByRaidID(int id) {
   var player=Players.Values.FirstOrDefault(p=>p.RaidId==id);
   return player==null ? null : Bridges.GetValueOrDefault(player.ProfileId);
  }
#else
  public Bridge GetAlivePlayerBridgeByProfileID(string p)=>p!=null&&Bridges.TryGetValue(p,out var x)?x:null;
#endif
 }
}
namespace Comfort.Common {public static class Singleton<T> {public static T Instance;}}
namespace BepInEx.Logging {public class ManualLogSource {public void LogInfo(object x){} public void LogError(object x){}}}
namespace BepInEx {
 [AttributeUsage(AttributeTargets.Class)] public class BepInPlugin(string a,string b,string c):Attribute{}
 [AttributeUsage(AttributeTargets.Class,AllowMultiple=true)] public class BepInDependency:Attribute {public BepInDependency(string a){}public BepInDependency(string a,string b){}}
 public class BaseUnityPlugin {public Logging.ManualLogSource Logger=new();}
}
namespace Fika.Core.Networking.LiteNetLib {public enum DeliveryMethod {ReliableUnordered,ReliableOrdered}}
namespace Fika.Core.Networking.LiteNetLib.Utils {
 public interface INetSerializable {void Serialize(NetDataWriter w);void Deserialize(NetDataReader r);}
 public class NetDataWriter {public MemoryStream Stream=new();public void Put(string s)=>new BinaryWriter(Stream).Write(s);public void PutUnmanaged<T>(T x) where T:unmanaged {Span<T> v=stackalloc T[1];v[0]=x;Stream.Write(MemoryMarshal.AsBytes(v));}public byte[] CopyData()=>Stream.ToArray();}
 public class NetDataReader(byte[] data) {MemoryStream stream=new(data);public int Position=>(int)stream.Position;public void SetPosition(int n)=>stream.Position=n;public int AvailableBytes=>(int)(stream.Length-stream.Position);public string GetString()=>new BinaryReader(stream).ReadString();public T GetUnmanaged<T>() where T:unmanaged {Span<byte>b=stackalloc byte[Marshal.SizeOf<T>()];stream.ReadExactly(b);return MemoryMarshal.Read<T>(b);}}
}
namespace Fika.Core.Networking {
 public interface IFikaNetworkManager {void RegisterPacket<T>(Action<T> a);void SendData<T>(ref T p,LiteNetLib.DeliveryMethod m,bool all);}
 public class FikaServer:IFikaNetworkManager {public List<object> Sent=new();public List<LiteNetLib.DeliveryMethod> Methods=new();public void RegisterPacket<T>(Action<T> a){}public void SendData<T>(ref T p,LiteNetLib.DeliveryMethod m,bool all){Sent.Add(p);Methods.Add(m);}}
}
namespace Fika.Core.Modding.Events {public abstract class FikaEvent { }
 public class FikaNetworkManagerCreatedEvent : FikaEvent {public Networking.IFikaNetworkManager Manager;}public class FikaNetworkManagerDestroyedEvent : FikaEvent { public Networking.IFikaNetworkManager Manager; }}
namespace Fika.Core.Modding {public static class FikaEventDispatcher {public static event Action<Events.FikaEvent> OnFikaEvent;}}
namespace Orbit {public static class Plugin {public const string PluginGuid="orbit",OrbitVersion="3.0.0",ReleaseVersion=OrbitVersion+"-test";}public static class Log {public static void Debug(string x){}}}
namespace Orbit.Fika {public class ScopeSyncBridge(BepInEx.Logging.ManualLogSource log){public void Tick(){}public void Dispose(){}}public class WorldSyncBridge(BepInEx.Logging.ManualLogSource l) { public void Dispose(){} public void Tick(){} } public class DoorSyncBridge(BepInEx.Logging.ManualLogSource l,ScopeSyncBridge s, WorldSyncBridge w){public void Tick(){}public void Dispose(){}}}
namespace Orbit.Helpers {public static class Log {public static void Debug(string x){}}public enum TransitionPhase {GhostShots,GhostAudioTail,GhostAudioPlay}public static class TransitionPerformance {public static IDisposable Measure(TransitionPhase p)=>new Empty();class Empty:IDisposable{public void Dispose(){}}}}
namespace Orbit.Systems {
 public partial class DormancySystem {
  private EFT.GameWorld _gameWorld=Comfort.Common.Singleton<EFT.GameWorld>.Instance;
  private List<PendingShot> _pendingShots=new();private int _windowShotsPlayed,_windowShotsDropped;
  private List<ActiveGhostFight> _activeFights=new();
  private class ActiveGhostFight {public string AudioId;public HashSet<string> AudioShooters=new();}
  private class Agent {public EFT.Player Player;}
  private class GhostUnit {public List<Agent> Agents=new();public List<EFT.BotOwner> VanillaBots=new();}
  public static HashSet<string> Dormant=new();public static bool IsDormantProfile(string p)=>Dormant.Contains(p);
  private float MinSqrDistanceToHumans(UnityEngine.Vector3 p)=>p.sqrMagnitude;
  public int Count=>_pendingShots.Count;public int Played=>_windowShotsPlayed;
  public WeaponSoundPlayer Sound(string profile)=>WeaponSoundFromProfile(profile);
  public void Add(string id,string profile,WeaponSoundPlayer sound,Api.GhostWeaponProfile weapon,params float[] times){
   var fight=_activeFights.Find(f=>f.AudioId==id);if(fight==null){fight=new(){AudioId=id};_activeFights.Add(fight);}fight.AudioShooters.Add(profile);
   QueueShooterShots(sound,weapon,new(){ProfileId=profile,ShotTimes=times.ToList()},id);
  }
  public void Tick()=>PumpGhostFightShots();public void Cancel(string id,string p=null)=>StopFightSounds(id,p);public void Removed(string p)=>CancelGhostShooter(p);
 }
}

namespace Orbit.Fika { internal static class FikaPatchCleanup { internal static void Unregister<T>(ref global::Fika.Core.Networking.IFikaNetworkManager manager, BepInEx.Logging.ManualLogSource log) => manager=null; } }
