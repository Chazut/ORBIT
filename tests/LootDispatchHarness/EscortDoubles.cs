using System;
using System.Collections.Generic;
using UnityEngine;
using Orbit.Entities;

public enum CoverType { Wall, Foliage, Other }
public enum CoverLevel { Stay, Sit, Lay }
namespace EFT
{
    public class Player { public Health HealthController=new(); }
    public class Health { public bool IsAlive; }
    public class BotsController { public CoverData CoversData=new(); }
    public class CoverData
    {
        public List<Voxel> Voxels=new();
        public (int x,int y,int z) GetIndexes(Vector3 v)=>(0,0,0);
        public List<Voxel> GetVoxelesExtended(int x,int y,int z,int radius,bool active)=>Voxels;
    }
    public class Voxel { public List<Point> Points=new(); }
    public class Point { public Vector3 Position,WallDirection;public CoverType CoverType;public CoverLevel CoverLevel; }
}
namespace UnityEngine.AI
{
    public enum NavMeshPathStatus { PathComplete,PathPartial,PathInvalid }
    public class NavMeshPath { public Vector3[] corners;public NavMeshPathStatus status; }
    public struct NavMeshHit { public Vector3 position; }
    public static class NavMesh
    {
        public const int AllAreas=-1;
        public static int PathCalls,SampleCalls;
        public static Func<Vector3,Vector3,bool> Reachable=(a,b)=>true;
        public static Func<Vector3,Vector3> Sample=v=>v;
        public static bool SamplePosition(Vector3 v,out NavMeshHit h,float distance,int area)
        { SampleCalls++;h=new(){position=Sample(v)};return (h.position-v).sqrMagnitude<=distance*distance; }
        public static bool CalculatePath(Vector3 a,Vector3 b,int area,NavMeshPath path)
        { PathCalls++;path.corners=new[]{a,b};var ok=Reachable(a,b);path.status=ok?NavMeshPathStatus.PathComplete:NavMeshPathStatus.PathPartial;return true; }
        public static void Reset(){PathCalls=SampleCalls=0;Reachable=(a,b)=>true;Sample=v=>v;}
    }
}
namespace Orbit.Helpers
{
    public static class PathHelper
    {
        public static float TotalLength(Vector3[] points){float sum=0;for(int i=1;i<points.Length;i++)sum+=(points[i]-points[i-1]).magnitude;return sum;}
    }
}
namespace Orbit.Systems
{
    public partial class WaypointSystem
    {
        internal EFT.BotsController _botsController=new();
        private int _next=10000000;
        private int NewRuntimeWaypointId()=>++_next;
        internal bool IsReachableFromPosition(Vector3 a,Vector3 b)=>UnityEngine.AI.NavMesh.Reachable(a,b);
    }
}
