using System;
using System.Collections.Generic;
using UnityEngine;
using EFT.Interactive;
namespace Comfort.Common { public static class Singleton<T> where T:new() { public static T Instance=new(); } }
namespace Orbit.Core { public class OrbitManager { public Orbit.Systems.DoorSystem DoorSystem=new(); } }
namespace UnityEngine {
 public struct Vector2Int(int x,int y) { public int x=x,y=y; public static Vector2Int operator+(Vector2Int a,Vector2Int b)=>new(a.x+b.x,a.y+b.y); }
 public struct Ray(Vector3 p,Vector3 d) { public Vector3 origin=p,direction=d; }
 public class Collider { public Bounds bounds=new(); }
 public struct Bounds { public bool Blocking; public void Expand(float x) {} public bool Contains(Vector3 p)=>false; public bool IntersectRay(Ray r,out float d) { d=.1f;return Blocking; } }
}
namespace UnityEngine.AI {
 public enum NavMeshPathStatus { PathComplete,PathPartial,PathInvalid }
 public class NavMeshPath { public Vector3[] corners=Array.Empty<Vector3>(); public NavMeshPathStatus status; }
 public struct NavMeshHit { public Vector3 position; }
 public static class NavMesh {
  public static bool SamplePosition(Vector3 point,out NavMeshHit hit,float radius,int mask){hit=new(){position=point};return true;}
  public const int AllAreas=-1;
  public static Func<Vector3,Vector3,(NavMeshPathStatus,Vector3[])> Path=(a,b)=>(NavMeshPathStatus.PathComplete,new[]{a,b});
  public static bool CalculatePath(Vector3 a,Vector3 b,int areas,NavMeshPath p) { var r=Path(a,b);p.status=r.Item1;p.corners=r.Item2;return p.status!=NavMeshPathStatus.PathInvalid; }
 }
}
namespace Orbit.Looting { public static class ItemPriceLookup { public static float GetPrice(TestItem item)=>item.Price;public static float GetPricePerSlot(TestItem item)=>item.PerSlot; } }
namespace Orbit.Systems {
 public class DoorSystem {
  public readonly List<Door> Doors=new(); public void Nearby(Vector3 p,float r,List<Door> target) { target.Clear();target.AddRange(Doors); }
 }
 public partial class WaypointSystem {
  private class Cell { public List<Orbit.Navigation.Waypoint> Waypoints=new(); }
  private readonly Cell[,] _cells=new Cell[3,3];
  private float _cellSize=100;
  private UnityEngine.AI.NavMeshPath _reachabilityScratchPath=new();
  public WaypointSystem() { for(int x=0;x<3;x++) for(int y=0;y<3;y++) _cells[x,y]=new(); }
  public Vector2Int WorldToCell(Vector3 p)=>new(1,1);
  public bool IsValidCell(Vector2Int c)=>c.x>=0&&c.x<3&&c.y>=0&&c.y<3;
 }
}
