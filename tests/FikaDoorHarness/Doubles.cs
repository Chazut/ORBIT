using System.Runtime.CompilerServices;
using Orbit.Fika;
namespace UnityEngine {
 public struct Vector3 {public float x,y,z;public static float Distance(Vector3 a,Vector3 b)=>MathF.Sqrt((a.x-b.x)*(a.x-b.x)+(a.y-b.y)*(a.y-b.y)+(a.z-b.z)*(a.z-b.z));}
 public class Transform {public Vector3 position;}
 public static class Time { public static float time; }
 public static class Mathf { public static float Min(float a,float b)=>Math.Min(a,b); public static float Abs(float v)=>Math.Abs(v); public static float DeltaAngle(float a,float b) { var d=(b-a)%360; if(d>180)d-=360;if(d< -180)d+=360;return d;} }
}
namespace BepInEx.Logging {
 public class ManualLogSource { public List<string> Lines=new(); public void LogDebug(object s)=>Lines.Add(s.ToString()); public void LogInfo(object s)=>Lines.Add(s.ToString()); public void LogWarning(object s)=>Lines.Add(s.ToString()); }
}
namespace Comfort.Common { public static class Singleton<T> { public static T Instance; } }
namespace EFT {
 public enum EInteractionType { Open,Close,Unlock }
 public class InteractionResult { public InteractionResult(EInteractionType t=EInteractionType.Open){} }
 public class GameWorld { public Dictionary<string,EFT.Interactive.WorldInteractiveObject> Doors=new(); public EFT.Interactive.WorldInteractiveObject FindDoor(string id)=>Doors.GetValueOrDefault(id); }
}
namespace EFT.Interactive {
 public class Switch:WorldInteractiveObject { public bool Operatable=true;public int Locks,Interactions;public void LockForInteraction(){Locks++;}public void Interact(EFT.InteractionResult r){Interactions++;DoorState=EDoorState.Open;} }
 public enum EDoorState : byte { None=0, Shut=1, Open=2, Locked=4, Interacting=8, Breaching=16 }
 public class WorldInteractiveObject {
  public class InteractionState { public bool Break {get;set;} public EDoorState ResultState {get;set;} public float Duration, ResultAngle; }
#if SPT5
  public InteractionState _interaction { get; set; } = new();
#else
  protected InteractionState _interaction=new();
#endif
  public UnityEngine.Transform transform=new(); public int GetInstanceID()=>GetHashCode();
  public string Id="door"; public bool IsBroken; public bool isActiveAndEnabled=true;
#if !SPT5
  public bool ForceLocalInteraction;
#endif
  public EDoorState DoorState=EDoorState.Shut; public float CurrentAngle;
  public int Stops,Restores; public bool PendingUnlock, PendingSwing;
  public bool BrokenInteraction=>_interaction.Break;
  public void StopAllCoroutines() { Stops++; PendingUnlock=PendingSwing=false; }
  public float GetAngle(EDoorState s)=>s==EDoorState.Open?90:0;
  public struct InteractiveObjectStatusInfo { public byte State;public bool IsBroken; }
  public void SetInitialSyncState(InteractiveObjectStatusInfo p) { Restores++; DoorState=(EDoorState)p.State;CurrentAngle=GetAngle(DoorState);if(p.IsBroken)IsBroken=true; }
  public void RunOldCoroutines() { if(PendingUnlock){DoorState=EDoorState.Shut;CurrentAngle=0;} if(PendingSwing&&!_interaction.Break)CurrentAngle=-90; }
 }
 public class Door:WorldInteractiveObject { }
 public class LootableContainer:WorldInteractiveObject { }
}
namespace EFT.GlobalEvents {
 public static class GlobalEventsController {public static int Calls; public static T CreateEvent<T>() where T:new()=>new(); }
 public class InteractiveObjectInteractionResultEvent {public void Invoke(EFT.Interactive.Door d,EFT.Interactive.EDoorState s)=>GlobalEventsController.Calls++;}
}
namespace Fika.Core.Networking.LiteNetLib {public enum DeliveryMethod { ReliableOrdered } public class NetPeer {public int Id;} }
namespace Fika.Core.Networking.LiteNetLib.Utils {
 public interface INetSerializable {void Serialize(NetDataWriter w);void Deserialize(NetDataReader r);}
 public class NetDataWriter {readonly MemoryStream ms=new(); public byte[] Data=>ms.ToArray(); BinaryWriter W=>new(ms,System.Text.Encoding.UTF8,true); public void Put(byte x)=>W.Write(x);public void Put(string x)=>W.Write(x);public void Put(ulong x)=>W.Write(x);public void Put(float x)=>W.Write(x);public void Put(bool x)=>W.Write(x);}
 public class NetDataReader(byte[] data) {readonly BinaryReader r=new(new MemoryStream(data)); public byte GetByte()=>r.ReadByte(); public string GetString(int max) {var s=r.ReadString();return s.Length>max?"":s;}public ulong GetULong()=>r.ReadUInt64();public float GetFloat()=>r.ReadSingle();public bool GetBool()=>r.ReadBoolean();}
}
namespace Fika.Core.Networking {
 using Fika.Core.Networking.LiteNetLib;using Fika.Core.Networking.LiteNetLib.Utils;
 public interface IFikaNetworkManager {void RegisterPacket<T,U>(Action<T,U> receive) where T:INetSerializable,new();void UnregisterPacket<T>();void SendDataToPeer<T>(ref T packet,DeliveryMethod method,NetPeer peer) where T:INetSerializable;void SendData<T>(ref T packet,DeliveryMethod method,bool broadcast=false) where T:INetSerializable;}
 internal class FakeNetwork:IFikaNetworkManager {
  internal List<(OrbitDoorPacket packet,NetPeer peer)> Sent=new(); internal Action<OrbitDoorPacket,NetPeer> Receiver;
  public void RegisterPacket<T,U>(Action<T,U> r) where T:INetSerializable,new() {Receiver=(p,peer)=>r((T)(object)p,(U)(object)peer);}
  public void UnregisterPacket<T>()=>Receiver=null;
  public void SendDataToPeer<T>(ref T p,DeliveryMethod m,NetPeer peer) where T:INetSerializable=>Sent.Add(((OrbitDoorPacket)(object)p,peer));
  public void SendData<T>(ref T p,DeliveryMethod m,bool b=false) where T:INetSerializable=>Sent.Add(((OrbitDoorPacket)(object)p,null));
  internal void Receive(OrbitDoorPacket p,NetPeer peer=null)=>Receiver?.Invoke(p,peer);
 }
 internal class FikaServer:FakeNetwork { }
}
namespace Fika.Core.Main.Players {
 using EFT;using EFT.Interactive;
 public class FikaPlayer {
  [MethodImpl(MethodImplOptions.NoInlining)] public virtual void ExecuteInteraction(WorldInteractiveObject door,InteractionResult result) {door.DoorState=EDoorState.Interacting;}
  [MethodImpl(MethodImplOptions.NoInlining)] public virtual void StartInteraction(WorldInteractiveObject interactiveObject,InteractionResult result,Action callback) {interactiveObject.DoorState=EDoorState.Interacting;}
 }
 public class ObservedPlayer:FikaPlayer {
  [MethodImpl(MethodImplOptions.NoInlining)] public override void ExecuteInteraction(WorldInteractiveObject door,InteractionResult result) {door.DoorState=EDoorState.Interacting;}
  [MethodImpl(MethodImplOptions.NoInlining)] public override void StartInteraction(WorldInteractiveObject interactiveObject,InteractionResult result,Action callback) {interactiveObject.DoorState=EDoorState.Interacting;}
 }
}
namespace Fika.Core.Modding.Events {
 using EFT;using Fika.Core.Networking;using Fika.Core.Networking.LiteNetLib;
 public class FikaEvent {}
 public class FikaNetworkManagerCreatedEvent(IFikaNetworkManager n):FikaEvent {public IFikaNetworkManager Manager=n;}
 public class FikaNetworkManagerDestroyedEvent(IFikaNetworkManager n):FikaEvent {public IFikaNetworkManager Manager=n;}
 public class GameWorldStartedEvent(GameWorld w):FikaEvent {public GameWorld GameWorld=w;}
 public class PeerConnectedEvent(NetPeer p,IFikaNetworkManager n):FikaEvent {public NetPeer Peer=p;public IFikaNetworkManager NetworkManager=n;}
 public class PeerDisconnectedEvent(NetPeer p,IFikaNetworkManager n):FikaEvent {public NetPeer Peer=p;public IFikaNetworkManager NetworkManager=n;}
}
namespace Fika.Core.Modding {
 using Fika.Core.Modding.Events;
 public static class FikaEventDispatcher {public static event Action<FikaEvent> OnFikaEvent;public static void Dispatch(FikaEvent e)=>OnFikaEvent?.Invoke(e);public static int Subscribers=>OnFikaEvent?.GetInvocationList().Length??0;}
}
