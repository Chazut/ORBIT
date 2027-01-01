using EFT;
using UnityEngine;using Orbit.Entities;using Orbit.Navigation;
namespace UnityEngine {
 public record struct Vector2Int(int x,int y){public static Vector2Int operator +(Vector2Int a,Vector2Int b)=>new(a.x+b.x,a.y+b.y);}
 public partial record struct Vector3(float x,float y,float z){public float sqrMagnitude=>x*x+y*y+z*z;public static Vector3 operator -(Vector3 a,Vector3 b)=>new(a.x-b.x,a.y-b.y,a.z-b.z);}
 public static class Time{public static float time;public static int frameCount;}
 public static class Mathf{public static float Clamp01(float v)=>Math.Clamp(v,0,1);public static float Abs(float v)=>MathF.Abs(v);public static float Sqrt(float v)=>MathF.Sqrt(v);public static int Max(int a,int b)=>Math.Max(a,b);public static int CeilToInt(float v)=>(int)MathF.Ceiling(v);}
 public static class Random{public static int Range(int a,int b)=>a;public static Queue<float> Values=new();public static int Calls;public static float value{get{Calls++;return Values.Count>0?Values.Dequeue():.99f;}}}
}
namespace EFT.Interactive {
 public enum EDoorState{Locked,Shut,Open}
 public class Door(int id){public UnityEngine.Transform transform=new();public UnityEngine.Collider Collider;public bool Protected;public EDoorState DoorState=EDoorState.Locked;public string Id=>"door"+id;public int GetInstanceID()=>id;}
 public class LootItem{public object Item=new();}
}
namespace Orbit.Navigation {
 public enum WaypointCategory{ContainerLoot,LooseLoot,Corpse,Synthetic,Quest,Exfil}
 public class Waypoint{public EFT.Interactive.Door VoronLootDoor; public string Name="loot";public int Id;public Vector3 Position;public float RadiusSqr=1;public WaypointCategory Category=WaypointCategory.LooseLoot;public List<EFT.Interactive.Door> LockedDoorsOnPath=new();public object Target;public override string ToString()=>"Waypoint("+Id+")";}
}
namespace Orbit.Entities {
 public class Entity{}
 public enum PersonalityArchetype{Timmy,Other}
 public class Personality{public float LockedDoorUnlockProba=.45f;}
 public class Squad:Entity{public Objective Objective=new();public List<Agent> Members=new();public Agent Leader=new();public int Id=1; public bool ExtractRequested;public Waypoint NearestExfilCached;public bool Pmc=true,Main;public PersonalityArchetype Archetype=PersonalityArchetype.Other;public Personality Personality=new();public HashSet<int> FailedDoorUnlockIds=new(),ForceUnlockDoorIds=new(),CompletedPoiIds=new();public List<EFT.Interactive.Door> OpenCarverDoors=new();public Vector2Int? LastLootCell;public Dictionary<Vector2Int,float> LootCellCooldowns=new();public Dictionary<int,float> RecentlyVisitedPoiCooldowns=new();}
 public enum ObjectiveStatus{None,Moving,Looting,Finished,Failed}
 public class Objective{public Waypoint Location;public ObjectiveStatus Status;public bool RepickRequested;}
 public class TestStuckState { public DetourHistory Recovery = new(); }
 public class DetourHistory {
  public Vector3? FailedAt;
  public bool HasFailedDetour(Vector3 position) => FailedAt is Vector3 failed && (position-failed).sqrMagnitude < 1;
 }
 public class Agent{public TestStuckState Stuck=new();public Orbit.Navigation.MemberWaypointRejections AccessRejectedPoiIds=new();public int Id;public bool SoloExtractRequested;public Vector3 Position=>Bot.Position;public EFT.Player Player=new();public bool IsActive=true,IsDormant;public Objective Objective=new();public EFT.BotOwner Bot=new();public Squad Squad;public HashSet<int> ValueSkippedPoiIds=new();}
}
namespace Orbit.Sain{public static class PersonalityFallback{public const float LockedDoorUnlockProba=.45f;}}
namespace Orbit.Tasks{public static class QuestObjectiveRecovery{public static void Retire(Squad s,Waypoint p,string reason){}}}
namespace Orbit.Systems {
 public static class ServerConfig{public static PersonalitiesSection Personalities=new();public static MainSection MainObjectives=new();public class PersonalitiesSection{public bool TimmyExtrasEnabled;}public class MainSection{public float CrossFloorSplinterChance=0,PmcLootCellCooldownSeconds=600,SameFloorLootYTolerance=1.5f;}}
 public static class Log{public static List<string> Lines=new();public static void Debug(string s)=>Lines.Add(s);public static void Info(string s)=>Lines.Add(s);}
 public static class DoorRoutingDiag{public static void LogBefore(Squad s,Waypoint w,EFT.Interactive.Door d){}}
 public static class DoorNavMesh{public static void CloseCarver(EFT.Interactive.Door d)=>Opened.Remove(d.GetInstanceID());public static HashSet<int> Opened=new();public static bool IsCarverOpened(int id)=>Opened.Contains(id);public static bool OpenCarver(EFT.Interactive.Door d)=>Opened.Add(d.GetInstanceID());}
 public partial class WaypointSystem {
  private const float TimmyWrongCellProba=.2f;private float _cellSize=75;
  public struct Cell{public int Congestion;public List<Waypoint> Waypoints;}
  internal Cell[,] _cells=new Cell[1,1]{{new Cell{Waypoints=new()}}};internal Dictionary<Entity,Vector2Int> _assignments=new();internal Dictionary<int,int> _claims=new();
  internal HashSet<int> Unreachable=new();private bool _cachedDispatchPick;private Dictionary<int,HashSet<int>> _squadReachable=new();private bool IsSquadKnownReachable(Squad s,int id)=>s!=null&&_squadReachable.TryGetValue(s.Id,out var set)&&set.Contains(id);private void MarkSquadReachable(int squad,int id){if(squad<0)return;if(!_squadReachable.TryGetValue(squad,out var set))_squadReachable[squad]=set=new();set.Add(id);}public int Force;public Waypoint Candidate;
  public Waypoint Assign(Squad s)=>AssignWaypoint(s,new(0,0));public bool Denied(Squad s,Waypoint w)=>HasFailedDoorOnPath(s,w);
  private Waypoint PickFromCell(in Cell c,Entity e,Vector2Int xy) {
   if(Candidate!=null)return e is not Squad squad || !HasFailedDoorOnPath(squad,Candidate) ? Candidate : null;
   return PickFromCell(in c,e,xy,null);
  }
  public Waypoint Select(Squad s)=>PickFromCell(in _cells[0,0],s,new(0,0));
  public bool Detour=true;
  private const float TimmyForgetBlacklistProba=.05f;
  private Queue<int> _pendingRemoval=new();private void RemoveWaypoint(int id){}
  private HashSet<float> _exhaustedFloorsScratch=new();
  private bool IsLootCooldownActive(Entity e,Vector2Int c)=>false;
  private bool CellHasRuntimeLootPoi(Cell c)=>false;
  private bool CanDiscoverCorpse(Squad squad, Waypoint point) => true; // All fixture corpses are visible.
  private float? ResolveSquadFloor(Squad s,Vector2Int c,List<Waypoint> w,float t)=>null;
  private bool IsRuntimeWaypoint(Waypoint w)=>false;
  private bool WasCorpseKilledBySquad(int id,int squad)=>false;
  private bool SquadCanUseWaypoint(Squad s,bool? pmc,Waypoint w)=>true;
  private bool SquadOwnsQuest(Squad s,Waypoint w)=>true;
  private bool RequiresReachabilityCheck(WaypointCategory c)=>true;

  private bool HasLineOfSightToCorpse(Squad s,Waypoint w)=>true;
  private bool WithinLootDetourRange(Waypoint w,Squad s)=>Detour;

  private bool RerollFloorIfExhausted(Squad s,Vector2Int xy,List<Waypoint> w,bool? pmc,bool bl,bool lc,float tol,HashSet<float> ex,out float y){y=0;return false;}
  private static bool IsSquadPmc(Squad s)=>s.Pmc;
  private bool IsWaypointMainAnchorOfSquad(Squad s,Waypoint w)=>s.Main;
  private Vector2Int? PickRandomAdjacentValidCell(Vector2Int c)=>null;
  private void LogScopedPick(Squad s,Vector2Int c,Waypoint w){}
  private void PropagateForce(Vector2Int c,float f){Force+=(int)f;}
  private static bool HasActiveKillsRoamMain(Squad s)=>false;
  private static bool IsLootCategory(WaypointCategory c)=>c is WaypointCategory.LooseLoot or WaypointCategory.ContainerLoot or WaypointCategory.Corpse;
  private Vector2Int WorldToCell(Vector3 p)=>new(0,0);
  private object ZoneFloorForCell(Squad s,Vector2Int c)=>null;
  private bool MatchesDestinationFloor(object f,Waypoint w)=>true;
  private bool IsValidCell(Vector2Int c)=>c.x==0&&c.y==0;
  private bool IsSquadKnownUnreachable(Squad s,int id)=>Unreachable.Contains(id) || _squadUnreachable.TryGetValue(s.Id,out var set) && set.Contains(id);
  private float ScopedWaypointWeight(Squad s,Waypoint w)=>1;
  private static float XzDistanceSqr(Vector3 a,Vector3 b){var d=a-b;return d.x*d.x+d.z*d.z;}
 }
}

namespace EFT {public class Health {public bool IsAlive=true;}public class Player {public Health HealthController=new();}public enum WildSpawnType {Pmc,Scav} public class BotOwner{public bool IsDead;public Vector3 Position;public Profile Profile=new();} public class Profile{public Info Info=new();}public class Info{public Settings Settings=new();}public class Settings{public WildSpawnType Role=WildSpawnType.Pmc;} public static class Roles{public static bool IsPMC(this WildSpawnType r)=>r==WildSpawnType.Pmc;}}
