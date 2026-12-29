global using Object = UnityEngine.Object;
using System.Collections;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
#if SPT5
using SPTushonka.Reflection.Patching;
#else
using SPT.Reflection.Patching;
#endif
using UnityEngine;

namespace UnityEngine {
 public class Object {public static EFT.Interactive.WorldInteractiveObject[] Scene=[]; public static T[] FindObjectsOfType<T>()=>Scene.OfType<T>().ToArray();}
 public class Transform
 {
    public Vector3 position;
    public Transform parent;
    public string name;
    public Collider collider;
    public List<Transform> Children = new();
    public int childCount => Children.Count;
    public Transform GetChild(int i) => Children[i];
    public T GetComponent<T>() where T:class => collider as T;
 }
 public struct Vector3(float x,float y,float z) {public float x=x,y=y,z=z;public static Vector3 up=>new(0,1,0);public float sqrMagnitude=>x*x+y*y+z*z; public static Vector3 operator +(Vector3 a,Vector3 b)=>new(a.x+b.x,a.y+b.y,a.z+b.z); public static Vector3 operator -(Vector3 a,Vector3 b)=>new(a.x-b.x,a.y-b.y,a.z-b.z);public static Vector3 operator *(Vector3 a,float k)=>new(a.x*k,a.y*k,a.z*k);}
 public struct Bounds {public Vector3 center,extents; public Vector3 ClosestPoint(Vector3 p)=>new(Math.Clamp(p.x,center.x-extents.x,center.x+extents.x),Math.Clamp(p.y,center.y-extents.y,center.y+extents.y),Math.Clamp(p.z,center.z-extents.z,center.z+extents.z));}
 public class Collider {public Bounds bounds;public bool isTrigger;public bool enabled=true;}
 public static class Mathf {public static float Sqrt(float v)=>MathF.Sqrt(v);public static int FloorToInt(float v)=>(int)MathF.Floor(v);}
 public static class Time {public static float time;}
 public static class Physics {public static int Writes; static readonly Dictionary<(Collider,Collider),bool> Pairs=new();public static bool GetIgnoreCollision(Collider a,Collider b)=>Pairs.GetValueOrDefault((a,b));public static void IgnoreCollision(Collider a,Collider b,bool ignore=true){Writes++;Pairs[(a,b)]=ignore;}}
}
public static class PhysicsExtensions {static readonly Dictionary<(Collider,Collider),bool> Pairs=new();public static bool GetIgnoreCollision(Collider a,Collider b)=>Pairs.GetValueOrDefault((a,b));public static void IgnoreCollision(Collider a,Collider b,bool ignore=true){Pairs[(a,b)]=ignore;Physics.IgnoreCollision(a,b,ignore);}}
namespace Comfort.Common {public static class Singleton<T> {public static T Instance;}}
internal static class HarmonyAdapter
{
    internal static void Install(ModulePatch patch)
    {
        var type = patch.GetType();
        var methods = type.GetMethods(BindingFlags.Static | BindingFlags.Public);
        var pre = methods.SingleOrDefault(m => m.IsDefined(typeof(PatchPrefixAttribute)));
        var post = methods.Single(m => m.IsDefined(typeof(PatchPostfixAttribute)));
        new Harmony(type.FullName).Patch(patch.TargetForTests(), pre == null ? null : new HarmonyMethod(pre), new HarmonyMethod(post));
    }
}
namespace EFT {
 public enum EPlayerState {None,DoorInteraction,BreachDoor}
 public enum EInteractionType {Open,Close}
 public class Controller {public Collider Collider=new();public Collider GetCollider()=>Collider;}
 public class Pom {public Collider Collider=new();}
 public class State {public EPlayerState Name;}
 public class Health {public bool IsAlive=true;}
 public class Player {public Controller CharacterController;public Pom POM;public MovementContext MovementContext;public State CurrentManagedState=new();public Health HealthController=new();public Vector3 Position;public bool Execute=true;public Player(){MovementContext=new();CharacterController=MovementContext.CharacterController;POM=MovementContext.POM;}public void ExecuteInteraction(Interactive.Door d,EInteractionType type){if(!Execute)return;d.DoorState=type==EInteractionType.Open?Interactive.EDoorState.Interacting:Interactive.EDoorState.Shut;}}
 public class MovementContext {
  public Controller CharacterController=new();public Pom POM=new();
#if SPT5
  public Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<Collider> _coroutineColliders { get; set; } = Array.Empty<Collider>();
#else
  private Collider[] _coroutineColliders = Array.Empty<Collider>();
#endif
  private readonly HashSet<Collider> _ignoredColliders=new();public IEnumerator Pending;public int Added, Stops;public void StopAnyInteractions()=>Stops++;public void ResetCanUsePropState(){}
  [MethodImpl(MethodImplOptions.NoInlining)] public void IgnoreInteractionCollision(Collider c2,bool ignore){if(ignore&&c2!=null){Added++;_ignoredColliders.Add(c2);Physics.IgnoreCollision(POM.Collider,c2);PhysicsExtensions.IgnoreCollision(CharacterController.GetCollider(),c2);return;}foreach(var c in _coroutineColliders){Physics.IgnoreCollision(POM.Collider,c,false);PhysicsExtensions.IgnoreCollision(CharacterController.GetCollider(),c,false);}_coroutineColliders=_ignoredColliders.ToArray();_ignoredColliders.Clear();Pending=UnignoreCollision();}
  [MethodImpl(MethodImplOptions.NoInlining)] public IEnumerator UnignoreCollision(){yield return "half second";foreach(var c in _coroutineColliders){Physics.IgnoreCollision(POM.Collider,c,false);PhysicsExtensions.IgnoreCollision(CharacterController.GetCollider(),c,false);}}
 }
 public class Mover {public void SetTargetMoveSpeed(float s){}}
 public class Bot {public bool IsDead;public Mover Mover=new();public void Sprint(bool v){}public void SetPose(float v){}}
}
namespace EFT.Interactive {
 public enum EDoorState {Shut,Locked,Interacting,Open,Breaching}
 public class WorldInteractiveObject:UnityEngine.Object {public Collider Collider=new();public Transform transform=new();public string Id=Guid.NewGuid().ToString();EDoorState _state;public int Subscribers=>OnDoorStateChanged?.GetInvocationList().Length??0;public event Action<WorldInteractiveObject,EDoorState,EDoorState> OnDoorStateChanged;public EDoorState DoorState{get=>_state;set{var old=_state;_state=value;OnDoorStateChanged?.Invoke(this,old,value);}}}
 public class Door:WorldInteractiveObject {public bool enabled=true,Operatable=true;public bool Accept=true;public int GetInstanceID()=>GetHashCode();public static bool PermitOpen=true;public static int NativeCalls;public struct Result {public string Error;public bool Succeeded;public EInteractionType Value;}public static Result Interact(Player p,Door d,EInteractionType t)=>new(){Succeeded=d.Accept,Value=t};public static Result Interact(Player p,EInteractionType t){ NativeCalls++; return new(){Succeeded=PermitOpen,Error=PermitOpen?null:"busy",Value=t}; }}
}
namespace Orbit {public static class Log {public static readonly List<string> Lines=[];public static void Debug(string s)=>Lines.Add(s);public static void Info(string s)=>Lines.Add(s);public static void Warning(string s)=>Lines.Add(s);}}
namespace Orbit.Helpers {public enum TransitionPhase{DoorSync}public static class TransitionPerformance {public static IDisposable Measure(TransitionPhase p)=>new Empty();class Empty:IDisposable{public void Dispose(){}}}public static class DoorNavMesh {public static bool IsCarverOpened(int id)=>false;}}
namespace Orbit.Core {public class OrbitManager {public Orbit.Systems.DoorSystem DoorSystem;}}
namespace Orbit.Api {public static class OrbitDoorEvents {public enum Operation{Open,Close}public static int Count;public static void Raise(EFT.Interactive.Door d,Operation op)=>Count++;}}
namespace Orbit.Entities {
 public enum HardStuckStatus{None,RePath}
 public class Resettable {public int Resets;public void Reset()=>Resets++;}
 public class Soft:Resettable {public float LastUpdate,LastSpeed,Timer;public Vector3 LastPosition;public new void Reset(){base.Reset();Timer=0;}}
 public class Hard {public HardStuckStatus Status;public float Timer,LastUpdate;public Resettable PositionHistory=new(),AverageSpeed=new();}
 public class Stuck {public Soft Soft=new();public Hard Hard=new();public Resettable TravelProgress=new();public float IdleRescueSince,SpawnIslandDisconnectedSince;public bool IdleRescueIntent;}
 public class Movement {public float DoorInteractHoldUntil=-1,NextDoorCloseGuardLog;internal Orbit.Systems.DoorRecoveryWindow DoorRecovery=new();internal Orbit.Systems.NearbyDoorCache GhostDoors=new();}
 public class Agent {public int Id;public bool IsActive=true,IsDormant;public EFT.Player Player=new();public EFT.Bot Bot=new();public Movement Movement=new();public Stuck Stuck=new();public Vector3 Position=>Player.Position;public List<EFT.Interactive.Door> RecentOpenedDoors=[];public override string ToString()=>"Agent(test)";}
}
namespace Orbit.Systems {
 public partial class MovementSystem {
  private readonly DoorSystem _doorSystem;private readonly List<Orbit.Entities.Agent> _recoveryAgents;private readonly List<EFT.Player> _humanPlayers;
  private readonly Dictionary<int,float> _doorInteractCooldown=new();private const float DoorInteractCooldownSeconds=1.5f,DoorInteractHoldSeconds=1.25f,CloseDoorBehindMinDistance=4,CloseDoorBehindMaxDistance=30;private const int MaxRecentOpenedDoors=10;
  public int Holds,Paused;public MovementSystem(DoorSystem system,List<Orbit.Entities.Agent> agents=null,List<EFT.Player> humans=null){_doorSystem=system;_recoveryAgents=agents??[];_humanPlayers=humans??[];}
  public bool Guard(Orbit.Entities.Agent a)=>HoldForDoorRecovery(a);public bool Open(Orbit.Entities.Agent a,EFT.Interactive.Door d)=>OpenDoor(a,d);
  private void HoldForDoorInteraction(Orbit.Entities.Agent a)=>Holds++;
  private void ObserveRescueProgress(Orbit.Entities.Agent a,bool paused=false){if(paused)Paused++;}
 }
}
