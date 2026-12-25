using UnityEngine;
namespace UnityEngine {
 public static class Time { public static float time; }
 public struct Vector3(float x,float y,float z) {
  public static Vector3 Lerp(Vector3 a, Vector3 b, float t) => a + (b-a) * Math.Clamp(t,0f,1f);
        public float x=x,y=y,z=z;public float sqrMagnitude=>x*x+y*y+z*z;public float magnitude=>MathF.Sqrt(sqrMagnitude);public Vector3 normalized=>magnitude>0?this*(1/magnitude):zero;
  public static Vector3 forward=>new(0,0,1);public static Vector3 up=>new(0,1,0);public static Vector3 down=>new(0,-1,0);public static Vector3 zero=>default;
  public static Vector3 operator +(Vector3 a,Vector3 b)=>new(a.x+b.x,a.y+b.y,a.z+b.z);
  public static Vector3 operator -(Vector3 a,Vector3 b)=>new(a.x-b.x,a.y-b.y,a.z-b.z);
  public static Vector3 operator *(Vector3 a,float f)=>new(a.x*f,a.y*f,a.z*f);
  public static float Distance(Vector3 a,Vector3 b)=>(a-b).magnitude;
  public static float Dot(Vector3 a,Vector3 b)=>a.x*b.x+a.y*b.y+a.z*b.z;
  public override string ToString()=>$"({x:F2},{y:F2},{z:F2})";
 }
 public static class Mathf {public static int Clamp(int x,int a,int b)=>Math.Clamp(x,a,b);public static int CeilToInt(float x)=>(int)MathF.Ceiling(x);public static float Min(float a,float b)=>MathF.Min(a,b);public const float PI=MathF.PI,Deg2Rad=MathF.PI/180f;public static float Abs(float n)=>MathF.Abs(n);public static float Max(float a,float b)=>MathF.Max(a,b);public static float Clamp(float n,float a,float b)=>Math.Clamp(n,a,b);public static float Cos(float n)=>MathF.Cos(n);public static float Sin(float n)=>MathF.Sin(n);}
 public struct Quaternion {
  public float x,y,z,w;
  public static Vector3 operator *(Quaternion q, Vector3 v) {
   var r=System.Numerics.Vector3.Transform(new System.Numerics.Vector3(v.x,v.y,v.z),new System.Numerics.Quaternion(q.x,q.y,q.z,q.w));
   return new(r.X,r.Y,r.Z);
  }
 }
 public static class LayerMask { public static int NameToLayer(string name)=>name=="LevelBorder"?16:-1; }
 public class Transform {public Quaternion rotation;public Vector3 position;public Vector3 lossyScale=new(1,1,1);public Vector3 up=Vector3.up;public Transform Parent;public Vector3 TransformPoint(Vector3 v)=>position+new Vector3(v.x*lossyScale.x,v.y*lossyScale.y,v.z*lossyScale.z);public bool IsChildOf(Transform t)=>this==t||Parent?.IsChildOf(t)==true;}
 public class Collider {public string name;public Transform transform=new();}
 public struct RaycastHit {public Collider collider;public Vector3 point,normal;public float distance;}
 public enum QueryTriggerInteraction {Ignore}
 public static class Physics {
  public static bool IgnoreBorder;
  public static bool GetIgnoreLayerCollision(int layer,int other)=>IgnoreBorder && other==16;
  public static int LastFloorMask;
  public static float Slope,FloorY,Ceiling=float.PositiveInfinity;public static bool Floor=true,Blocked,FullBuffer;public static int Rays,Spheres,Overlaps;public static Func<Vector3,bool> FloorAt;
  public static Func<Vector3,float,RaycastHit?> Support;
  public static Func<Vector3,bool> OccupiedAt;
  public static Func<Vector3,Vector3,bool> SegmentBlocked;
  public static Vector3 LastBottom,LastTop;public static float LastRadius;
  public static Vector3 Normal=>new Vector3(-Slope,1,0)*(1/MathF.Sqrt(1+Slope*Slope));
  public static void Reset(){IgnoreBorder=false;LastFloorMask=0;Slope=FloorY=0;Ceiling=float.PositiveInfinity;Floor=true;Blocked=FullBuffer=false;FloorAt=null;Support=null;OccupiedAt=null;SegmentBlocked=null;Rays=Spheres=Overlaps=0;}
  public static bool CheckSphere(Vector3 origin,float radius,int mask,QueryTriggerInteraction q) => Blocked || OccupiedAt?.Invoke(origin)==true;
  public static bool Raycast(Vector3 origin,Vector3 direction,float length,int mask,QueryTriggerInteraction q) => Raycast(origin,direction,out _,length,mask,q);
  public static bool Raycast(Vector3 origin,Vector3 direction,out RaycastHit hit,float length,int mask,QueryTriggerInteraction q) {
   Rays++;LastFloorMask=mask;if(Support!=null){var h=Support(origin,0);hit=h??default;return h.HasValue&&hit.distance<=length;}hit=default;if(!Floor||FloorAt?.Invoke(origin)==false)return false;
   float floor=FloorY+Slope*origin.x,t=origin.y-floor;if(t<0||t>length)return false;
   hit=new(){point=new(origin.x,floor,origin.z),normal=Normal,distance=t};return true;
  }
  public static bool SphereCast(Vector3 origin,float radius,Vector3 direction,out RaycastHit hit,float length,int mask,QueryTriggerInteraction q) {
   Spheres++;if(Support!=null){var h=Support(origin,radius);hit=h??default;return h.HasValue&&hit.distance<=length;}hit=default;if(!Floor||FloorAt?.Invoke(origin)==false)return false;
   var n=Normal;float floor=FloorY+Slope*origin.x,t=origin.y-floor-radius/n.y;if(t<0||t>length)return false;
   var center=origin+direction*t;hit=new(){distance=t,normal=n,point=center-n*radius};return true;
  }
  public static int OverlapCapsuleNonAlloc(Vector3 bottom,Vector3 top,float radius,Collider[] results,int mask,QueryTriggerInteraction q){
   LastBottom=bottom;LastTop=top;LastRadius=radius;
   Overlaps++;if(FullBuffer)return results.Length;
   var n=Normal;bool floor=Floor&&FloorAt?.Invoke(bottom)!=false&&Vector3.Dot(bottom-new Vector3(0,FloorY,0),n)<radius-.0001f;
   if(Blocked||OccupiedAt?.Invoke(bottom)==true||floor||MathF.Max(top.y,bottom.y)+radius>Ceiling){results[0]=new Collider();return 1;}return 0;
  }
  public static bool Linecast(Vector3 a,Vector3 b,int mask,QueryTriggerInteraction q)=>Blocked||SegmentBlocked?.Invoke(a,b)==true;
  public static bool Linecast(Vector3 a,Vector3 b,int mask)=>Blocked||SegmentBlocked?.Invoke(a,b)==true;
 }
}
namespace UnityEngine.AI {
 public struct NavMeshHit{public bool hit;public float distance;public Vector3 position;}
 public enum NavMeshPathStatus{PathComplete,PathPartial,PathInvalid}
 public class NavMeshPath{public NavMeshPathStatus status;public Vector3[] corners=Array.Empty<Vector3>();public int GetCornersNonAlloc(Vector3[] buffer){var count=Math.Min(buffer.Length,corners.Length);Array.Copy(corners,buffer,count);return count;}}
 public static class NavMesh{
  public const int AllAreas=-1;public static int Calls;public static bool Available=true;public static NavMeshPathStatus PathStatus=NavMeshPathStatus.PathComplete;
  public static Func<Vector3,float,Vector3?> Sampler;public static Func<Vector3,Vector3,Vector3[]> Router;
  public static bool SamplePosition(Vector3 pos,out NavMeshHit hit,float radius,int mask){Calls++;if(Sampler!=null){var v=Sampler(pos,radius);hit=new(){position=v??default};return v.HasValue;}var p=new Vector3(pos.x,Physics.FloorY+Physics.Slope*pos.x,pos.z);hit=new(){position=p};return Available&&MathF.Abs(pos.y-p.y)<=radius;}
  public static bool CalculatePath(Vector3 a,Vector3 b,int mask,NavMeshPath path){path.status=PathStatus;path.corners=Router?.Invoke(a,b)??new[]{a,b};return Available;}
 }
}
public class Controller {
 public Collider collider=new();public Vector3 center=new(0,.9f,0);public float height=1.8f,radius=.3f,slopeLimit=60;public Collider GetCollider()=>collider;
}
public enum EBotLinkResult { fail,superFail,complete,extraConnect }
public partial class BotMover {
 public int Stops,NativePlacements,Fallbacks,DirectWrites;public bool Pause,_linkedToNavmeshInitially;
 public bool LinkWorks;public void Stop(){Stops++;}
 public EFT.BotOwner _owner;public Vector3 _lastGoodCastPoint,_prevSuccessLinkedFrom,_prevLinkPos,PositionOnWayInner,_positionOnWayCasted,_prevOffsetGoodCasted;
 public float _lastGoodCastPointTime,_prevPosLinkedTime,_prevOffsetGoodCastedTime;
 public TestPath ActualPathController=new();
 [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
 public EBotLinkResult SetPlayerToNavMesh(Vector3 p){
  NativePlacements++;
  if(LinkWorks){_linkedToNavmeshInitially=true;_prevSuccessLinkedFrom=p;return EBotLinkResult.complete;}
  Fallbacks++;
#if SPT5
  if(!FindBetterPosition(p,out PositionOnWayInner))return EBotLinkResult.fail;
#else
  PositionOnWayInner=FindBetterPosition(p);
#endif
  _owner.GetPlayer.Teleport(PositionOnWayInner);
  // This write still happens if someone incorrectly tries to suppress only Teleport.
  _owner.GetPlayer.Position=PositionOnWayInner;DirectWrites++;return EBotLinkResult.superFail;
 }
 public void NativeTick(){if(_linkedToNavmeshInitially){_owner.GetPlayer.Position=_prevSuccessLinkedFrom;DirectWrites++;}SetPlayerToNavMesh(_owner.GetPlayer.Position);}
}
public class TestPath{public Vector3 CurrentCornerPoint,PrevCorner;}
public static class LayersMaskController { public const int HighPolyWithTerrainMask=1; }
namespace EFT {
 public class GameObject {public int layer;public bool activeSelf=true;}
 public class Context {public bool IsGrounded=true,IsInPronePose;public float FreefallTime;public int GroundMask=1;}
 public class Memory {public bool IsUnderFire;public object GoalEnemy;}
 public class Profile {public string Nickname="TestBot";}
 public class SteeringDouble { public Vector3 Forward; public float Speed; public void LookToDirection(Vector3 v,float speed){Forward=v;Speed=speed;} }
 public class BotOwner {
  public SteeringDouble Steering=new();
  internal Orbit.Brain.HandoffBrainOwner Brain=new();
  public Vector3 Position=>GetPlayer.Position;
  public bool IsDead;public Player GetPlayer;public Profile Profile=new();public GameObject gameObject=new();public Memory Memory=new();public BotMover Mover;
  public BotOwner(){GetPlayer=new Player();Mover=new(){_owner=this};}
 }
 public class Health{public bool IsAlive=true;}public class AiData{public bool IsAI=true;}public class Bone{public Transform Original=new();}public class Bones{public Bone Head=new();}
 public class Player {public GameObject gameObject=new();
  public Profile Profile=new(); public Transform Transform=>CharacterController.collider.transform;
  public Controller CharacterController=new();public Context MovementContext=new();public bool Busy;public int Teleports;public Health HealthController=new();public AiData AIData=new();public Bones PlayerBones=new();
  public Vector3 Position{get=>CharacterController.collider.transform.position;set=>CharacterController.collider.transform.position=value;}
  public void Teleport(Vector3 p){Position=p;Teleports++;}
 }
 public class GameWorld {public List<Player> AllAlivePlayersList=new();}
}
namespace Comfort.Common {public static class Singleton<T>{public static T Instance;}}
namespace Orbit.Navigation {public static class DangerZones{public static bool Inside;public static bool IsInside(Vector3 v)=>Inside;}}
namespace Orbit.Systems {
 public static class GhostBodyTransition{public static bool Busy(EFT.Player p)=>p.Busy;}
 public static class Log{public static List<string> Lines=new();public static void Debug(string s)=>Lines.Add(s);public static void Info(string s)=>Lines.Add(s);public static void Warning(string s)=>Lines.Add(s);}
}

namespace Orbit.Brain {
 internal sealed class HandoffBrain { internal event System.Action<AICoreLayer<BotLogicDecision>> OnLayerChangedTo; }
 internal sealed class HandoffBrainOwner { internal readonly HandoffBrain BaseBrain=new(); }
 internal sealed class HandoffOwnership {
  internal HandoffOwnership BotExclusions => this;
  internal bool IsCurrentLayer(EFT.BotOwner bot, object restore) => bot != null && restore != null;
 }
}
namespace Orbit.Api { internal static class OrbitBotControl { internal static bool IsBotExcluded(EFT.BotOwner bot)=>false; } }
namespace Orbit.Sain { internal static class GrenadeThreatReader { internal static void OnHandoff(Orbit.Brain.HandoffAgent agent,string layer) { } } }
