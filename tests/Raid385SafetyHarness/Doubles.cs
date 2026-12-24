namespace UnityEngine {
 public class Object {public static void Destroy(Object o){} }
 public struct Vector3(float x,float y,float z) {
  public float x=x,y=y,z=z;public static Vector3 zero=>new();public static Vector3 one=>new(1,1,1);public static Vector3 up=>new(0,1,0);public float sqrMagnitude=>x*x+y*y+z*z;
  public static Vector3 operator +(Vector3 a,Vector3 b)=>new(a.x+b.x,a.y+b.y,a.z+b.z);
  public static Vector3 operator -(Vector3 a,Vector3 b)=>new(a.x-b.x,a.y-b.y,a.z-b.z);
  public static Vector3 operator *(Vector3 a,float s)=>new(a.x*s,a.y*s,a.z*s);
 }
 public struct Quaternion {public static Quaternion identity=>new();}
 public struct Matrix4x4 {internal Transform T;public static Matrix4x4 identity=>new();public Vector3 MultiplyPoint3x4(Vector3 p){if(T==null)return p;p-=T.position;float c=MathF.Cos(T.Angle),s=MathF.Sin(T.Angle);return new(c*p.x+s*p.z,p.y,-s*p.x+c*p.z);}}
 public class Transform {public Vector3 position,localScale=Vector3.one;public float Angle;public Quaternion rotation;public Vector3 lossyScale=>localScale;public Matrix4x4 worldToLocalMatrix=>new(){T=this};public void SetParent(Transform t,bool keep){} }
 public class GameObject(string name="") : Object {public bool activeInHierarchy=true,activeSelf=true;public Transform transform=new();public void SetActive(bool on){activeSelf=activeInHierarchy=on;} public T AddComponent<T>() where T:new()=>new();}
 public class Collider : Object {static int serial;readonly int id=++serial;public int GetInstanceID()=>id;public bool enabled=true,isTrigger;public GameObject gameObject=new();public Transform transform=new();public T GetComponent<T>() where T:class=>null;public virtual Bounds bounds=>new(transform.position,Vector3.one);}
 public class BoxCollider : Collider {public Vector3 center,size;public override Bounds bounds {get{float c=MathF.Abs(MathF.Cos(transform.Angle)),s=MathF.Abs(MathF.Sin(transform.Angle));return new(transform.position+center,new(c*size.x+s*size.z,size.y,s*size.x+c*size.z));}}}
 public struct Bounds(Vector3 center,Vector3 size) {
  public Vector3 center=center,size=size;public Vector3 extents=>size*.5f;
  public void Expand(Vector3 v){size+=v;}
  public bool Contains(Vector3 p){var d=p-center;var h=extents;return MathF.Abs(d.x)<=h.x&&MathF.Abs(d.y)<=h.y&&MathF.Abs(d.z)<=h.z;}
  public bool Intersects(Bounds b){var h=(size+b.size)*.5f;var d=b.center-center;return MathF.Abs(d.x)<=h.x&&MathF.Abs(d.y)<=h.y&&MathF.Abs(d.z)<=h.z;}
  public void Encapsulate(Vector3 p){var a=center-extents;var b=center+extents;a=new(MathF.Min(a.x,p.x),MathF.Min(a.y,p.y),MathF.Min(a.z,p.z));b=new(MathF.Max(b.x,p.x),MathF.Max(b.y,p.y),MathF.Max(b.z,p.z));center=(a+b)*.5f;size=b-a;}
 }
 public static class Mathf {public static float Abs(float v)=>MathF.Abs(v);public static float Max(float a,float b)=>MathF.Max(a,b);}
}
namespace UnityEngine.AI {public enum NavMeshObstacleShape {Box} public class NavMeshObstacle {public bool carving,carveOnlyStationary;public NavMeshObstacleShape shape;public UnityEngine.Vector3 center,size;}}
public class MineDirectional : UnityEngine.Object {
 public static List<MineDirectional> Mines=new();public string name="test mine";public UnityEngine.GameObject gameObject=new();public UnityEngine.Transform transform=>gameObject.transform;public List<UnityEngine.Collider> Colliders=new();public T[] GetComponentsInChildren<T>()=>Colliders.Cast<T>().ToArray();
}
public class MineDirectionalColliders { }
namespace Orbit {public static class Log {public static void Info(string s){} }}
