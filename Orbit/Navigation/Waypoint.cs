using System;
using System.Collections.Generic;
using EFT.Interactive;
using UnityEngine;

namespace Orbit.Navigation;

public enum WaypointCategory
{
    ContainerLoot,
    LooseLoot,
    Corpse,
    Quest,
    Synthetic,
    Exfil
}

/// <summary>
/// A point of interest in the world — a container, a corpse, a quest trigger, an exfil, etc. The dispatch
/// strategy treats waypoints as the atomic unit of "place a squad can be sent to". Equality is id-based.
/// </summary>
public class Waypoint(
    int id,
    WaypointCategory category,
    string name,
    Vector3 position,
    float radiusSqr,
    List<Door> doors,
    List<CoverPoint> coverPoints,
    MonoBehaviour target
) : IEquatable<Waypoint>
{
    private readonly int _id = id;
    public int Id => _id;
    /// <summary>Identifier-like string, e.g. for Quest the TriggerWithId
    /// gameObject name (which doubles as the quest zone ID).</summary>
    public readonly string Name = name;
    public readonly Vector3 Position = position;
#if SPT5
    // A verified, physical last leg across missing Interchange NavMesh.
    internal bool InterchangeWalk;
    // Set only on a private recovery patrol confined to the Scav's current storey.
    internal string RecoveryPatrolFloor;
#endif
    // Keep the original approach for selection and local fallback; navigation can aim inside a bunker.
    public Vector3? ExfilInteriorPosition;
    internal Door ExfilGate;
    internal bool FactoryKeyedExit;
    internal Vector3? ExfilGateApproach;
    public readonly float RadiusSqr = radiusSqr;
    public readonly WaypointCategory Category = category;
    public readonly List<Door> Doors = doors;
    public readonly List<CoverPoint> CoverPoints = coverPoints;
    /// <summary>
    /// The EFT interactable this POI refers to, when applicable. For lootable categories the target is an
    /// InteractableObject (LootableContainer / LootItem / Corpse). For Exfil it's an ExfiltrationPoint (a
    /// MonoBehaviour, not an InteractableObject — that's why this field is typed at the common base). For
    /// Quest retains its TriggerWithId for arrival containment; Synthetic has no target.
    /// </summary>
    public readonly MonoBehaviour Target = target;
    internal bool IsAirdrop;
    internal Door VoronLootDoor;

    /// <summary>
    /// Doors associated with access to this POI during shared or member route checks, including
    /// complete paths crossing a still-locked leaf. Each squad must authorize the locked doors
    /// before assignment; physical unlocking happens on arrival. Null means none discovered yet.
    /// </summary>
    public List<Door> LockedDoorsOnPath;

    public bool Equals(Waypoint other)
    {
        if (other is null) return false;
        return _id == other._id;
    }

    public override bool Equals(object obj)
    {
        if (obj is null) return false;
#if SPT5
        if (Orbit.Helpers.Same.Ref(this, obj)) return true;
#else
        if (ReferenceEquals(this, obj)) return true;
#endif
        return obj.GetType() == GetType() && Equals((Waypoint)obj);
    }

    public override int GetHashCode() => _id;

    public static bool operator ==(Waypoint lhs, Waypoint rhs)
    {
        if (lhs is null) return rhs is null;
        return lhs.Equals(rhs);
    }

    public static bool operator !=(Waypoint lhs, Waypoint rhs) => !(lhs == rhs);

    public override string ToString() => $"Waypoint({_id}, {Category}, {Name})";
}
