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

internal static class TarconeTests
{
    private static void Check(bool ok, string detail)
    {
        if (!ok) throw new Exception(detail + " " + string.Join(" / ", Orbit.Log.Messages.TakeLast(8)));
    }

    internal static void Run()
    {
        var landing = new Vector3(-206.24f, 6.94f, -111.65f);
        var door = new Door { Id = TarconeWalk.DoorId, DoorState = EDoorState.Open,
            transform = new() { position = new(-205.52f, 8.1f, -110f) } };
        var office = new Door { Id = TarconeWalk.Offices[0], DoorState = EDoorState.Shut,
            transform = new() { position = new(-204.99f, 8.1f, -106.41f) } };
        var walk = new TarconeWalk(landing, -206.03f, office, -106.41f);
        var hole = false;
        var landingHeight = 6.94f;
        Physics.GeometryQuery = (p, d) => (d.y < 0 && (!hole || p.z < -109), new RaycastHit
            { normal = Vector3.up, point = new(p.x, p.z < -110 ? landingHeight : 7.05f, p.z) });
        NavMesh.SampleQuery = (p, radius) => (p.z < -110.4f, p);
        var stairs = new Vector3(-205.97f, 6.94f, -113.07f);
        Check(TarconeWalk.Landing(stairs, out _), "second squad reaching the top landing");
        Check(!TarconeWalk.Landing(stairs - Vector3.up * .35f, out _), "step below the landing");
        landingHeight -= .22f;
        Check(!TarconeWalk.Landing(stairs, out _), "body offset over a lower step");
        landingHeight = 6.94f;
        NavMesh.SampleQuery = (p, radius) => (true, stairs - Vector3.up * .35f);
        Check(!TarconeWalk.Landing(stairs, out _), "sample on stairs below the landing");
        NavMesh.SampleQuery = (p, radius) => (p.z < -110.4f, p);
        Check(walk.TryPath(landing, walk.Hall, door, out var path) && path.Length >= 4, "walk in");
        Check(walk.TryPath(path[^1], landing, door, out _), "walk back");
        Check(!walk.TryPath(walk.Hall, new(-203,7,-106), door, out _), "closed internal door");
        Check(!walk.TryPath(landing - Vector3.up * 3, walk.Hall, door, out _), "wrong floor");
        door.DoorState = EDoorState.Locked;
        Check(!walk.TryPath(landing, walk.Hall, door, out _), "locked front door");
        door.DoorState = EDoorState.Open;
        hole = true;
        Check(!walk.TryPath(landing, walk.Hall, door, out _), "missing floor");
        hole = false;
        Physics.WalkBlocked = (a,b) => a.z < -110 && b.z >= -110;
        Check(!walk.TryPath(landing, walk.Hall, door, out _), "physical obstruction");
        Physics.WalkBlocked = null;
        office.DoorState = EDoorState.Locked;
        Check(!walk.TryReturn(new(-202,7,-106), door, out _, out _), "cannot unlock another door on return");
        RunVisit(false, false);
        RunVisit(false, false, start: stairs);
        RunVisit(true, false);
        RunVisit(false, true);
        RunVisit(true, true);
        RunVisit(true, true, refuse: true);
        NavMesh.SampleQuery = null;
        RunVisit(false, false, native: true);
        Physics.GeometryQuery = null;
        Console.WriteLine("PASS Tarcone physical Rush, reclosed doors and obstruction checks");
    }

    private static void RunVisit(bool closeOffice, bool closeEntry, bool refuse = false, bool native = false, Vector3? start = null)
    {
        var landing = start ?? new Vector3(-206.24f, 6.94f, -111.65f);
        var door = new Door { Id = TarconeWalk.DoorId, DoorState = EDoorState.Open,
            transform = new() { position = new(-205.52f, 8.1f, -110f) } };
        var office = new Door { Id = TarconeWalk.Offices[0], DoorState = EDoorState.Shut,
            transform = new() { position = new(-204.99f, 8.1f, -105.95f) } };
        Time.time = 1;
        ServerConfig.Rush = new();
        Singleton<AbstractGame>.Instance = new();
        var squad = new Squad();
        var actor = new Agent { Squad = squad, Position = landing, BotCategory = "PMC" };
        squad.Members.Add(actor);
        var site = new RushPoint { Kind = "Marked", Id = "office", Name = "Tarcone", DoorId = door.Id,
            X = -206.35f, Y = 7.05f, Z = -109.31f, LootX = -205.82f, LootY = 7.05f, LootZ = -104.05f, Radius = 7.86f };
        var w = new WaypointSystem();
        w.Setup([site], "bigmap");
        w.Door(door);
        w.Door(office);
        var hallway = new SpatialAudioRoom { Bounds = new(new(-205.82f,8.49f,-103.90f),new(2.24f,3,12.16f)),RoomSize = 1 };
        var room = new SpatialAudioRoom { Bounds = new(new(-202.80f,8.54f,-106.95f),new(4.48f,3.10f,5.96f)),RoomSize = 2 };
        w.Portal(new() { DoorID = door.Id, FrontRoom = hallway });
        w.Portal(new() { DoorID = office.Id, FrontRoom = hallway, BackRoom = room,
            portalCollider = new() { center = new(-204.99f,8.1f,-106.41f), size = new(.2f,2,1) } });
        var box = new LootableContainer { transform = new() { position = new(-202.5f,7.6f,-106.72f) } };
        box.ItemOwner.RootItem.Slots = [new() { ContainedItem = new() }];
        w.TarconeLoot = [new(42, WaypointCategory.ContainerLoot, "pc", box.transform.position, 1, new(), new(), box)];
        var legs = new List<Vector3[]>();
        w.WalkPhysical = (a, p) =>
        {
            if (door.DoorState != EDoorState.Open) Check(p.All(x => x.z > -110), "never walk through a closed exit");
            if (office.DoorState != EDoorState.Open)
                Check(p.All(x => x.x < -205) || p.All(x => x.x > -205), "stay on the current side of the office");
            legs.Add(p);
            return true;
        };
        var plan = new RushPlan("Marked", [site], 1);
        plan.Main = new() { Type = MainObjectiveType.Rush, Rush = plan };
        squad.MainObjectives = [plan.Main];
        var searched = false;
        var reopens = new List<Door>();
        w.OpenRushDoor = (a, d) =>
        {
            if (searched)
            {
                Check(d == office ? a.Position.x > -205f : a.Position.z > -110f, "open from the room side");
                Check((a.Position - d.transform.position).sqrMagnitude <= 4f, "open from within reach");
                reopens.Add(d);
                if (refuse) return true; // Accepted request, but the door never opens.
            }
            d.DoorState = EDoorState.Open;
            return true;
        };
        for (int i = 0; i < 250 && !plan.Main.Completed; i++)
        {
            Time.time += .25f;
            Time.frameCount++;
            w.TickRush(squad, false);
            w.PumpWork();
            if (actor.Objective.Location is not { } target) continue;
            if (actor.Objective.Status == ObjectiveStatus.Looting)
            {
                Check(target.Id == 42 && actor.Position.x > -205f && plan.OwnsRoomWalk(actor), "actual room search");
                searched = true;
                if (closeOffice) office.DoorState = EDoorState.Shut;
                if (closeEntry) door.DoorState = EDoorState.Shut;
            }
            else actor.Position = target.Position;
            actor.Objective.Status = ObjectiveStatus.Finished;
        }
        if (native)
        {
            Check(plan.Main.Completed && legs.Count == 0 && !searched && !plan.OwnsRoomWalk(actor),
                "ordinary route keeps native movement and loot selection");
            return;
        }
        if (refuse)
        {
            Check(plan.Main.Completed && plan.Status.Contains("room return blocked") && reopens.Count == 1
                && actor.Position.x > -205 && !plan.OwnsRoomWalk(actor), "bounded refusal without crossing");
            return;
        }
        var expected = new[] { closeOffice ? office : null, closeEntry ? door : null }.Where(d => d != null);
        Check(reopens.SequenceEqual(expected), "reopen once in order");
        Check(plan.Main.Completed && plan.Status == "completed" && searched && legs.Count == 3 + reopens.Count,
            "missing-floor rush");
        Check((actor.Position - landing).sqrMagnitude < .1f && !plan.OwnsRoomWalk(actor)
            && actor.Objective.RoomLootTarget == null && w.Claims.Count == 0, "return and release");
    }
}
