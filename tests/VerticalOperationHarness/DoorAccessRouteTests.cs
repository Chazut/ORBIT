using Orbit.Navigation;
using UnityEngine;
using UnityEngine.AI;

internal static class DoorAccessRouteTests
{
    internal static void Run()
    {
        int checks=0;
        void Check(bool value,string message){checks++;if(!value)throw new Exception(message);}
        var origin=new Vector3(-3,0,0);
        var target=new Vector3(0,0,0);
        NavMesh.SampleQuery=(p,r)=>(true,target);
        NavMesh.PathQuery=(a,b,p)=>{p.status=NavMeshPathStatus.PathComplete;p.corners=[a,b+new Vector3(-.8f,0,0)];return true;};
        var search=new OperationRouteSearch();
        bool found=false;bool arrived=false;
        do
        {
            int before=NavMesh.Calls;
            found=search.Find(origin,target,out _,out arrived,localAccess:true,groundedTarget:true,
                finalPoint:p=>p.x>=-.1f);
            Check(NavMesh.Calls-before<=3,"door access retains navigation slice budget");
        }while(!found&&search.Pending);
        Check(!found||!arrived,"complete path ending behind obstruction cannot authorize interaction");
        Check(search.Diagnostics.Contains("interaction:20"),"rejected actual endpoints are diagnosed");

        search.Reset();
        var failed=target;
        NavMesh.SampleQuery=(p,r)=>(true,p);
        NavMesh.PathQuery=(a,b,p)=>{p.status=NavMeshPathStatus.PathComplete;p.corners=[a,b];return true;};
        found=false;Vector3 selected=default;bool final=false;
        do{found=search.Find(origin,target,out selected,out final,avoided:new[]{failed},localAccess:true,groundedTarget:true);}
        while(!found&&search.Pending);
        Check(found&&final,"alternative local standing point remains reachable");
        Check(Vector3.Distance(selected,failed)>=.35f,"failed access position is not selected again");
        Check(search.Diagnostics.Contains("visited:4"),"small failed-anchor neighborhood is diagnosed");

        search.Reset();
        Check(search.Find(origin,target,out selected,out final,localAccess:true,groundedTarget:true,finalPoint:p=>true)
            &&final&&selected==target,"valid door access remains accepted");
        NavMesh.SampleQuery=null;NavMesh.PathQuery=null;
        Console.WriteLine($"Door access routes: {checks} checks passed");
    }
}
