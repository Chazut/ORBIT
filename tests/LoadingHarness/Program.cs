using EFT;
using EFT.Interactive;
using Orbit;
using Orbit.Helpers;
using Orbit.Navigation;
using UnityEngine;
using UnityEngine.AI;
using UObject=UnityEngine.Object;

var checks=0;
void Check(bool value,string why){checks++;if(!value)throw new Exception(why);}
var random=new System.Random(4871);
var data=new AICoversData{VoxelesArray=new NavGraphVoxelSimple[14,12,14]};
for(int x=0;x<data.MaxX;x++)for(int y=0;y<data.MaxY;y++)for(int z=0;z<data.MaxZ;z++)
{
    var v=data.VoxelesArray[x,y,z]=new();
    for(int n=0;n<random.Next(0,5);n++)
    {
        var p=new Vector3(x*10+(float)random.NextDouble()*10,y*5+(float)random.NextDouble()*5,z*10+(float)random.NextDouble()*10);
        v.Points.Add(new(){Position=p,WallDirection=new(1,0,0),CoverType=(CoverType)(n%3),CoverLevel=CoverLevel.Stay});
        if(n==1)v.Points.Add(new(){Position=p,WallDirection=new(0,0,1),CoverType=CoverType.Foliage});
    }
    v.DoorLinks.Add(new(){Door=new(){transform=new(){position=new(x*10,y*5,z*10)}}});
}
// Compare the production voxel collector with the shipped helper contract, including
// negative/outside indexes, upper edges, doors-only cells and multiple vertical layers.
#if LOADING_PROFILE
var query=new LoadingCoverQuery();
for(int i=0;i<800;i++)
{
    var pos=new Vector3(random.Next(-30,180),random.Next(-15,90),random.Next(-30,180));
    int range=i%8;var index=data.GetIndexes(pos);
    var expected=data.GetVoxelesExtended(index.x,index.y,index.z,range,true);
    Check(expected.SequenceEqual(query.Query(data,pos,range)),"voxel order or boundary changed");
}
#endif
NavMesh.Sample=p=>
{
    if((int)MathF.Abs(p.x+p.z)%23==0)return(false,p);
    return(true,new Vector3(MathF.Round(p.x*2)/2,p.y,MathF.Round(p.z*2)/2));
};
NavMesh.Route=(a,b)=>
{
    int bucket=(int)MathF.Abs(b.x*3+b.z*5+b.y*7)%13;
    if(bucket==0)return(false,NavMeshPathStatus.PathInvalid,Array.Empty<Vector3>());
    if(bucket==1||MathF.Abs(a.y-b.y)>3)return(true,NavMeshPathStatus.PathPartial,new[]{a,b});
    if(bucket==2)return(true,NavMeshPathStatus.PathComplete,new[]{a,a+new Vector3(0,0,25),b});
    if(bucket==3)
    {
        var points=new Vector3[40];
        for(int j=0;j<points.Length;j++)points[j]=new(a.x+(b.x-a.x)*j/39,a.y+(b.y-a.y)*j/39,a.z+(b.z-a.z)*j/39);
        return(true,NavMeshPathStatus.PathComplete,points);
    }
    return(true,NavMeshPathStatus.PathComplete,new[]{a,b});
};
var bots=new BotsController{CoversData=data};
var old=new LegacyGatherer(75,bots);
int beforePaths=NavMeshPath.Allocations;
var current=new CurrentGatherer(75,bots);
#if LOADING_PROFILE
Check(NavMeshPath.Allocations-beforePaths==1,"one reusable path per gatherer");
#endif
long oldAllocations=0,newAllocations=0;int oldPaths=0,newPaths=0,oldCorners=0,newCorners=0;
#if LOADING_PROFILE
using(var profile=new LoadingProfile())
#endif
{
#if LOADING_PROFILE
    using var timer=LoadingProfile.Measure(LoadingProfile.Phase.Waypoints);
#endif
    for(int i=0;i<900;i++)
    {
        var p=new Vector3(random.Next(0,140),random.Next(0,60),random.Next(0,140));
        var kind=(WaypointCategory)(i%6);
        int paths=NavMesh.Calls,corners=NavMeshPath.CornerArrays;long alloc=GC.GetAllocatedBytesForCurrentThread();
        var a=kind==WaypointCategory.Synthetic?old.CreateSyntheticWaypoint(p):old.Create(kind,p);
        oldAllocations+=GC.GetAllocatedBytesForCurrentThread()-alloc;oldPaths+=NavMesh.Calls-paths;oldCorners+=NavMeshPath.CornerArrays-corners;
        paths=NavMesh.Calls;corners=NavMeshPath.CornerArrays;alloc=GC.GetAllocatedBytesForCurrentThread();
        var b=kind==WaypointCategory.Synthetic?current.CreateSyntheticWaypoint(p):current.Create(kind,p);
        newAllocations+=GC.GetAllocatedBytesForCurrentThread()-alloc;newPaths+=NavMesh.Calls-paths;newCorners+=NavMeshPath.CornerArrays-corners;
        Check(a.Position.Equals(b.Position)&&a.Radius==b.Radius,"arrival or position changed");
        Check(a.Doors.SequenceEqual(b.Doors),"door hints changed");
        Check(a.Covers.Count==b.Covers.Count,"cover count changed");
        for(int j=0;j<a.Covers.Count;j++)
        {
            var left=a.Covers[j];var right=b.Covers[j];
            Check(left.Position.Equals(right.Position)&&left.Direction.Equals(right.Direction)&&left.Level==right.Level&&left.Category==right.Category,"cover/order/type changed");
        }
    }
#if LOADING_PROFILE
    Check(profile.PathCacheHits>0,"duplicate targets actually exercised");
    Check(profile.CornerFallbacks>0,"long paths actually exercised");
    profile.Complete();
#endif
}
#if LOADING_PROFILE
Check(newPaths<oldPaths,"duplicate path calls reduced");
Check(newCorners<oldCorners/4,"corner arrays reduced");
Check(newAllocations<oldAllocations,"managed allocations reduced in deterministic fixture");
// The same target with a different threshold must use the length, not a cached boolean.
var probe=new LoadingPathProbe();var target=new Vector3(3,0,0);
NavMesh.Route=(a,b)=>(true,NavMeshPathStatus.PathComplete,new[]{a,b});
probe.Begin(Vector3.zero);
Check(!probe.Reachable(target,2)&&probe.Reachable(target,3),"cache retains distance threshold");
probe.Begin(new(3,4,0));Check(!probe.Reachable(target,3),"new origin invalidates cache");
NavMesh.Route=(a,b)=>(false,NavMeshPathStatus.PathInvalid,Array.Empty<Vector3>());
probe.Begin(Vector3.zero);Check(!probe.Reachable(target,float.PositiveInfinity),"invalid path with infinite limit");
NavMesh.Route=(a,b)=>(true,NavMeshPathStatus.PathComplete,Enumerable.Range(0,100).Select(i=>new Vector3(i,0,0)).ToArray());
foreach(bool zero in new[]{false,true})
{
    NavMesh.ZeroOnOverflow=zero;var longProbe=new LoadingPathProbe();longProbe.Begin(Vector3.zero);
    Check(!longProbe.Reachable(target,40)&&longProbe.Reachable(target,99),"full long path, both native overflow conventions");
}
NavMesh.ZeroOnOverflow=false;
NavMesh.Route=(a,b)=>(true,NavMeshPathStatus.PathComplete,Array.Empty<Vector3>());
probe.Begin(Vector3.zero);Check(probe.Reachable(target,0),"empty complete native path retains baseline semantics");
// Inventory: preserve active/inactive/type order and prevent stale objects next raid.
UObject.Scene.Clear();
var active=new Door();var inactive=new Door();inactive.gameObject.activeInHierarchy=false;
var noCollider=new Door{Collider=null};var switchObject=new WorldInteractiveObject();
UObject.Scene.AddRange(new UObject[]{active,switchObject,inactive,noCollider});UObject.Scans=0;
using(var profile=new LoadingProfile())
{
    Check(LoadingSceneInventory.Interactables(true).SequenceEqual(new WorldInteractiveObject[]{active,switchObject,inactive,noCollider}),"inclusive scan order");
    Check(LoadingSceneInventory.Doors().SequenceEqual(new[]{active,inactive,noCollider}),"typed scan order");
    Check(LoadingSceneInventory.Interactables(false).Where(o=>o.Collider!=null).OfType<Door>().SequenceEqual(new[]{active}),"DoorSystem filters preserved");
    Check(UObject.Scans==1,"three inventories share one scan");
    using(var inner=new LoadingProfile()){Check(!ReferenceEquals(LoadingProfile.Current,profile),"nested scope isolated");inner.Complete();}
    Check(ReferenceEquals(LoadingProfile.Current,profile),"parent scope restored");profile.Complete();
}
Check(LoadingProfile.Current==null,"scope released");
UObject.Scene.Clear();var nextDoor=new Door();UObject.Scene.Add(nextDoor);
using(var profile=new LoadingProfile()){Check(LoadingSceneInventory.Doors().Single()==nextDoor,"no previous raid objects");profile.Complete();}
try{using var failed=new LoadingProfile();throw new InvalidOperationException("fixture");}catch(InvalidOperationException){}
Check(LoadingProfile.Current==null&&Log.Reports.Last().Contains("status=failed"),"failure releases inventory and logs failure");
Check(Log.Reports.Any(l=>l.Contains("status=ready")&&l.Contains("phasesInclusive=")),"completion reports inclusive timings");
#else
Check(newPaths == oldPaths && newCorners == oldCorners, "shipped gatherer matches baseline navigation cost");
#endif
Console.WriteLine($"PASS {checks} checks; 900 old/new waypoint comparisons; paths {oldPaths}->{newPaths}; corner arrays {oldCorners}->{newCorners}; fixture managed bytes {oldAllocations}->{newAllocations}. Unity timing not measured.");
