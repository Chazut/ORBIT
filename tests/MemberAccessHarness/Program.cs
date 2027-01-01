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
    wp.SeedPositive(s,p);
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
    wp.SeedPositive(s,p);Random.Values.Enqueue(.1f);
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

// Interchange, 21 December. A lower-level visitor made the shared route look
// reachable to a scav upstairs. The two endpoints can even overlap in XZ.
foreach (bool ghost in new[] { false, true })
foreach (var (id, destination, end) in new[]
{
    (1096, new Vector3(-163.31f, 21.35f, 6.63f), new Vector3(-163.31f, 27.11f, 6.63f)),
    (1095, new Vector3(-219.41f, 21.34f, 6.37f), new Vector3(-197.12f, 27.11f, 11.9f)),
    (941, new Vector3(-275.81f, 23.53f, -49.25f), new Vector3(-196.77f, 27.39f, -44.73f)),
    (1000048, new Vector3(-214.77f, 21.36f, 11.38f), new Vector3(-197.12f, 27.11f, 11.9f)),
})
{
    var (wp,s,m,p,_) = Setup(false);
    wp._mapId = "Interchange";
    p.Id = id;
    p.Category = id == 1000048 ? WaypointCategory.Corpse : WaypointCategory.Synthetic;
    p.Position = destination;
    if (p.Category == WaypointCategory.Corpse)
    {
        p.Position = new(-214, 21.38f, 10.10f);
        p.Target = new Corpse { Pelvis = destination };
    }
    m.IsDormant = ghost;
    m.Bot.Position = end + new Vector3(3, 0, 0);
    wp.SeedPositive(s,p);
    Check(wp.SharedReachable(p,s) && wp.Queries == 0, "the squad's own earlier path answers without a query");
    wp.Path = (a,b,path) =>
    {
        Check(a == (wp.ExtraLegs == 0 ? m.Position : end) && b == destination, "start at the assigned member, continue at the partial endpoint");
        path.status = ghost ? NavMeshPathStatus.PathComplete : NavMeshPathStatus.PathPartial;
        path.corners = new[]{a,end};
        return true;
    };
    wp.ExhaustBudget();
    Check(!wp.TryPrepareMemberWaypoint(m,p,null,out var pending) && pending && wp.Queries == 0,
        "cross-floor members must wait for the path budget");
    Time.frameCount++;
    Check(!wp.TryPrepareMemberWaypoint(m,p,null,out pending) && !pending && s.Objective.RepickRequested,
        "a partial or wrongly snapped upper-level path must trigger a new dispatch");
    Check(wp.ExtraLegs == (ghost ? 0 : 1), "only a partial path needs the continuation probe");
    Check(!wp.PerSquadUnreachable(s,p) && !s.CompletedPoiIds.Contains(p.Id),
        "a single member cannot invalidate a lower-level destination for the squad");
    for (int tick = 0; tick < 30; tick++)
    {
        Time.frameCount++;
        Time.time += .1f;
        Check(!wp.TryPrepareMemberWaypoint(m,p,null,out pending) && !pending && wp.Queries == 1,
            "repeated dispatch cannot re-query an unchanged approach");
    }
    var mate = new Agent { Id=2, Squad=s };
    mate.Bot.Position = destination + new Vector3(4,0,0);
    s.Members.Add(mate);
    Check(wp.TryPrepareMemberWaypoint(mate,p,null,out _) && wp.Queries == 1,
        "a member downstairs still uses the shared result");
    Time.time = 14;
    m.Bot.Position += new Vector3(6,0,0);
    wp.Path = (a,b,path) =>
    {
        path.status = NavMeshPathStatus.PathComplete;
        path.corners = new[]{a,a + new Vector3(9,0,0),b + new Vector3(10,0,0),b};
        return true;
    };
    Check(wp.TryPrepareMemberWaypoint(m,p,null,out _) && wp.Queries == 2,
        "a changed approach with a complete staircase path remains valid");
}
// Woods depot. One squad primed the map-wide positive from the other side.
// The prepared cell can yield a different random result on final consumption.
foreach (bool ghost in new[] { false, true })
{
    var (wp,s,m,p,_) = Setup(false);
    wp._mapId = "Woods";
    m.IsDormant = ghost;
    m.Bot.Position = new(-707.77f, 8.15f, 118.46f);
    p.Category = WaypointCategory.Synthetic;
    p.Id = 245;
    p.Position = new(-506f, 8.29f, 53.75f);
    var alternative = new Waypoint { Id = 246, Category = WaypointCategory.Synthetic, Position = new(-472.78f,7.98f,53.69f) };
    wp.AddGridPoint(alternative);
    wp.AddGridPoint(p);
    wp.SeedPositive(s,alternative);
    var other = new Squad { Id = 2, Pmc = false };
    other.Leader.Bot.Position = p.Position + new Vector3(30,0,0);
    wp.Path = (a,b,path) =>
    {
        Check(b == p.Position, "only the final selected target needs a member query");
        bool blocked = a == m.Position || a == new Vector3(-605.14f,8.12f,126.99f);
        path.status = blocked ? NavMeshPathStatus.PathPartial : NavMeshPathStatus.PathComplete;
        path.corners = [a, blocked ? new Vector3(-605.14f,8.12f,126.99f) : b];
        return true;
    };
    Check(wp.SharedReachable(p,other) && wp.Queries == 1, "other squad primes the destination");
    Check(wp.CachedPick(s) == alternative, "first draw uses prepared cell");
    Random.Values.Enqueue(.9f);
    Random.Values.Enqueue(.1f);
    Check(wp.CachedPick(s) == alternative && wp.Queries == 1, "another squad's path never makes a point this squad's pick");
    wp.SeedPositive(s,p); // an earlier path of its own, from where it stood then
    Random.Values.Clear();
    Random.Values.Enqueue(.9f);
    Random.Values.Enqueue(.1f);
    Check(wp.CachedPick(s) == p && wp.Queries == 1, "final draw changes without probing all points");
    wp.ExhaustBudget();
    Check(!wp.TryPrepareMemberWaypoint(m,p,null,out var pending) && pending && !s.Objective.RepickRequested
        && wp.Queries == 1 && wp.TryResumeMemberWaypoint(m,out var saved,out _) && saved == p,
        "exhausted frame holds the final pick without rejecting it");
    Time.frameCount++;
    Check(!wp.TryPrepareMemberWaypoint(m,p,null,out pending) && !pending && s.Objective.RepickRequested
        && wp.Queries == 2 && wp.PerSquadUnreachable(s,p) && !s.CompletedPoiIds.Contains(p.Id),
        "the depot solo must repick before starting movement");
    Time.time += 16;
    Check(wp.CachedPick(s) == alternative && !wp.SharedReachable(p,s) && wp.SharedReachable(p,other)
        && wp.Queries == 2 && m.IsDormant == ghost, "only the stranded solo skips the point after the personal cooldown");
    s.Objective.Location = alternative;
    wp.Path = (a,b,path) => { path.status = NavMeshPathStatus.PathComplete; path.corners = [a,b]; return true; };
    Check(wp.TryPrepareMemberWaypoint(m,alternative,null,out pending) && !pending && wp.Queries == 3,
        "an accessible long alternative still passes");
}
foreach (bool leaderBlocked in new[] { false, true })
{
    var (wp,s,m,p,_) = Setup(false);
    p.Category = WaypointCategory.Synthetic;
    p.Position = new(150,0,0);
    wp.AddGridPoint(p);
    wp.SeedPositive(s,p);
    var mate = new Agent { Id = 2, Squad = s };
    s.Members.Add(mate);
    mate.Bot.Position = new(230,0,0);
    var blocked = leaderBlocked ? m : mate;
    var allowed = leaderBlocked ? mate : m;
    wp.Path = (a,b,path) =>
    {
        bool denied = a == blocked.Position;
        path.status = denied ? NavMeshPathStatus.PathInvalid : NavMeshPathStatus.PathComplete;
        path.corners = denied ? [] : [a,b];
        return true;
    };
    Check(!wp.TryPrepareMemberWaypoint(blocked,p,null,out _) && !s.Objective.RepickRequested
        && !wp.PerSquadUnreachable(s,p) && wp.CachedPick(s) == p, "one member's rejection preserves the anchor");
    Check(wp.TryPrepareMemberWaypoint(allowed,p,null,out _) && wp.Queries == 2,
        "a squadmate can still reach it from the other side");
}
foreach (var (distance, grid) in new[] { (6f, true), (60f, true), (145f, false) })
{
    var (wp,s,m,p,_) = Setup(false);
    wp._mapId = "bigmap";
    p.Category = WaypointCategory.Synthetic;
    p.Position = m.Position + new Vector3(distance,0,0);
    if (grid) wp.AddGridPoint(p);
    Check(wp.TryPrepareMemberWaypoint(m,p,null,out _) && wp.Queries == 0,
        "nearby grid points and virtual objectives keep their existing route cost");
}
#if SPT5
// A corpse can move from its cached waypoint. A reverse path and both forward
// legs must terminate at the current body when Unity returns a partial route.
foreach (var blocked in new[] { false, true })
{
    var (wp,s,m,p,_) = Setup(false);
    wp._mapId = "Interchange";
    var source = new Vector3(-197, 27, 11);
    var stairs = new Vector3(-206, 24, 26);
    var body = new Vector3(-215, 21, 11);
    p.Category = WaypointCategory.Corpse;
    p.Position = new(-208, 21, 11);
    p.Target = new Corpse { Pelvis = body };
    m.Bot.Position = source;
    wp.Path = (a,b,path) =>
    {
        Check(a == (wp.ExtraLegs == 0 ? source : stairs) && b == body, "the path and its continuation target the live body");
        path.status = NavMeshPathStatus.PathPartial;
        path.corners = [a, stairs];
        return true;
    };
    var reverse = false;
    var finalLeg = false;
    NavMesh.Query = (a,b,path) =>
    {
        Check(a != p.Position && b != p.Position, "the stale waypoint must not enter the stitched path");
        reverse |= a == body && b == source;
        finalLeg |= a == stairs && b == body;
        path.status = blocked && b == body ? NavMeshPathStatus.PathPartial : NavMeshPathStatus.PathComplete;
        path.corners = b == source ? [a,stairs,b] : [a,b];
        return true;
    };
    Check(wp.TryPrepareMemberWaypoint(m,p,null,out var pending) == !blocked && !pending,
        "accept a stitched route only when its forward legs are complete");
    Check(reverse && finalLeg, "verify both directions at the current corpse position");
    NavMesh.Query = null;
}
#endif
Console.WriteLine($"PASS {checks} including Interchange floor changes and Woods depot patrols");
