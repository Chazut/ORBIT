using System.Collections.Generic;
namespace UnityEngine
{
    public struct Vector3(float x,float y,float z) : System.IEquatable<Vector3>
    {
        public float x=x,y=y,z=z;
        public static Vector3 zero=>new(0,0,0);
        public float sqrMagnitude=>x*x+y*y+z*z;
        public float magnitude=>MathF.Sqrt(sqrMagnitude);
        public static Vector3 operator -(Vector3 a,Vector3 b)=>new(a.x-b.x,a.y-b.y,a.z-b.z);
        public static Vector3 operator +(Vector3 a,Vector3 b)=>new(a.x+b.x,a.y+b.y,a.z+b.z);
        public static float Distance(Vector3 a,Vector3 b)=>(a-b).magnitude;
        public bool Equals(Vector3 b)=>x.Equals(b.x)&&y.Equals(b.y)&&z.Equals(b.z);
        public override bool Equals(object b)=>b is Vector3 p&&Equals(p);
        public override int GetHashCode()=>HashCode.Combine(x,y,z);
    }
    public struct Vector3Int(int x,int y,int z) { public int x=x,y=y,z=z; }
    public static class Mathf
    {
        public const float PI=MathF.PI;
        public static float Sqrt(float x)=>MathF.Sqrt(x);
        public static float Cos(float x)=>MathF.Cos(x);
        public static float Sin(float x)=>MathF.Sin(x);
        public static float Clamp(float x,float a,float b)=>Math.Clamp(x,a,b);
        public static int Clamp(int x,int a,int b)=>Math.Clamp(x,a,b);
        public static int CeilToInt(float x)=>(int)MathF.Ceiling(x);
    }
    public class Object
    {
        public static readonly List<Object> Scene=new(); public static int Scans;
        public static T[] FindObjectsOfType<T>(bool includeInactive=false) where T:Object
        { Scans++; return Scene.OfType<T>().Where(x=>includeInactive||((MonoBehaviour)(Object)x).gameObject.activeInHierarchy).ToArray(); }
    }
    public class GameObject { public bool activeInHierarchy=true; }
    public class Transform { public Vector3 position; }
    public class MonoBehaviour:Object { public GameObject gameObject=new(); public Transform transform=new(); }
}
namespace EFT.Interactive
{
    public class WorldInteractiveObject:UnityEngine.MonoBehaviour { public object Collider=new(); }
    public class Door:WorldInteractiveObject { }
}
public enum CoverLevel { Lay, Stay }
public enum CoverType { Wall, Foliage, Other }
public class GroupPoint
{
    public UnityEngine.Vector3 Position,WallDirection; public CoverType CoverType; public CoverLevel CoverLevel;
}
public class DoorLink { public EFT.Interactive.Door Door; }
public class NavGraphVoxelSimple { public List<GroupPoint> Points=new(); public List<DoorLink> DoorLinks=new(); }
public class AICoversData
{
    public int MaxX=>VoxelesArray.GetLength(0); public int MaxY=>VoxelesArray.GetLength(1); public int MaxZ=>VoxelesArray.GetLength(2);
    public NavGraphVoxelSimple[,,] VoxelesArray;
    public UnityEngine.Vector3Int GetIndexes(UnityEngine.Vector3 p)=>new((int)((int)p.x/10f),(int)((int)p.y/5f),(int)((int)p.z/10f));
    public List<NavGraphVoxelSimple> GetVoxelesExtended(int x,int y,int z,int rad,bool onlyWithPoints)
    {
        var list=new List<NavGraphVoxelSimple>();
        for(int i=UnityEngine.Mathf.Clamp(x-rad,0,MaxX-1);i<UnityEngine.Mathf.Clamp(rad+x+1,0,MaxX-1);i++)
        for(int j=UnityEngine.Mathf.Clamp(y-rad,0,MaxY-1);j<UnityEngine.Mathf.Clamp(rad+y+1,0,MaxY-1);j++)
        for(int k=UnityEngine.Mathf.Clamp(z-rad,0,MaxZ-1);k<UnityEngine.Mathf.Clamp(rad+z+1,0,MaxZ-1);k++)
        { var v=VoxelesArray[i,j,k]; if(!onlyWithPoints||v.Points.Count>0) list.Add(v); }
        return list;
    }
}
namespace EFT { public class BotsController { public AICoversData CoversData; } }
namespace UnityEngine.AI
{
    public enum NavMeshPathStatus { PathComplete,PathPartial,PathInvalid }
    public class NavMeshPath
    {
        public static int Allocations,CornerArrays; public NavMeshPath(){Allocations++;}
        public Vector3[] Data=Array.Empty<Vector3>(); public NavMeshPathStatus status;
        public Vector3[] corners {get{CornerArrays++;return Data.ToArray();}}
        public int GetCornersNonAlloc(Vector3[] results)
        {
            if(NavMesh.ZeroOnOverflow && Data.Length>=results.Length)return 0;
            int n=Math.Min(results.Length,Data.Length); Array.Copy(Data,results,n);return n;
        }
    }
    public struct NavMeshHit {public Vector3 position;}
    public static class NavMesh
    {
        public const int AllAreas=-1; public static int Calls; public static bool ZeroOnOverflow;
        public static Func<Vector3,Vector3,(bool success,NavMeshPathStatus status,Vector3[] corners)> Route;
        public static Func<Vector3,(bool success,Vector3 point)> Sample;
        public static bool CalculatePath(Vector3 a,Vector3 b,int mask,NavMeshPath p)
        { Calls++;var r=Route(a,b);p.status=r.status;p.Data=r.corners;return r.success; }
        public static bool SamplePosition(Vector3 p,out NavMeshHit hit,float distance,int mask)
        {var r=Sample?.Invoke(p)??(true,p);hit=new(){position=r.Item2};return r.Item1;}
    }
}
namespace Orbit.Navigation
{
    public enum WaypointCategory { ContainerLoot,LooseLoot,Corpse,Quest,Synthetic,Exfil }
    public class Waypoint(int id,WaypointCategory category,string name,UnityEngine.Vector3 position,float radius,List<EFT.Interactive.Door> doors,List<CoverPoint> covers,UnityEngine.MonoBehaviour target)
    { public UnityEngine.Vector3 Position=position;public float Radius=radius;public List<EFT.Interactive.Door> Doors=doors; public List<CoverPoint> Covers=covers; }
}
namespace Orbit.Helpers
{
    public static class PathHelper
    { public static float TotalLength(UnityEngine.Vector3[] p){float n=0;for(int i=1;i<p.Length;i++)n+=UnityEngine.Vector3.Distance(p[i-1],p[i]);return n;} }
}
namespace Orbit
{
    public static class Log
    { public static List<string> Reports=new(); public static void Debug(string text){} public static void Loading(string text)=>Reports.Add(text); }
}
