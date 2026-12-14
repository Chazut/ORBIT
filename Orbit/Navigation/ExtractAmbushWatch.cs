using EFT;
using UnityEngine;
using UnityEngine.AI;

namespace Orbit.Navigation;

internal static class ExtractAmbushWatch
{
    // Probe the exit itself, then its walkable perimeter. A clear view of
    // the floor beside the camper says nothing about the destination.
    internal const int WatchProbeCount = 5;

    internal static bool TryWatchApproach(Vector3 feet, Vector3 eye, Vector3 exit, int probe, out Vector3 target)
    {
        target = default;
        if ((uint)probe >= WatchProbeCount) return false;
        Vector3 offset = probe switch
        {
            1 => new Vector3(2f, 0, 0),
            2 => new Vector3(-2f, 0, 0),
            3 => new Vector3(0, 0, 2f),
            4 => new Vector3(0, 0, -2f),
            _ => default
        };
        if (!NavMesh.SamplePosition(exit + offset, out var ground, 1.5f, NavMesh.AllAreas) ||
            (ground.position - exit).sqrMagnitude > 9f || (ground.position - feet).sqrMagnitude < 1f)
            return false;
        target = ground.position + Vector3.up;
        return !Physics.Linecast(eye, target, LayersMaskController.HighPolyWithTerrainMask, QueryTriggerInteraction.Ignore);
    }
}
