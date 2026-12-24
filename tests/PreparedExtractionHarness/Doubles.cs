using Orbit.Navigation;
using Orbit.Entities;
using UnityEngine;
using UnityEngine.AI;
namespace UnityEngine {
 public readonly record struct Vector3(float x,float y,float z) {
  public float sqrMagnitude=>x*x+y*y+z*z;
  public static Vector3 operator -(Vector3 a,Vector3 b)=>new(a.x-b.x,a.y-b.y,a.z-b.z);
  public static float Distance(Vector3 a,Vector3 b)=>MathF.Sqrt((a-b).sqrMagnitude);
 }
 public static class Time { public static float time; public static int frameCount; }
 public static class Mathf { public static float Sqrt(float v)=>MathF.Sqrt(v); public static float Abs(float v)=>Math.Abs(v); public static float Min(float a, float b)=>Math.Min(a,b); public static float DeltaAngle(float a,float b)=>b-a; }
 public static class Random { public static int Reads; public static float Next; public static float value { get { Reads++;return Next; } } }
}
namespace UnityEngine.AI {
 public enum NavMeshPathStatus { PathComplete,PathPartial,PathInvalid }
 public class NavMeshPath { public static int CornerReads; public NavMeshPathStatus status; public Vector3[] Points=Array.Empty<Vector3>(); public Vector3[] corners {get {CornerReads++;return Points;}} }
}
namespace EFT {
 public enum Role { Pmc,Scav }
 public enum EExfiltrationStatus { Regular,NotPresent,Hidden,AwaitsManualActivation }
 public class Profile { public string Id="id"; public bool PlayerScav; public Info Info=new(); public bool WillBeAPlayerScav()=>PlayerScav; }
 public class Info { public BotSettings Settings=new(); }
 public class BotSettings { public Role Role; }
 public class Bot { public bool IsDead; public Profile Profile=new(); }
}
namespace EFT.Interactive {
 public enum EDoorState { Shut,Open,Locked,Breaching }
 public class WorldInteractiveObject { public EDoorState DoorState; public bool IsBroken; public InteractionState _interaction; public class InteractionState { public bool Break; public float Duration, ResultAngle; public EDoorState ResultState; } }
 public class Door:WorldInteractiveObject { public float CurrentAngle;public float GetAngle(EDoorState s)=>90; }
 public class ExfiltrationPoint { public object Settings=new();public EFT.EExfiltrationStatus Status;public bool Entry=true; }
}
namespace Orbit.Helpers {
 public static class Roles { public static bool IsPMC(this EFT.Role role)=>role==EFT.Role.Pmc; }
 public static class Log { public static void Debug(string s)=>Lines.Add(s); public static List<string> Lines=new();public static void Info(string s)=>Lines.Add(s);public static void Warning(string s)=>Lines.Add(s); }
 public enum TransitionPhase { ExfilSearch,ExfilEligibility,ExfilPath }
 public static class PerformanceJournal {
  public static bool Enabled=false;public static IDisposable Measure(TransitionPhase p,string tag,int squad)=>new Empty();
  public static void Event(string tag,string profile,string detail,int squad) {}
  class Empty:IDisposable {public void Dispose() {}}
 }
 public static class ServerConfig {public static Orbit.Settings.MultiStepSettings MultiStep=new();public static LootSettings Loot=new();}
 public class LootSettings {public Factions ExtractAllowedFor=new();}
 public class Factions {public bool Enabled=true;public bool IsBotEnabled(EFT.Role role)=>Enabled;}
}
namespace Orbit.Navigation {
 // This harness uses ordinary exits and the Customs power chain. The Woods harness exercises its native gate.
 internal static class KeyedExfilAccess {
  internal static bool Applies(Waypoint p)=>false;
  internal static bool Available(Waypoint p)=>throw new InvalidOperationException();
  internal static bool Accepted(Squad s,Agent a)=>throw new InvalidOperationException();
  internal static bool Choose(Squad s,Agent a,Waypoint p,bool? pmc)=>throw new InvalidOperationException();
  internal static Vector3 Destination(Waypoint p)=>throw new InvalidOperationException();
 }
 public class Waypoint { public int Id;public string Name="exit";public object Target=new EFT.Interactive.ExfiltrationPoint();public Vector3 Position;public bool Usable=true; public EFT.Interactive.Door ExfilGate; }
}
namespace Orbit.Entities {
 public class Entity {}
 public class Agent:Entity {public Squad Squad; public bool SoloExtractRequested;public EFT.Bot Bot=new();public Vector3 Position;public string BotCategory="PMC";public int Id;}
 public class Squad:Entity {
  public int Id;public Agent Leader=new();public List<Agent> Members=new();public HashSet<int> CompletedPoiIds=new();
  internal List<Orbit.Systems.MainObjective> MainObjectives;internal Orbit.Systems.OperationPlan Operation;
  public bool SainResolutionPending,ExtractRequested=true,OperationExtractRolled,OperationExtractCommitted;
  public float OperationExtractRetryAt;public HashSet<string> FailedOperationExits=new();public Activity Camp=new(),CorpseEscort=new();
  public Waypoint NearestExfilCached;public float NearestExfilCachedAt;public Personality Personality=new();
  internal Approach MainApproach=new(); public Squad() {Members.Add(Leader);}
 }
 public class Personality {public object Archetype="Average";}
 public class Activity {public bool Active;}
 internal class Approach {internal Orbit.Systems.MainObjective Select(Squad s)=>s.MainObjectives?.FirstOrDefault();}
}
namespace Orbit.Systems {
 using EFT.Interactive;
 internal enum OperationStepKind {Switch,Access,Wait,Loot,Regroup,Extract}
 internal enum MainObjectiveType {MultiStep}
 internal class OperationStep { internal OperationStepKind Kind;internal WorldInteractiveObject Object;internal Vector3 Position;internal Vector3? SwitchApproach;internal Waypoint Exit;internal bool OptionalAlarm,BestEffort; internal bool CanInteract(Vector3 feet)=>throw new InvalidOperationException(); }
 internal class OperationDefinition {internal string Id="zb013";internal bool Extraction=true,RequiresCredential=true;internal List<OperationStep> Steps=new();internal bool AllowsCategory(string c)=>c!="PlayerScav"||!RequiresCredential;}
 internal class MainObjective {internal MainObjectiveType Type;internal OperationPlan Operation;internal Vector3 Position,CellCoords;}
 internal partial class OperationPlan {
  internal bool Active;internal OperationDefinition Definition;internal MainObjective Main;internal OperationStep Current=>Definition.Steps[0];
  internal OperationPlan(OperationDefinition d,bool alarm) {Definition=d;}
  internal void RefreshPending(WaypointSystem w) {}internal void Begin(Squad s)=>Active=true;
  internal bool Tick(Squad s,WaypointSystem w,bool combat)=>Active;
 }
 internal class MultiStepCatalog {internal static readonly string[] LabsExtractionIds = { "labs-main", "labs-med", "labs-hangar", "labs-collector", "labs-parking" };internal List<OperationDefinition> Operations=new();}
 public partial class WaypointSystem {
  private static WaypointSystem Current;public WaypointSystem() {Current=this;}
  internal string _mapId="bigmap";internal MultiStepCatalog _operations=new();private float _nextOperationPlan;
  private readonly FrameSearchQueue _dispatchQueue=new(2,4,()=>0);
  internal int Queries;internal Dictionary<int,(NavMeshPathStatus status,Vector3[] corners)> Routes=new();
  internal static Orbit.Settings.MultiStepStyle OperationStyle(Squad s)=>Orbit.Helpers.ServerConfig.MultiStep.Style(s.Personality?.Archetype.ToString(),s.Leader?.BotCategory=="PlayerScav");
  internal Vector3 WorldToCell(Vector3 v)=>v;
  private bool MatchesBotSpawnEntry(Squad s,ExfiltrationPoint e)=>e.Entry;
  private bool BeginExfilDiagnostics(Squad s,bool? pmc)=>false;
  private void LogEligibleExfil(Squad s,Waypoint p,Vector3 from,bool entry) {}
  private bool SquadCanUseWaypoint(Squad s,bool? pmc,Waypoint p,Agent solo)=>p.Usable&&((ExfiltrationPoint)p.Target).Entry;
  private bool SquadCanUseWaypointIgnoringEntry(Squad s,bool? pmc,Waypoint p,Agent solo)=>p.Usable;
  private static bool CalculateTimedPath(Vector3 from,Vector3 to,NavMeshPath path,Orbit.Helpers.TransitionPhase phase,string name,int squad) {
   Current.Queries++;var p=Current._exfilPoints.First(p=>p.Position==to);var route=Current.Routes[p.Id];path.status=route.status;path.Points=route.corners;return route.status!=NavMeshPathStatus.PathInvalid;
  }
  internal void Add(Waypoint p,NavMeshPathStatus status,params Vector3[] corners) {_exfilPoints.Add(p);Routes[p.Id]=(status,corners);}
 }
}

namespace UnityEngine
{
    public readonly record struct Color(float r, float g, float b, float a);
    public readonly record struct Quaternion(float x, float y, float z, float w);
    public readonly record struct Vector2(float x, float y);
}
