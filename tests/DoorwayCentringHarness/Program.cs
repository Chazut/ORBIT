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
Console.WriteLine($"Doorway centring: {passed} checks passed.");
#else
Console.WriteLine("Doorway centring requires SPT 5.");
#endif
