using Orbit.Entities;using UnityEngine;
namespace EFT {
 public class Lay {public bool IsLay;public void TryLay()=>IsLay=true;public void GetUp(bool yes)=>IsLay=false;}
 public class AIData {public int EnvironmentId;public void SetPosToVoxel(Vector3 p){}}
 public class AimManager {public Aim CurrentAiming=new();}public class Aim {public void Move(float s){}}
}
namespace Orbit.Entities {public class Pacing {public bool Allowed()=>false;}}
namespace UnityEngine {
 public struct Quaternion {float z;
 public static Quaternion AngleAxis(float degrees,Vector3 axis)=>Euler(0,0,degrees);
 public static Vector3 operator *(Quaternion q,Vector3 v)=>new(MathF.Cos(q.z)*v.x+MathF.Sin(q.z)*v.z,v.y,-MathF.Sin(q.z)*v.x+MathF.Cos(q.z)*v.z);public static Quaternion Euler(float x,float y,float z)=>new(){z=z*MathF.PI/180};public static Vector2 operator *(Quaternion q,Vector2 v)=>new(MathF.Cos(q.z)*v.x-MathF.Sin(q.z)*v.y,MathF.Sin(q.z)*v.x+MathF.Cos(q.z)*v.y);}
}
namespace Orbit.Helpers {
 public static class VectorPorts {public static Vector2 ToVector2(this Vector3 v)=>new(v.x,v.z);public static Vector3 ToVector3(this Vector2 v)=>new(v.x,0,v.y);}
 public static class PathHelper {public static Vector2 ClosestPointOnLine(Vector2 a,Vector2 b,Vector2 p){var d=b-a;var len=d.x*d.x+d.y*d.y;if(len==0)return a;var t=Math.Clamp(((p.x-a.x)*d.x+(p.y-a.y)*d.y)/len,0,1);return new(a.x+d.x*t,a.y+d.y*t);}}
}
namespace Orbit.Systems {
 public partial class MovementSystem {
  private const float TargetEpsSqr=2.25f,CornerWalkEpsSqr=.35f*.35f,CornerSprintEpsSqr=.6f*.6f,DoorHoldMoveSpeed=.33f;private const int RetryLimit=10;
  internal class Remediation {internal int Calls;internal Action<Agent> Action;internal bool Update(Agent a){Calls++;Action?.Invoke(a);return Action!=null;}}
  internal Remediation Recovery=new();private Remediation _stuckRemediation=>Recovery;
  // These recovery scenarios run away from the Customs rail gate.
#if SPT5
  private sealed class TestRailGate { internal bool WalkThroughOpening(Vector3 position) => false; }
  private readonly TestRailGate RailGate = new();
#endif
  private bool HoldAtRailGate(Agent agent, ref float step) => false;
  internal static bool DoorsNearby, SprintAllowed=true;
  internal static bool DoorOpen;
  private const float StuckTimerStaleSeconds = .2f;
  private static bool NearOpenDoor(Agent agent) => DoorOpen;
  private static bool HandleDoors(Agent a)=>DoorsNearby;private static bool WantsTravelSprint(Agent a,bool want)=>want;private static bool CanSprint(Agent a)=>SprintAllowed;
  internal static bool ChooseDetour(Agent a, Orbit.Navigation.NavJob job, AvoidPoints avoid, Vector3 edge) => TryDetour(a,job,avoid,edge);
  internal void Awake(Agent a)=>UpdateMovement(a);
  internal void BlockedGate(Agent a)=>RetryShortPath(a,a.Position);
  internal void AirborneRecovery(Agent a)=>ObserveAwakeRecovery(a,CanRecoverAirborneFall(a.Player));
 }
}
