using System.Text.Json;
using Audio.SpatialSystem;
using EFT.Interactive;
using Orbit.Entities;
using Orbit.Looting;
using Orbit.Navigation;
using Orbit.Systems;
using UnityEngine;

internal static class RewindCottage
{
    // Shoreline level402, actual oriented trigger boxes and connections. Positions are
    // from Satellite's static containers and first loot snapshot of the 2026-11-30 raid.
    internal static void Run(Action<bool,string> check)
    {
        var w = new WaypointSystem();
        var squad = new Squad();
        var actor = squad.Leader;
        actor.Squad = squad;
        actor.Position = new(102.90f,-48.13f,102.96f); // RewindUK at 03:24.766, just past the door plane
        var rooms = new Dictionary<string,SpatialAudioRoom> { ["Village_Outdoor"]=new(){ IsOutdoor=true } };
        var names = new Dictionary<string,Waypoint>();
        var doors = w.Doors;
        var entryId = "door_Shoreline_Middle_00018";
        foreach (var row in File.ReadLines(Path.Combine(AppContext.BaseDirectory,"RewindCottage.jsonl")))
        {
            using var doc=JsonDocument.Parse(row);
            var r=doc.RootElement;
            if (r.TryGetProperty("room",out var name))
            {
                rooms[name.GetString()]=new() {
                    Bounds=new(V(r.GetProperty("center")),V(r.GetProperty("extents"))*2),
                    Colliders=r.GetProperty("boxes").EnumerateArray().Select(Box).ToArray()
                };
            }
            else if (r.TryGetProperty("edge",out var e))
            {
                var a=rooms[e[0].GetString()]; var b=rooms[e[1].GetString()]; var id=e[2].GetString();
                var link=new SpatialAudioPortal { FrontRoom=a, BackRoom=b, DoorID=id,
                    portalType=(BaseSpatialAudioPortal.PortalType)e[3].GetInt32(),
                    state=(BaseSpatialAudioPortal.PortalState)e[4].GetInt32(), ToOutdoor=e[5].GetInt32()!=0 };
                a.roomConnections.Add(new(b,[link])); b.roomConnections.Add(new(a,[link]));
                if (!string.IsNullOrEmpty(id))
                {
                    w._rushPortals[id]=link;
                    doors[id]=new Door { Id=id, DoorState=EDoorState.Shut };
                }
            }
            else if (r.TryGetProperty("entry",out var frame))
            {
                var box=Box(frame);
                w._rushPortals[entryId].portalCollider=box;
                doors[entryId].Collider=box;
                doors[entryId].transform=box.transform;
            }
            else
            {
                var p=r.GetProperty("item"); var pos=new Vector3(p[2].GetSingle(),p[3].GetSingle(),p[4].GetSingle());
                var container=p[0].GetString()=="box";
                InteractableObject item=container ? new LootableContainer {
                    Id=p[1].GetString(), KeyId=p.GetArrayLength()>6?p[6].GetString():null,
                    DoorState=p[5].GetBoolean()?EDoorState.Locked:EDoorState.Shut } : new InteractableObject();
                item.Physical=pos;
                // The laptop's projected stand deliberately lands outdoors on the wrong floor.
                var point=new Waypoint(names.Count+1,container?WaypointCategory.ContainerLoot:WaypointCategory.LooseLoot,
                    p[1].GetString()=="Laptop" ? new(108,-48,109) : pos){ Target=item };
                names.Add(p[1].GetString(),point); w.Add(point);
            }
        }
        var entry=doors[entryId]; var linkEntry=w._rushPortals[entryId];
        var inside=linkEntry.FrontRoom; var outside=linkEntry.BackRoom;
        check(UnlockedLootArea.DoorNormal(linkEntry.portalCollider).z>.99f,"zero-depth cottage doorway has a usable normal");
        var area=UnlockedLootArea.From(inside,outside,entry,id=>doors.GetValueOrDefault(id));
        check(area.RoomCount==12,"entry, hall, stairs and upstairs form twelve accessible native rooms");
        var bedroom=doors["door_Shoreline_Middle_00015"];
        bedroom.DoorState=EDoorState.Locked;
        check(!UnlockedLootArea.From(inside,outside,entry,id=>doors.GetValueOrDefault(id))
            .Contains(((InteractableObject)names["Saiga-9"].Target).Physical),"a second lock isolates its bedroom");
        bedroom.DoorState=EDoorState.Shut;
        var nuts=names["Nuts"]; actor.Objective.Location=nuts;
        w.RegisterUnlockedRoom(actor,entry); w.RegisterUnlockedRoom(actor,entry);
        check(actor.UnlockedRooms.Count==1 && !w.TickUnlockedRoom(actor),"duplicate unlock requests and closed leaf do not dispatch");
        entry.DoorState=EDoorState.Open;
        actor.Position=new(103.38f,-48.18f,102.33f); // at 03:27.860 when the leaf finished opening
        squad.CompletedPoiIds.Add(names["Laptop"].Id); // previously skipped by a coverage roll
        w.TryClaim(names["Laptop"].Id,37);
        var seen=new List<string>();
        var expected=names.Keys.Except(["Cottage"]).ToHashSet();
        var safePoint=names["Lootable_00004"];
        var safe=(LootableContainer)safePoint.Target;
        w.Add(new Waypoint(999,WaypointCategory.ContainerLoot,safe.Physical)
            {Target=new LootableContainer {Physical=safe.Physical,Id="another safe",KeyId=safe.KeyId,DoorState=EDoorState.Locked}});
        check(!CottageSafeAccess.Matches(bedroom,safe)
            && !CottageSafeAccess.Matches(entry,new(){Id=safe.Id,KeyId="another key"})
            && !CottageSafeAccess.Matches(entry,new(){Id="another safe",KeyId=safe.KeyId}),
            "only the cottage entry and its recorded upstairs safe and key match");
        for (var tick=0; tick<30 && actor.UnlockedRooms!=null;tick++)
        {
            Time.time++;
            w.TickUnlockedRoom(actor);
            var current=actor.UnlockedRooms?.Peek().Current;
            if (current==null) {w.ReleaseClaim(names["Laptop"].Id,37);continue;}
            var key=names.Single(x=>x.Value==current).Key;
            if (current==safePoint)
            {
                check(safe.DoorState==EDoorState.Locked && !CottageSafeAccess.AtAssignedSafe(actor,current),
                    "assignment leaves the safe locked while RewindUK is downstairs");
                var previous=actor.Position;
                actor.Position=safe.Physical;
                check(CottageSafeAccess.AtAssignedSafe(actor,current),"RewindUK reaches his assigned safe upstairs");
                var stand=actor.Objective.RoomLootStand;
                actor.Objective.RoomLootStand=null;
                check(CottageSafeAccess.AtAssignedSafe(actor,current),"recorded door access still permits the upstairs stand");
                actor.Position=safe.Physical-Vector3.up*3;
                check(!CottageSafeAccess.AtAssignedSafe(actor,current),"recorded door access never unlocks from the floor below");
                actor.Objective.RoomLootStand=stand;
                actor.Position=safe.Physical;
                actor.Objective.Location=names["Laptop"];
                check(!CottageSafeAccess.AtAssignedSafe(actor,current),"a preempted visit cannot unlock");
                actor.Objective.Location=current;
                actor.Position=previous;
            }
            if (key=="Laptop")
            {
                check(!actor.Objective.RoomLootStand(current.Position)
                    && actor.Objective.RoomLootStand(new(100.2f,-45.44f,107)),"use a stand upstairs for the laptop despite the exterior projection");
            }
            if (seen.Count==1 && tick<2)
            {
                // A higher-priority order replaced the current assignment during combat.
                actor.Objective.Location=null;
                continue;
            }
            seen.Add(key);
            actor.Objective.Status=ObjectiveStatus.Finished;
        }
        check(seen.Count==10 && expected.SetEquals(seen),"all five loose items and five containers including the separately locked safe inspected once");
        check(!seen.Contains("Cottage"),"outside key excluded");
        check(seen.Last()=="Laptop" && w._claims.Count==0 && actor.UnlockedRooms==null,"foreign claim retried and all claims released at completion");
        actor.Position=new(103,-48.1f,104);
        w.RegisterUnlockedRoom(actor,entry);
        check(!w.TickUnlockedRoom(actor) && actor.UnlockedRooms==null,"opening out onto the village never sweeps the neighbourhood");
        actor.Position=new(103,-48.1f,101);
        w.RegisterUnlockedRoom(actor,entry); w.TickUnlockedRoom(actor);
        squad.ExtractRequested=true; w.ReadyUnlockedRoom(actor);
        check(w._claims.Count==0 && actor.UnlockedRooms==null,"urgent departure releases the current pickup");

        // In the actual recording the nuts disappeared between Unlock and Open. The next
        // ordinary order was the key outside. The queued interior must survive both events.
        squad.ExtractRequested=false;
        actor.Position=new(102.90f,-48.13f,102.96f);
        actor.Objective.Location=nuts;
        entry.DoorState=EDoorState.Shut;
        w.RegisterUnlockedRoom(actor,entry);
        nuts.Target=null;
        actor.Objective.Location=names["Cottage"];
        actor.Position=new(103.38f,-48.18f,102.33f);
        entry.DoorState=EDoorState.Open;
        w.TickUnlockedRoom(actor);
        var remaining=actor.UnlockedRooms.Peek().Remaining;
        check(remaining.Count==9 && !remaining.Contains(names["Cottage"]) && remaining.Contains(names["Laptop"]) && remaining.Contains(safePoint),
            "RewindUK at 03:27 resumes the nine remaining eligible pickups including the safe after the nuts have gone");
        w.CancelUnlockedRooms(actor);
        // Streets bank: no portal, no prior path through the door, and
        // visible, occluded, exterior and upstairs targets in the same grid.
        w = new WaypointSystem();
        squad = new Squad();
        squad.Members.RemoveAt(1);
        actor = squad.Leader;
        actor.Squad = squad;
        actor.Position = new(12,0,1);
        var bank = new Door { Id="bank", DoorState=EDoorState.Open };
        bank.transform.position = new(12,0,3);
        Waypoint Place(int id, Vector3 pos)
        {
            var point = new Waypoint(id,WaypointCategory.LooseLoot,pos){Target=new InteractableObject {Physical=pos}};
            w.Add(point);
            return point;
        }
        var reachable = Place(501,new(13,0,6));
        squad.Objective.Location = reachable;
        Place(502,new(13,0,2));
        Place(503,new(13,4,5));
        LootVisibility.Occluded=(InteractableObject)Place(504,new(13,0,5)).Target;
        w.RegisterUnlockedRoom(actor,bank);
        check(w.TickUnlockedRoom(actor) && actor.Objective.Location==reachable
            && actor.UnlockedRooms.Peek().Remaining.Count==1, "Unmapped doorway only includes visible interior loot");
        check(!actor.Objective.RoomLootStand(actor.Position) && actor.Objective.RoomLootStand(new(13,0,5)),
            "A bot must enter through the unmapped doorway");
        actor.Objective.Status=ObjectiveStatus.Finished;
        check(!w.TickUnlockedRoom(actor) && squad.Objective.RepickRequested && w._claims.Count==0,
            "Solo completion releases the anchor immediately");
        LootVisibility.Occluded=null;
        check(LootProximity.IsFallbackStand(new(13,0,3.5f),reachable.Position)
            && !LootProximity.IsFallbackStand(new(13,0,3.4f),reachable.Position)
            && !LootProximity.IsFallbackStand(new(13,3,6),reachable.Position), "Short furniture reach stays on the same floor");
        CheckSafeOpening(safe,check).GetAwaiter().GetResult();
    }

    private static async Task CheckSafeOpening(LootableContainer safe, Action<bool,string> check)
    {
        // A command being issued is not an acknowledgement from the game's lock or lid.
        var commands=new List<string>();
        int polls=0;
        safe.DoorState=EDoorState.Locked;
        bool opened=await CottageSafeAccess.OpenAsync(safe,()=>commands.Add("unlock"),()=>
        {
            check(safe.DoorState==EDoorState.Shut,"open waits for the second lock to release");
            commands.Add("open");
        },()=>
        {
            if (++polls==3) safe.DoorState=EDoorState.Shut;
            if (polls==5) safe.DoorState=EDoorState.Open;
        },default);
        check(opened && polls==5 && commands.SequenceEqual(["unlock","open"]),
            "only one unlock and one open; contents accessible after the lid opens");
        commands.Clear();
        check(await CottageSafeAccess.OpenAsync(safe,()=>commands.Add("unlock"),()=>commands.Add("open"),()=>{},default)
            && commands.Count==0,"already open safe does not repeat either interaction");
        safe.DoorState=EDoorState.Shut;
        check(await CottageSafeAccess.OpenAsync(safe,()=>commands.Add("unlock"),()=>safe.DoorState=EDoorState.Open,()=>{},default)
            && commands.Count==0,"already unlocked safe opens without another key");
        using var stop=new CancellationTokenSource();
        safe.DoorState=EDoorState.Locked;
        try
        {
            await CottageSafeAccess.OpenAsync(safe,stop.Cancel,()=>commands.Add("open"),()=>{},stop.Token);
            check(false,"cancelled interaction must not succeed");
        }
        catch (OperationCanceledException) { check(commands.Count==0,"combat cancellation before unlocking never opens the safe"); }
        bool failed=await CottageSafeAccess.OpenAsync(safe,()=>commands.Add("unlock"),()=>commands.Add("open"),()=>{},default);
        check(!failed && commands.SequenceEqual(["unlock"]),"a jammed lock times out without opening or exposing the contents");
    }

    private static Vector3 V(JsonElement p)=>new(p[0].GetSingle(),p[1].GetSingle(),p[2].GetSingle());
    private static BoxCollider Box(JsonElement p)=>new() {
        transform=new(){position=V(p[0]),scale=V(p[1]),right=V(p[2]),forward=V(p[3])},
        center=V(p[4]),size=V(p[5])
    };
}
