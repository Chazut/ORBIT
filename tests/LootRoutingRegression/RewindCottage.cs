using System.Text.Json;
using Audio.SpatialSystem;
using EFT.Interactive;
using Orbit.Entities;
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
        var expected=names.Keys.Except(["Cottage","Lootable_00004"]).ToHashSet();
        for (var tick=0; tick<30 && actor.UnlockedRooms!=null;tick++)
        {
            Time.time++;
            w.TickUnlockedRoom(actor);
            var current=actor.UnlockedRooms?.Peek().Current;
            if (current==null) {w.ReleaseClaim(names["Laptop"].Id,37);continue;}
            var key=names.Single(x=>x.Value==current).Key;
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
        check(seen.Count==9 && expected.SetEquals(seen),"all five interior loose items and four unlocked containers inspected once");
        check(!seen.Contains("Cottage") && !seen.Contains("Lootable_00004"),"outside key and separately locked safe excluded");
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
        check(remaining.Count==8 && !remaining.Contains(names["Cottage"]) && remaining.Contains(names["Laptop"]),
            "RewindUK at 03:27 resumes the eight remaining eligible pickups after the nuts have gone");
        w.CancelUnlockedRooms(actor);
    }

    private static Vector3 V(JsonElement p)=>new(p[0].GetSingle(),p[1].GetSingle(),p[2].GetSingle());
    private static BoxCollider Box(JsonElement p)=>new() {
        transform=new(){position=V(p[0]),scale=V(p[1]),right=V(p[2]),forward=V(p[3])},
        center=V(p[4]),size=V(p[5])
    };
}
