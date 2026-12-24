namespace Orbit.Api {public static class OrbitTelemetry {public static int MainObjectivesRevision;}}
namespace Orbit.Helpers {
 public enum TransitionPhase {StrategyDispatch,StrategySelection,StrategyObjectives}
 public static class PerformanceJournal {public static System.IDisposable Measure(TransitionPhase phase,string kind,string detail=null,int squad=-1)=>null;}
}
