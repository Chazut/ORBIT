using System.Collections;
using System.Reflection;
using System.Runtime.CompilerServices;
using Comfort.Common;
using EFT;
using EFT.Interactive;
using Orbit;
using Orbit.Core;
using Orbit.Helpers;
using Orbit.Patches;

int checks = 0, failures = 0;
void Check(bool passed, string name)
{
    checks++;
    if (passed) return;
    failures++;
    Console.WriteLine("FAIL " + name);
}
int Count(string field)
{
    object value = typeof(DoorNavMesh).GetField(field, BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
    return (int)value.GetType().GetProperty("Count").GetValue(value);
}
bool Empty()
{
#if SPT5
    if (Count("_linkIds") != 0 || DoorNavMesh.AllLinks.Count != 0) return false;
#endif
    return Count("_linksByDoorInstanceId") == 0 && Count("_linksByDoorId") == 0 && Count("_carverOpenedDoorIds") == 0;
}
void Reset()
{
    DoorNavMesh.Clear();
    Singleton<OrbitManager>.Instance = null;
    Singleton<BotRoster>.Instance = null;
    UnityEngine.Object.SceneController = null;
    DebugExport.ThrowOnEnd = false;
    DebugExport.Ends = 0;
    Plugin.LogSource.Warnings.Clear();
}
foreach (string scenario in new[] { "normal", "no manager", "manager throws", "snapshot throws", "both throw" })
{
    Reset();
    if (scenario != "no manager") Singleton<OrbitManager>.Instance = new() { ThrowOnDispose = scenario is "manager throws" or "both throw" };
    DebugExport.ThrowOnEnd = scenario is "snapshot throws" or "both throw";
    var retained = Populate(590);
    Check(Count("_linksByDoorInstanceId") == 590 && Count("_linksByDoorId") == 590 && Count("_carverOpenedDoorIds") == 590,
        scenario + ": registers and opens all links");
    OrbitDisposePatch.Postfix();
    Check(Empty(), scenario + ": clears all link collections at teardown");
    GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
    Check(!retained.IsAlive, scenario + ": releases strong reference to previous link");
    Check(DebugExport.Ends == 1, scenario + ": retains debug export finalization");
    OrbitDisposePatch.Postfix();
    Check(Empty(), scenario + ": repeated teardown is safe");
    if (scenario.Contains("throw")) Check(Plugin.LogSource.Warnings.Count > 0, scenario + ": cleanup failure still reported");
}
Reset();
Populate(590);
DoorCarverShrinkPatch.Patch();
Check(Empty(), "startup clears old state even without a door controller");
for (int raid = 1; raid <= 4; raid++)
{
    var door = new Door { Id = "same-door", InstanceId = raid };
    var fallback = new Door { Id = "fallback", InstanceId = 99 + raid };
    var linked = new NavMeshDoorLink { Door = door, DoorId = "link-alias" };
    var late = new NavMeshDoorLink { DoorId = "fallback" };
    var controller = new BotDoorsController();
    controller._navMeshDoorLinks.AddRange(new[] { linked, linked, late });
    UnityEngine.Object.SceneController = controller;
    DoorCarverShrinkPatch.Patch();
#if SPT5
    Check(DoorNavMesh.AllLinks.Count == 2 && Count("_linkIds") == 2, "one centring link per instance " + raid);
#endif
    Check(ReferenceEquals(DoorNavMesh.GetLink(door), linked), "current instance lookup " + raid);
    Check(ReferenceEquals(DoorNavMesh.GetLink(fallback), late), "string fallback lookup " + raid);
    Check(linked.Carver_Opened.size == 3 && linked.Carver_Closed.size == 3 && late.Carver_Closed.size == 3,
        "deduplicated geometry unchanged " + raid);
    Check(DoorNavMesh.OpenCarver(door) && !linked.Carver_Closed.carving && door.DoorState == EDoorState.Locked,
        "route opens without unlocking " + raid);
    Check(DoorNavMesh.CloseCarver(door) && linked.Carver_Closed.carving && !DoorNavMesh.IsCarverOpened(raid),
        "route closes " + raid);
    DoorNavMesh.OpenCarver(door);
    OrbitDisposePatch.Postfix();
    Check(Empty() && DoorNavMesh.GetLink(door) == null && DoorNavMesh.GetLink(fallback) == null,
        "next raid cannot see previous instance or string links " + raid);
}
Console.WriteLine($"{checks - failures}/{checks} checks passed");
Environment.ExitCode = failures == 0 ? 0 : 1;

[MethodImpl(MethodImplOptions.NoInlining)]
static WeakReference Populate(int count)
{
    NavMeshDoorLink last = null;
    for (int id = 1; id <= count; id++)
    {
        var door = new Door { Id = "door-" + id, InstanceId = id };
        last = new NavMeshDoorLink { Door = door, DoorId = door.Id };
        DoorNavMesh.RegisterLink(last);
        DoorNavMesh.OpenCarver(door);
    }
    return new WeakReference(last);
}
