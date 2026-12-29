#if SPT5
using EFT.Interactive;
using Orbit.Systems;
using UnityEngine;
using UnityEngine.AI;

// Customs. The pre-open path clips the right jamb, then turns back towards the room.
var link = DoorNavMesh.AllLinks.Single();
var start = new Vector3(227.77f, 2.87f, 131.46f);
var goal = new Vector3(225.03f, 2.91f, 130.00f);
Vector3[] original = [start, new(226.70f, 2.91f, 129.10f), goal];
var passed = 0;

void Check(bool ok, string description)
{
    if (!ok) throw new InvalidOperationException(description);
    passed++;
}

void Align(float bottom, bool leaf)
{
    DoorwayCentring.Clear();
    link.BottomY = bottom;
    Physics.Leaf = leaf;
    Vector3[] path = leaf ? [..original, new(224.2f, 2.91f, 131.4f)] : original;
    var oldMask = leaf ? 1UL << 3 : 0UL;
    var snapshot = path.ToArray();
    Check(DoorwayCentring.TryAlignOpenedDoor(link.Door, start, path, 1, oldMask, out var route, out var held),
        $"Cross the opened door with BottomY={bottom}, leaf={leaf}");
    Check(path.SequenceEqual(snapshot), "Leave the source path intact");
    Check(route[0] == start && route[4] == goal && route[^1] == snapshot[^1], "Preserve start, rejoin and destination");
    Check(Vector3.Distance(route[2], new(227.01f, 2.91f, 128.89f)) < .06f, "Cross at floor height in the clear gap");
    Check(held == (0b1110UL | oldMask << 2), "Hold the crossing and remap later holds");
    Check(MathF.Abs(route[1].x - 227.01f - (leaf ? 1.55f : .8f)) < .02f, "Allow extra approach depth only if required");
    Physics.Leaf = false;
}

void Reject(string reason, Vector3[] path, ulong held = 0)
{
    DoorwayCentring.Clear();
    var snapshot = path.ToArray();
    Check(!DoorwayCentring.TryAlignOpenedDoor(link.Door, path[0], path, 1, held, out var route, out var mask)
        && ReferenceEquals(route, path) && path.SequenceEqual(snapshot) && mask == held, reason);
}

Align(0f, false);
Align(float.NaN, true);
var backOff19 = new Vector3(228.52f, 2.87f, 131.78f);
Check(DoorwayCentring.TryAlignOpenedDoor(link.Door, backOff19, original, 1, 0, out var second, out _)
    && second[^1] == goal, "Account for observed backstep at door 19");
Check(!DoorwayCentring.TryAlignOpenedDoor(link.Door, new(228.8f, 2.87f, 132.7f), original, 1, 0, out _, out _),
    "Reject a door too far away to be the immediate turn");
link.Door.DoorState = EDoorState.Shut;
Reject("Shut door", original);
link.Door.DoorState = EDoorState.Open;
Physics.Blocked = true;
Reject("Blocked opening", original);
Physics.Blocked = false;
NavMesh.MissingStrip = true;
Reject("No navmesh between the bot and the approach", original);
NavMesh.MissingStrip = false;
Reject("Another storey", original.Select(p => p + Vector3.up * 3f).ToArray());
Reject("Same side of the door", [start, new(227.9f, 2.91f, 129.1f), new(228.3f, 2.91f, 128.9f)]);
Reject("Crossing beyond the nearest jamb", [start, new(225f, 2.91f, 131.46f)]);
Reject("Never skip an existing hold", original, 1UL << 1);
Reject("Never lose a hold beyond the 64-bit mask", [..original, ..Enumerable.Repeat(goal, 61)], 1UL << 63);

// Other dorms stall (door 17). Model the 1.08 m span from the recorded hinge.
// The previous corridor corners are already behind us, the far goal must survive.
link.Open1 = new(227.88f, 3.90f, 134.55f);
link.Open2 = new(227.88f, 3.90f, 135.63f);
link.BottomY = 0f;
var backedOff = new Vector3(229.16f, 2.87f, 137.66f);
Vector3[] turn = [start, backedOff, new(228.10f, 2.91f, 135.30f), new(227.50f, 2.91f, 135.30f), new(223.60f, 3f, 136.58f)];
Check(DoorwayCentring.TryAlignOpenedDoor(link.Door, backedOff, turn, 2, 1UL, out var updated, out var updatedHeld),
    "Realign a second-floor turn after backing away from the swing");
Check(updated[0] == backedOff && updated[^1] == turn[^1] && updatedHeld == 0b1110UL, "Discard only old and replaced corners");
Check(Vector3.Distance(updated[2], new(227.88f, 2.91f, 135.09f)) < .06f, "Do not reuse a stale gap from a previous swing");
Physics.Blocked = true;
Check(!DoorwayCentring.TryAlignOpenedDoor(link.Door, backedOff, turn, 2, 1UL, out _, out _),
    "A blocked second opening invalidates a cached clear route");

// Pump Station has no polygon on its sill. The pre-open path aimed at x=604.89
// and wedged against the right side of the frame despite a fully open door.
link.Door.Id = "door_custom_Pump_Station_00001";
link.Open1 = new(604.26f, 2.26f, -120.94f);
link.Open2 = new(605.16f, 2.26f, -120.94f);
Vector3[] pump = [new(605.17f, 1.19f, -119.84f), new(604.89f, 1.56f, -122.22f), new(601.4f, 1.46f, -122.1f)];
Physics.Blocked = false;
Reject("Do not cross a missing floor on a one-way link", pump);
Orbit.Helpers.PadlockBridge.TwoWay = true;
Orbit.Navigation.PhysicalWalk.Void = true;
Reject("A two-way link on its own does not prove a physical floor", pump);
Orbit.Navigation.PhysicalWalk.Void = false;
Check(DoorwayCentring.TryAlignOpenedDoor(link.Door, pump[0], pump, 1, 0, out var aligned, out var mask)
    && mask == 0b1110 && aligned[^1] == pump[^1], "Hold a verified central route over the pump sill");
Check(MathF.Abs(aligned[2].x - 604.71f) < .055f && MathF.Abs(aligned[2].y - 1.44f) < .025f,
    "Use the measured centre and the physical floor");
var reverse = DoorwayCentring.Apply([pump[1], pump[0]], "return", out mask);
Check(mask == 0b1110 && reverse[^1] == pump[0] && MathF.Abs(reverse[2].x - 604.71f) < .055f,
    "Centre a new path in the other direction while the door remains open");
var atSill = new Vector3(604.67f, 1.44f, -120.85f);
var rewind = new Vector3(604.67f, 1.43f, -120.50f);
Check(DoorwayCentring.IsPumpBackwardSnap(atSill, aligned[3], rewind),
    "Ignore repeated snaps to the outside edge while entering");
Check(DoorwayCentring.IsPumpBackwardSnap(atSill, reverse[3], new(604.67f, 1.44f, -121.21f)),
    "Protect the reverse walk too");
Check(!DoorwayCentring.IsPumpBackwardSnap(atSill, reverse[3], rewind),
    "Keep forward corrections");
Check(!DoorwayCentring.IsPumpBackwardSnap(atSill, aligned[3], atSill + Vector3.up * .05f),
    "Keep floor adjustments");
Check(!DoorwayCentring.IsPumpBackwardSnap(atSill, aligned[3], pump[0]),
    "Keep long-range recoveries");
Check(!DoorwayCentring.IsPumpBackwardSnap(atSill, pump[1], rewind),
    "Do not affect a route outside the proven opening");
link.Door.DoorState = EDoorState.Shut;
Check(!DoorwayCentring.IsPumpBackwardSnap(atSill, aligned[3], rewind),
    "Never protect a shut doorway");
link.Door.DoorState = EDoorState.Open;
Physics.Blocked = true;
Reject("Real obstructions still block the pump doorway", pump);
Check(!DoorwayCentring.NearPumpSill(atSill), "An obstructed scan invalidates the previous opening");
Console.WriteLine($"Doorway centring: {passed} checks passed.");
#else
Console.WriteLine("Doorway centring requires SPT 5.");
#endif
