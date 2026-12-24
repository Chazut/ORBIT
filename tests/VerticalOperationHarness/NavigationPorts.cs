using UnityEngine;
using UnityEngine.AI;

namespace Orbit.Helpers
{
    internal static class NavMeshCompat
    {
        internal static int GetCornersNonAlloc(NavMeshPath path, Vector3[] buffer)
            => path.GetCornersNonAlloc(buffer);
    }
}
