namespace UnityEngine {
 public record struct Vector3(float x,float y,float z){public float sqrMagnitude=>x*x+y*y+z*z;public static Vector3 operator -(Vector3 a,Vector3 b)=>new(a.x-b.x,a.y-b.y,a.z-b.z);}
 public static class Time {public static float time;}
 public static class Mathf {public static float Min(float a,float b)=>Math.Min(a,b);}
}
namespace Orbit.Navigation {
 public enum WaypointCategory {Corpse,Quest,Exfil,Synthetic}
 public class Waypoint {public int Id;public object Target;public UnityEngine.Vector3 Position;public UnityEngine.Vector3? ExfilInteriorPosition;public WaypointCategory Category;}
 public static class ExfilArrival {public static void Abandon(Orbit.Entities.Agent a,Waypoint p){}}
}
namespace Orbit.Entities {
 public enum ObjectiveStatus {None,Moving,Failed}
 public class Objective {public Orbit.Navigation.Waypoint Location;public ObjectiveStatus Status;public float DispatchTime;public UnityEngine.Vector3[] ArrivalPath;}
 public class Movement {public float DoorInteractHoldUntil;public bool HasPath;public UnityEngine.Vector3[] Path;}
 public class Squad {public float GhostFightUntil;public HashSet<int> CompletedPoiIds=new();}
 public class Agent {public int Id;public Objective Objective=new();public bool IsDormant,IsActive=true,TravelPaused;public Squad Squad=new();public Movement Movement=new();public UnityEngine.Vector3 Position;}
}
namespace EFT.Interactive {public class ExfiltrationPoint{}}
namespace Orbit.Systems {
 public class MovementSystem {public int Moves;public static bool IsTravelPaused(Orbit.Entities.Agent a)=>a.TravelPaused;public void MoveToByPath(Orbit.Entities.Agent a,UnityEngine.Vector3 dest,bool sprint,bool styledTravel)=>Moves++;}
 public static class NoBackpackExfil {public enum Preparation{Rejected,Pending}public static bool RequiresDrop(EFT.Interactive.ExfiltrationPoint p)=>false;public static void PauseRecovery(Orbit.Entities.Agent a){}public static Preparation Prepare(Orbit.Entities.Agent a,Orbit.Navigation.Waypoint p)=>Preparation.Pending;public static bool RetainAfterDrop(Orbit.Entities.Agent a,Orbit.Navigation.Waypoint p)=>false;}
}
namespace Orbit.Tasks {public static class QuestObjectiveRecovery {public static void Retire(Orbit.Entities.Squad s,Orbit.Navigation.Waypoint p,string r){}}}
namespace Orbit.Tasks.Actions {public static class ExtractAction {public static bool TryRecoverNoBackpack(Orbit.Entities.Agent a)=>false;}}
namespace Orbit {public static class Log {public static void Debug(string s){} public static void Info(string s){}}}
