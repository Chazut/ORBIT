using System;
using System.Collections.Generic;
namespace UnityEngine {
 public static class Time {public static float time=200,realtimeSinceStartup=1000;}
 public static class Random {public static float Next; public static int Calls; public static float value {get{Calls++;return Next;}}}
 public record struct Vector2(float x, float y);
 public record struct Quaternion(float x, float y, float z, float w);
 public record struct Color(float r, float g, float b, float a);
 public struct Vector3 {
  public float x,y,z; public Vector3(float x,float y=0,float z=0){this.x=x;this.y=y;this.z=z;}
  public float sqrMagnitude=>x*x+y*y+z*z;
  public static Vector3 operator -(Vector3 a,Vector3 b)=>new(a.x-b.x,a.y-b.y,a.z-b.z);
  public static float Distance(Vector3 a,Vector3 b)=>(float)Math.Sqrt((a-b).sqrMagnitude);
 }
 public static class Mathf {public static float Min(float a,float b)=>Math.Min(a,b);public static float Clamp(float x,float a,float b)=>Math.Clamp(x,a,b);public static float Sqrt(float x)=>MathF.Sqrt(x);public static float Max(float a,float b)=>Math.Max(a,b);public static float Lerp(float a,float b,float t)=>a+(b-a)*Math.Clamp(t,0,1);}
}
namespace Orbit.Systems {
 public static class Log {public static void Debug(string s){} public static void Info(string s){}}
 public enum PersonalityArchetype {VeryAggressive,Aggressive,Cautious,Timmy,Balanced}
 public class Profile {public EFT.BotInfo Info;public string Nickname="Native";public bool PlayerScav;public bool WillBeAPlayerScav()=>PlayerScav;}
 public class Bot {public Profile Profile=new();}
 public class Player {public string ProfileId=Guid.NewGuid().ToString();public UnityEngine.Vector3 Position;public Health HealthController=new();}
 public class Health {public bool IsAlive=true;}
 public class WeaponSoundPlayer {public bool IsSilenced;}
 public class NativeBot {public Player GetPlayer=new();}
 public class GhostUnit {public Squad Squad;public List<Agent> Agents=new();public List<NativeBot> VanillaBots=new();public int Count=>Agents.Count+VanillaBots.Count;}
 public class Agent {public Player Player=new();public UnityEngine.Vector3 Position;public EFT.BotOwner Bot=new();public Squad Squad;public bool IsDormant=true;}
 public class Squad {
 public int Id=12;public object Personality=new();public PersonalityArchetype Archetype=PersonalityArchetype.Aggressive;
 public List<Agent> Members=new(){new Agent{Player=new Player{ProfileId="leader"},Position=new UnityEngine.Vector3(100)},new Agent{Player=new Player{ProfileId="follower"},Position=new UnityEngine.Vector3(101)}};
 public float InvestigateNoiseExpiresAt;
 public List<MainObjective> MainObjectives=new();
 public Activity Operation, Camp=new(), CorpseEscort=new();
 public bool Dormant=true,ExtractRequested; public UnityEngine.Vector3? InvestigateNoisePosition;
 public float GhostFightUntil,LastNoiseReactionAt=-999;
 }
}

namespace Orbit.Systems {
 public class Activity { public bool Active; }
 public class MainObjective { public bool ActiveRush; public static bool HasPendingRush(List<MainObjective> objectives) => objectives.Exists(m=>m.ActiveRush); }
 internal enum TransitionPhase { HearingSource,HearingTelemetry,HearingNative,HearingAvailability,HearingInvestigate }
 internal static class TransitionPerformance { internal static IDisposable Measure(TransitionPhase phase) => null; }
}
namespace Orbit.Helpers { internal static class DiagnosticCapture { internal static void Wake(Orbit.Api.OrbitGhostWake wake) { } } }
