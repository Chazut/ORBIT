using UnityEngine;using Orbit.Entities;
namespace UnityEngine {public static class Random {public static float value=>.5f;}}
namespace Orbit.Navigation {
 internal class TravelRequest {public object Result;public Style Style=new();}
 internal class Style {public float ExposedSprintChance;}
 internal class TravelRoutePlanner {public void Submit(NavJob job,Vector3[] path,float time){job.Path=path;}public void Update(float time){} }
}
namespace Orbit.Systems {
 internal class TravelMotion {internal Orbit.Navigation.TravelRequest Request;internal bool ExposedSprint;}
 public partial class MovementSystem {
 // GrenadeDetourRegression covers the full bypass adapter.
 static bool ResolveGrenadeRoute(Agent a, Orbit.Navigation.NavJob job,int revision)=>true;
 static void EndTravelObservation(Agent a){}
 static Orbit.Navigation.TravelRequest CreateTravel(Agent a,Vector3 d,int r)=>null;
 static System.IDisposable MeasureMovement(Orbit.Helpers.TransitionPhase p,string s,Agent a)=>null;
 }
}
namespace Orbit.Helpers {
 public enum TransitionPhase {MovementJob,TravelPlanning,MovementSpawnRescue,MovementRecovery}
 public static class PerformanceJournal {public static System.IDisposable Measure(TransitionPhase p,string s)=>null;}
}

// Squad travel is exercised through its production adapter in SquadTravelHarness.
// This older recovery harness keeps that unrelated steering boundary transparent.
namespace Orbit.Systems {
 internal class SquadTravelMotion { internal void Suspend() {} }
 internal static class SquadTravel {
  internal static Func<Vector3,Vector3,bool> OpenLane = (_,_)=>true;
  internal static bool TryLane(Vector3 start,Vector3 end,out Vector3 target)
  { target=end; return OpenLane(start,end); }
  internal static Vector3? Override;internal static Vector3 Steer(Agent agent,Vector3 ordinary,bool doors,bool sprint)=>Override??ordinary;
 }
}

namespace Orbit.Systems {public partial class MovementSystem {internal const float StuckDoorWindowCap=2f, StuckDoorWindowDecay=.5f;}}
namespace Orbit.Entities {public class GrenadeMemory {public bool Active;public Vector3 Danger;public bool Armed(float now)=>Active;}}
namespace Orbit.Navigation {
 internal static class GrenadeDetourPlan { public static Func<Vector3[],bool> Accept=p=>true;public static bool Clears(Vector3 origin,Vector3[] path,Vector3 danger)=>Accept(path); }
 internal static class KeyedExfilAccess {public static Vector3 Destination(Location l)=>l.ExfilInteriorPosition??l.Position;}
}
