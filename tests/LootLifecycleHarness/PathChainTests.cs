using System;
using Orbit.Navigation;
using UnityEngine;
using UnityEngine.AI;

// Raid 117: Unity's path search stops early on long routes and reports PathPartial for connected targets.
static class PathChainTests
{
    static bool Same(Vector3 p,Vector3 q)=>(p-q).sqrMagnitude<1e-6f;
    internal static void Run(Action<bool,string> check)
    {
        var a=new Vector3(0,0,0);var m=new Vector3(100,0,0);var d=new Vector3(150,0,0);var b=new Vector3(200,0,0);
        var path=new NavMeshPath();var leg=new NavMeshPath();
        var old=NavMesh.Path;
        try
        {
            // Long connected route: the first query stops at m, the next one from m arrives.
            NavMesh.Path=(f,t)=>Same(f,a)?(NavMeshPathStatus.PathPartial,new[]{a,m}):(NavMeshPathStatus.PathComplete,new[]{f,t});
            var ok=PartialPathChain.Calculate(a,b,path,leg,out var status,out var corners,out var queries);
            check(ok&&status==NavMeshPathStatus.PathComplete&&queries==2,"a long route completes from the partial end");
            check(corners.Length==3&&Same(corners[0],a)&&Same(corners[1],m)&&Same(corners[2],b),"merged corners keep every leg once, in walking order");

            // Locked door: the next query from the door ends where it starts, so the blocked end stays.
            NavMesh.Path=(f,t)=>(NavMeshPathStatus.PathPartial,new[]{f,Same(f,a)?d:f});
            ok=PartialPathChain.Calculate(a,b,path,leg,out status,out corners,out queries);
            check(ok&&status==NavMeshPathStatus.PathPartial&&queries==2&&Same(corners[corners.Length-1],d),"a real gap keeps its blocked end after one extra query");

            // Long route to a locked door: the chain reaches the door and stops there.
            NavMesh.Path=(f,t)=>Same(f,a)?(NavMeshPathStatus.PathPartial,new[]{a,m}):Same(f,m)?(NavMeshPathStatus.PathPartial,new[]{m,d}):(NavMeshPathStatus.PathPartial,new[]{f,f});
            ok=PartialPathChain.Calculate(a,b,path,leg,out status,out corners,out queries);
            check(ok&&status==NavMeshPathStatus.PathPartial&&queries==3&&Same(corners[corners.Length-1],d),"a far locked room ends at its door");

            foreach (var snapStart in new[] {true, false})
            {
                var up = new Vector3(0,4,0);
                NavMesh.Path=(f,t)=>Same(f,a)?(NavMeshPathStatus.PathPartial,new[]{a,m})
                    :(NavMeshPathStatus.PathComplete,snapStart?new[]{m+up,b}:new[]{m,b+up});
                ok=PartialPathChain.Calculate(a,b,path,leg,out status,out corners,out queries);
                check(ok&&status==NavMeshPathStatus.PathPartial&&queries==2&&Same(corners[1],m),
                    "a continuation cannot jump between floors at either end");
            }

            // Endless partial progress is bounded.
            NavMesh.Path=(f,t)=>(NavMeshPathStatus.PathPartial,new[]{f,f+new Vector3(10,0,0)});
            ok=PartialPathChain.Calculate(a,b,path,leg,out status,out corners,out queries);
            check(ok&&status==NavMeshPathStatus.PathPartial&&queries==PartialPathChain.MaxQueries,"the chain stops after MaxQueries queries");

            NavMesh.Path=(f,t)=>(NavMeshPathStatus.PathInvalid,Array.Empty<Vector3>());
            ok=PartialPathChain.Calculate(a,b,path,leg,out status,out corners,out queries);
            check(!ok&&status==NavMeshPathStatus.PathInvalid&&corners.Length==0,"an unmappable start fails");
        }
        finally { NavMesh.Path=old; }
    }
}
