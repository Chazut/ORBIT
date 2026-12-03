namespace Orbit.Helpers;
// Behavioral harness double. Real diagnostics are exercised by the production capture harness.
internal static class PerformanceJournal {
 internal const float FrameBudgetSeconds = 1f / 60f;
 internal static bool Enabled => false;
 internal readonly struct WorkScope : System.IDisposable { public void Dispose(){} }
 internal static WorkScope Measure(TransitionPhase phase,string kind,object subject=null,int squad=-1,string profile=null,bool always=false,bool details=false)=>default;
 internal static void RecordPhase(TransitionPhase phase,long ticks,int frame,bool external=false){}
 internal static void Event(string kind,string profileId=null,string detail=null,int squadId=-1){}
}
