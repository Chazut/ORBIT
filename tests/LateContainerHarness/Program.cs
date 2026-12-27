using System.Reflection;
#if SPT5
using EFT.Interactive;
using EFT.InventoryLogic;
using Orbit;
using Orbit.Core;
using Orbit.Patches;
using Orbit.Systems;

if (new LateContainerInitPatch().TargetForTests() != typeof(LootableContainer).GetMethod(nameof(LootableContainer.Init), [typeof(ItemController)]))
    throw new Exception("Wrong container registration overload.");

foreach (bool observesInit in new[] { true, false })
{
    var pending = new LateContainerQueue();
    OrbitSingleton<OrbitManager>.Create(new OrbitManager(pending));
    var ready = new LootableContainer();
    var empty = new LootableContainer();
    var inactive = new LootableContainer();
    inactive.gameObject.activeInHierarchy = false;
    var late = new LootableContainer();
    UnityEngine.Object.Scene = [ready, empty, inactive];
    UnityEngine.Object.Scans = 0;
    if (observesInit) LateContainerInitPatch.Postfix(ready);
    pending.StartPass(false, observesInit);
    if (pending.Dequeue() != ready || pending.Dequeue() != empty)
        throw new Exception("Initial container discovery failed.");
    pending.Remember(empty);
    if (pending.Count != 0 && pending.Dequeue() != null)
        throw new Exception("Inactive container was sent for collection.");

    inactive.gameObject.activeInHierarchy = true;
    UnityEngine.Object.Scene = [ready, empty, inactive, late];
    if (observesInit)
    {
        LateContainerInitPatch.Postfix(empty);
        LateContainerInitPatch.Postfix(late);
    }
    pending.StartPass(true, observesInit);
    var seen = new HashSet<LootableContainer> { ready };
    while (pending.Count > 0)
        if (pending.Dequeue() is { } item) seen.Add(item);
    if (!seen.SetEquals(UnityEngine.Object.Scene) || UnityEngine.Object.Scans != (observesInit ? 1 : 2))
        throw new Exception("Missed late loot or repeated a full scan.");
    LateContainerInitPatch.Postfix(new LootableContainer());
    if (pending.Count != 0) throw new Exception("Tracking outlived the second pass.");
}
Console.WriteLine("Passed late container discovery, activation, registration and fallback checks.");

namespace UnityEngine
{
    internal static class Object
    {
        internal static LootableContainer[] Scene;
        internal static int Scans;
        internal static IEnumerable<T> FindObjectsOfType<T>(bool includeInactive)
        {
            Scans++;
            return Scene.Where(c => includeInactive || c.gameObject.activeInHierarchy).Cast<T>();
        }
    }
}
namespace EFT.InventoryLogic
{
    internal class ItemController;
}
namespace EFT.Interactive
{
    internal class LootableContainer
    {
        public readonly GameObject gameObject = new();
        public void Init(ItemController owner) { }
        public void Init() { }
    }
    internal class GameObject { public bool activeInHierarchy = true; }
}
namespace Orbit.Core
{
    internal class OrbitManager(LateContainerQueue queue)
    {
        public OrbitManager WaypointSystem => this;
        public void TrackLateContainer(LootableContainer container) => queue.Remember(container);
    }
}
#else
if (Assembly.GetExecutingAssembly().GetTypes().Any(t => t.Name is "LateContainerQueue" or "LateContainerInitPatch"))
    throw new Exception("Late container collection must be exclusive to SPT 5.");
Console.WriteLine("SPT 4.1 excludes the late container hook.");
#endif
