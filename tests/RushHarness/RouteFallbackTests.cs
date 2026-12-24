using Orbit.Navigation;
using UnityEngine;
using UnityEngine.AI;

internal static class RouteFallbackTests
{
    internal static void Run()
    {
        int checks=0;
        void Check(bool ok,string name) {checks++;if(!ok)throw new Exception(name);}
        void Reset()
        {
            NavMesh.SampleQuery=(p,r)=>(true,new(p.x,0,p.z));
            NavMesh.PathQuery=null;NavMesh.Route=null;NavMesh.Result=null;NavMesh.Calls=0;
        }
        bool Find(OperationRouteSearch search,out Vector3 point,out bool final,int expansion=0,
            bool floors=false,List<Vector3> avoided=null)
        {
            bool result;int slices=0;
            do
            {
                var calls=NavMesh.Calls;
                result=search.Find(new(),new(100,0,0),out point,out final,expansion,avoided,floors);
                Check(NavMesh.Calls-calls<=3,"maximum three path queries per slice, including retries");
                Check(++slices<300,"bounded search completion");
            } while(search.Pending);
            return result;
        }
        foreach(var floors in new[]{false,true}) foreach(var expansion in new[]{0,1,2})
        {
            Reset();var badChecks=0;
            NavMesh.PathQuery=(a,b,path)=>
            {
                if(Vector3.Distance(b,new(85,0,0))<.001f)
                {badChecks++;path.status=NavMeshPathStatus.PathPartial;path.corners=[a,new(84.5f,0,0)];}
                else if(b.x>=85) {path.status=NavMeshPathStatus.PathPartial;path.corners=[a,new(85,0,0)];}
                else {path.status=NavMeshPathStatus.PathComplete;path.corners=[a,b];}
                return true;
            };
            var search=new OperationRouteSearch();
            Check(Find(search,out var leg,out var final,expansion,floors),"complete fallback survives better partial endpoint");
            Check(!final&&leg.x<85&&leg.x>=20,"fallback remains an intermediate leg");
            Check(badChecks==(floors?0:1),"floor-aware routes prefer a known complete leg; other routes verify a duplicate wall endpoint only once");
            Check(search.Diagnostics.Contains("approachRejected="+(floors?0:1))&&search.Diagnostics.Contains("lastRejection="+(floors?"none":"partial-endpoint")),"diagnostics reflect performed checks only");
            search.Reset();
            Check(search.Diagnostics.Contains("approachChecks=0")&&search.Diagnostics.Contains("lastRejection=none"),"reset clears diagnostics");
            NavMesh.SampleQuery=(p,r)=>(false,p);
            Check(!Find(search,out _,out _),"reset discards previous candidates");
            Check(search.Diagnostics.Contains("no-sample:23"),"no mesh diagnostic");
        }
        foreach(var reason in new[]{"partial","invalid","failed"})
        {
            Reset();var seen=new Dictionary<float,int>();
            NavMesh.PathQuery=(a,b,path)=>
            {
                seen.TryGetValue(b.x,out var n);seen[b.x]=++n;
                if(b.x>=90) {path.status=NavMeshPathStatus.PathPartial;path.corners=[a,new(90,0,0)];return true;}
                if(n>1&&b.x>20)
                {path.status=reason=="partial"?NavMeshPathStatus.PathPartial:NavMeshPathStatus.PathInvalid;path.corners=[a];return reason!="failed";}
                path.status=NavMeshPathStatus.PathComplete;path.corners=[a,b];return true;
            };
            var search=new OperationRouteSearch();
            Check(Find(search,out var leg,out var final)&&leg.x==20&&!final,"third complete candidate used after repeated "+reason+" rejections");
            Check(search.Diagnostics.Contains("approachRejected=3"),"each discarded candidate counted");
            var expected=reason=="partial"?"partial-endpoint":reason=="invalid"?"invalid-endpoint":"query-failed";
            Check(search.Diagnostics.Contains("lastRejection="+expected),"precise final verification reason "+reason);
        }
        Reset();int local=0;
        NavMesh.PathQuery=(a,b,path)=>
        {
            if(b.x>=98) {path.status=NavMeshPathStatus.PathPartial;path.corners=[a,new(85+(local++%20)*.6f,0,0)];}
            else if(b.x>=85) {path.status=NavMeshPathStatus.PathInvalid;path.corners=[a];}
            else {path.status=NavMeshPathStatus.PathComplete;path.corners=[a,b];}
            return true;
        };
        var crowded=new OperationRouteSearch();
        Check(Find(crowded,out var alternative,out var done)&&alternative.x==65&&!done,"many partial candidates cannot crowd out complete alternatives");
        Check(crowded.Diagnostics.Contains("approachRejected=8"),"partial candidate pool bounded at eight");

        Reset();int sameEndpoint=0;
        NavMesh.PathQuery=(a,b,path)=>
        {
            if(b.x>=85) {path.status=NavMeshPathStatus.PathPartial;path.corners=[a,new(65,0,0)];}
            else if(b.x==65&&++sameEndpoint>1) {path.status=NavMeshPathStatus.PathInvalid;path.corners=[a];}
            else {path.status=NavMeshPathStatus.PathComplete;path.corners=[a,b];}
            return true;
        };
        var duplicate=new OperationRouteSearch();
        Check(Find(duplicate,out var different,out done)&&different.x==40&&!done,"same endpoint shared by complete and partial paths is discarded once");
        Check(sameEndpoint==2&&duplicate.Diagnostics.Contains("approachRejected=1"),"cross-pool duplicates cannot consume repeated verification slices");

        Reset();NavMesh.PathQuery=(a,b,path)=>{path.status=NavMeshPathStatus.PathComplete;path.corners=[a,b];return true;};
        var direct=new OperationRouteSearch();
        Check(Find(direct,out var destination,out done)&&done&&destination.x==100,"local full route still arrives normally");

        Reset();NavMesh.PathQuery=(a,b,path)=>
        {path.status=b.x>=85?NavMeshPathStatus.PathPartial:NavMeshPathStatus.PathComplete;path.corners=[a,b.x>=85?new(85,0,0):b];return true;};
        var remembered=new OperationRouteSearch();
        Check(Find(remembered,out var next,out done,avoided:[new(85,0,0),new(65,0,0)])&&next.x==40&&!done,"approach history excludes both partial and complete revisits");
        Check(remembered.Diagnostics.Contains("visited:21"),"visited rejections diagnosed");

        Reset();NavMesh.PathQuery=(a,b,path)=>{path.status=NavMeshPathStatus.PathPartial;path.corners=[a,a];return true;};
        var blocked=new OperationRouteSearch();
        Check(!Find(blocked,out _,out done,2,true)&&!done,"truly unreachable target still fails without remote arrival");
        Check(blocked.Diagnostics.Contains("near:279"),"no-progress endpoints diagnosed");
        NavMesh.SampleQuery=null;NavMesh.PathQuery=null;
        Console.WriteLine($"PASS {checks} alternative route and rejection diagnostic checks");
    }
}
