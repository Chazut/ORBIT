using EFT;
using EFT.CameraControl;
using EFT.InventoryLogic;
namespace UnityEngine {
 public partial struct Vector3 {
  public Vector3(float x,float y,float z){this.x=x;this.y=y;this.z=z;}
  public float sqrMagnitude=>x*x+y*y+z*z;
  public Vector3 normalized=>this/(float)Math.Sqrt(sqrMagnitude);
  public void Normalize(){this=normalized;}
  public static Vector3 operator +(Vector3 a,Vector3 b)=>new(a.x+b.x,a.y+b.y,a.z+b.z);
  public static Vector3 operator /(Vector3 a,float f)=>new(a.x/f,a.y/f,a.z/f);
 }
 public static partial class Mathf {
  public const float Deg2Rad=MathF.PI/180,Rad2Deg=180/MathF.PI;
  public static float Tan(float f)=>MathF.Tan(f);public static float Atan(float f)=>MathF.Atan(f);
  public static float Cos(float f)=>MathF.Cos(f);public static float Sqrt(float f)=>MathF.Sqrt(f);
  public static float Max(float a,float b)=>Math.Max(a,b);public static float Clamp(float f,float a,float b)=>Math.Clamp(f,a,b);
 }
 public class Camera {public float fieldOfView=65;public bool enabled=true;public Transform transform=new();}
}
namespace EFT.CameraControl {
 public class OpticSight {}
 public class OpticManager
 {
  public OpticSight CurrentOpticSight;
  public bool IsAnyOpticCameraRendering => CurrentOpticSight != null;
  public UnityEngine.Camera Camera = new();
 }
 public class CameraManager {public static bool Exist=true;public static CameraManager Instance=new();public UnityEngine.Camera Camera=new();public OpticManager OpticCameraManager=new();}
}
namespace EFT.InventoryLogic {
 public class Item {public string Id="scope-1";}
 public class SightComponent {public Item Item=new();public float Zoom=4,MaxZoom=6;public float GetCurrentOpticZoom()=>Zoom;public float GetMaxOpticZoom()=>MaxZoom;}
 public class Weapon {public List<SightComponent> Sights=new();public IEnumerable<T> GetItemComponentsInChildren<T>(bool b)=>Sights.Cast<T>();}
}
namespace EFT {
 public class Health {public bool IsAlive=true;}
 public class AI {public bool IsAI;}
 public class ProfileInfo {public string MainProfileNickname="test";}
 public class Profile {public ProfileInfo Info=new();}
 public class Cache {public OpticSight CurrentModOpticSight=new();}
 public class Scope {public bool IsOptic=true;public SightComponent Mod=new();public Cache ScopePrefabCache=new();}
 public class Pwa {public Scope CurrentScope=new();}
 public class Player {
  public class FirearmController {public bool IsAiming=true;public Weapon Item=new();}
  public string ProfileId="p1";public bool IsYourPlayer;public AI AIData=new();public Health HealthController=new();
  public object HandsController=new FirearmController();public Pwa ProceduralWeaponAnimation=new();public Profile Profile=new();
  public UnityEngine.Vector3 LookDirection=new(0,0,1),Position;
 }
 public partial class GameWorld {public Player MainPlayer;public List<Player> AllAlivePlayersList=new();}
}
namespace BepInEx {
 public class BaseUnityPlugin {public bool isActiveAndEnabled=true;}
 public class PluginInfo {public BaseUnityPlugin Instance;}
}
namespace BepInEx.Bootstrap {public static class Chainloader {public static Dictionary<string,BepInEx.PluginInfo> PluginInfos=new();}}
namespace PiPDisabler {
 public class FakePlugin:BepInEx.BaseUnityPlugin {}
 internal static class ScopeLifecycle {
  internal static bool Enabled=true,Scoped=true,Bypassed,Throws;
  public static OpticSight ActiveOptic {get;set;}
  public static bool ShouldSuppressVanillaPiPNow(){if(Throws)throw new Exception("fixture");return Enabled&&Scoped&&!Bypassed;}
 }
 internal static class FovController {public static float Zoom=4;public static float GetEffectiveMagnification()=>Zoom;}
 internal static class FreelookTracker {public static bool IsFreelooking {get;set;}}
}
namespace Orbit {public static class Log {public static List<string> Lines=new();public static void Always(string s)=>Lines.Add(s);}}
