using Comfort.Common;
using EFT;
using EFT.Interactive;
using Orbit.Entities;
using Orbit.Helpers;
using Orbit.Navigation;
using Orbit.Settings;
using Orbit.Systems;
using UnityEngine;
using UnityEngine.AI;

internal static class Raid216Tests
{
    internal static void Run(Action<bool,string> check)
    {
        foreach(var scenario in new[]{"partial legs","descending terrain","sideways detour","closest blocked frontier"})
        {
            Reset();
            var site=new RushPoint{Id="marked",Name="Water treatment marked room",Kind="Marked",X=200,
                DoorId="door",LootX=202,Radius=1,SearchSeconds=1};
            if(scenario=="descending terrain") site.Y=site.LootY=-40;
            var s=new Squad();s.Members.Add(new(){Squad=s,BotCategory="PMC",Position=new()});
            var w=new WaypointSystem();w.Setup([site]);
            var door=new Door{transform=new(){position=new(site.X,site.Y,site.Z)}};w.Door(door);
            var m=w.RollRushMain(s);s.MainObjectives=[m];
            NavMesh.PathQuery=(a,b,path)=>
            {
                if(scenario=="sideways detour")
                {
                    var allowed=Vector3.Distance(a,b)<5 || Math.Abs(a.z)>=30 || Math.Abs(b.x)<.01 && Math.Abs(b.z)>=30;
                    path.status=allowed?NavMeshPathStatus.PathComplete:NavMeshPathStatus.PathInvalid;
                    path.corners=allowed?[a,b]:[a];return allowed;
                }
                if(scenario=="descending terrain")
                {
                    var allowed=Vector3.Distance(a,b)<85;
                    path.status=allowed?NavMeshPathStatus.PathComplete:NavMeshPathStatus.PathInvalid;
                    path.corners=allowed?[a,b]:[a];return allowed;
                }
                var end=Vector3.MoveTowards(a,b,40);
                if(scenario=="closest blocked frontier") end=new(Math.Min(120,end.x),0,0);
                path.status=Vector3.Distance(end,b)<.01?NavMeshPathStatus.PathComplete:NavMeshPathStatus.PathPartial;
                path.corners=[a,end];return true;
            };
            if(scenario=="descending terrain") NavMesh.SampleQuery=(p,r)=>
            {
                var ground=new Vector3(p.x,-p.x*.2f,p.z);
                return(Math.Abs(ground.y-p.y)<=r,ground);
            };
            var unlocks=0;var legs=0;var last=new Vector3();var widened=false;
            for(var tick=0;tick<1400&&!m.Completed;tick++)
            {
                Time.time+=.2f;Time.frameCount++;var calls=NavMesh.Calls;
                w.TickRush(s,false);w.PumpWork();
                check(NavMesh.Calls-calls<=3,"bounded route queries "+scenario);
                if(door.UnlockCalls>unlocks) check(Vector3.Distance(s.Leader.Position,door.transform.position)<=2,"no remote unlock "+scenario);
                unlocks=door.UnlockCalls;
                if(s.Leader.Objective.Location is {} point && Vector3.Distance(last,point.Position)>.1)
                {
                    legs++;last=point.Position;
                    if(Math.Abs(last.z)>=30)widened=true;
                    s.Leader.Position=point.Position;
                    // Native movement can flag failure when it stops at a partial endpoint.
                    s.Leader.Objective.Status=scenario=="partial legs"&&point.Position.x<199?ObjectiveStatus.Failed:ObjectiveStatus.Finished;
                }
            }
            if(scenario=="closest blocked frontier")
            {
                check(m.Completed&&m.Rush.Status=="failed: unreachable",$"unreachable marked room never succeeds (completed={m.Completed}, status={m.Rush.Status}, time={Time.time}, position={s.Leader.Position})");
                check(s.Leader.Position.x>=119&&door.UnlockCalls==0,"walk to closest connected frontier before failing");
                check(m.Rush.Snapshot()[0].State=="skipped: unreachable","RR point retains failure");
            }
            else
            {
                check(m.Completed&&m.Rush.Status=="completed","reachable marked approach succeeds "+scenario);
                check(door.UnlockCalls==1&&m.Rush.Snapshot()[0].State=="visited","physical marked visit "+scenario);
                if(scenario=="partial legs")check(legs>=5,"many partial legs finish despite mover failed status");
                if(scenario=="sideways detour")check(widened,"lateral detour used before abandonment");
            }
        }
        Reset();
        {
            var s=new Squad();s.Members.Add(new(){Squad=s,BotCategory="PMC"});
            var w=new WaypointSystem();w.Setup(new[]{5f,25f,45f}.Select(x=>new RushPoint{Id="s"+x,Name="s"+x,Kind="Spawn",X=x,Radius=1,SearchSeconds=1}).ToList());
            ServerConfig.Rush.SpawnSectors=2;
            var m=w.RollRushMain(s);s.MainObjectives=[m];
            NavMesh.SampleQuery=(p,r)=>(p.x>10,p);
            for(var tick=0;tick<1000&&!m.Completed;tick++)
            {
                Time.time+=.2f;Time.frameCount++;w.TickRush(s,false);w.PumpWork();
                if(s.Leader.Objective.Location is {} point){s.Leader.Position=point.Position;s.Leader.Objective.Status=ObjectiveStatus.Finished;}
            }
            check(m.Rush.Snapshot().Count(x=>x.State=="visited")==2,"skipped spawn sector does not consume visit quota");
            check(m.Completed&&m.Rush.Status=="completed","remaining spawn sectors finish opening objective");
        }
        Reset();
    }
    private static void Reset()
    {
        Time.time=1;Time.frameCount=0;ServerConfig.Rush=new();ServerConfig.Rush.Average.Chance=1;
        ServerConfig.Rush.Average.SpawnWeight=1;NavMesh.PathQuery=null;NavMesh.SampleQuery=null;
        NavMesh.Route=null;NavMesh.Result=null;NavMesh.SampleOffset=new();NavMesh.Reachable=NavMesh.SampleOk=true;
        UnityEngine.Random.value=0;Singleton<AbstractGame>.Instance=new();
    }
}
