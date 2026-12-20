using System;
using System.Collections.Generic;

namespace Orbit.Settings;

// Stable preset keys shared by the server, Web UI and raid client. Permissions
// are separate from the distance rules, including in presets made before this list.
public static class GhostBotTypes
{
    public static Dictionary<string, bool> Defaults() => new(StringComparer.Ordinal)
    {
        ["PMC"] = true,
        ["PlayerScav"] = true,
        ["Scav"] = true,
        ["SniperScav"] = true,
        ["Goons"] = true,
        ["Boss"] = true,
        ["Follower"] = true,
        ["Cultist"] = true,
        ["Raider"] = true,
        ["Rogue"] = true,
        ["Bloodhound"] = true,
        ["UNTAR"] = true,
        ["RUAF"] = true,
        ["BlackDivision"] = true,
        ["ISB"] = true,
        ["Combine"] = true,
        ["ArmyOfTwo"] = true,
        ["Other"] = true,
    };
}
