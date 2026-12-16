using System;
using System.Collections.Generic;
using System.Linq;
using EFT;
using EFT.Interactive;
using EFT.Airdrop;
using EFT.SynchronizableObjects;
using Orbit.Helpers;
using UnityEngine;
using UnityEngine.AI;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

namespace Orbit.Navigation;

/// <summary>
/// Boot-time scrape of every interesting world object on the map into the initial waypoint set: quest
/// triggers, lootable containers, loose loot items, exfiltration points. Each candidate is sampled against
/// the navmesh and dropped if the bot can't physically stand near it. Corpses are added at runtime (see
/// CorpseRegistrationPatch), so this gatherer doesn't touch them.
/// </summary>
public class WaypointGatherer(float cellSize, BotsController botsController)
{
    private static int _idCounter;
    internal readonly List<TriggerWithId> LateTriggerCandidates = new();
    internal bool GatherVoronRoom { private get; set; }
    private readonly HashSet<int> _seenQuestTriggers = new();
    private readonly HashSet<int> _seenQuestItems = new();
    private readonly HashSet<string> _questNames = new(StringComparer.Ordinal);
    internal Func<string, bool> HasQuestItemTarget { private get; set; }

    public List<Waypoint> CollectBuiltinWaypoints() => CollectBuiltinWaypoints(null);

    internal List<Waypoint> CollectBuiltinWaypoints(Action<LootableContainer> registerLandedAirdrop,
        Action<TriggerWithId> registerQuestTrigger = null)
    {
        var collection = new List<Waypoint>();

        Log.Debug("Collecting quests POIs");

        _idCounter = 0;

        var beforeQuest = collection.Count;
        foreach (var trigger in Object.FindObjectsOfType<TriggerWithId>(true))
        {
            if (!trigger.gameObject.activeInHierarchy)
            {
                LateTriggerCandidates.Add(trigger);
                continue;
            }
            var point = CollectQuestTrigger(trigger, registerQuestTrigger);
            if (point != null) collection.Add(point);
        }
        Log.Debug($"Quest POIs collected: {collection.Count - beforeQuest}");

        var beforeContainer = collection.Count;
        foreach (var container in Object.FindObjectsOfType<LootableContainer>())
        {
            if (container.transform == null || !container.enabled || container.Template == null)
                continue;

            if (registerLandedAirdrop != null && container.GetComponentInParent<AirdropSynchronizableObject>() is { } drop)
            {
                // A restored crate may already be on the ground before the landing callback is wired.
                if (drop.IsStatic || drop.Logic is ClientAirDrop { _fallingStage: EAirdropFallingStage.Landed })
                {
                    AirdropVisibility.Register(container, drop.transform);
                    registerLandedAirdrop(container);
                }
                continue;
            }
            ValidateAndAddWaypoint(collection, WaypointCategory.ContainerLoot, container.name, container.transform.position, target: container);
        }
        Log.Debug($"ContainerLoot POIs collected: {collection.Count - beforeContainer}");

        var beforeLoose = collection.Count;
        var lootItemsSeen = 0;
        var lootItemsSkippedQuest = 0;
        foreach (var lootItem in Object.FindObjectsOfType<LootItem>())
        {
            if (lootItem.transform == null || lootItem.Item == null)
                continue;
            lootItemsSeen++;
            if (lootItem.Item.QuestItem)
            {
                var point = CollectQuestItem(lootItem);
                if (point != null) collection.Add(point);
                lootItemsSkippedQuest++;
                continue;
            }

            ValidateAndAddWaypoint(collection, WaypointCategory.LooseLoot, lootItem.name, lootItem.transform.position, target: lootItem);
        }
        Log.Debug($"LooseLoot POIs collected: {collection.Count - beforeLoose} (LootItem objects scanned: {lootItemsSeen}, skipped quest: {lootItemsSkippedQuest})");

        Log.Debug("Collecting exfil POIs");

        // Collect every ExfiltrationPoint regardless of faction — we want both PMC and Scav extracts
        // available in the POI grid. PickFromCell does the faction filtering at assignment time.
        var uniqueExfils = new HashSet<Exfil>();

        foreach (var point in LocationScene.GetAllObjects<ExfiltrationPoint>())
        {
            uniqueExfils.Add(new Exfil(point));
        }

        Log.Debug($"Found {uniqueExfils.Count} exfils");

        foreach (var exfil in uniqueExfils)
        {
            var access = exfil.Point is SharedExfiltrationPoint
                ? "shared"
                : exfil.Point is ScavExfiltrationPoint
                    ? "scav-only"
                    : "pmc-only";
            var coop = HasScavCoopRequirement(exfil.Point) ? " co-op" : "";
            // EligibleEntryPoints is empty here because BSG hasn't finished LoadSettings yet (we run before
            // it). Real entries surface at runtime via the OnStatusChanged log.
            Log.Info($"Exfil {exfil.Point.name} [{access}{coop}] status={exfil.Point.Status}");
            var hasInterior = ExfilNavigation.TryInteriorPoint(exfil.Point, out var interior);
            // Bias the navmesh sample toward the inside of the trigger volume: transform.position can be
            // anywhere relative to the volume (Customs bunker-style hatches have transforms at the
            // surface marker while the actual trigger goes underground). Use bounds.center, then snap
            // toward the floor for tall verticals so the sample lands INSIDE the volume — bots end up
            // navigating into the trigger rather than stopping at the surface and despawning above it.
            var pos = exfil.Point.transform.position;
            var maxNavDist = 5f;
            var exfilCollider = exfil.Point.GetComponent<Collider>();
            if (exfilCollider != null)
            {
                var bounds = exfilCollider.bounds;
                pos = bounds.center;
                if (bounds.extents.y > 1.5f)
                    pos.y = bounds.min.y + 0.75f;
                if (bounds.size.sqrMagnitude > 100f) maxNavDist = 10f;
            }
            var before = collection.Count;
            ValidateAndAddWaypoint(collection, WaypointCategory.Exfil, exfil.Point.name, pos, maxNavDist, target: exfil.Point);
            if (hasInterior)
            {
                if (collection.Count == before)
                    collection.Add(CreateBuiltinWaypoint(WaypointCategory.Exfil, exfil.Point.name, interior, exfil.Point));
                var waypoint = collection[collection.Count - 1];
                waypoint.ExfilInteriorPosition = interior;
                Log.Info($"EXFIL NAV: {exfil.Point.name} interior target={interior} approach={waypoint.Position}");
            }
            else
            {
                if (collection.Count == before && ExfilNavigation.TryApproachPoint(exfil.Point, out var approach))
                    collection.Add(CreateBuiltinWaypoint(WaypointCategory.Exfil, exfil.Point.name, approach, exfil.Point));
                Log.Info($"EXFIL NAV: {exfil.Point.name} no interior NavMesh point; approach={(collection.Count > before ? collection[collection.Count - 1].Position.ToString() : "unavailable")}");
            }
        }

        Log.Debug($"Collected {collection.Count} points of interest");

        Shuffle(collection);

        return collection;
    }

    internal bool NewQuestTrigger(TriggerWithId trigger) => trigger != null && !_seenQuestTriggers.Contains(trigger.GetInstanceID());

    internal Waypoint CollectQuestItem(LootItem loot)
    {
        if (loot?.Item?.QuestItem != true || !_seenQuestItems.Add(loot.GetInstanceID())) return null;
        var key = Orbit.Quests.QuestDestination.ItemKey(loot.Item.TemplateId);
        if (HasQuestItemTarget?.Invoke(key) != true) return null;
        var origin = loot.transform.position;
        if (!NavMesh.SamplePosition(origin, out var hit, 2f, NavMesh.AllAreas)
            || Mathf.Abs(hit.position.y - origin.y) > 1.5f || DangerZones.IsInside(hit.position)) return null;
        return CreateBuiltinWaypoint(WaypointCategory.Quest, QuestName(key), hit.position, loot);
    }

    private string QuestName(string name) => _questNames.Add(name) ? name : name + "#" + _idCounter;

    internal Waypoint CollectQuestTrigger(TriggerWithId trigger, Action<TriggerWithId> register)
    {
        if (trigger == null || !_seenQuestTriggers.Add(trigger.GetInstanceID())) return null;
        register?.Invoke(trigger);
        if (QuestWaypointPlacement.IsEliminationZone(trigger.Id) || QuestWaypointPlacement.IsEliminationZone(trigger.name))
        {
            Log.Debug($"QUEST POINT: id={trigger.name} state=excluded reason=elimination zone");
            return null;
        }
        var volume = trigger.GetComponent<Collider>();
        if (!QuestWaypointPlacement.TryFind(trigger.transform.position, volume, out var position))
        {
            Log.Debug($"QUEST POINT: id={trigger.name} state=excluded reason=no walkable point inside trigger");
            return null;
        }
        Log.Debug($"QUEST POINT: id={trigger.name} state=placed point={position} bounds={volume?.bounds}");
        return CreateBuiltinWaypoint(WaypointCategory.Quest, QuestName(trigger.name), position, trigger);
    }

    public Waypoint CreateSyntheticWaypoint(Vector3 position)
    {
        // Cover scan stays wide (half a cell, 10-25m) — guards want sightline candidates around the
        // whole patrol area. The ARRIVAL radius is decoupled and tight: with the old shared radius a
        // bot "arrived" at a patrol point from up to 25m away, which made patrol legs evaporate (picks
        // completed the moment the bot clipped the radius edge) and parked guards far from the actual
        // point. 5m = the bot visibly walks TO the patrol point; BSG's nav-snap drift (1.5-2.5m) still
        // fits comfortably inside.
        var coverScanRadius = Mathf.Clamp(cellSize / 2f, 10f, 25f);
        const float arrivalRadius = 5f;
        var name = $"Synthetic_{_idCounter}";
        const WaypointCategory category = WaypointCategory.Synthetic;

        var coverData = CollectBuiltinCoverData(position, coverScanRadius);

        if (coverData.CoverPoints.Count < 16)
        {
            var extraPoints = 16 - coverData.CoverPoints.Count;
            CollectSyntheticCoverData(coverData.CoverPoints, position, coverScanRadius, extraPoints);
        }

        if (coverData.CoverPoints.Count == 0)
        {
            Log.Debug($"Waypoint {category}:{name} has 0 cover points in proximity");
        }

        var waypoint = new Waypoint(_idCounter, category, name, position, arrivalRadius * arrivalRadius, coverData.Doors, coverData.CoverPoints, target: null);
        _idCounter++;
        return waypoint;
    }

    private Waypoint CreateBuiltinWaypoint(WaypointCategory category, string name, Vector3 position, MonoBehaviour target)
    {
        // Arrival radii for "real" targets. 1m euclidean — matches BSG's native interaction range.
        // Wall-through false-arrivals are prevented by the 3D Physics.Raycast (vs.
        // LayersMaskController.HighPolyWithTerrainMask) gate in GotoObjectiveAction, same raycast BSG uses for
        // cover/vision. BSG's BotMover nav-snap drift (1.5-2.5m off Waypoint.Position) is absorbed by
        // GotoObjectiveAction's nav-snap rescue path (Stopped + ≤4m + raycast clear → accept arrival).
        //
        // Synthetic (patrol filler) keeps its wider radius — it's not a specific target, just a navmesh point
        // in a cell. Exfil radius also stays — EFT's own extract zone gates the actual transition.
        var radius = category switch
        {
            WaypointCategory.ContainerLoot or WaypointCategory.LooseLoot => LootProximity.ArrivalRadius,
            WaypointCategory.Corpse => 1f,
            WaypointCategory.Quest => 1f,
            WaypointCategory.Synthetic => Mathf.Clamp(cellSize / 2f, 10f, 15f),
            WaypointCategory.Exfil => Mathf.Clamp(cellSize / 2f, 10f, 15f),
            _ => 10f
        };

        var coverData = CollectBuiltinCoverData(position, radius);

        if (coverData.CoverPoints.Count < 16)
        {
            var extraPoints = 16 - coverData.CoverPoints.Count;
            CollectSyntheticCoverData(coverData.CoverPoints, position, radius, extraPoints);
        }

        if (coverData.CoverPoints.Count == 0)
        {
            Log.Debug($"Waypoint {category}:{name} has 0 cover points in proximity");
        }

        var radiusSqr = radius * radius;
        var waypoint = new Waypoint(_idCounter, category, name, position, radiusSqr, coverData.Doors, coverData.CoverPoints, target);
        _idCounter++;
        return waypoint;
    }

    private void ValidateAndAddWaypoint(List<Waypoint> collection, WaypointCategory category, string name, Vector3 position, float maxDistance = 2f, MonoBehaviour target = null)
    {
        // Never place a POI inside a punitive border zone (minefields damage by position, dormant
        // ghosts included). Exfils excluded: EFT owns those placements and they must stay reachable.
        if (category != WaypointCategory.Exfil && DangerZones.IsInside(position))
        {
            Log.Debug($"Waypoint {category}:{name} skipped — inside a border zone (minefield)");
            return;
        }

        if (NavMesh.SamplePosition(position, out var navTarget, maxDistance, NavMesh.AllAreas))
        {
            var objective = CreateBuiltinWaypoint(category, name, navTarget.position, target);
            collection.Add(objective);
        }
        else if (GatherVoronRoom && category is (WaypointCategory.ContainerLoot or WaypointCategory.LooseLoot)
            && target is InteractableObject item && Orbit.Systems.VoronEntranceRoute.InLootRoom(LootVisibility.ItemPosition(item)))
        {
            // Shelves may have no NavMesh under them. Index the real object at the
            // interior entry; the looter must still find a reachable stand near it.
            collection.Add(CreateBuiltinWaypoint(category, name, Orbit.Systems.VoronEntranceRoute.RoomStand, target));
        }
        else
        {
            Log.Debug($"Skipping Waypoint({category}, {name}, {position}), too far from navmesh");
        }
    }

    private static void Shuffle<T>(List<T> items)
    {
        // Fisher-Yates in-place.
        for (var i = 0; i < items.Count; i++)
        {
            var randomIndex = Random.Range(i, items.Count);
            (items[i], items[randomIndex]) = (items[randomIndex], items[i]);
        }
    }

    private static bool HasScavCoopRequirement(ExfiltrationPoint exfil)
    {
        var reqs = exfil.Requirements;
        if (reqs == null) return false;
        for (var i = 0; i < reqs.Length; i++)
        {
            if (reqs[i] != null && reqs[i].Requirement == ERequirementState.ScavCooperation)
                return true;
        }
        return false;
    }

    private CoverData CollectBuiltinCoverData(Vector3 position, float radius)
    {
        // BSG's CoversData voxel grid is actually 10x5x10 but we round it.
        const float voxelSize = 10f;
        var innerRadius = 0.75f * radius;
        var voxelSearchRange = Mathf.CeilToInt(2f * radius / voxelSize);
        var voxelIndex = botsController.CoversData.GetIndexes(position);

        var neighborVoxels = botsController.CoversData.GetVoxelesExtended(
            voxelIndex.x, voxelIndex.y, voxelIndex.z, voxelSearchRange, true
        );

        var doors = new HashSet<Door>();
        var coverPoints = new HashSet<CoverPoint>();

        for (var i = 0; i < neighborVoxels.Count; i++)
        {
            var voxel = neighborVoxels[i];

            for (var j = 0; j < voxel.DoorLinks.Count; j++)
            {
                var doorLink = voxel.DoorLinks[j];

                if ((doorLink.Door.transform.position - position).magnitude > radius)
                    continue;

                doors.Add(doorLink.Door);
            }

            for (var j = 0; j < voxel.Points.Count; j++)
            {
                var groupPoint = voxel.Points[j];

                if ((groupPoint.Position - position).magnitude > innerRadius)
                    continue;

                if (!IsReachable(position, groupPoint.Position, innerRadius))
                    continue;

                var coverPoint = new CoverPoint(groupPoint.Position, groupPoint.WallDirection, groupPoint.CoverType, groupPoint.CoverLevel);
                coverPoints.Add(coverPoint);
            }
        }

        return new CoverData(doors.ToList(), coverPoints.ToList());
    }

    private static void CollectSyntheticCoverData(List<CoverPoint> coverPoints, Vector3 waypointPosition, float radius, int count)
    {
        var innerRadius = 0.75f * radius;
        var goldenAngle = Mathf.PI * (3f - Mathf.Sqrt(5f));
        // 0.5 × r × √(π/N) ~= 0.886 × r / √N
        var navmeshSampleEps = 0.886f * innerRadius / Mathf.Sqrt(count);

        // Sunflower seed pattern — uniform-ish coverage of the disk.
        for (var i = 0; i < count; i++)
        {
            var theta = i * goldenAngle;
            var r = innerRadius * Mathf.Sqrt((float)i / count);

            var x = waypointPosition.x + r * Mathf.Cos(theta);
            var z = waypointPosition.z + r * Mathf.Sin(theta);

            var candidatePosition = new Vector3(x, waypointPosition.y, z);

            if (!NavMesh.SamplePosition(candidatePosition, out var target, navmeshSampleEps, NavMesh.AllAreas))
                continue;

            if (!IsReachable(waypointPosition, target.position, innerRadius))
                continue;

            var coverPoint = new CoverPoint(target.position, Vector3.zero, CoverCategory.None, CoverLevel.Lay);
            coverPoints.Add(coverPoint);
        }

        // Fall back to the waypoint itself if nothing else seeded.
        if (coverPoints.Count == 0)
        {
            coverPoints.Add(new CoverPoint(waypointPosition, Vector3.zero, CoverCategory.None, CoverLevel.Lay));
        }
    }

    private static bool IsReachable(Vector3 origin, Vector3 target, float lengthLimit)
    {
        var path = new NavMeshPath();
        if (!NavMesh.CalculatePath(origin, target, NavMesh.AllAreas, path))
            return false;

        return path.status == NavMeshPathStatus.PathComplete && PathHelper.TotalLength(path.corners) <= lengthLimit;
    }

    private readonly struct CoverData(List<Door> doors, List<CoverPoint> coverPoints)
    {
        public readonly List<Door> Doors = doors;
        public readonly List<CoverPoint> CoverPoints = coverPoints;
    }

    private readonly struct Exfil(ExfiltrationPoint point) : IEquatable<Exfil>
    {
        public readonly ExfiltrationPoint Point = point;

        // ExfiltrationPoint.Id is empty in SPT 4.0 (BSG API change), so the original MongoID-based equality
        // would collapse every exfil on the map into a single deduped entry. Dedupe on the component
        // reference instead — each ExfiltrationPoint is a unique MonoBehaviour.
        public bool Equals(Exfil other) => ReferenceEquals(Point, other.Point);

        public override bool Equals(object obj) => obj is Exfil other && Equals(other);

        public override int GetHashCode() => Point != null ? Point.GetInstanceID() : 0;
    }
}
