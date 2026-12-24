global using EFT.Interactive;
global using Orbit.Api;
namespace Orbit.Api { public static class OrbitTelemetry { public static int MainObjectivesRevision; } }
namespace UnityEngine { public static class Mathf { public static float Abs(float n)=>Math.Abs(n); public static float Min(float a,float b)=>Math.Min(a,b); public static float DeltaAngle(float a,float b)=>(float)Math.IEEERemainder(b-a,360); } public static class Random { public static float value=0; } }
namespace EFT.Interactive {
public enum EDoorState { Shut, Open, Locked, Breaching }
public class WorldInteractiveObject { public class InteractionState { public bool Break {get;set;} public EDoorState ResultState {get;set;} public float Duration, ResultAngle; } public InteractionState _interaction=new(); public EDoorState DoorState; }
public class Door:PendingTests.WorldObject { public float CurrentAngle; public bool IsBroken; public float GetAngle(EDoorState state)=>state==EDoorState.Breaching?180:state==EDoorState.Open?90:0; }
}
namespace PendingTests {
static class MultiStepCatalog
{
    internal static readonly string[] LabsExtractionIds = { "labs-main", "labs-med", "labs-hangar", "labs-collector", "labs-parking" };
}
enum OperationStepKind { Switch, Access, Wait, Loot }
enum MainObjectiveType { MultiStep }
readonly record struct Vec(float x,float y) { public float sqrMagnitude=>x*x+y*y; public static Vec operator -(Vec a,Vec b)=>new(a.x-b.x,a.y-b.y); }
public class WorldObject : WorldInteractiveObject { }
class OperationStep { public OperationStepKind Kind; public WorldObject Object; public Vec Position=default; }
class OperationDefinition { public string Id="test"; public WorldObject Power; public List<OperationStep> Steps; }
class MainObjective { public bool CanPursue(List<MainObjective> all)=>!Completed; public bool Completed; public OperationPlan Operation; public Vec Position,CellCoords; public MainObjectiveType Type; }
class Actor { public string BotCategory="PMC"; public Vec Position=default; }
class Activity { public bool Active=false; }
class ApproachPort { public MainObjective Select(Squad s)=>s.MainObjectives?.FirstOrDefault(m=>m.CanPursue(s.MainObjectives)); }
class Squad { public ApproachPort MainApproach=new(); public float OperationExtractRetryAt; public HashSet<string> FailedOperationExits=new(); public List<MainObjective> MainObjectives; public OperationPlan Operation; public bool SainResolutionPending=false,ExtractRequested=false,OperationExtractRolled=false,OperationExtractCommitted=false; public Activity Camp=new(),CorpseEscort=new(); public Actor Leader=new(); }
static class Time { public static float time=0; }
static class Mathf { public static float Abs(float n)=>Math.Abs(n); public static float DeltaAngle(float a,float b)=>b-a; }
static class ServerConfig { public static Config MultiStep=new(); public class Config { public bool Allows(string category)=>true; } }
partial class OperationPlan {
    private void RememberSaferoomAccess() {}
    public bool Active; public MainObjective Main; public OperationDefinition Definition; public int Index; public int Count=>Definition.Steps.Count; public OperationStep Current=>Definition.Steps[Index];
    public OperationPlan(OperationDefinition def,bool alarm) { Definition=def; }
    public bool Tick(Squad squad,WaypointSystem waypoints,bool combat)=>Active;
    public void Begin(Squad squad) { Active=true; }
}
static class Log { public static void Info(string message) {} }
partial class WaypointSystem {
    private bool TryPreparedExtractionChance(Squad squad,float original,out float chance) { chance=original; return true; }
    private string _mapId="interchange";
    private object FindNearestEligibleExfil(Squad squad)=>new();
    private bool ExfilSearchPending(Squad squad)=>false;
    private float _nextOperationPlan;
    public Vec WorldToCell(Vec p)=>p;
    private OperationDefinition PickOperation(Squad s,bool extraction)=>null;
    class Style { public float ExtractionChance=0; }
    private static Style OperationStyle(Squad s)=>new();
}
}
