namespace UnityEngine {
 public static class Time { public static float time; }
 public class GameObject { public readonly Transform transform; public readonly List<Component> components=new(); public GameObject(){transform=new(this);}
 public T GetComponent<T>() where T:class=>components.OfType<T>().FirstOrDefault();
 public void GetComponentsInChildren<T>(bool includeInactive,List<T> list) { list.Clear(); list.AddRange(components.OfType<T>()); }
 public T Add<T>() where T:Component,new(){var c=new T{gameObject=this};components.Add(c);return c;}}
 public class Transform(GameObject root) { public GameObject gameObject=root; public Transform parent; public bool IsChildOf(Transform t)=>this==t || parent!=null&&parent.IsChildOf(t); }
 public class Component { public GameObject gameObject;public Transform transform=>gameObject.transform; }
 public class Renderer:Component { public bool forceRenderingOff; public bool enabled=true; }
 public class Light:Component { public bool enabled=true; }
}
public class WeaponPrefab:UnityEngine.Component {}
namespace EFT {public class Player { public string ProfileId;public Hands HandsController=new();public Health HealthController=new(); } public class Hands {public UnityEngine.GameObject ControllerGameObject;} public class Health{public bool IsAlive=true;} }
namespace Orbit {public static class Log {public static bool DebugEnabled=true;public static void Debug(string s){} public static void Warning(string s)=>throw new Exception(s);} }
namespace Orbit.Helpers {public static class PerformanceJournal{public static bool Enabled=true;public static List<string> Events=new();public static void Event(string k,string p,string d)=>Events.Add(d);} }
namespace Orbit.Systems {public static class DormancySystem {public static HashSet<string> Sleeping=new();public static bool IsDormantProfile(string p)=>Sleeping.Contains(p);} }

namespace Orbit.Helpers
{
    internal enum TransitionPhase { GhostVisualScan, GhostVisualApply }
    internal static class TransitionPerformance
    {
        internal static IDisposable Measure(TransitionPhase phase) => null;
    }
}
