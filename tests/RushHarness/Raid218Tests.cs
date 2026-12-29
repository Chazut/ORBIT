using System.Text.Json;
using EFT.Interactive;
using Orbit.Entities;
using Orbit.Helpers;
using Orbit.Navigation;
using Orbit.Settings;
using Orbit.Systems;
using UnityEngine;
using UnityEngine.AI;

internal static class Raid218Tests
{
    internal static void Run(Action<bool,string> check)
    {
        using var native=JsonDocument.Parse(File.ReadAllText("work/raid218-marked/native-marked-room.json"));
        using var loot=JsonDocument.Parse(File.ReadAllText("work/raid218-marked/loose_loot.json"));
        Vector3 V(JsonElement p)=>new(p.GetProperty("x").GetSingle(),p.GetProperty("y").GetSingle(),p.GetProperty("z").GetSingle());
        SpatialAudioRoom Room(JsonElement p)
        {
            var data=p.GetProperty("data");var bounds=data.GetProperty("_bounds");
            return new(){name=p.GetProperty("room").GetString(),RoomSize=data.GetProperty("_roomSize").GetSingle(),Bounds=new(V(bounds.GetProperty("m_Center")),V(bounds.GetProperty("m_Extent"))*2)};
        }
        var hallway=Room(native.RootElement[1]);var room=Room(native.RootElement[2]);
        var scope=new MarkedRoomScope(new(179.751f,6.011f,183.366f),6,room);
        var points=loot.RootElement.EnumerateArray().Where(p=>p.GetProperty("inContainer").GetInt32()==0&&scope.Contains(V(p))).Select(p=>(Pos:V(p),Name:p.GetProperty("itemName").GetString())).ToList();
        check(points.Count==13,"all 13 recorded loose items lie inside the native marked room");
        check(!scope.Contains(new(179.751f,6.011f,183.366f)),"old entry seed was in hallway");
        check(scope.Contains(scope.Center)&&scope.Center.x>181.3f,"entry relocated to actual interior");
        check(!scope.Contains(new(179.358475f,-.10155f,180.37535f)),"raid218 condensed milk downstairs excluded");
        check(!scope.Contains(new(174.529922f,6.275351f,183.6605f)),"nearby corpse container outside room excluded");
        check(!scope.ContainsPath([scope.Center,new(179.3f,6,183.3f),points[0].Pos]),"route through corridor rejected even if endpoint inside");
        check(!scope.ContainsPath([scope.Center,new(184,0,183),points[0].Pos]),"route changing floors rejected");
        room.Colliders=[new(){center=room.Bounds.center,size=room.Bounds.size}];
        var precise=new MarkedRoomScope(new(179.751f,6.011f,183.366f),6,room);
        foreach(var p in points)check(precise.Contains(p.Pos),"native volume contains recorded "+p.Name);

        (Squad s,WaypointSystem w,MainObjective m,List<Waypoint> items) Setup()
        {
            Time.time=1;Time.frameCount=1;NavMesh.Route=null;NavMesh.PathQuery=null;NavMesh.Result=null;NavMesh.SampleQuery=null;NavMesh.SampleOk=true;NavMesh.Reachable=true;NavMesh.SampleOffset=default;
            ServerConfig.Rush=new();ServerConfig.Rush.Average.Chance=1;UnityEngine.Random.value=0;
            Comfort.Common.Singleton<EFT.AbstractGame>.Instance=new();
            var site=new RushPoint{Id="marked",Kind="Marked",Name="Dorms314",DoorId="door",X=181.232f,Y=6.011f,Z=182.403f,LootX=179.751f,LootY=6.011f,LootZ=183.366f,Radius=6,SearchSeconds=1};
            var w=new WaypointSystem{ActualRoomSelection=true};w.Setup([site],"bigmap");w.Door(new(){DoorState=EDoorState.Open,transform=new(){position=new(site.X,site.Y,site.Z)}});
            w.Portal(new(){DoorID="door",FrontRoom=hallway,BackRoom=room});
            var s=new Squad();for(var n=0;n<3;n++)s.Members.Add(new(){Id=n+1,Squad=s,Position=new(180,6,182)});
            var m=w.RollRushMain(s);s.MainObjectives=[m];
            var items=new List<Waypoint>();var id=800;
            foreach(var p in points){var item=new Waypoint(id++,WaypointCategory.LooseLoot,p.Name,p.Pos,1,new(),new(),new MonoBehaviour());items.Add(item);w.Add(item);}
            w.Add(new(999,WaypointCategory.LooseLoot,"milk downstairs",new(179.35f,-.1f,180.37f),1,new(),new(),new MonoBehaviour()));
            return(s,w,m,items);
        }
        void Tick(Squad s,WaypointSystem w,bool consume=true,bool firstFull=false,bool combat=false,int leave=-1)
        {
            Time.time+=1;Time.frameCount++;w.TickRush(s,combat);w.PumpWork();
            foreach(var a in s.Members)
            {
                var p=a.Objective.Location;if(p==null)continue;
                a.Position=p.Position;
                if(p.Category==WaypointCategory.LooseLoot)
                {
                    check(p.Id!=999,"room planner never assigns the ground-floor sweep");
                    if(!consume){a.Objective.Status=ObjectiveStatus.Looting;continue;}
                    bool taken = (!firstFull || a.Id != 1) && p.Id != leave;
                    s.Rush.RecordRoomLoot(a,p,taken,!taken,false,false);
                    if(taken) w.Consume(p);
                    s.CompletedPoiIds.Add(p.Id);
                }
                a.Objective.Status=ObjectiveStatus.Finished;
            }
        }
        // Streets: an actual pickup and one inaccessible remainder must survive member handoffs.
        foreach (var ghost in new[] { false, true })
        {
            var (s,w,m,items) = Setup();
            foreach (var member in s.Members) member.IsDormant = ghost;
            for (var i=0; i<180 && !m.Completed; i++) Tick(s,w,leave:800);
#if SPT5
            // On SPT 5 an inaccessible item still counts as a visit after the squad looted the room.
            check(m.Completed && m.Rush.Status == "completed", $"visited room outcome: {m.Rush.Status}");
            check(m.Rush.Snapshot()[0].State == "visited", "completed room is marked visited");
            check(Orbit.Log.Messages.Any(x=>x.Contains("state=collection finished members=3") && x.Contains("left=1 (bags full or out of reach)")),
                "the remaining item is recorded after the final handoff");
#else
            check(m.Completed && m.Rush.Status == "partial: 1 loot point remaining", $"partial room outcome: {m.Rush.Status}");
            check(m.Rush.Snapshot()[0].State == m.Rush.Status, "room snapshot and main status agree");
#endif
            check(w.RemainingMarkedLoot(scope)==1, "uncollected point stays available");
            check(Orbit.Log.Messages.Any(x=>x.Contains("RUSH REMAINDER:") && x.Contains("point=800 ") && x.Contains("NoPlacement")),
                "remaining point has pickup evidence");
        }
        // Raid231: an opened room without an interior route must not consume eight minutes.
        foreach(var ghost in new[]{false,true})
        {
            var(s,w,m,items)=Setup();foreach(var a in s.Members)a.IsDormant=ghost;
            for(var i=0;i<100&&m.Rush.Status!="entering room";i++)
            {
                Time.time+=1;Time.frameCount++;w.TickRush(s,false);w.PumpWork();
                if(m.Rush.Status!="entering room") foreach(var a in s.Members)
                    if(a.Objective.Location!=null){a.Position=a.Objective.Location.Position;a.Objective.Status=ObjectiveStatus.Finished;}
            }
            check(m.Rush.Status=="entering room","fixture reaches unlocked room entrance");
            foreach(var a in s.Members){a.Position=new(179.751f,6.011f,183.366f);a.Objective.Status=ObjectiveStatus.Moving;}
            for(var i=0;i<20;i++){Time.time+=1;Time.frameCount++;w.TickRush(s,false);w.PumpWork();}
            Time.time+=1;w.TickRush(s,true);
            Time.time+=300;w.TickRush(s,true);
            check(!m.Completed,"combat time excluded from entrance stall budget");
            for(var i=0;i<35&&!m.Completed;i++){Time.time+=1;Time.frameCount++;w.TickRush(s,false);w.PumpWork();}
            check(m.Completed&&m.Rush.Status.Contains("room entrance stalled"),$"stationary entrance abandoned within 45 active seconds after pause: {m.Rush.Status}, pos={s.Leader.Position}, center={scope.Center}");
            check(w.RemainingMarkedLoot(scope)==13,"failed entrance never pretends room was looted");
        }
        foreach(var ghost in new[]{false,true})
        {
            var(s,w,m,items)=Setup();foreach(var a in s.Members)a.IsDormant=ghost;
            for(var i=0;i<100&&m.Rush.Status!="looting";i++)Tick(s,w,false);
            for(var i=0;i<70;i++)Tick(s,w,false);
            check(!m.Completed,"room collection does not expire after old search timer");
            var seen=new HashSet<int>();
            for(var i=0;i<150&&!m.Completed;i++)
            {
                Tick(s,w,true,firstFull:true);
                foreach(var a in s.Members)if(a.Objective.Location?.Category==WaypointCategory.LooseLoot)seen.Add(a.Id);
            }
            check(m.Completed&&m.Rush.Status=="completed","all room items collected before successful completion");
            check(seen.Contains(1)&&seen.Contains(2),"second member tries leftovers when first has no capacity");
            check(w.RemainingMarkedLoot(scope)==0,"no recorded room loot remains");
            check(w.Cells[1,1].Waypoints.Any(p=>p.Id==999),"ground-floor milk remains untouched");
        }
        {
            var(s,w,m,items)=Setup();
            for(var i=0;i<100&&m.Rush.Status!="looting";i++)Tick(s,w,false);
            foreach(var item in items)w.Claims[item.Id]=777;
            for(var i=0;i<20;i++)Tick(s,w,false);
            check(!m.Completed,"claims by another squad do not falsely empty the room");
            w.Claims.Clear();
            for(var i=0;i<150&&!m.Completed;i++)Tick(s,w);
            check(m.Rush.Status=="completed","collection resumes after competing claims release");
        }
        {
            var(s,w,m,items)=Setup();
            for(var i=0;i<100&&m.Rush.Status!="looting";i++)Tick(s,w,false);
            NavMesh.Route=p=>[scope.Center,new(179,6,183),p];
            for(var i=0;i<150&&!m.Completed;i++)Tick(s,w);
            check(m.Completed&&m.Rush.Status=="failed: 13 loot points remaining","inaccessible leftovers produce failure rather than a false success");
            NavMesh.Route=null;
        }
        {
            var(s,w,m,items)=Setup();
            for(var i=0;i<100&&m.Rush.Status!="looting";i++)Tick(s,w,false);
            Tick(s,w,false,combat:true);check(!m.Completed&&m.Rush.Status=="paused","combat still pauses room collection");
            s.ExtractRequested=true;Tick(s,w);check(m.Completed&&m.Rush.Status.Contains("extraction"),"urgent extraction remains possible");
        }
    }
}
