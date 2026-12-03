using System.Collections;
using System.Reflection;
using UnityEngine;
namespace UnityEngine {
 public class Transform {public string name="parent";public Transform parent;}
 public class GameObject {public bool activeInHierarchy=true;public int layer=12;public Scene scene=new();}
 public class Scene {public string name="LighthouseRework";}
 public struct RaycastHit {public Collider collider;public float distance;}
}
namespace EFT {
 public enum EBotState {Active,Inactive}
 public class Player {public string ProfileId="enemy";public Vector3 Position;public GameObject gameObject=new();}
 public class Profile {public string Nickname="observer";}
 public class Memory {public EnemyInfo GoalEnemy;}
 public class BotOwner {public string ProfileId="observer";public bool IsDead;public EBotState BotState;public Profile Profile=new();public Memory Memory=new();public GameObject gameObject=new();public Vector3 Position;}
 public class GameWorld {public object Manager;public object GetComponent(Type t)=>Manager;}
}
public class EnemyInfo {public EFT.BotOwner Owner;public EFT.Player Person=new();public bool IsVisible,CanShoot;}
namespace Comfort.Common {public static class Singleton<T> {public static T Instance;}}
namespace HarmonyLib {public static class AccessTools {public static PropertyInfo Property(Type t,string n)=>t.GetProperty(n);public static FieldInfo Field(Type t,string n)=>t.GetField(n,BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public);}}
namespace Orbit.Helpers {public static class OptionalModTypes {public static Type Find(string name)=>name.EndsWith("ERaycastCheck")?typeof(RayCheck):typeof(VisionManager);}}
public enum RayCheck {LineofSight,Shoot,Vision}
namespace Orbit.Systems {public static class DormancySystem {public static HashSet<string> Dormant=[];public static bool IsDormantProfile(string id)=>Dormant.Contains(id);}}
public class VisionManager {public IDictionary Bots=new Hashtable();}
public class VisionBot {public EFT.BotOwner BotOwner;public bool BotActive=true,BotInStandBy;public VisionEnemies EnemyController=new();}
public class VisionEnemies {public IDictionary Enemies=new Hashtable();}
public class VisionEnemy {public Vision Vision=new();}
public class Vision {public Angles Angles=new();public Parts EnemyParts=new();}
public class Angles {public float AngleToEnemy=10,MaxVisionAngle=120;public bool CanBeSeen=true;}
public class Parts {public bool CanBeSeen,LineOfSight;public object[] PartsArray=[new Part()];}
public class CompactPart {public string BodyPart="Head";private Ray[] _raycastResults=[new(),new(),new()];}
public class Part {public string BodyPart="Head";public IDictionary RaycastResults=new Hashtable{{"Vision",new Ray()}};}
public class Ray {public float TimeLastChecked=2;public RaycastHit LastRaycastHit=new(){collider=new(),distance=.3f};}
