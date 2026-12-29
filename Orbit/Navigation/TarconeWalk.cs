using System.Collections.Generic;
using EFT.Interactive;
using UnityEngine;
using UnityEngine.AI;

namespace Orbit.Navigation;

// The Customs office floor can be absent even after the door opens. Only use this
// short, reversible route after the normal room search fails, never as a public link.
internal sealed class TarconeWalk
{
    internal const string DoorId = "door_custom_Tamozhnya_00000";
    internal static readonly string[] Offices = { "door_custom_Tamozhnya_00001", "door_custom_Tamozhnya_00002" };
    internal readonly Vector3 Return;
    internal readonly Vector3 Hall;
    internal readonly Door Office;
    internal bool Entered, Leaving;
    internal int Attempts, Searches;
    internal float DoorWait, MoveUntil;
    internal Door WaitingFor;
    internal bool Requested;
    internal Waypoint Candidate;
    private readonly Vector3 _front, _back;
    private Vector3 OfficeStand => new(-204.3f, Hall.y, Hall.z);

    internal TarconeWalk(Vector3 landing, float axis, Door office, float hallZ)
    {
        Return = landing;
        // Stay aligned with the narrow leaf until the whole body clears the frame.
        _front = new Vector3(axis, landing.y, -110.86f);
        _back = new Vector3(axis, landing.y, -108.95f);
        Hall = new Vector3(-205.87f, landing.y, hallZ);
        Office = office;
    }

    internal static bool InRoom(Vector3 point) => point.y >= 6.55f && point.y <= 9.2f
        && point.x >= -207.2f && point.x <= -200.2f && point.z >= -109.8f && point.z <= -98.2f;

    internal static bool Local(Vector3 feet) => Mathf.Abs(feet.y - 7f) <= .6f
        && (InRoom(feet) || feet.x >= -207.5f && feet.x <= -204.5f && feet.z >= -113.75f && feet.z <= -109.8f);

    internal static bool Landing(Vector3 feet, out Vector3 position)
    {
        position = default;
        // An already open door can start the search at the back of the landing.
        // Confirm the top floor underfoot instead of accepting a nearby stair.
        if (!Local(feet) || feet.z > -110.25f || !PhysicalWalk.Ground(feet, out var floor)
            || Mathf.Abs(floor.y - 6.94f) > .16f || Mathf.Abs(feet.y - floor.y) > .25f
            || !NavMesh.SamplePosition(feet, out var hit, .55f, NavMesh.AllAreas)
            || hit.position.z > -110.25f || !Local(hit.position) || Mathf.Abs(hit.position.y - floor.y) > .16f) return false;
        position = hit.position;
        return true;
    }

    // Another actor can shut one or both leaves behind us. Approach only the
    // nearest handle on this side and recheck the full route once it opens.
    internal bool TryReturn(Vector3 feet, Door door, out Vector3[] path, out Door reopen)
    {
        path = null;
        var insideOffice = feet.x > -205f && InRoom(feet);
        reopen = insideOffice && Office != null && Office.DoorState != EDoorState.Open ? Office
            : door != null && door.DoorState != EDoorState.Open && feet.z > -110f ? door : null;
        if (reopen == null) return TryPath(feet, Return, door, out path);
        if (!Local(feet) || !reopen.Operatable || reopen.DoorState is not (EDoorState.Shut or EDoorState.Interacting))
            return false;
        var handle = reopen == Office ? OfficeStand : _back;
        if ((feet - handle).sqrMagnitude <= .25f) return true;
        var points = new List<Vector3>(4) { feet };
        if (insideOffice && reopen == door && (Office == null || Office.DoorState != EDoorState.Open
            || feet.x > OfficeStand.x && !PhysicalWalk.Append(points, OfficeStand)
            || !PhysicalWalk.Append(points, Hall))) return false;
        if (!PhysicalWalk.Append(points, handle)) return false;
        path = points.ToArray();
        return true;
    }

    internal bool TryPath(Vector3 feet, Vector3 goal, Door door, out Vector3[] path)
    {
        path = null;
        if (door == null || door.Id != DoorId || door.DoorState != EDoorState.Open
            || !Local(feet) || !Local(goal)) return false;
        var points = new List<Vector3>(6) { feet };
        // The office door is perpendicular to the entrance. Never cut the corner
        // through a partition, especially on the way back from a loot stand.
        if (goal.z < -110.25f)
        {
            if (feet.x > -205f && InRoom(feet) && (Office == null || Office.DoorState != EDoorState.Open
                || feet.x > OfficeStand.x && !Add(OfficeStand) || !Add(Hall))) return false;
            if (feet.z > _back.z && !Add(_back)) return false;
            if (feet.z > _front.z && !Add(_front)) return false;
        }
        else if (feet.z < _back.z)
        {
            if (feet.z < _front.z && !Add(_front)) return false;
            if (!Add(_back)) return false;
        }
        else if (feet.x < -205f && goal.x > -205f && (Office == null || Office.DoorState != EDoorState.Open
            || !Add(Hall) || !Add(OfficeStand))) return false;
        if (!Add(goal) || points.Count < 2 || (points[points.Count - 1] - goal).sqrMagnitude > .25f) return false;
        path = points.ToArray();
        return true;

        bool Add(Vector3 position) => (points[points.Count - 1] - position).sqrMagnitude < .01f
            || PhysicalWalk.Append(points, position);
    }
}
