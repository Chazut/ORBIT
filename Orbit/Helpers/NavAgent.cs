#if SPT5
using System;
using Comfort.Common;
using EFT;
using UnityEngine;
using UnityEngine.AI;

namespace Orbit.Helpers;

// SPT 5.0 port: the agent type of the raid's navmesh. Maps differ (Reserve 0, Customs 1479372276), and a NavMesh link
// made for another agent type is valid but never joins the mesh, so paths ignore it. Taken from the largest
// NavMeshData once per raid.
internal static class NavAgent
{
    private static IntPtr _world;
    private static int _type;
    private static bool _enLooked;
    private static System.Reflection.PropertyInfo _en;

    internal static int Type
    {
        get
        {
            // Pathing Fixes knows the type (any navmesh mod that swaps in its own mesh tells it, PathingApi.SetNavAgentType); an emptied
            // stock mesh is just as large and can report another type (Customs: 0 vs 1479372276), so the largest-mesh guess below can pick wrong.
            // Read on every call, never cached: it is set per raid in BotsController.Init prefixes (Pathing Fixes, then any navmesh mod).
            if (!_enLooked)
            {
                _enLooked = true;
                try
                {
                    _en = System.Type.GetType("PathingFixes.PathingApi, PathingFixes")
                        ?.GetProperty("NavAgentType", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
                }
                catch
                {
                    _en = null;
                }
            }
            if (_en != null)
            {
                try
                {
                    return (int)_en.GetValue(null);
                }
                catch
                {
                }
            }
            var world = Singleton<GameWorld>.Instantiated ? Singleton<GameWorld>.Instance : null;
            var key = world?.Pointer ?? IntPtr.Zero;
            if (key == _world && key != IntPtr.Zero) return _type;
            _world = key;
            _type = 0;
            try
            {
                float area = -1f;
                foreach (NavMeshData d in Resources.FindObjectsOfTypeAll<NavMeshData>())
                {
                    if (d == null) continue;
                    var size = d.sourceBounds.size;
                    if (size.x * size.z <= area) continue;
                    area = size.x * size.z;
                    _type = d.buildSettings.agentTypeID;
                }
            }
            catch
            {
                _type = 0;
            }
            return _type;
        }
    }
}
#endif
