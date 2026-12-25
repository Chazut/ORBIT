using EFT;
using UnityEngine;
using Orbit.Systems;
using Orbit.Patches;
using HarmonyLib;
using System.Reflection;
using Comfort.Common;
using Orbit.Core;

int checks=0;
void Check(bool condition,string text){if(!condition)throw new Exception(text);checks++;}
var harmony=new Harmony("test.spawn-contact");
foreach(var patch in new TestModulePatch[]{new GhostSpawnRegistrationPatch(),new GhostSpawnActivationPatch(),new GhostSpawnContactPatch()})
{
 var method=(MethodBase)patch.GetType().GetMethod("GetTargetMethod",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(patch,null);
 HarmonyMethod Find(string name) => patch.GetType().GetMethod(name) is { } m ? new HarmonyMethod(m) : null;
 harmony.Patch(method, prefix:Find("Prefix"), postfix:Find("Postfix"), finalizer:Find("Finalizer"));
}
#if SPT5
BirdEyeChecks.Run(Check);
#endif
foreach(var block in new[]{"none","human-close","groupmate-close","target-groupmate-close","human-target","seen","shooting","under-fire","enemy-memory","hurt","medicine","grenade","floor","ineligible","scoped-member","expired","spectator","no-human","disabled","real-fights","wake-preferred","old-target","old-ghost","unregistered"})
{
 Time.time=100;var d=new DormancySystem();Singleton<OrbitManager>.Instance=new(){DormancySystem=d};
 var human=new Player{AIData=new(){IsAI=false},Position=new(0,0,0)};d.World.AllAlivePlayersList.Add(human);
 var a=new BotOwner{Position=new(650,0,0)};var b=new BotOwner{Position=new(665,0,0)};
 a.PreActivate();b.PreActivate();a.Activate();b.Activate();var e=new EnemyInfo{Owner=a,Person=b.GetPlayer};
 switch(block){
 case "human-close":human.Position=new(600,0,0);break;
 case "groupmate-close":case "target-groupmate-close":case "scoped-member":var c=new BotOwner{Position=new(block=="scoped-member"?700:100,0,0)};c.PreActivate();(block=="target-groupmate-close"?b:a).BotsGroup.Members.Add(c);if(block=="scoped-member")d.Scoped=c.Position;break;
 case "human-target":e.Person=human;break;case "seen":e.HaveSeenPersonal=true;break;case "shooting":e.PersonalShoot=1;break;
 case "under-fire":a.Memory.IsUnderFire=true;break;case "enemy-memory":a.Memory.GoalEnemy=new(){Person=human};break;
 case "hurt":a.GetPlayer.HealthController.Current=400;break;case "medicine":b.Medecine.Using=true;break;case "grenade":a.WeaponManager.Grenades.ThrowindNow=true;break;
 case "floor":d.Floor=1;break;case "ineligible":b.Eligible=false;break;case "expired":Time.time=109;break;case "spectator":d.Spectator=true;break;case "no-human":d.World.AllAlivePlayersList.Clear();break;case "disabled":d.Enabled=false;break;case "real-fights":d.Real=true;break;case "wake-preferred":d.Config.GhostAwakeBehavior="wake_ghost";break;
 case "old-target":case "old-ghost":Time.time=110;var fresh=new BotOwner{Position=a.Position};fresh.PreActivate();a=fresh;e.Owner=a;if(block=="old-ghost")d.DormantProfileIds.Add(b.ProfileId);break;
 case "unregistered":b=new BotOwner{Position=b.Position};e.Person=b.GetPlayer;break;
 }
 a.Memory.GoalEnemy=e;
 Check(ReferenceEquals(a.Memory.GoalEnemy,e)==(block!="none"&&block!="old-ghost"),"real setter initial contact policy: "+block);
 if(block=="none") {
  Check(!d.DeferSpawnContact(new(){Owner=a,Person=human}),"player never hidden by spawn grace");
  Time.time=109;a.Memory.GoalEnemy=e;Check(ReferenceEquals(a.Memory.GoalEnemy,e),"initialization hold expires even when sleep is refused elsewhere");
  a.PreActivate();a.Activate();Check(!d.DeferSpawnContact(e),"repeat activation cannot rearm first-spawn window");
 }
}
Console.WriteLine($"Spawn contact: {checks} checks passed, including patched goal setter.");

namespace UnityEngine {public static class Mathf {public static float Sqrt(float n)=>MathF.Sqrt(n);} public static class Time {public static float time;} public struct Vector3(float x,float y,float z){public float x=x,y=y,z=z;public float sqrMagnitude=>x*x+y*y+z*z;public static Vector3 operator -(Vector3 a,Vector3 b)=>new(a.x-b.x,a.y-b.y,a.z-b.z);}}
namespace Comfort.Common {public static class Singleton<T>{public static T Instance;}}
namespace Orbit.Core {public class BotRoster { public Agent GetAgent(BotOwner owner)=>null; } public class Agent { public bool IsDormant; } public class OrbitManager {public DormancySystem DormancySystem;}}

namespace EFT {
 public enum EBotState { PreActive, Active } public enum WildSpawnType {pmc,shooterBTR} public enum EBodyPart{Common}
 public class Info {public string Nickname="bot";public Settings Settings=new();} public class Settings {public WildSpawnType Role;}public class Profile{public string Id="id";public string Nickname="bot";public Info Info=new();}
 public class AIData{public bool IsAI=true;public BotOwner BotOwner;}
 public class Health {public bool IsAlive=true;public float Current=440;public HP GetBodyPartHealth(EBodyPart p,bool b)=>new(){Current=Current,Maximum=440};} public struct HP{public float Current,Maximum;}
 public class Player {public int RaidId;public Profile Profile=new();public string ProfileId=Guid.NewGuid().ToString();public AIData AIData=new();public Vector3 Position;public Health HealthController=new();}
 public class BotMemory {public BotOwner _owner;public bool IsUnderFire;private EnemyInfo _goal;public EnemyInfo GoalEnemy{[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)] get=>_goal;[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)] set=>_goal=value;}}
 public class Group {public List<BotOwner> Members=new();public int MembersCount=>Members.Count;public BotOwner Member(int i)=>Members[i];}
 public class Medicine {public bool Using;}public class Grenades {public bool ThrowindNow;}public class Weapons {public Grenades Grenades=new();}
 public class BrainDouble { public BrainDouble BaseBrain=>this;public BrainDouble CurLayerInfo=>this;public string Name()=>"None"; }
 public class BotOwner {
  public BrainDouble Brain;
  [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)] public void Activate()=>BotState=EBotState.Active;
  public EBotState BotState { get; [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)] set; }
  public BotOwner(){GetPlayer.AIData.BotOwner=this;BotsGroup.Members.Add(this);}
  public string ProfileId=>GetPlayer.ProfileId;
  public Vector3 Position{get=>GetPlayer.Position;set=>GetPlayer.Position=value;}public Player GetPlayer=new();public BotMemory Memory=new();public Group BotsGroup=new();public bool IsDead,Eligible=true;public Profile Profile=new();public Medicine Medecine=new();public Weapons WeaponManager=new();
  [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)] public void PreActivate(){}
 }
 public class World {public List<Player> AllAlivePlayersList=new();}
}
public class EnemyInfo {public void SetVisible(bool value)=>IsVisible=value; public void SetCanShoot(bool value)=>CanShoot=value;public EFT.BotOwner Owner;public EFT.Player Person;public bool HaveSeenPersonal,IsVisible,CanShoot;public int PersonalShoot;}
namespace Orbit.Systems {
 public class Config {public bool NativeGhostMovement=true;public string GhostAwakeBehavior="sleep_awake";}
 public static class Log{public static void Warning(string msg){}public static void Info(string message){}}
 public partial class DormancySystem {
  internal HashSet<string> DormantProfileIds=new();
  private enum GhostFightsMode{Simulated,Real,Off} private GhostFightsMode _fightsMode;
  private bool _enabled=true,_spectatorSuspended;private readonly Config _cfg=new();private int _minAwakeBots;private readonly float _sleepDistanceSqr=62500,_scavSleepDistanceSqr=48400;private readonly EFT.World _gameWorld=new();
  public EFT.World World=>_gameWorld;public Config Config=>_cfg;public bool Enabled{set=>_enabled=value;}public bool Spectator{set=>_spectatorSuspended=value;}public bool Real{set=>_fightsMode=GhostFightsMode.Real;}public int Floor{set=>_minAwakeBots=value;}public static bool GhostMovementEnabled=true;public Vector3? Scoped;
  private float MinSqrDistanceToHumans(Vector3 p) => World.AllAlivePlayersList.Where(x=>!x.AIData.IsAI).Select(x=>(x.Position-p).sqrMagnitude).DefaultIfEmpty(float.MaxValue).Min();
  private bool IsNativeGhostEligible(EFT.BotOwner b)=>b.Eligible;private bool IsDefaultDormant(EFT.BotOwner b)=>false;private void UpdateScopeState(){}private bool InScopedView(Vector3 p,out object o){o=null;return Scoped.HasValue&&(p-Scoped.Value).sqrMagnitude<1;}
 }
}

namespace Orbit.Helpers {
 public static class PerformanceJournal { public static void Event(string kind, string profileId) { } }
 public static class SpawnDeathDiagnostics { public static void Register(EFT.BotOwner bot, bool active=false) { } }
}
namespace Orbit.Systems { public static class GhostBodyTransition { public static bool Busy(EFT.Player player) => false; } }
namespace Orbit.Patches { internal static class Log { public static void Warning(string msg) {} } }
