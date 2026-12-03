using EFT.Interactive;
using Orbit.Systems;
using Orbit.Looting;
using UnityEngine;

internal static class TransitionTests
{
    internal static void Run(Action<bool,string> check)
    {
        var random = new Random(739);
        var index = new DoorSpatialIndex();
        var doors = Enumerable.Range(0,725).Select(i => new Door()).ToArray();
        foreach (var door in doors)
        {
            door.transform.position = new(random.Next(-150,151), random.Next(-10,11), random.Next(-150,151));
            index.Update(door);
        }
        var nearby = new List<Door>();
        var candidates = 0;
        for (var i = 0; i < 1000; i++)
        {
            var pos = i < doors.Length ? doors[i].transform.position : new Vector3(random.Next(-150,151),0,random.Next(-150,151));
            index.Query(pos, 12, nearby);
            candidates += nearby.Count;
            var expected = doors.Where(d => (d.transform.position-pos).sqrMagnitude <= 144).ToHashSet();
            check(expected.IsSubsetOf(nearby), "spatial index contains every nearby door, including negative cells and floors");
            check(nearby.Count == nearby.Distinct().Count(), "index query contains no duplicate doors");
        }
        Console.WriteLine($"Synthetic 725-door layout: {candidates/1000.0:F2} candidates per cached search instead of 725");
        var moved = doors[0]; moved.transform.position = new(999,0,999); index.Update(moved);
        index.Query(moved.transform.position, 4, nearby);
        check(nearby.Contains(moved), "door state update can reindex a relocated door");
        var localDoor = new Door { DoorState = EDoorState.Shut };
        var doorSystem = new DoorSystem { Doors = [localDoor] };
        var cache = new NearbyDoorCache();
        Time.time = 0;
        var initial = cache.Get(doorSystem, default);
        for(var i=1;i<200;i++) { Time.time=i*.01f; cache.Get(doorSystem, new(1,0,1)); }
        check(doorSystem.Queries==1, "two second cache reuses one spatial search");
        localDoor.DoorState=EDoorState.Open;
        check(cache.Get(doorSystem,default)[0].DoorState==EDoorState.Open && doorSystem.Queries==1, "opened door visible without rescanning");
        localDoor.DoorState=EDoorState.Shut;
        check(cache.Get(doorSystem,default)[0].DoorState==EDoorState.Shut, "closed door visible without rescanning");
        Time.time=2;
        check(ReferenceEquals(initial,cache.Get(doorSystem,default)) && doorSystem.Queries==2, "expiry refreshes existing buffer");
        cache.Get(doorSystem,new(8,0,0));
        check(doorSystem.Queries==3, "travel or teleport outside margin refreshes immediately");

        var plan = new GhostSleepPlan();
        object orbit = new(), native = new(), faction = new();
        var a=plan.Add("ORBIT"); plan.Member(a,orbit,new(0,0,0));
        var b=plan.Add("native"); plan.Member(b,native,new(50,0,0));
        var c=plan.Add("faction"); plan.Member(c,faction,new(100,0,0));
        plan.Awake(orbit,new(0,0,0)); plan.Awake(native,new(50,0,0)); plan.Awake(faction,new(100,0,0));
        plan.Resolve(75*75);
        check(a.Allowed&&b.Allowed&&c.Allowed,"eligible mixed groups can all sleep together");
        plan.Awake(new object(),new(160,0,0)); plan.Resolve(75*75);
        check(!a.Allowed&&!b.Allowed&&!c.Allowed,"ineligible neighbour propagates across whole connected group chain");
        plan.Clear(); a=plan.Add("squad"); plan.Member(a,orbit,new(0,0,0)); plan.Member(a,native,new(200,0,0));
        b=plan.Add("independent"); plan.Member(b,faction,new(0,200,0));
        plan.Awake(new object(),new(225,0,0)); plan.Resolve(75*75);
        check(!a.Allowed&&b.Allowed,"distant follower blocks whole squad, 3D-separated group remains eligible");
        plan.Clear(); a=plan.Add("near"); plan.Member(a,orbit,new(0,0,0)); plan.Awake(null,new(75,0,0)); plan.Resolve(75*75);
        check(!a.Allowed,"unknown awake owner blocks at exact boundary");
        plan.Clear(); a=plan.Add("near"); plan.Member(a,orbit,new(0,0,0)); plan.Awake(null,new(1,0,0)); plan.Resolve(0);
        check(a.Allowed,"zero distance disables non-overlapping encounter guard");
        // Warmed buffers and leases allocate nothing in repeated planning/cache reads.
        var before=GC.GetAllocatedBytesForCurrentThread();
        for(var i=0;i<1000;i++) { plan.Clear(); a=plan.Add(orbit); plan.Member(a,orbit,default); plan.Awake(orbit,default); plan.Resolve(75*75); }
        check(GC.GetAllocatedBytesForCurrentThread()==before,"steady-state plan reuses buffers without allocations");
        var gate = new LootBodyGate();
        check(!gate.Busy,"idle loot can hand off");
        using(gate.Enter(true)) { check(gate.Busy,"animated pickup blocks handoff"); using(gate.Enter(true)) check(gate.Busy,"nested hands lease blocks handoff"); check(gate.Busy,"outer operation still blocks"); }
        check(!gate.Busy,"completed animation releases handoff");
        try { using(gate.Enter(true)) throw new OperationCanceledException(); } catch(OperationCanceledException) { }
        check(!gate.Busy,"cancelled operation releases lease");
        using(gate.Enter(false)) check(!gate.Busy,"data-only loot does not block handoff");
    }
}
