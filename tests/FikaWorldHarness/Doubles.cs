using System.Runtime.CompilerServices;
using Orbit.Fika;
namespace UnityEngine {
 public struct Vector3(float a,float b,float c) {public float x=a,y=b,z=c;public static float Distance(Vector3 a,Vector3 b)=>MathF.Sqrt((a.x-b.x)*(a.x-b.x)+(a.y-b.y)*(a.y-b.y)+(a.z-b.z)*(a.z-b.z));}
 public struct Quaternion(float a,float b,float c,float d) {public float x=a,y=b,z=c,w=d;}
 public class Transform {public Vector3 position;public Quaternion rotation=new(0,0,0,1);}
 public class GameObject {public bool activeSelf=true;public void SetActive(bool v)=>activeSelf=v;}
 public static class Time {public static float time;}
 public static class Mathf {public static float Max(float a,float b)=>Math.Max(a,b);}
}
namespace BepInEx.Logging {public class ManualLogSource {public List<string> Lines=new();public void LogDebug(object s)=>Lines.Add(s.ToString());public void LogInfo(object s)=>Lines.Add(s.ToString());public void LogWarning(object s)=>Lines.Add(s.ToString());}}
namespace Orbit {public static class Log {public static int Warnings;public static void Warning(string s)=>Warnings++;}}
namespace Comfort.Common {public static class Singleton<T> {public static T Instance;}}
namespace EFT {public enum EDamageType {Undefined,Bullet}}
namespace EFT.Interactive {
 public enum EExfiltrationStatus:byte {NotPresent=1,UncompleteRequirements,Countdown,RegularMode,Pending,AwaitsManualActivation,Hidden}
 public enum EExfiltrationType {Individual,SharedTimer}
 public class ExitSettings {public string Name="car";public EExfiltrationType ExfiltrationType=EExfiltrationType.SharedTimer;public int StartTime;}
 public class ExfiltrationPoint {
  public ExitSettings Settings=new();public float ExfiltrationStartTime;public int NativeBroadcasts,Transitions,Payments=1;public bool Counting;
  public event Action<ExfiltrationPoint,EExfiltrationStatus> OnStatusChanged;
  private EExfiltrationStatus _status=EExfiltrationStatus.UncompleteRequirements;
  public EExfiltrationStatus Status {get=>_status;set {
   if(value!=EExfiltrationStatus.Countdown)ExfiltrationStartTime=-float.Epsilon;
   if(value==_status)return;
   var old=_status;_status=value;Transitions++;
   // Fika manager subscribes before ORBIT, with this exact countdown sentinel contract.
   if(Counting&&value!=EExfiltrationStatus.Countdown){ExfiltrationStartTime=-100;Counting=false;}
   if(!Counting&&value==EExfiltrationStatus.Countdown){if(ExfiltrationStartTime<=0&&ExfiltrationStartTime>-90){NativeBroadcasts++;ExfiltrationStartTime=Clock.PastTime;}Counting=true;}
   OnStatusChanged?.Invoke(this,old);
  }}
 }
 public static class Clock {public static float PastTime;}
}
namespace CommonAssets.Scripts.Game {public class ExfiltrationController {public static ExfiltrationController Instance;public EFT.Interactive.ExfiltrationPoint[] ExfiltrationPoints;}}
namespace Fika.Core.Main.GameMode {
 public interface IFikaGame {GameController GameController {get;}}
 public class GameController {public GameInstance GameInstance=new();}
 public class GameInstance {public float PastTime=>EFT.Interactive.Clock.PastTime;}
 public class TestGame:IFikaGame {public GameController GameController {get;}=new();}
}
namespace Fika.Core.Networking.LiteNetLib {public enum DeliveryMethod {ReliableOrdered} public class NetPeer {public int Id;}}
namespace Fika.Core.Networking.LiteNetLib.Utils {
 public interface INetSerializable {void Serialize(NetDataWriter w);void Deserialize(NetDataReader r);}
 public class NetDataWriter {readonly MemoryStream ms=new();public byte[] Data=>ms.ToArray();BinaryWriter W=>new(ms,System.Text.Encoding.UTF8,true);public void Put(byte x)=>W.Write(x);public void Put(string x)=>W.Write(x);public void Put(ulong x)=>W.Write(x);public void Put(float x)=>W.Write(x);public void Put(int x)=>W.Write(x);}
 public class NetDataReader(byte[] bytes) {readonly BinaryReader r=new(new MemoryStream(bytes));public byte GetByte()=>r.ReadByte();public int GetInt()=>r.ReadInt32();public ulong GetULong()=>r.ReadUInt64();public float GetFloat()=>r.ReadSingle();public string GetString(int max=65535)=>r.ReadString();public T GetEnum<T>() where T:unmanaged,Enum=>(T)Enum.ToObject(typeof(T),r.ReadByte());}
}
namespace Fika.Core.Networking {
 using LiteNetLib;using LiteNetLib.Utils;
 internal interface IFikaNetworkManager {void RegisterPacket<T,U>(Action<T,U> a) where T:INetSerializable,new();void UnregisterPacket<T>();void SendDataToPeer<T>(ref T p,DeliveryMethod d,NetPeer peer) where T:INetSerializable;void SendData<T>(ref T p,DeliveryMethod d) where T:INetSerializable;}
 internal class FakeNetwork:IFikaNetworkManager {
  internal List<(OrbitWorldPacket packet,NetPeer peer)> Sent=new();internal List<string> Order=new();internal bool Throw;
  internal Action<OrbitWorldPacket,NetPeer> Receiver;
  public void RegisterPacket<T,U>(Action<T,U> a) where T:INetSerializable,new()=>Receiver=(p,peer)=>a((T)(object)p,(U)(object)peer);
  public void UnregisterPacket<T>()=>Receiver=null;
  public void SendDataToPeer<T>(ref T p,DeliveryMethod d,NetPeer peer) where T:INetSerializable {if(Throw)throw new IOException("network unavailable");var packet=(OrbitWorldPacket)(object)p;Sent.Add((packet,peer));Order.Add(packet.Kind.ToString());}
  public void SendData<T>(ref T p,DeliveryMethod d) where T:INetSerializable=>SendDataToPeer(ref p,d,null);
  internal void Receive(OrbitWorldPacket p,NetPeer peer=null)=>Receiver?.Invoke(p,peer);
 }
 internal class FikaServer:FakeNetwork {}
}
namespace Fika.Core.Main.Players {
 public class SnapshotBuffer {public bool Cleared;public void Clear()=>Cleared=true;}
 public class FikaPlayer {
  public string ProfileId="bot";public int NetId=7;public UnityEngine.Transform Transform=new();public UnityEngine.GameObject gameObject=new();public UnityEngine.Vector3 Position=>Transform.position;
  public SnapshotBuffer Snapshotter=new();public static Action NativeDeath;
  [MethodImpl(MethodImplOptions.NoInlining)] public void SetupCorpseSyncPacket(object packet){NativeDeath?.Invoke();}
  public void Teleport(UnityEngine.Vector3 p){Transform.position=p;}
 }
 public class FikaBot:FikaPlayer {}
 public class ObservedPlayer:FikaPlayer {
  public UnityEngine.Vector3 BodyPosition;public int Bodies;
  [MethodImpl(MethodImplOptions.NoInlining)] public void OnDead(EFT.EDamageType d){BodyPosition=Position;Bodies++;}
 }
}
namespace Fika.Core.Networking.Packets.Generic.SubPackets {
 public class ExfilCountdown {
  public string ExfilName;public int Executions;
  [MethodImpl(MethodImplOptions.NoInlining)] public void Execute(){Executions++;var point=CommonAssets.Scripts.Game.ExfiltrationController.Instance.ExfiltrationPoints.Single(p=>p.Settings.Name==ExfilName);point.ExfiltrationStartTime=EFT.Interactive.Clock.PastTime;point.Status=EFT.Interactive.EExfiltrationStatus.Countdown;}
 }
}
namespace Fika.Core.Networking.Packets.World {
 public static class RequestSubPackets {
  public class ExfiltrationRequest {
   public byte[] Data;
   [MethodImpl(MethodImplOptions.NoInlining)] public void HandleResponse(){var reader=new LiteNetLib.Utils.NetDataReader(Data);var count=reader.GetInt();for(int i=0;i<count;i++){var id=reader.GetString();var status=reader.GetEnum<EFT.Interactive.EExfiltrationStatus>();var settings=reader.GetInt();var start=status==EFT.Interactive.EExfiltrationStatus.Countdown?reader.GetInt():-1;var p=CommonAssets.Scripts.Game.ExfiltrationController.Instance.ExfiltrationPoints.FirstOrDefault(p=>p.Settings.Name==id);if(p!=null){p.Status=status;p.Settings.StartTime=settings;if(start>0)p.ExfiltrationStartTime=start;}}}
  }
 }
}
namespace Fika.Core.Modding.Events {
 using Fika.Core.Networking;using Fika.Core.Networking.LiteNetLib;
 public class FikaEvent {}
 internal class FikaNetworkManagerCreatedEvent(IFikaNetworkManager n):FikaEvent {public IFikaNetworkManager Manager=n;}
 internal class FikaNetworkManagerDestroyedEvent(IFikaNetworkManager n):FikaEvent {public IFikaNetworkManager Manager=n;}
 internal class PeerConnectedEvent(NetPeer p,IFikaNetworkManager n):FikaEvent {public NetPeer Peer=p;public IFikaNetworkManager NetworkManager=n;}
 internal class PeerDisconnectedEvent(NetPeer p,IFikaNetworkManager n):FikaEvent {public NetPeer Peer=p;public IFikaNetworkManager NetworkManager=n;}
}
namespace Fika.Core.Modding {
 public static class FikaEventDispatcher {
  private static Action<Events.FikaEvent> subscribers;
  public static Exception SubscribeError;
  public static event Action<Events.FikaEvent> OnFikaEvent {
   add { if(SubscribeError != null) throw SubscribeError; subscribers += value; }
   remove { subscribers -= value; }
  }
  public static void Dispatch(Events.FikaEvent e)=>subscribers?.Invoke(e);
  public static int Subscribers=>subscribers?.GetInvocationList().Length??0;
 }
}
