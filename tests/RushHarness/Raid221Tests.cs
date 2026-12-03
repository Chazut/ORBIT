using Orbit.Navigation;
using UnityEngine;
using UnityEngine.AI;

internal static class Raid221Tests
{
    internal static void Run(Action<bool,string> check)
    {
        foreach(var sign in new[]{1f,-1f})
        {
            NavMesh.Route=null;NavMesh.Result=null;
            var target=new Vector3(0,15*sign,10);
            var under=new Vector3(0,0,10);
            NavMesh.SampleQuery=(p,r)=>
            {
                var floor=(float)Math.Round(p.y/5)*5;
                return (Math.Abs(p.y-floor)<1.25,new(p.x,floor,p.z));
            };
            NavMesh.PathQuery=(a,b,path)=>
            {
                var stair=b.x>30 && Math.Abs(b.y-5*sign)<.1;
                var arrived=a.x>30 && Math.Abs(a.y-5*sign)<.1;
                var same=Vector3.Distance(b,under)<.01;
                path.status=stair||arrived||same?NavMeshPathStatus.PathComplete:NavMeshPathStatus.PathPartial;
                path.corners=path.status==NavMeshPathStatus.PathComplete?[a,b]:[a,under];return true;
            };
            var route=new OperationRouteSearch();var history=new List<Vector3>();var origin=new Vector3();
            bool Find(int expansion,out Vector3 point,out bool final)
            {
                bool result;
                do {var count=NavMesh.Calls;result=route.Find(origin,target,out point,out final,expansion,history,true);
                    check(NavMesh.Calls-count<=3,"height search limited to three path queries per slice");}while(route.Pending);
                return result;
            }
            check(Find(0,out var leg,out var done)&&!done&&leg.x>30&&Math.Abs(leg.y-5*sign)<.1,
                "autonomous vertical search prefers reachable stairs over the partial wall endpoint");
            origin=leg;OperationRouteSearch.Remember(history,origin);route.Reset();
            check(Find(0,out leg,out done)&&done&&Math.Abs(leg.y-target.y)<.1,"complete path after staircase reaches correct floor");
        }
        NavMesh.SampleQuery=null;NavMesh.PathQuery=(a,b,p)=>{p.status=NavMeshPathStatus.PathPartial;p.corners=[a,a];return true;};
        var blocked=new OperationRouteSearch();var ok=false;bool final;
        do {var calls=NavMesh.Calls;ok=blocked.Find(new(),new(0,15,1),out _,out final,2,null,true);
            check(NavMesh.Calls-calls<=3,"disconnected mesh work bounded");}while(blocked.Pending);
        check(!ok&&!final,"disconnected roof remains failed, no remote arrival");
        NavMesh.SampleQuery=null;NavMesh.PathQuery=null;
    }
}
