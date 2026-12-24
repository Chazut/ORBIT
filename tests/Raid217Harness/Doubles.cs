using Orbit.Entities;
using Orbit.Navigation;
using UnityEngine;
namespace Orbit.Helpers { }

namespace UnityEngine {
 public static class Time { public static float time; }
 public readonly record struct Vector2Int(int x,int y);
 public readonly record struct Vector3(float x,float y,float z)
 {
     public float sqrMagnitude => x*x+y*y+z*z;
     public static Vector3 operator -(Vector3 a,Vector3 b) => new(a.x-b.x,a.y-b.y,a.z-b.z);
 }
}
namespace Orbit.Navigation {
 public enum WaypointCategory { Synthetic,ContainerLoot,LooseLoot,Corpse,Quest,Exfil }
 public class CoverPoint { }
 public class Waypoint { public int Id;public Vector3 Position;public WaypointCategory Category;public float RadiusSqr; }
}
namespace Orbit.Entities {
 public class Entity { }
 public class Agent:Entity {
  public int Id; public Vector3 Position;public Objective Objective=new();public bool IsDormant;
  public EFT.Player Player=new();public EFT.BotOwner Bot=new();public Movement Movement=new();
  public List<EFT.Interactive.Door> RecentOpenedDoors=new();
 }
 public class Movement { public float DoorInteractHoldUntil; }
 public class Squad:Entity {
  public int Id=3;public List<Agent> Members=new(); public int Size=>Members.Count;public Agent Leader=>Members.FirstOrDefault();
  public SquadObjective Objective=new();public int CombatCallerMemberIdx=-1;public bool PendingDispatchCompletedCurrent;
  public HashSet<int> CompletedPoiIds=new();public Dictionary<Vector2Int,float> RecentlyRefreshedCells=new();
 }
 public enum MainObjectiveType { LootValue }
 public class MainObjective {
  public bool FullLootSweep, AreaReturnDeferred;
  public bool LootTimeoutReached(float timeout) => !FullLootSweep && LootValueElapsedEngaged >= timeout;
  public MainObjectiveType Type;public Vector2Int CellCoords;public bool Completed,LootValueInterrupted,LootValueLocalValidation;
  public float LootValueStartedAt,LootValueEnteredAt,LootValueElapsedEngaged,LootValueLastEngagedAt;
 }
}
internal static class Log {public static void Info(string s){}public static void Debug(string s){} public static void Warning(string s){} }
internal static class ServerConfig {public static MainSettings MainObjectives=new();}
internal class MainSettings {public float LootValueTimeoutSeconds=300;}
namespace Orbit.Systems {
 public class Cell {public List<Waypoint> Waypoints=new();public bool HasWaypoints=>Waypoints.Count>0;}
 public class Search:IDisposable {public bool Disposed;public void Dispose()=>Disposed=true;}
 public class QueueProbe {public int Removed;public void Remove(Search s)=>Removed++;}
 public partial class WaypointSystem {
  private readonly Vector2Int _gridSize=new(20,20);
  private readonly Cell[,] _cells=new Cell[20,20];
  private readonly Dictionary<int,HashSet<int>> _squadUnreachable=new();
  private readonly Dictionary<Entity,Search> _dispatchSearches=new();
  private readonly QueueProbe _dispatchQueue=new();
  public bool SweepPointOutstanding(Squad squad, Waypoint point) => !squad.CompletedPoiIds.Contains(point.Id);
  public Cell[,] Cells=>_cells;public Vector2Int GridSize=>_gridSize;public int Cancelled=>_dispatchQueue.Removed;
  public WaypointSystem(){for(var x=0;x<20;x++)for(var y=0;y<20;y++)_cells[x,y]=new();}
  public Vector2Int WorldToCell(Vector3 p)=>new((int)(p.x/10),(int)(p.z/10));
  public void Add(Waypoint p){var c=WorldToCell(p.Position);_cells[c.x,c.y].Waypoints.Add(p);}
  public void Negative(Squad s,int id){if(!_squadUnreachable.TryGetValue(s.Id,out var set))_squadUnreachable[s.Id]=set=new();set.Add(id);}
  public bool IsSquadKnownUnreachable(Squad s,int id)=>_squadUnreachable.TryGetValue(s.Id,out var set)&&set.Contains(id);
  public void ApplyLootCoverageRollForCell(Squad s,Vector2Int c){}
  public static bool AllAliveMembersValueSkipped(Squad s,int id)=>false;
  public bool DispatchPending(Entity e)=>_dispatchSearches.ContainsKey(e);
  public Search Start(Entity e){var s=new Search();_dispatchSearches[e]=s;return s;}
  public void Finish(Entity e)=>CancelDispatch(e);
 }
 internal partial class DoorProbe {
  private readonly Dictionary<int,float> _doorInteractCooldown=new();
  private const float DoorInteractCooldownSeconds=1.5f,DoorInteractHoldSeconds=1.8f;
  private const int MaxRecentOpenedDoors=10;
  private readonly HashSet<EFT.Interactive.Door> _pending=new();
  private readonly Refusals _doorSystem=new();
  private sealed class Refusals
  {
      private readonly Dictionary<int,DoorOpenRefusals> refused=new();
      public void RecordOpenRefusal(int door,int actor,Vector3 pos)
      {
          if (!refused.TryGetValue(door,out var entries)) refused.Add(door,entries=new());
          entries.Record(actor,pos,Time.time);
      }
      public bool OpenRecentlyRefused(int door,int actor,Vector3 pos) =>
          refused.TryGetValue(door,out var entries) && entries.Contains(actor,pos,Time.time);
  }
  public int Watches,GhostOpens;
  private void StartDoorWatch(Agent a,EFT.Interactive.Door d,string why)=>Watches++;
  private bool IsGhostDoorPending(EFT.Interactive.Door d)=>_pending.Contains(d);
  private void GhostOpenDoor(Agent a,EFT.Interactive.Door d,string why,bool respectCooldown){GhostOpens++;_pending.Add(d);d.DoorState=EFT.Interactive.EDoorState.Interacting;}
 }
}
namespace EFT {
 public enum EInteractionType { Open }
 public class InteractionResult {public bool Validated;}
 public class Result {public string Error;public bool Succeeded;public InteractionResult Value;}
 public class MovementContext { public int ResetCalls;public void ResetCanUsePropState()=>ResetCalls++; public void IgnoreInteractionCollision(object o,bool b){} }
 public class Player {
  public bool Accept=true;public int Executions;public MovementContext MovementContext=new();
  public void ExecuteInteraction(Interactive.Door d,InteractionResult r){if(!r.Validated)throw new Exception("invalid hand-built result");Executions++;d.DoorState=Interactive.EDoorState.Interacting;}
 }
 public class BotOwner {public Mover Mover=new();public void Sprint(bool s){}public void SetPose(float p){} }
 public class Mover {public void SetTargetMoveSpeed(float f){} }
}
namespace EFT.Interactive {
 public enum EDoorState { Shut,Locked,Interacting,Open }
 public class Door {
  public string Id="marked";public bool Operatable=true;public EDoorState DoorState;public object InteractingPlayer,Collider;
  public int GetInstanceID()=>1;
  public static EFT.Result Interact(EFT.Player p,EFT.EInteractionType t)=>new(){Succeeded=p.Accept,Value=new(){Validated=true}};
 }
}
namespace Orbit.Api {
 public static class OrbitDoorEvents {public enum Operation{Open}public static int Raised;public static void Raise(EFT.Interactive.Door d,Operation o)=>Raised++;}
}

namespace Orbit.Api { public static class OrbitTelemetry { public static int MainObjectivesRevision; } }
namespace Orbit.Tasks { public static class LootContainerAction { public static void ReevaluateLootDeparture(Squad squad) { } } }
namespace Orbit.Systems { public static class OperationInteraction { public static bool IsOwned(EFT.Interactive.Door door)=>false; } }
