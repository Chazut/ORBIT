using Orbit.Systems;
using Orbit.Navigation;
using EFT;
using UnityEngine;

int checks = 0;
void Check(bool ok,string why) { checks++; if(!ok)throw new Exception(why); }
var ws=new WaypointSystem(); var result=new List<CoverPoint>(); var diagnostics=new AmbushSearchBudget();
ws.CollectCorpseEscortCover(default,result,true,diagnostics);
Check(diagnostics.NativeQueries==1 && diagnostics.NativeDataMissing==1 && result.Count==0,"missing controller recorded");
ws._botsController=new(); ws.CollectCorpseEscortCover(default,result,true,diagnostics);
Check(diagnostics.NativeDataMissing==2,"missing cover data recorded");
ws._botsController.CoversData=new();
var data=ws._botsController.CoversData;
ws.CollectCorpseEscortCover(default,result,true,diagnostics);
Check(diagnostics.NativeDataMissing==2 && diagnostics.NativePoints==0,"empty catalogue differs from unavailable data");
NativePoint Point(Vector3 p,CoverType type=CoverType.Wall)=>new(){Position=p,CoverType=type};
data.Voxels.Add(new(){Points=[Point(new(5,0,0)),Point(new(5,0,0)),Point(new(6,0,0),CoverType.Foliage),
 Point(new(6,0,1),CoverType.Other),Point(new(0,5,0)),Point(new(16,0,0))]});
ws.CollectCorpseEscortCover(default,result,true,diagnostics);
Check(result.Count==2 && result[0].Category==CoverCategory.Hard && result[1].Category==CoverCategory.Soft,"hard/soft candidates retained and duplicates excluded");
Check(diagnostics.NativePoints==6 && diagnostics.NativeHeightRejected==1 && diagnostics.NativeTypeRejected==1 && diagnostics.NativeRangeRejected==1,"filter causes counted independently");
Check(data.LastRange==3 && data.Extended,"voxel query scope unchanged");
data.Voxels[0].Points=[Point(new(1,0,0)),Point(new(5,3,0)),Point(new(6,0,0))];
ws.CollectCorpseEscortCover(default,result);
Check(result.Count==1 && result[0].Position.x==6,"ordinary corpse escort still applies inner radius and2m height");
ws.CollectCorpseEscortCover(default,result,true);
Check(result.Count==3,"ambush retains near samples and4m gathering height");
data.Voxels[0].Points=Enumerable.Range(0,100).Select(i=>Point(new(i*.1f,0,0))).ToList();
ws.CollectCorpseEscortCover(default,result,true,diagnostics);
Check(result.Count==64,"native batch stays capped64");
data.Voxels.Clear();ws.CollectCorpseEscortCover(default,result,true,diagnostics);
Check(result.Count==0,"scratch clears without stale results");
Check(diagnostics.Diagnostics.Contains("dataMissing=2") && diagnostics.Diagnostics.Contains("heightFiltered=1"),"diagnostic output preserves cause counters");
Console.WriteLine($"PASS {checks} production cover collection checks");

public enum CoverType { Wall,Foliage,Other }
public enum CoverLevel { Stay,Sit }
namespace UnityEngine {
 public struct Vector3(float x,float y,float z) {
  public float x=x,y=y,z=z; public float sqrMagnitude=>x*x+y*y+z*z;
  public Vector3 normalized { get { float m=MathF.Sqrt(sqrMagnitude);return m>0?new(x/m,y/m,z/m):default; } }
  public static Vector3 operator -(Vector3 a,Vector3 b)=>new(a.x-b.x,a.y-b.y,a.z-b.z);
  public static Vector3 operator +(Vector3 a,Vector3 b)=>new(a.x+b.x,a.y+b.y,a.z+b.z);
  public static Vector3 operator *(Vector3 a,float b)=>new(a.x*b,a.y*b,a.z*b);
 }
 public static class Mathf { public const float PI=MathF.PI; public static float Abs(float f)=>MathF.Abs(f); public static float Cos(float f)=>MathF.Cos(f); public static float Sin(float f)=>MathF.Sin(f); }
}
namespace UnityEngine.AI {
 public enum NavMeshPathStatus { PathComplete,PathPartial }
 public class NavMeshPath { public Vector3[] corners=[];public NavMeshPathStatus status; }
 public struct NavMeshHit { public Vector3 position; }
 public static class NavMesh {public const int AllAreas=-1;
 public static bool SamplePosition(Vector3 v,out NavMeshHit h,float r,int mask){h=new(){position=v};return true;}
 public static bool CalculatePath(Vector3 a,Vector3 b,int mask,NavMeshPath path)=>true; }
}
namespace EFT {
 public class BotsController { public CoverData CoversData; }
 public class CoverData { public List<Voxel> Voxels=new();public int LastRange;public bool Extended;
  public (int x,int y,int z) GetIndexes(Vector3 p)=>(0,0,0);
  public List<Voxel> GetVoxelesExtended(int x,int y,int z,int range,bool extended){LastRange=range;Extended=extended;return Voxels;}
 }
 public class Voxel { public List<NativePoint> Points=new(); }
 public class NativePoint { public Vector3 Position,WallDirection;public CoverType CoverType;public CoverLevel CoverLevel; }
}
namespace EFT.Interactive {public class Door {}}
namespace Orbit.Entities {public class Agent {public int Id;public Vector3 Position;}}
namespace Orbit.Helpers {public static class PathHelper {public static float TotalLength(Vector3[] a)=>0;}}
namespace Orbit.Navigation {
 public enum WaypointCategory { Synthetic }
 public class Waypoint(int id,WaypointCategory category,string name,Vector3 position,float radius,List<EFT.Interactive.Door> doors,List<CoverPoint> covers,object target) {}
}
namespace Orbit.Systems {
 public partial class WaypointSystem {
  private readonly Dictionary<int,int> _claims=new();internal BotsController _botsController;
  private int NewRuntimeWaypointId()=>0;
  private bool IsReachableFromPosition(Vector3 a,Vector3 b)=>true;
 }
}
