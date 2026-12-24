using UnityEngine;
public enum EDamageType { Undefined, Landmine, Fall }
namespace UnityEngine {
 public static class Time { public static float realtimeSinceStartup; }
 public struct Vector3(float x,float y,float z) { public float x=x,y=y,z=z; public override string ToString()=>$"({x},{y},{z})"; }
 public class GameObject { public bool activeSelf=true; }
}
namespace UnityEngine.AI {
 public struct NavMeshHit { public Vector3 position; }
 public static class NavMesh { public const int AllAreas=-1; public static int Calls; public static bool Fail; public static bool SamplePosition(Vector3 p,out NavMeshHit hit,float r,int mask){Calls++;if(Fail)throw new Exception("unavailable");hit=new(){position=p};return true;} }
}
namespace EFT {
 public interface IPlayer { string ProfileId {get;} }
 public class Profile { public string Nickname="Kita";public Info Info=new(); }
 public class Info { public Settings Settings=new(); }
 public class Settings { public string Role="followerGluhar"; }
 public class Movement { public bool IsGrounded=true; }
 public class Player:IPlayer { public string ProfileId {get;set;}="test";public string KillerId; public IPlayer LastAggressor;public Vector3 Position;public Profile Profile=new();public Movement MovementContext=new();public void OnDead(EDamageType damageType){} }
 public class BotOwner { public Player GetPlayer=new();public string BotState="Active";public GameObject gameObject=new(); }
}
namespace Orbit.Systems { public static class DormancySystem { public static bool Ghost;public static bool IsDormantProfile(string id)=>Ghost; } }
namespace Orbit.Navigation { public static class DangerZones { public static bool IsInside(Vector3 p)=>false; } }
namespace Orbit.Helpers {
 public static class Log { public static List<string> Lines=new();public static void Warning(string line)=>Lines.Add(line); }
 public static class PerformanceJournal { public static List<string> Entries=new();public static void Event(string name,string id,string detail)=>Entries.Add(name+":"+id+":"+detail); }
}
namespace SPT.Reflection.Patching { public abstract class ModulePatch { protected abstract System.Reflection.MethodBase GetTargetMethod(); }public class PatchPrefix:Attribute{} }
