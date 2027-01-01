using Orbit.Entities;
using Orbit.Navigation;
using UnityEngine;
#if SPT5
using ExtractionId = System.Int32;
#else
using ExtractionId = System.String;
#endif
namespace UnityEngine {
 public struct Vector3(float x,float y,float z) { public float x=x,y=y,z=z;public float sqrMagnitude=>x*x+y*y+z*z;public static float Distance(Vector3 a,Vector3 b)=>MathF.Sqrt((a-b).sqrMagnitude);public static Vector3 operator +(Vector3 a,Vector3 b)=>new(a.x+b.x,a.y+b.y,a.z+b.z);public static Vector3 operator -(Vector3 a,Vector3 b)=>new(a.x-b.x,a.y-b.y,a.z-b.z);public static Vector3 operator *(Vector3 a,float b)=>new(a.x*b,a.y*b,a.z*b); }
 public record struct Vector2(float x,float y) { public static Vector2 zero=>default;public void Normalize(){}public static float Angle(Vector2 a,Vector2 b)=>0; public static Vector2 operator +(Vector2 a,Vector2 b)=>new(a.x+b.x,a.y+b.y);public static Vector2 operator *(Vector2 a,float b)=>new(a.x*b,a.y*b); }
 public record struct Vector2Int(int x,int y) { public static Vector2Int operator +(Vector2Int a,Vector2Int b)=>new(a.x+b.x,a.y+b.y);public static Vector2Int operator -(Vector2Int a,Vector2Int b)=>new(a.x-b.x,a.y-b.y);public static implicit operator Vector2(Vector2Int v)=>new(v.x,v.y); }
 public static class Random { public static Vector2 insideUnitCircle; }
 public static class Mathf { public static int CeilToInt(float f)=>(int)Math.Ceiling(f); public static float Abs(float f)=>Math.Abs(f);public static int Max(int a,int b)=>Math.Max(a,b);public static float Max(float a,float b)=>Math.Max(a,b);public static float Min(float a,float b)=>Math.Min(a,b); }
 public static class Time { public static float time;public static int frameCount; }
 public class Bounds { public Vector3 min,max;public Vector3 size=>max-min;public Vector3 center=>(max+min)*.5f;public Vector3 extents=>size*.5f;public bool Contains(Vector3 p)=>p.x>=min.x&&p.y>=min.y&&p.z>=min.z&&p.x<=max.x&&p.y<=max.y&&p.z<=max.z; }
 public class Collider { public string name="wall";public Transform transform=new();public GameObject gameObject=new();public bool isTrigger;public Bounds bounds=new(){min=new(-5,-2,-5),max=new(5,2,5)}; public Vector3 ClosestPoint(Vector3 p)=>new(Math.Clamp(p.x,bounds.min.x,bounds.max.x),Math.Clamp(p.y,bounds.min.y,bounds.max.y),Math.Clamp(p.z,bounds.min.z,bounds.max.z)); }
}
namespace UnityEngine.AI {
 public struct NavMeshHit { public Vector3 position; }
 public static class NavMesh {public const int AllAreas=-1;public static int Queries;public static Func<Vector3,float,Vector3?> Sampler;public static bool SamplePosition(Vector3 p,out NavMeshHit hit,float r,int mask){Queries++;var v=Sampler?.Invoke(p,r);hit=new(){position=v??default};return v.HasValue;} }
}
namespace EFT.Interactive {
 public enum EExfiltrationType {Individual,SharedTimer,Manual}
 public enum EExfiltrationStatus {RegularMode,UncompleteRequirements,Countdown,NotPresent}
 public class Settings {public EExfiltrationType ExfiltrationType;}
 public class ExfiltrationPoint {public Settings Settings=new();public object[] Requirements=[];public string name="exit";public EExfiltrationStatus Status=EExfiltrationStatus.RegularMode;public Collider Collider=new();public bool Conditional,NoBackpack;public HashSet<ExtractionId> Queue=new();public T GetComponent<T>() where T:class=>Collider as T;public void SetStatusLogged(EExfiltrationStatus s,string reason){Status=s;} public void OnItemTransferred(ExtractionId id)=>Queue.Add(id);public void Despawn(ExtractionId id){if(Queue.Remove(id)&&Queue.Count==0)Status=EExfiltrationStatus.UncompleteRequirements;} }
}
namespace Orbit {
 public static class Log {public static bool DebugEnabled;public static List<string> Messages=[];public static void Info(string s)=>Messages.Add(s);public static void Warning(string s){}public static void Debug(string s){}public static void Always(string s){} }
}
namespace Orbit.Helpers {
 public enum TransitionPhase {WaypointSearch}
 public static class PerformanceJournal {public static bool Enabled;public static List<string> Events=[];public static IDisposable Measure(TransitionPhase p,string k,string d,int id)=>new Scope();public static void Event(string k,string detail)=>Events.Add(k+detail);public static void Event(string k,string id,string detail)=>Events.Add(k+detail);class Scope:IDisposable{public void Dispose(){}}}
}
namespace Orbit.Entities {
 public enum SquadObjectiveState {None,Moving}
 public enum ObjectiveStatus {None,Failed,Finished}
 public class Entity {}
 public class Bot:EFT.BotOwner {public Player GetPlayer=new();}
 public class Player {
#if SPT5
    private static int NextId;
    public int PlayerId=++NextId;
    public ExtractionId ExitKey => PlayerId;
#else
    public string ProfileId=Guid.NewGuid().ToString();
    public ExtractionId ExitKey => ProfileId;
#endif
 }
 public class Objective {public Waypoint Location;public SquadObjectiveState Status;}
 public class Agent:Entity {public Vector3 Position;public Bot Bot=new();public AgentObjective Objective=new();public bool IsActive,IsDormant;public Squad Squad;}
 public class AgentObjective {public ObjectiveStatus Status;}
 public class MainObjective {public bool Completed, AreaReturnDeferred; public float AreaStartedAt; public Vector2Int CellCoords;}
 public class Squad:Entity {public int Id;public Agent Leader=new();public List<Agent> Members=[];public List<MainObjective> MainObjectives=[];public Objective Objective=new();public bool ExtractRequested,PendingDispatchCompletedCurrent,Combat;public HashSet<int> CompletedPoiIds=new();public int ConsecutiveDispatchFailures;public Camp Camp=new();}
}
namespace Orbit.Navigation {
 public enum WaypointCategory {Quest,LooseLoot}
 public class Waypoint {public string Name;public string RecoveryPatrolFloor;public int Id;public WaypointCategory Category;public Vector3 Position;}
 // Leg counting only: each path costs Legs navmesh queries, one per dispatch step.
 public struct PartialPathChain {public bool Found,Pending;public int Left;}
 public class Cell {public List<Waypoint> Waypoints=[];public bool HasWaypoints=>Waypoints.Count>0;}
 public static class DangerZones {public static bool Dangerous;public static bool IsInside(Vector3 p)=>Dangerous;}
 public static class NoBackpackExfil {public static bool RequiresDrop(EFT.Interactive.ExfiltrationPoint e)=>e.NoBackpack;}
}
namespace Orbit.Systems {
 public static class MultiStepAccess {public static bool IsConditional(EFT.Interactive.ExfiltrationPoint e)=>e.Conditional;}
 public partial class WaypointSystem {
  private Cell[,] _cells=new Cell[3,3];private Vector2[,] _advectionField=new Vector2[3,3],_convergenceField=new Vector2[3,3];
  private Dictionary<int,int> _corpseKillerSquadId=new(),_claims=new();private Dictionary<int,Vector2Int> _waypointCells=new();private HashSet<int> _pathReachable=new(),_unreachable=new();private Queue<Vector2Int> _validCellQueue=new();private const int OwnKillCorpseMaxCellDistance=3;private const int IslandedFailureThreshold=3;private Vector2Int _gridSize=new(3,3);public bool Islanded;
  public int Queries;public bool Reachable;public WaypointSystem(){for(int x=0;x<3;x++)for(int y=0;y<3;y++){_cells[x,y]=new();_validCellQueue.Enqueue(new(x,y));}}
  public void Add(int id,Vector2Int cell){var p=new Waypoint{Id=id,Position=new(cell.x,0,cell.y)};_cells[cell.x,cell.y].Waypoints.Add(p);_waypointCells.Add(id,cell);}
  public void Claim(int id)=>_claims[id]=99;
  public void ClearCache(){_pathReachable.Clear();_unreachable.Clear();}
  private bool IsSquadKnownUnreachable(Squad s,int id)=>_unreachable.Contains(id);private bool IsSquadKnownReachable(Squad s,int id)=>_pathReachable.Contains(id);
  private bool RequiresReachabilityCheck(WaypointCategory c)=>true;
  public int Legs=1;
  private bool TryReachabilityWithoutPath(Waypoint p,Squad s,Vector3? m,Agent a,out bool verdict,out Vector3 origin){verdict=false;origin=default;return false;}
  private PartialPathChain StartReachabilityPath(Vector3 f,Vector3 t,string d,int s){Queries++;return new PartialPathChain{Found=Reachable,Left=Legs-1,Pending=Legs>1};}
  private void ContinueReachabilityPath(ref PartialPathChain c,string d,int s){Queries++;c.Left--;c.Pending=c.Left>0;}
  private bool ApplyReachability(Waypoint p,Squad s,Vector3? m,Agent a,Vector3 o,in PartialPathChain c){if(c.Found)_pathReachable.Add(p.Id);else _unreachable.Add(p.Id);return c.Found;}
  private Waypoint PickFromCell(Cell c,Entity e,Vector2Int v)=>c.Waypoints.FirstOrDefault(p=>!_claims.ContainsKey(p.Id)&&_pathReachable.Contains(p.Id));
  private Waypoint CommitWaypoint(Entity e,Vector2Int c,Waypoint p)=>p;
  private Vector2Int ChooseAssignmentCell(Entity e,Vector2Int c)=>c;
  private void ReleaseAssignment(Entity e){}
  private bool SquadOwnsQuest(Squad s,Waypoint p)=>true;private bool SquadCanUseWaypoint(Squad s,bool pmc,Waypoint p)=>true;private bool IsSquadPmc(Squad s)=>true;
  private Waypoint TryPickOwnKillCorpse(Squad s)=>null;
  private static bool ObjectiveCombat(Squad s)=>s.Combat;
  private void ClearSquadUnreachabilityForCell(Squad s,Vector2Int c){}private void PruneExfilSearches(){}
  private QuestScavs _questScavs;
  private class QuestScavs
  {
      public bool AppliesTo(Squad squad)=>false;
      public Vector2 Pull(Vector3 pos,out bool inside){inside=false;return default;}
      public float PatrolWeight(Waypoint point)=>1f;
  }
  private MainObjective EngagedLootSweep(Squad squad)=>null;
  private Waypoint FindSweepPoint(Squad squad,Vector2Int coords)=>null;
  private bool SweepPointOutstanding(Squad squad,Waypoint point)=>false;
  private void PruneMemberAccess(){}
  public Vector2Int WorldToCell(Vector3 p)=>new((int)p.x,(int)p.z);
  private bool IsValidCell(Vector2Int c)=>c.x>=0&&c.y>=0&&c.x<3&&c.y<3;
  internal bool LocalOnly=true, StrandedScav;
  internal int PatrolRequests;
  internal Waypoint PatrolTarget;
  internal bool RecoveryFloorMatches=true;
  private bool HasReachedZoneFloor(Squad squad, Waypoint point, Vector3 position)=>RecoveryFloorMatches;
  private bool FactionLocalOnly(Entity e)=>LocalOnly;
  private bool IsCurrentCellAnchorOfPendingMain(Squad s,Vector2Int c)=>false;
  private bool IsSquadIslanded(Entity e)=>StrandedScav || Islanded;
  private bool CanPatrolLocally(DispatchSearch search)=>StrandedScav && !search.Squad.ExtractRequested;
  private IEnumerable<Waypoint> SearchLocalPatrol(DispatchSearch search)
  {
      if (!CanPatrolLocally(search)) throw new InvalidOperationException("Unexpected Scav patrol");
      PatrolRequests++;
      yield return null;
      if (PatrolTarget == null) yield break;
      search.LocalPatrol=true;
      yield return PatrolTarget;
  }
  private Vector2 ScopedAttraction(Squad s,Vector2Int c)=>default;private Vector2 ComputeHomeAttraction(Entity e,Vector2Int c)=>default;private Vector2 ComputeMainObjectiveAttraction(Entity e,Vector2Int c)=>default;
 }
}
