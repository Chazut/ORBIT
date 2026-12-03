using EFT.Interactive;
using Orbit.Entities;
using Orbit.Navigation;
using Orbit.Systems;
using UnityEngine;
using UnityEngine.AI;
using Random=UnityEngine.Random;
int checks=0;
void Check(bool ok,string message){checks++;if(!ok)throw new Exception(message);}
(WaypointSystem wp,Squad s,Agent m,Waypoint p,Door door) Setup(bool pmc=true)
{
    Time.frameCount++;Time.time=10;Random.Calls=0;Random.Values.Clear();DoorNavMesh.Opened.Clear();
    var door=new Door(240){transform=new(){position=new(0,3.26f,0)}};
    UnityEngine.Object.Doors=new[]{door};
    var p=new Waypoint{Id=1622,Position=new(2,3.26f,0),LockedDoorsOnPath=null};
    var s=new Squad{Pmc=pmc};s.Objective.Location=p;
    var m=new Agent{Id=1,Squad=s};m.Bot.Position=new(-2,2.24f,0);s.Leader=m;s.Members.Add(m);
    var wp=new WaypointSystem();wp.Path=(a,b,path)=>{path.status=NavMeshPathStatus.PathPartial;path.corners=new[]{a,new Vector3(-.5f,2.24f,0)};return true;};
    return(wp,s,m,p,door);
}
foreach(var ghost in new[]{false,true})foreach(var allow in new[]{false,true})
{
    var(wp,s,m,p,d)=Setup();m.IsDormant=ghost;Random.Values.Enqueue(allow?.1f:.99f);
    // The previous gate returned true without discovering any door or drawing the roll.
    Check(wp.TryPrepareMemberWaypoint(s,p)&&Random.Calls==0,"old metadata-only gate reproduces missed roll");
    Check(wp.TryPrepareMemberWaypoint(m,p,null,out var pending)==allow&&!pending,"partial member route is checked before assignment");
    Check(p.LockedDoorsOnPath?.Contains(d)==true,"small steps retain door detection");
    Check(Random.Calls==1,"exactly one decision for first room target");
    Check(DoorNavMesh.Opened.Contains(240)==allow,"only granted access prepares carver");
    Check(d.DoorState==EDoorState.Locked,"preparation never physically unlocks door");
    foreach(var id in new[]{1855,2701,2360})
    {
        var next=new Waypoint{Id=id,Position=new(3,3.26f,0),LockedDoorsOnPath=null};
        Time.frameCount++;
        Check(wp.TryPrepareMemberWaypoint(m,next,p,out pending)==allow,"badge, moonshine and kunai share decision");
        Check(Random.Calls==1,"no reroll for another item behind same door");
    }
    Check(m.IsDormant==ghost,"access check preserves Ghost state");
}
{
    var(wp,s,m,p,d)=Setup(false);
    Check(!wp.TryPrepareMemberWaypoint(m,p,null,out _)&&s.Objective.RepickRequested,"scav anchor requests new dispatch after discovery");
    var count=wp.Queries;
    for(int i=0;i<10;i++) Check(!wp.TryPrepareMemberWaypoint(m,p,null,out _),"known locked door remains ineligible");
    Check(wp.Queries==count&&Random.Calls==0,"scav rejection cannot reroll or query repeatedly");
    Check(!s.CompletedPoiIds.Contains(p.Id),"refusal does not consume loot");
    wp._cells[0,0].Waypoints.Add(p);
    Check(wp.Select(s)==null,"new shared selection excludes the refused scav anchor");
    Check(wp.FindRoamSplinterForMember(new(-5,2.24f,0),p.Position,s,new(),30,true,true,false,false)==null,"locked item filtered in subsequent selection");
    d.DoorState=EDoorState.Open;wp.Path=(a,b,path)=>{path.status=NavMeshPathStatus.PathComplete;path.corners=new[]{a,b};return true;};Time.frameCount++;
    Check(wp.TryPrepareMemberWaypoint(m,p,null,out _),"physical unlock restores scav access");
    Check(wp.Select(s)==p,"shared selection also accepts physically unlocked door");
}
foreach(var y in new[]{2.24f,7.2f})
{
    var(wp,s,m,p,d)=Setup();UnityEngine.Object.Doors=Array.Empty<Door>();
    wp.SeedPositive(p);
    wp.Path=(a,b,path)=>{path.status=NavMeshPathStatus.PathComplete;path.corners=new[]{a,new Vector3(b.x,y,b.z)};return true;};
    Check(!wp.TryPrepareMemberWaypoint(m,p,null,out _),"complete status cannot hide displaced endpoint");
    Check(!wp.PerSquadUnreachable(s,p) && m.AccessRejectedPoiIds.Contains(p.Id,m.Position,Time.time),"wrong endpoint rejected only for requesting member");
    Check(wp.Select(s)==null,"personal refusal filters the shared selection");
}
{
    var(wp,s,m,p,d)=Setup();UnityEngine.Object.Doors=Array.Empty<Door>();
    wp.Path=(a,b,path)=>{path.status=NavMeshPathStatus.PathComplete;path.corners=new[]{a,b};return true;};
    Check(wp.TryPrepareMemberWaypoint(m,p,null,out _),"valid route up small steps remains allowed");
    Check(Random.Calls==0,"nearby unlocked route requires no roll");
}
foreach(var invalidate in new[]{"none","anchor","target","death","moved","extract","claim","gone","expired"})
{
    var(wp,s,m,p,d)=Setup();Random.Values.Enqueue(.1f);wp.ExhaustBudget();
    Check(!wp.TryPrepareMemberWaypoint(m,p,p,out var pending)&&pending,"exhausted shared frame budget defers path");
    Check(wp.Queries==0&&Random.Calls==0&&!wp._claims.ContainsKey(p.Id),"pending target has no query, roll or claim");
    Check(wp.TryResumeMemberWaypoint(m,out var resume,out var parent)&&resume==p&&parent==p,"pending selected target is stable");
    switch(invalidate)
    {
        case "anchor":s.Objective.Location=new();break;
        case "target":m.Objective.Location=new();break;
        case "death":m.Bot.IsDead=true;break;
        case "moved":m.Bot.Position=new(100,2,0);break;
        case "extract":s.ExtractRequested=true;break;
        case "claim":wp._claims[p.Id]=99;break;
        case "gone":wp.Gone=true;break;
        case "expired":Time.time+=4;break;
    }
    Time.frameCount++;wp.Prune();wp.PumpFrameSearches();
    if(invalidate=="none") Check(wp.TryPrepareMemberWaypoint(m,p,p,out pending)&&!pending&&wp.Queries==1,"next frame completes exact selected target once");
    else if(invalidate is "claim" or "gone")
    {
        Check(!wp.TryPrepareMemberWaypoint(m,p,p,out pending)&&Random.Calls==0,"live eligibility checked before grant");
        Check(s.Objective.RepickRequested==(invalidate=="gone"),"consumed anchor repicks while another member claim is preserved");
    }
    else Check(!wp.TryResumeMemberWaypoint(m,out _,out _)&&wp.Queries==0&&Random.Calls==0,"stale check discarded without access mutation: "+invalidate);
}
foreach(var height in new[]{0f,1.02f,5f})foreach(var rotate in new[]{false,true})
{
    var(wp,s,m,p,d)=Setup();
    var box=new BoxCollider{center=new(0,1,0),size=new(.2f,2,1)};box.transform.position=new(0,2.24f,0);box.transform.Rotate=rotate;d.Collider=box;
    var start=new Vector3(-2,2.24f+height,0);var end=new Vector3(2,2.24f+height,0);
    if(rotate){start=new(0,start.y,-2);end=new(0,end.y,2);}
    Check(LockedDoorPath.Crosses(d,new[]{start,end})==(height<2),"door leaf crossing uses geometry, including rotated doors and another floor");
    Check(!LockedDoorPath.Crosses(d,new[]{start,new Vector3(start.x,start.y,start.z-.2f)}),"nearby non-crossing path stays eligible");
}
{
    var(wp,s,m,p,d)=Setup();d.Collider=new BoxCollider{center=new(0,3.2f,0),size=new(.2f,2,1)};
    wp.Path=(a,b,path)=>{path.status=NavMeshPathStatus.PathComplete;path.corners=new[]{a,b};return true;};
    wp.SeedPositive(p);Random.Values.Enqueue(.1f);
    Check(wp.TryPrepareMemberWaypoint(m,p,null,out _),"member revalidates route despite shared positive cache");
    Check(p.LockedDoorsOnPath?.Contains(d)==true&&Random.Calls==1,"complete route through locked leaf still requires decision");
}
foreach(var otherEligible in new[]{false,true})
{
 var(wp,s,m,p,d)=Setup();m.ValueSkippedPoiIds.Add(p.Id);
 if(otherEligible)s.Members.Add(new Agent{Id=2,Squad=s});
 Check(!wp.TryPrepareMemberWaypoint(m,p,null,out _),"refused container cannot be assigned again");
 Check(s.Objective.RepickRequested==!otherEligible,"lesochek singleton repicks but another member still eligible preserves shared anchor");
 Check(wp.Queries==0,"value refusal spends no route work");
}
foreach(var offset in new[]{new Vector3(0,5,0),new Vector3(20,0,0)})
{
 var(wp,s,m,p,d)=Setup();
 d.transform.position+=offset;
 p.Position=d.transform.position+new Vector3(1,0,0);
 Check(!wp.TryPrepareMemberWaypoint(m,p,null,out _),"raid267 nearby loot door cannot hide wrong-floor or distant endpoint");
 Check(Random.Calls==0&&!DoorNavMesh.Opened.Contains(240),"unreached door cannot grant an unlock or open carver");
 Check(m.AccessRejectedPoiIds.Contains(p.Id,m.Position,Time.time),"bad route cached for the member that tested it");
}
{
 var rejected=new MemberWaypointRejections();var origin=new Vector3(0,0,0);var moved=new Vector3(6,0,0);
 Check(rejected.Reject(1,origin,10),"first failed anchor is recorded");
 Check(rejected.Contains(1,moved,12.99f),"moving more than 5m cannot bypass minimum retry delay");
 var excluded=new HashSet<int>();rejected.AddTo(excluded,moved,12.99f);
 Check(excluded.Contains(1),"shared picker uses the same minimum delay as individual access");
 Check(!rejected.Reject(1,moved,12.99f),"repeated refusal does not extend or relog the cooldown");
 Check(!rejected.Contains(1,moved,13),"a changed approach can be retried after minimum delay");
 rejected.Reject(2,origin,10);excluded.Clear();rejected.AddTo(excluded,origin,24.99f);
 Check(excluded.Contains(2)&&rejected.Contains(2,origin,24.99f),"unchanged approach retains full cooldown");
 Check(!rejected.Contains(2,origin,25),"cooldown eventually releases unchanged approach");
 rejected.Reject(3,origin,10,true);rejected.Reject(4,origin,10,false);
 rejected.DoorOpened(3);rejected.DoorOpened(4);
 Check(!rejected.Contains(3,origin,10.1f),"real door unlock releases door refusal immediately");
 Check(rejected.Contains(4,origin,10.1f),"door unlock cannot release unrelated route refusal");
}
Console.WriteLine($"Member access: {checks} checks passed.");
{
 var(wp,s,m,p,d)=Setup(); UnityEngine.Object.Doors=Array.Empty<Door>();
 wp.Path=(a,b,path)=>{path.status=NavMeshPathStatus.PathComplete;path.corners=new[]{a,b};return true;};
 wp._claims[p.Id]=99;
 for(int i=0;i<20;i++) Check(!wp.TryPrepareMemberWaypoint(m,p,null,out _)&&wp.Queries==0,"claimed anchor cannot cause repeated path work");
 var excluded=new HashSet<int>();m.AccessRejectedPoiIds.AddTo(excluded,m.Position,Time.time);
 Check(excluded.Contains(p.Id)&&!s.CompletedPoiIds.Contains(p.Id),"temporary refusal excludes repeated splinter selection without consuming loot");
 wp._claims.Remove(p.Id);
 Check(wp.TryPrepareMemberWaypoint(m,p,null,out _),"released claim is immediately eligible without waiting for route cooldown");
 m.AccessRejectedPoiIds.Reject(p.Id,m.Position,Time.time);
 Check(!wp.TryPrepareMemberWaypoint(m,p,null,out _),"fresh eligibility does not clear a real route failure");
}
Console.WriteLine($"PASS {checks} including temporary member eligibility regressions");
