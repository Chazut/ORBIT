#if SPT5
using System;

namespace Orbit.Helpers;

/// <summary>
/// SPT 5.0 [2026-12-14, the user's call]: maps whose bots are scripted (event spawns, a fixed story, a tutorial). ORBIT
/// does nothing there: no runtime, no navmesh cutters, no waypoints, and the brain layer stays off, so every bot keeps
/// the game's own AI. Location ids from the server's locations (GameWorld.LocationId).
/// - Icebreaker: event spawns (Wedge, Black Division, Knight) and one heli exit.
/// - Terminal (Terminal, Terminal_ui): the end-game map.
/// - Sandbox_start: the Ground Zero tutorial raid (assaultTutorial bots, one exit).
/// </summary>
public static class ScriptedMaps
{
    private static readonly string[] Ids = ["Icebreaker", "Terminal", "Terminal_ui", "Sandbox_start"];

    public static bool IsScripted(string locationId)
    {
        if (string.IsNullOrEmpty(locationId)) return false;
        foreach (var id in Ids)
            if (string.Equals(id, locationId, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }
}
#endif
