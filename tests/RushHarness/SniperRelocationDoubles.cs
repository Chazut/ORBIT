using Orbit.Entities;
using UnityEngine;
namespace UnityEngine {
 public struct Ray(Vector3 origin,Vector3 direction){public Vector3 origin=origin,direction=direction;}
 public class TerrainCollider : Collider {}
 public class Collider {public string name;public Transform transform=new();public GameObject gameObject=new();public Bounds bounds=new(new(100,0,0),new(1,1,1));}
}
namespace EFT {public class GameWorld {public List<Player> AllAlivePlayersList=new();}}
namespace Orbit.Navigation {public static class DangerZones {public static Func<Vector3,bool> Inside;public static bool IsInside(Vector3 p)=>Inside?.Invoke(p)==true;}}
namespace Orbit.Entities {
 public enum MovementStatus {Stopped,Moving,Failed}
 public class Movement {public float Pose;public float DoorInteractHoldUntil=-1;public Orbit.Systems.TravelMotion Travel;public MovementStatus Status;public int PathRevision;}
 public class Stuck {public Recovery Recovery=new();}
 public class Recovery {public int Recorded;public void RecordLocalRescue(Vector3 a,Vector3 b){Recorded++;}}
}
namespace Orbit.Systems {
 public static class OrbitMovementRecovery {public static int Invalidations;public static void InvalidateNativePosition(object mover,Vector3 position){Invalidations++;}}
 public class TravelMotion {public bool Paused;}
 public static class GhostBodyTransition {public static bool IsBusy;public static bool Busy(EFT.Player p)=>IsBusy;}
 public class DoorSystem {public List<EFT.Interactive.Door> Doors=new();}
 public static class BotGroundPlacement {
  public static Func<Vector3,bool> Supported;public static Vector3 Offset;
  public static bool Finite(Vector3 p)=>float.IsFinite(p.x)&&float.IsFinite(p.y)&&float.IsFinite(p.z);
  public static bool TryResolve(EFT.Player p,Vector3 surface,out Vector3 landing,out string reason){landing=surface+Offset;reason="test";return Supported?.Invoke(surface)!=false;}
 }
 public static class BotLandingGuard {
  public static Action<EFT.BotOwner,Vector3> Place;public static bool Reject;public static int Calls;
  public static bool TryPlace(EFT.BotOwner b,Vector3 p,string source,Action repath=null,bool validateGround=false){Calls++;if(Reject)return false;if(!validateGround)throw new Exception("ground validation required");Place?.Invoke(b,p+BotGroundPlacement.Offset);return true;}
 }
 public partial class MovementSystem {
  private readonly List<EFT.Player> _humanPlayers=new();
  private readonly DoorSystem _doorSystem=new();
  public bool Hidden=true,SourceSafe=true;public Func<Vector3,bool> DestinationHidden;
  public int Resets,Resumes;
  private bool TeleportSafe(Agent a,List<EFT.Player> humans)=>SourceSafe;
  private bool IsRescueDestinationHidden(Vector3 p)=>Hidden&&(DestinationHidden?.Invoke(p)!=false);
  private void ResumeGroundPlacement(Agent a){}
  private void ResetAfterRescue(Agent a,bool resume=true){Resets++;a.Movement.PathRevision++;if(resume)Resumes++;}
  private void ResumeAfterRescue(Agent a){Resumes++;}
  public void Bind(WaypointSystem w)=>w.TrySniperRelocation=TryEnterSniperPost;
  public bool Enter(Agent a,Vector3 target,MainObjective m)=>TryEnterSniperPost(a,target,m);
  public bool Transit(Agent a,Vector3 target)=>TryRecordedSniperTransit(a,target);
  public DoorSystem Doors=>_doorSystem;
 }
}
