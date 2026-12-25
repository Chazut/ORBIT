#nullable disable
using System;
using System.Collections.Generic;

namespace Orbit.Settings;

// PMC spawn sectors on SPT 5.0 spawn points, boss zones and scene door interaction points. These are possible sites, not live spawns.
public static class RushDefaults
{
    // Keep old catalogues valid, but never select the island guardian for a rush.
    public static bool IsBossRushTarget(string map, string boss) =>
        boss != "bossZryachiy" && IsResident(map, boss);

    // Mysterious needs crouched passages and a breached exit that Rush cannot execute yet.
    // Check the scene door, so renamed or duplicated entries in older presets stay excluded.
    public static bool IsMarkedRushTarget(string map, string doorId) =>
#if SPT5
        !string.Equals(map, "TarkovStreets", StringComparison.OrdinalIgnoreCase)
#else
        !string.Equals(map?.Split('@')[0], "TarkovStreets", StringComparison.OrdinalIgnoreCase)
#endif
        || doorId != "door_City_SW_01_B_Chekannaya_13_indoor_00000";

    public static bool IsResident(string map, string boss)
    {
#if SPT5
        return map?.ToLowerInvariant() switch
#else
        if (string.Equals(map, "Lighthouse@rework", StringComparison.OrdinalIgnoreCase))
            return boss == "bossZryachiy" || boss == "bossGluhar";
        if (string.Equals(map, "Interchange@rework", StringComparison.OrdinalIgnoreCase))
            return boss == "bossKilla" || boss == "bossTagilla";
        var key = map.Split('@')[0].ToLowerInvariant();
        return key switch
#endif
        {
            "bigmap" => boss == "bossBully",
            "factory4_day" => boss == "bossTagilla",
            "factory4_night" => boss == "bossTagilla",
#if SPT5
            "interchange" => boss == "bossKilla" || boss == "bossTagilla",
#else
            "interchange" => boss == "bossKilla",
#endif
            "rezervbase" => boss == "bossGluhar",
            "shoreline" => boss == "bossSanitar",
            "woods" => boss == "bossKojaniy",
            "tarkovstreets" => boss == "bossBoar" || boss == "bossKolontay",
            "sandbox_high" => boss == "bossKolontay",
            "lighthouse" => boss == "bossZryachiy",
            "labyrinth" => boss == "bossKillaAgro" || boss == "bossTagillaAgro",
            _ => false
        };
    }
    public static Dictionary<string, List<RushPoint>> Create()
    {
        var maps = CreateBase();
        SniperDefaults.AddTo(maps);
#if !SPT5
        SeedCustomsBackport(maps);
#endif
        return maps;
    }

#if !SPT5
    public static void SeedCustomsBackport(Dictionary<string, List<RushPoint>> maps)
    {
        List<RushPoint> customs = null;
        foreach (var pair in maps)
        {
            if (string.Equals(pair.Key, CustomsBackport.Key, StringComparison.OrdinalIgnoreCase)) return;
            if (string.Equals(pair.Key, CustomsBackport.BaseId, StringComparison.OrdinalIgnoreCase)) customs = pair.Value;
        }
        if (customs != null) maps.Add(CustomsBackport.Key, customs.ConvertAll(point => point.Copy()));
    }
#endif
    private static Dictionary<string, List<RushPoint>> CreateBase() => new()
    {
        ["bigmap"] = new()
        {
            new() { Id = "bossBully-ZoneDormitory-1", Name = "ZoneDormitory 1", Kind = "Boss", Boss = "bossBully", X = 181.104f, Y = -0.113f, Z = 178.054f, Radius = 40f, SearchSeconds = 30f },
            new() { Id = "bossBully-ZoneDormitory-2", Name = "ZoneDormitory 2", Kind = "Boss", Enabled = false, Boss = "bossBully", X = 122.026f, Y = 0.262f, Z = 129.291f, Radius = 40f, SearchSeconds = 30f },
            new() { Id = "bossBully-ZoneGasStation-1", Name = "ZoneGasStation 1", Kind = "Boss", Boss = "bossBully", X = 420.47f, Y = 1.149f, Z = 22.55f, Radius = 40f, SearchSeconds = 30f },
            new() { Id = "bossBully-ZoneGasStation-2", Name = "ZoneGasStation 2", Kind = "Boss", Enabled = false, Boss = "bossBully", X = 422.29f, Y = 4.16f, Z = 97.16f, Radius = 40f, SearchSeconds = 30f },
            new() { Id = "bossBully-ZoneScavBase-1", Name = "ZoneScavBase 1", Kind = "Boss", Enabled = false, Boss = "bossBully", X = 286.326f, Y = 1.492f, Z = -52.319f, Radius = 40f, SearchSeconds = 30f },
            new() { Id = "bossBully-ZoneScavBase-2", Name = "ZoneScavBase 2", Kind = "Boss", Boss = "bossBully", X = 208.203f, Y = 1.782f, Z = -116.86f, Radius = 40f, SearchSeconds = 30f },
            new() { Id = "bossBully-ZoneScavBase-3", Name = "ZoneScavBase 3", Kind = "Boss", Enabled = false, Boss = "bossBully", X = 125.176f, Y = 1.322f, Z = -146.139f, Radius = 40f, SearchSeconds = 30f },
            new() { Id = "bossBully-ZoneScavBase-4", Name = "ZoneScavBase 4", Kind = "Boss", Enabled = false, Boss = "bossBully", X = 77.778f, Y = 1.432f, Z = -108.103f, Radius = 40f, SearchSeconds = 30f },
            new() { Id = "door_custom_Obshezhitie_2_indoor_00045", Name = "Dorms 314", Kind = "Marked", DoorId = "door_custom_Obshezhitie_2_indoor_00045", X = 181.232f, Y = 6.011f, Z = 182.403f, LootX = 179.751f, LootY = 6.011f, LootZ = 183.366f, Radius = 6f, SearchSeconds = 60f },
            new() { Id = "spawn-1", Name = "PMC spawn sector 1", Kind = "Spawn", X = 571.41f, Y = 1.49f, Z = -53.48f, Radius = 30f, SearchSeconds = 20f },
#if !SPT5
            new() { Id = "spawn-2", Name = "PMC spawn sector 2", Kind = "Spawn", X = 363.141f, Y = 1.32f, Z = -109.225f, Radius = 30f, SearchSeconds = 20f },
#endif
            new() { Id = "spawn-3", Name = "PMC spawn sector 3", Kind = "Spawn", X = 584.06f, Y = 9.66f, Z = 146.22f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-4", Name = "PMC spawn sector 4", Kind = "Spawn", X = -220.212f, Y = 1.071f, Z = -141.936f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-5", Name = "PMC spawn sector 5", Kind = "Spawn", X = 288.068f, Y = 1.718f, Z = -201.166f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-6", Name = "PMC spawn sector 6", Kind = "Spawn", X = 531.88f, Y = 9.52f, Z = 195.79f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-7", Name = "PMC spawn sector 7", Kind = "Spawn", X = 546.888f, Y = 2.208f, Z = 45.564f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-8", Name = "PMC spawn sector 8", Kind = "Spawn", X = 574f, Y = 1.46f, Z = -114.85f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-9", Name = "PMC spawn sector 9", Kind = "Spawn", X = -195.952f, Y = 1.458f, Z = -234.646f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-10", Name = "PMC spawn sector 10", Kind = "Spawn", X = -132.9f, Y = -1.67f, Z = 39.9f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-11", Name = "PMC spawn sector 11", Kind = "Spawn", X = -151.782f, Y = 1.258f, Z = -129.816f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-12", Name = "PMC spawn sector 12", Kind = "Spawn", X = 363.248f, Y = 12.698f, Z = 155.594f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-13", Name = "PMC spawn sector 13", Kind = "Spawn", X = 100.598f, Y = 1.168f, Z = -110.826f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-14", Name = "PMC spawn sector 14", Kind = "Spawn", X = 317.338f, Y = 1.128f, Z = -78.756f, Radius = 30f, SearchSeconds = 20f },
#if !SPT5
            new() { Id = "spawn-15", Name = "PMC spawn sector 15", Kind = "Spawn", X = 19.389f, Y = 1.141f, Z = -66.09f, Radius = 30f, SearchSeconds = 20f },
#endif
            new() { Id = "spawn-16", Name = "PMC spawn sector 16", Kind = "Spawn", X = -309.95f, Y = 0.99f, Z = -94.51f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-17", Name = "PMC spawn sector 17", Kind = "Spawn", X = -216.552f, Y = -1.462f, Z = -2.106f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-18", Name = "PMC spawn sector 18", Kind = "Spawn", X = 13.098f, Y = 1.198f, Z = -125.626f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-19", Name = "PMC spawn sector 19", Kind = "Spawn", X = 478f, Y = 2.7f, Z = -83.14f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-20", Name = "PMC spawn sector 20", Kind = "Spawn", X = -14.372f, Y = -7.742f, Z = 126.364f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-21", Name = "PMC spawn sector 21", Kind = "Spawn", X = 645.31f, Y = 1.5f, Z = 46.22f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-22", Name = "PMC spawn sector 22", Kind = "Spawn", X = 620.14f, Y = -0.35f, Z = -96.98f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-23", Name = "PMC spawn sector 23", Kind = "Spawn", X = -323.862f, Y = 1.16f, Z = -225.596f, Radius = 30f, SearchSeconds = 20f },
#if SPT5
            new() { Id = "spawn-25", Name = "PMC spawn sector 25", Kind = "Spawn", X = 377.708f, Y = 1.418f, Z = -93.356f, Radius = 30f, SearchSeconds = 20f },
#else
            new() { Id = "spawn-24", Name = "PMC spawn sector 24", Kind = "Spawn", X = 659.519f, Y = 1.13f, Z = -60.333f, Radius = 30f, SearchSeconds = 20f },
#endif
        },
        ["factory4_day"] = new()
        {
            new() { Id = "bossTagilla-BotZone-1", Name = "BotZone 1", Kind = "Boss", Boss = "bossTagilla", X = -19.19f, Y = -3.78f, Z = -4.91f, Radius = 40f, SearchSeconds = 30f },
            new() { Id = "bossTagilla-BotZone-2", Name = "BotZone 2", Kind = "Boss", Boss = "bossTagilla", X = 36.043f, Y = 1.09f, Z = 38.348f, Radius = 40f, SearchSeconds = 30f },
            new() { Id = "spawn-1", Name = "PMC spawn sector 1", Kind = "Spawn", X = -45.397f, Y = 0.29f, Z = 5.581f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-2", Name = "PMC spawn sector 2", Kind = "Spawn", X = 11.22f, Y = 0.04f, Z = -42.11f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-3", Name = "PMC spawn sector 3", Kind = "Spawn", X = 42.433f, Y = -2.639f, Z = -8.306f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-4", Name = "PMC spawn sector 4", Kind = "Spawn", X = 56.864f, Y = 0.261f, Z = 52.568f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-5", Name = "PMC spawn sector 5", Kind = "Spawn", X = 70.758f, Y = 0.311f, Z = -72.802f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-6", Name = "PMC spawn sector 6", Kind = "Spawn", X = 10.23f, Y = 1.14f, Z = 58.76f, Radius = 30f, SearchSeconds = 20f },
        },
        ["factory4_night"] = new()
        {
            new() { Id = "bossTagilla-BotZone-1", Name = "BotZone 1", Kind = "Boss", Boss = "bossTagilla", X = -19.19f, Y = -3.78f, Z = -4.91f, Radius = 40f, SearchSeconds = 30f },
            new() { Id = "bossTagilla-BotZone-2", Name = "BotZone 2", Kind = "Boss", Boss = "bossTagilla", X = 36.043f, Y = 1.09f, Z = 38.348f, Radius = 40f, SearchSeconds = 30f },
            new() { Id = "spawn-1", Name = "PMC spawn sector 1", Kind = "Spawn", X = -45.397f, Y = 0.29f, Z = 5.581f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-2", Name = "PMC spawn sector 2", Kind = "Spawn", X = 11.22f, Y = 0.04f, Z = -42.11f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-3", Name = "PMC spawn sector 3", Kind = "Spawn", X = 42.433f, Y = -2.639f, Z = -8.306f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-4", Name = "PMC spawn sector 4", Kind = "Spawn", X = 56.864f, Y = 0.261f, Z = 52.568f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-5", Name = "PMC spawn sector 5", Kind = "Spawn", X = 70.758f, Y = 0.311f, Z = -72.802f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-6", Name = "PMC spawn sector 6", Kind = "Spawn", X = 10.23f, Y = 1.14f, Z = 58.76f, Radius = 30f, SearchSeconds = 20f },
        },
        ["Interchange"] = new()
        {
            new() {
#if SPT5
                Id = "a57b7c8c88974bb5a6a0e1b6e90d28e8", Name = "Techlight loot rush", Kind = "Custom",
                Boss = "bossKilla", X = 94.004036f, Y = 36.735f, Z = 52.243095f,
                LootX = 94.004036f, LootY = 36.735f, LootZ = 52.243095f,
#else
                Id = "48b4403069fc47a1a053fa5910a5a70b", Name = "Techlight loot rush", Kind = "Custom",
                Boss = "bossKilla", X = 93.772865f, Y = 36.735f, Z = 50.922386f,
                LootX = 93.772865f, LootY = 36.735f, LootZ = 50.922386f,
#endif
                Radius = 20f, SearchSeconds = 25f, CustomMode = "Loot", CampSeconds = 60f,
                LootRadius = 20f, LootSeconds = 120f, FloorId = "3rd-floor"
            },
            new() { Id = "bossKilla-ZoneCenterBot-1", Name = "ZoneCenterBot 1", Kind = "Boss", Boss = "bossKilla", X = -27.08f, Y = 27.119f, Z = -2.07f, Radius = 40f, SearchSeconds = 30f },
            new() { Id = "bossKilla-ZoneCenterBot-2", Name = "ZoneCenterBot 2", Kind = "Boss", Boss = "bossKilla", X = 20.18f, Y = 36.625f, Z = -80.62f, Radius = 40f, SearchSeconds = 30f },
            new() { Id = "bossKilla-ZoneCenterBot-3", Name = "ZoneCenterBot 3", Kind = "Boss", Boss = "bossKilla", X = 56.58f, Y = 27.06f, Z = -11.05f, Radius = 40f, SearchSeconds = 30f },
            new() { Id = "bossKilla-ZoneCenter-1", Name = "ZoneCenter 1", Kind = "Boss", Boss = "bossKilla", X = 60.467f, Y = 36.735f, Z = -29.253f, Radius = 40f, SearchSeconds = 30f },
            new() { Id = "bossKilla-ZoneOLI-1", Name = "ZoneOLI 1", Kind = "Boss", Boss = "bossKilla", X = -76.799f, Y = 27.12f, Z = 83.478f, Radius = 40f, SearchSeconds = 30f },
            new() { Id = "bossKilla-ZoneIDEA-1", Name = "ZoneIDEA 1", Kind = "Boss", Boss = "bossKilla", X = -65.831f, Y = 27.27f, Z = -275.619f, Radius = 40f, SearchSeconds = 30f },
            new() { Id = "bossKilla-ZoneIDEA-2", Name = "ZoneIDEA 2", Kind = "Boss", Boss = "bossKilla", X = -35.646f, Y = 27.3f, Z = -194.558f, Radius = 40f, SearchSeconds = 30f },
            new() { Id = "bossKilla-ZoneGoshan-1", Name = "ZoneGoshan 1", Kind = "Boss", Boss = "bossKilla", X = -157.41f, Y = 27.12f, Z = -72.74f, Radius = 40f, SearchSeconds = 30f },
#if !SPT5
            new() { Id = "spawn-1", Name = "PMC spawn sector 1", Kind = "Spawn", X = -182.89f, Y = 21.452f, Z = 133.53f, Radius = 30f, SearchSeconds = 20f },
#endif
            new() { Id = "spawn-2", Name = "PMC spawn sector 2", Kind = "Spawn", X = -337.664f, Y = 21.492f, Z = 261.536f, Radius = 30f, SearchSeconds = 20f },
#if !SPT5
            new() { Id = "spawn-3", Name = "PMC spawn sector 3", Kind = "Spawn", X = -252.88f, Y = 21.452f, Z = 57.74f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-4", Name = "PMC spawn sector 4", Kind = "Spawn", X = 110.49f, Y = 20.062f, Z = -353.2f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-5", Name = "PMC spawn sector 5", Kind = "Spawn", X = -203.93f, Y = 21.452f, Z = -77.83f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-6", Name = "PMC spawn sector 6", Kind = "Spawn", X = 367.557f, Y = 16.802f, Z = -188.871f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-7", Name = "PMC spawn sector 7", Kind = "Spawn", X = 234.23f, Y = 19.812f, Z = -288.46f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-8", Name = "PMC spawn sector 8", Kind = "Spawn", X = 298.75f, Y = 21.662f, Z = -423.15f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-9", Name = "PMC spawn sector 9", Kind = "Spawn", X = 273.33f, Y = 21.46f, Z = -46f, Radius = 30f, SearchSeconds = 20f },
#endif
            new() { Id = "spawn-10", Name = "PMC spawn sector 10", Kind = "Spawn", X = 149.89f, Y = 20.032f, Z = -412.26f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-11", Name = "PMC spawn sector 11", Kind = "Spawn", X = -198.6f, Y = 25.112f, Z = 273.88f, Radius = 30f, SearchSeconds = 20f },
#if !SPT5
            new() { Id = "spawn-12", Name = "PMC spawn sector 12", Kind = "Spawn", X = -78.72f, Y = 22.662f, Z = 288.95f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-13", Name = "PMC spawn sector 13", Kind = "Spawn", X = 278.444f, Y = 21.412f, Z = 333.002f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-14", Name = "PMC spawn sector 14", Kind = "Spawn", X = 398.5f, Y = 18.25f, Z = -393f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-15", Name = "PMC spawn sector 15", Kind = "Spawn", X = -64.834f, Y = 21.381f, Z = 196.823f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-16", Name = "PMC spawn sector 16", Kind = "Spawn", X = 314.933f, Y = 17.042f, Z = -137.221f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-17", Name = "PMC spawn sector 17", Kind = "Spawn", X = 384.959f, Y = 15.122f, Z = -294.962f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-18", Name = "PMC spawn sector 18", Kind = "Spawn", X = 59.11f, Y = 21.452f, Z = 269.98f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-19", Name = "PMC spawn sector 19", Kind = "Spawn", X = -218.2f, Y = 21.452f, Z = 5.43f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-20", Name = "PMC spawn sector 20", Kind = "Spawn", X = -320.802f, Y = 23.393f, Z = 143.043f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-21", Name = "PMC spawn sector 21", Kind = "Spawn", X = 284.123f, Y = 20.983f, Z = -195.844f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-22", Name = "PMC spawn sector 22", Kind = "Spawn", X = 4.96f, Y = 21.452f, Z = 253.92f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-23", Name = "PMC spawn sector 23", Kind = "Spawn", X = -134.85f, Y = 27.232f, Z = 199.64f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-24", Name = "PMC spawn sector 24", Kind = "Spawn", X = -167.013f, Y = 21.452f, Z = -389.174f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-25", Name = "PMC spawn sector 25", Kind = "Spawn", X = -22.916f, Y = 20.448f, Z = -348.08f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-26", Name = "PMC spawn sector 26", Kind = "Spawn", X = 0.61f, Y = 21.46f, Z = -404.91f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-27", Name = "PMC spawn sector 27", Kind = "Spawn", X = 434.9f, Y = 16.88f, Z = -258.8f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-28", Name = "PMC spawn sector 28", Kind = "Spawn", X = -260.36f, Y = 21.43f, Z = 219.11f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-29", Name = "PMC spawn sector 29", Kind = "Spawn", X = -256.85f, Y = 21.6f, Z = 131.94f, Radius = 30f, SearchSeconds = 20f },
#endif
            new() { Id = "spawn-30", Name = "PMC spawn sector 30", Kind = "Spawn", X = 94.07f, Y = 21.642f, Z = -412.13f, Radius = 30f, SearchSeconds = 20f },
#if SPT5
            new() { Id = "spawn-38", Name = "PMC spawn sector 38", Kind = "Spawn", X = -334.114f, Y = 19.812f, Z = -6.85f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-39", Name = "PMC spawn sector 39", Kind = "Spawn", X = -318.7f, Y = 22.363f, Z = 110.608f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-40", Name = "PMC spawn sector 40", Kind = "Spawn", X = -318.604f, Y = 23.432f, Z = -110.585f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-41", Name = "PMC spawn sector 41", Kind = "Spawn", X = -291.297f, Y = 23.562f, Z = -193.077f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-42", Name = "PMC spawn sector 42", Kind = "Spawn", X = -278.157f, Y = 20.05f, Z = -309.553f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-43", Name = "PMC spawn sector 43", Kind = "Spawn", X = -241.307f, Y = 20.368f, Z = 15.463f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-44", Name = "PMC spawn sector 44", Kind = "Spawn", X = -187.212f, Y = 21.802f, Z = -410.17f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-45", Name = "PMC spawn sector 45", Kind = "Spawn", X = -94.078f, Y = 22.832f, Z = 282.835f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-46", Name = "PMC spawn sector 46", Kind = "Spawn", X = -58.674f, Y = 22.062f, Z = -394.002f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-47", Name = "PMC spawn sector 47", Kind = "Spawn", X = 22.962f, Y = 24.824f, Z = -384.012f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-48", Name = "PMC spawn sector 48", Kind = "Spawn", X = 24.088f, Y = 22.072f, Z = 319.409f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-49", Name = "PMC spawn sector 49", Kind = "Spawn", X = 152.111f, Y = 21.492f, Z = 276.413f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-50", Name = "PMC spawn sector 50", Kind = "Spawn", X = 155.446f, Y = 21.972f, Z = 375.523f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-51", Name = "PMC spawn sector 51", Kind = "Spawn", X = 214.598f, Y = 18.922f, Z = -331.044f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-52", Name = "PMC spawn sector 52", Kind = "Spawn", X = 251.663f, Y = 21.432f, Z = -435.262f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-53", Name = "PMC spawn sector 53", Kind = "Spawn", X = 279.86f, Y = 21.452f, Z = -7.77f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-54", Name = "PMC spawn sector 54", Kind = "Spawn", X = 289.535f, Y = 21.552f, Z = 108.774f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-55", Name = "PMC spawn sector 55", Kind = "Spawn", X = 314.278f, Y = 23.269f, Z = 331.326f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-56", Name = "PMC spawn sector 56", Kind = "Spawn", X = 337.402f, Y = 19.192f, Z = -108.537f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-57", Name = "PMC spawn sector 57", Kind = "Spawn", X = 358.375f, Y = 17.682f, Z = -192.29f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-58", Name = "PMC spawn sector 58", Kind = "Spawn", X = 367.679f, Y = 18.844f, Z = -401.687f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-59", Name = "PMC spawn sector 59", Kind = "Spawn", X = 411.167f, Y = 17.602f, Z = -287.636f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "bossTagilla-ZoneTagilla-1", Name = "ZoneTagilla 1", Kind = "Boss", Enabled = false, Boss = "bossTagilla", Radius = 30f, SearchSeconds = 30f, X = -155.04f, Y = 21.38f, Z = -176.31f },
            new() { Id = "bossTagilla-ZoneTagilla-2", Name = "ZoneTagilla 2", Kind = "Boss", Enabled = false, Boss = "bossTagilla", Radius = 30f, SearchSeconds = 30f, X = -183.057f, Y = 21.373f, Z = -130.534f },
            new() { Id = "bossTagilla-ZoneTagilla-3", Name = "ZoneTagilla 3", Kind = "Boss", Enabled = false, Boss = "bossTagilla", Radius = 30f, SearchSeconds = 30f, X = -138.05f, Y = 21.37f, Z = -124.74f },
#else
            new() { Id = "spawn-31", Name = "PMC spawn sector 31", Kind = "Spawn", X = 167.432f, Y = 22.952f, Z = 385.537f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-32", Name = "PMC spawn sector 32", Kind = "Spawn", X = 242.69f, Y = 19.914f, Z = 94.02f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-33", Name = "PMC spawn sector 33", Kind = "Spawn", X = 164.577f, Y = 21.4f, Z = -69.529f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-34", Name = "PMC spawn sector 34", Kind = "Spawn", X = -245.08f, Y = 21.34f, Z = -269.19f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-35", Name = "PMC spawn sector 35", Kind = "Spawn", X = 37.958f, Y = 21.445f, Z = 193.436f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-36", Name = "PMC spawn sector 36", Kind = "Spawn", X = 201.6f, Y = 19.35f, Z = -389.19f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-37", Name = "PMC spawn sector 37", Kind = "Spawn", X = 304.99f, Y = 18.88f, Z = -302.77f, Radius = 30f, SearchSeconds = 20f },
#endif
        },
        ["RezervBase"] = new()
        {
            new() { Id = "bossGluhar-ZoneRailStrorage-1", Name = "ZoneRailStrorage 1", Kind = "Boss", Boss = "bossGluhar", X = 23.48f, Y = -5.108f, Z = -128.25f, Radius = 40f, SearchSeconds = 30f },
            new() { Id = "bossGluhar-ZonePTOR2-1", Name = "ZonePTOR2 1", Kind = "Boss", Boss = "bossGluhar", X = 74.39f, Y = -6.746f, Z = -41.15f, Radius = 40f, SearchSeconds = 30f },
            new() { Id = "bossGluhar-ZoneBarrack-1", Name = "ZoneBarrack 1", Kind = "Boss", Boss = "bossGluhar", X = -153.22f, Y = -6.936f, Z = 52.2f, Radius = 40f, SearchSeconds = 30f },
            new() { Id = "bossGluhar-ZoneBarrack-2", Name = "ZoneBarrack 2", Kind = "Boss", Boss = "bossGluhar", X = -118.6f, Y = -6.936f, Z = -3.04f, Radius = 40f, SearchSeconds = 30f },
            new() { Id = "bossGluhar-ZoneSubStorage-1", Name = "ZoneSubStorage 1", Kind = "Boss", Boss = "bossGluhar", X = 58.35f, Y = -12.226f, Z = -155.19f, Radius = 40f, SearchSeconds = 30f },
            new() { Id = "door_Reserve_Base_Casarms_00042", Name = "RB-BK", Kind = "Marked", DoorId = "door_Reserve_Base_Casarms_00042", X = -158.012f, Y = -8.156f, Z = 71.943f, LootX = -158.166f, LootY = -8.156f, LootZ = 71.984f, Radius = 6f, SearchSeconds = 60f },
            new() { Id = "door_Reserve_Base_VOHR_Camps_00011", Name = "RB-VO", Kind = "Marked", DoorId = "door_Reserve_Base_VOHR_Camps_00011", X = 189.479f, Y = -6.813f, Z = -223.346f, LootX = 190.341f, LootY = -6.813f, LootZ = -224.571f, Radius = 6f, SearchSeconds = 60f },
            new() { Id = "door_Rezerv_Base_Bunkers2_00013", Name = "RB-PKPM", Kind = "Marked", DoorId = "door_Rezerv_Base_Bunkers2_00013", X = -120.08f, Y = -14.493f, Z = 26.26f, LootX = -120.942f, LootY = -14.493f, LootZ = 27.485f, Radius = 6f, SearchSeconds = 60f },
            new() { Id = "spawn-1", Name = "PMC spawn sector 1", Kind = "Spawn", X = 148.69f, Y = -10.82f, Z = 38.07f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-2", Name = "PMC spawn sector 2", Kind = "Spawn", X = -115.93f, Y = -5.47f, Z = -22.954f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-3", Name = "PMC spawn sector 3", Kind = "Spawn", X = 62.28f, Y = -6.927f, Z = -174.45f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-4", Name = "PMC spawn sector 4", Kind = "Spawn", X = 86.823f, Y = -6.77f, Z = -33.847f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-5", Name = "PMC spawn sector 5", Kind = "Spawn", X = 60.72f, Y = -6.708f, Z = 63.77f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-6", Name = "PMC spawn sector 6", Kind = "Spawn", X = -168.593f, Y = -6.298f, Z = 55.698f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-7", Name = "PMC spawn sector 7", Kind = "Spawn", X = 164.5f, Y = -6.818f, Z = -234.906f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-8", Name = "PMC spawn sector 8", Kind = "Spawn", X = 189.64f, Y = -6.783f, Z = -101.46f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-9", Name = "PMC spawn sector 9", Kind = "Spawn", X = 164.81f, Y = -5.173f, Z = -161.37f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-10", Name = "PMC spawn sector 10", Kind = "Spawn", X = -108.281f, Y = -10.45f, Z = 73.566f, Radius = 30f, SearchSeconds = 20f },
#if !SPT5
            new() { Id = "spawn-11", Name = "PMC spawn sector 11", Kind = "Spawn", X = -143.15f, Y = -6.866f, Z = -131.07f, Radius = 30f, SearchSeconds = 20f },
#endif
            new() { Id = "spawn-12", Name = "PMC spawn sector 12", Kind = "Spawn", X = -79f, Y = 21.26f, Z = 193.82f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-13", Name = "PMC spawn sector 13", Kind = "Spawn", X = -27.86f, Y = 12.61f, Z = 184.18f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-14", Name = "PMC spawn sector 14", Kind = "Spawn", X = 23.63f, Y = -6.927f, Z = 8.21f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-15", Name = "PMC spawn sector 15", Kind = "Spawn", X = -37.52f, Y = -6.791f, Z = -172.26f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-16", Name = "PMC spawn sector 16", Kind = "Spawn", X = -50.74f, Y = -6.49f, Z = 15.7f, Radius = 30f, SearchSeconds = 20f },
#if SPT5
            new() { Id = "spawn-17", Name = "PMC spawn sector 17", Kind = "Spawn", X = -137.97f, Y = -7.05f, Z = -129.99f, Radius = 30f, SearchSeconds = 20f },
#endif
        },
        ["Shoreline"] = new()
        {
            new() { Id = "bossSanitar-ZoneGreenHouses-1", Name = "ZoneGreenHouses 1", Kind = "Boss", Boss = "bossSanitar", X = 128.37f, Y = -48.441f, Z = 76.78f, Radius = 40f, SearchSeconds = 30f },
            new() { Id = "bossSanitar-ZoneSanatorium1-1", Name = "ZoneSanatorium1 1", Kind = "Boss", Boss = "bossSanitar", X = -156.266f, Y = -3.644f, Z = -82.51f, Radius = 40f, SearchSeconds = 30f },
            new() { Id = "bossSanitar-ZoneSanatorium1-2", Name = "ZoneSanatorium1 2", Kind = "Boss", Boss = "bossSanitar", X = -231.303f, Y = -4.143f, Z = -136.391f, Radius = 40f, SearchSeconds = 30f },
            new() { Id = "bossSanitar-ZoneSanatorium1-3", Name = "ZoneSanatorium1 3", Kind = "Boss", Enabled = false, Boss = "bossSanitar", X = -227.107f, Y = -5.083f, Z = -54.086f, Radius = 40f, SearchSeconds = 30f },
            new() { Id = "bossSanitar-ZoneSanatorium1-4", Name = "ZoneSanatorium1 4", Kind = "Boss", Enabled = false, Boss = "bossSanitar", X = -135.68f, Y = -5.13f, Z = -171.28f, Radius = 40f, SearchSeconds = 30f },
            new() { Id = "bossSanitar-ZoneSanatorium2-1", Name = "ZoneSanatorium2 1", Kind = "Boss", Boss = "bossSanitar", X = -325.729f, Y = -3.712f, Z = -82.488f, Radius = 40f, SearchSeconds = 30f },
            new() { Id = "bossSanitar-ZoneSanatorium2-2", Name = "ZoneSanatorium2 2", Kind = "Boss", Boss = "bossSanitar", X = -272.846f, Y = -4.153f, Z = -133.515f, Radius = 40f, SearchSeconds = 30f },
            new() { Id = "bossSanitar-ZonePort-1", Name = "ZonePort 1", Kind = "Boss", Enabled = false, Boss = "bossSanitar", X = -358.353f, Y = -62.015f, Z = 555.866f, Radius = 40f, SearchSeconds = 30f },
            new() { Id = "bossSanitar-ZonePort-2", Name = "ZonePort 2", Kind = "Boss", Boss = "bossSanitar", X = -323.523f, Y = -62.038f, Z = 498.486f, Radius = 40f, SearchSeconds = 30f },
#if !SPT5
            new() { Id = "spawn-1", Name = "PMC spawn sector 1", Kind = "Spawn", X = -917.42f, Y = -58.32f, Z = 254.24f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-2", Name = "PMC spawn sector 2", Kind = "Spawn", X = -788.9f, Y = -40.049f, Z = 40.31f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-3", Name = "PMC spawn sector 3", Kind = "Spawn", X = -936.45f, Y = -55.47f, Z = 163.39f, Radius = 30f, SearchSeconds = 20f },
#endif
            new() { Id = "spawn-4", Name = "PMC spawn sector 4", Kind = "Spawn", X = 452.73f, Y = -54.49f, Z = 190.86f, Radius = 30f, SearchSeconds = 20f },
#if !SPT5
            new() { Id = "spawn-5", Name = "PMC spawn sector 5", Kind = "Spawn", X = 409.83f, Y = -54.32f, Z = 90.91f, Radius = 30f, SearchSeconds = 20f },
#endif
            new() { Id = "spawn-6", Name = "PMC spawn sector 6", Kind = "Spawn", X = 345.33f, Y = -64.34f, Z = 333.19f, Radius = 30f, SearchSeconds = 20f },
#if !SPT5
            new() { Id = "spawn-7", Name = "PMC spawn sector 7", Kind = "Spawn", X = 420.55f, Y = -54.49f, Z = 153.66f, Radius = 30f, SearchSeconds = 20f },
#endif
            new() { Id = "spawn-8", Name = "PMC spawn sector 8", Kind = "Spawn", X = 338.39f, Y = -41.93f, Z = -272.38f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-9", Name = "PMC spawn sector 9", Kind = "Spawn", X = -872.58f, Y = -43.98f, Z = 5.26f, Radius = 30f, SearchSeconds = 20f },
#if !SPT5
            new() { Id = "spawn-10", Name = "PMC spawn sector 10", Kind = "Spawn", X = -837.81f, Y = -55.44f, Z = 279.81f, Radius = 30f, SearchSeconds = 20f },
#endif
            new() { Id = "spawn-11", Name = "PMC spawn sector 11", Kind = "Spawn", X = -847.96f, Y = -55.86f, Z = 372.85f, Radius = 30f, SearchSeconds = 20f },
#if !SPT5
            new() { Id = "spawn-12", Name = "PMC spawn sector 12", Kind = "Spawn", X = -810.46f, Y = -59.17f, Z = 458.04f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-13", Name = "PMC spawn sector 13", Kind = "Spawn", X = -845.37f, Y = -45.631f, Z = 123.57f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-14", Name = "PMC spawn sector 14", Kind = "Spawn", X = 269.37f, Y = -56.42f, Z = 188.09f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-15", Name = "PMC spawn sector 15", Kind = "Spawn", X = 136.01f, Y = -40.571f, Z = -188.54f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-16", Name = "PMC spawn sector 16", Kind = "Spawn", X = 342.23f, Y = -56.29f, Z = 116.64f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-17", Name = "PMC spawn sector 17", Kind = "Spawn", X = -597.4f, Y = -45.41f, Z = 155.61f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-18", Name = "PMC spawn sector 18", Kind = "Spawn", X = 235.57f, Y = -56.13f, Z = 129.72f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-19", Name = "PMC spawn sector 19", Kind = "Spawn", X = -816.48f, Y = -41.13f, Z = 2.33f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-20", Name = "PMC spawn sector 20", Kind = "Spawn", X = -693.97f, Y = -59.57f, Z = 497.6f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-21", Name = "PMC spawn sector 21", Kind = "Spawn", X = -667.78f, Y = -54.45f, Z = 324.84f, Radius = 30f, SearchSeconds = 20f },
#endif
            new() { Id = "spawn-22", Name = "PMC spawn sector 22", Kind = "Spawn", X = 391.45f, Y = -60.17f, Z = 254.16f, Radius = 30f, SearchSeconds = 20f },
#if SPT5
            new() { Id = "spawn-32", Name = "PMC spawn sector 32", Kind = "Spawn", X = -929.152f, Y = -55.69f, Z = 95.788f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-33", Name = "PMC spawn sector 33", Kind = "Spawn", X = -899.19f, Y = -55.335f, Z = 204.08f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-34", Name = "PMC spawn sector 34", Kind = "Spawn", X = -790.96f, Y = -59.46f, Z = 465.53f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-35", Name = "PMC spawn sector 35", Kind = "Spawn", X = -784.218f, Y = -39.58f, Z = -13.713f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-36", Name = "PMC spawn sector 36", Kind = "Spawn", X = -655.7f, Y = -59.429f, Z = 476.29f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-37", Name = "PMC spawn sector 37", Kind = "Spawn", X = -533.13f, Y = -59.61f, Z = 469.47f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-38", Name = "PMC spawn sector 38", Kind = "Spawn", X = -457.953f, Y = -48.12f, Z = 392.468f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-39", Name = "PMC spawn sector 39", Kind = "Spawn", X = -414.61f, Y = -11.45f, Z = -375.3f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-40", Name = "PMC spawn sector 40", Kind = "Spawn", X = -335.145f, Y = -51.2f, Z = 371.93f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-41", Name = "PMC spawn sector 41", Kind = "Spawn", X = -275.519f, Y = 0.57f, Z = -353.432f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-42", Name = "PMC spawn sector 42", Kind = "Spawn", X = -187.192f, Y = -46.49f, Z = 324.906f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-43", Name = "PMC spawn sector 43", Kind = "Spawn", X = -38.22f, Y = -47.99f, Z = 306.82f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-44", Name = "PMC spawn sector 44", Kind = "Spawn", X = -1.37f, Y = -25f, Z = -286.04f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-45", Name = "PMC spawn sector 45", Kind = "Spawn", X = 90.32f, Y = -48.686f, Z = 290.486f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-46", Name = "PMC spawn sector 46", Kind = "Spawn", X = 129.086f, Y = -32.92f, Z = -296.31f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-47", Name = "PMC spawn sector 47", Kind = "Spawn", X = 213.67f, Y = -38.529f, Z = -284.51f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-48", Name = "PMC spawn sector 48", Kind = "Spawn", X = 218.76f, Y = -52.7f, Z = 246.73f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-49", Name = "PMC spawn sector 49", Kind = "Spawn", X = 418.87f, Y = -54.3f, Z = 76.96f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-50", Name = "PMC spawn sector 50", Kind = "Spawn", X = 440.649f, Y = -53.51f, Z = -22.697f, Radius = 30f, SearchSeconds = 20f },
#else
            new() { Id = "spawn-23", Name = "PMC spawn sector 23", Kind = "Spawn", X = 293.57f, Y = -62.851f, Z = 327.62f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-24", Name = "PMC spawn sector 24", Kind = "Spawn", X = -689.077f, Y = -51.15f, Z = 403.95f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-25", Name = "PMC spawn sector 25", Kind = "Spawn", X = -844.5f, Y = -46.377f, Z = 59.5f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-26", Name = "PMC spawn sector 26", Kind = "Spawn", X = 318.4f, Y = -54.56f, Z = -144.01f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-27", Name = "PMC spawn sector 27", Kind = "Spawn", X = 446.35f, Y = -53.9f, Z = -74.74f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-28", Name = "PMC spawn sector 28", Kind = "Spawn", X = -683.59f, Y = -40.09f, Z = 122.38f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-29", Name = "PMC spawn sector 29", Kind = "Spawn", X = -581.52f, Y = -43.541f, Z = 109.78f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-30", Name = "PMC spawn sector 30", Kind = "Spawn", X = -753.81f, Y = -40.641f, Z = 120.44f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-31", Name = "PMC spawn sector 31", Kind = "Spawn", X = -749.71f, Y = -37.611f, Z = -50.68f, Radius = 30f, SearchSeconds = 20f },
#endif
        },
        ["Woods"] = new()
        {
            new() { Id = "bossKojaniy-ZoneWoodCutter-1", Name = "ZoneWoodCutter 1", Kind = "Boss", Boss = "bossKojaniy", X = 102.62f, Y = 7.215f, Z = -152.19f, Radius = 40f, SearchSeconds = 30f },
            new() { Id = "bossKojaniy-ZoneWoodCutter-2", Name = "ZoneWoodCutter 2", Kind = "Boss", Boss = "bossKojaniy", X = -2.308f, Y = -1.441f, Z = -74.571f, Radius = 40f, SearchSeconds = 30f },
            new() { Id = "bossKojaniy-ZoneWoodCutter-3", Name = "ZoneWoodCutter 3", Kind = "Boss", Enabled = false, Boss = "bossKojaniy", X = 125.9f, Y = 0.277f, Z = 4.92f, Radius = 40f, SearchSeconds = 30f },
            new() { Id = "bossKojaniy-ZoneWoodCutter-4", Name = "ZoneWoodCutter 4", Kind = "Boss", Boss = "bossKojaniy", X = 63.217f, Y = -7.551f, Z = 35.216f, Radius = 40f, SearchSeconds = 30f },
            new() { Id = "bossKojaniy-ZoneWoodCutter-5", Name = "ZoneWoodCutter 5", Kind = "Boss", Enabled = false, Boss = "bossKojaniy", X = 87.767f, Y = -15.896f, Z = 114.386f, Radius = 40f, SearchSeconds = 30f },
            new() { Id = "spawn-1", Name = "PMC spawn sector 1", Kind = "Spawn", X = 370.67f, Y = 17.26f, Z = -595.67f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-2", Name = "PMC spawn sector 2", Kind = "Spawn", X = 487.359f, Y = -18.744f, Z = 331.25f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-3", Name = "PMC spawn sector 3", Kind = "Spawn", X = 365.905f, Y = 13.94f, Z = -698.066f, Radius = 30f, SearchSeconds = 20f },
#if !SPT5
            new() { Id = "spawn-4", Name = "PMC spawn sector 4", Kind = "Spawn", X = -502.046f, Y = 20.766f, Z = -46.367f, Radius = 30f, SearchSeconds = 20f },
#endif
            new() { Id = "spawn-5", Name = "PMC spawn sector 5", Kind = "Spawn", X = -275.98f, Y = -1.087f, Z = 334.3f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-6", Name = "PMC spawn sector 6", Kind = "Spawn", X = 410.78f, Y = -5.352f, Z = 13.39f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-7", Name = "PMC spawn sector 7", Kind = "Spawn", X = -63.1f, Y = 9.764f, Z = -587.32f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-8", Name = "PMC spawn sector 8", Kind = "Spawn", X = -420.16f, Y = 12.174f, Z = -509.62f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-9", Name = "PMC spawn sector 9", Kind = "Spawn", X = 368.65f, Y = -1.628f, Z = -81.74f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-10", Name = "PMC spawn sector 10", Kind = "Spawn", X = -522.77f, Y = -2.595f, Z = 218.57f, Radius = 30f, SearchSeconds = 20f },
#if !SPT5
            new() { Id = "spawn-11", Name = "PMC spawn sector 11", Kind = "Spawn", X = 465.16f, Y = -14.391f, Z = 167.44f, Radius = 30f, SearchSeconds = 20f },
#endif
            new() { Id = "spawn-12", Name = "PMC spawn sector 12", Kind = "Spawn", X = -615f, Y = 14.66f, Z = -328.99f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-13", Name = "PMC spawn sector 13", Kind = "Spawn", X = -519.45f, Y = 12.632f, Z = -156.3f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-14", Name = "PMC spawn sector 14", Kind = "Spawn", X = 518.41f, Y = -20.94f, Z = 264.3f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-15", Name = "PMC spawn sector 15", Kind = "Spawn", X = -265.82f, Y = 10.58f, Z = -632.22f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-16", Name = "PMC spawn sector 16", Kind = "Spawn", X = 231.43f, Y = 26.17f, Z = -314.43f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-17", Name = "PMC spawn sector 17", Kind = "Spawn", X = -354.73f, Y = 0.951f, Z = 239.63f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-18", Name = "PMC spawn sector 18", Kind = "Spawn", X = 443.008f, Y = -20.525f, Z = 364.098f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-19", Name = "PMC spawn sector 19", Kind = "Spawn", X = -518.69f, Y = 7.275f, Z = 145.43f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-20", Name = "PMC spawn sector 20", Kind = "Spawn", X = -331.468f, Y = 18.527f, Z = -138.726f, Radius = 30f, SearchSeconds = 20f },
#if !SPT5
            new() { Id = "spawn-21", Name = "PMC spawn sector 21", Kind = "Spawn", X = -498.21f, Y = -1.884f, Z = 283.89f, Radius = 30f, SearchSeconds = 20f },
#endif
            new() { Id = "spawn-22", Name = "PMC spawn sector 22", Kind = "Spawn", X = 226.43f, Y = -8.698f, Z = 197.5f, Radius = 30f, SearchSeconds = 20f },
#if !SPT5
            new() { Id = "spawn-23", Name = "PMC spawn sector 23", Kind = "Spawn", X = -542.07f, Y = 12.379f, Z = -432.8f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-24", Name = "PMC spawn sector 24", Kind = "Spawn", X = 61.22f, Y = 9.034f, Z = -657.75f, Radius = 30f, SearchSeconds = 20f },
#endif
            new() { Id = "spawn-25", Name = "PMC spawn sector 25", Kind = "Spawn", X = 280.78f, Y = -11.907f, Z = 319.279f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-26", Name = "PMC spawn sector 26", Kind = "Spawn", X = -92.95f, Y = -1.125f, Z = 385.31f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-27", Name = "PMC spawn sector 27", Kind = "Spawn", X = 388.49f, Y = 13.16f, Z = -407.26f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-28", Name = "PMC spawn sector 28", Kind = "Spawn", X = -523.6f, Y = 9.854f, Z = 93.04f, Radius = 30f, SearchSeconds = 20f },
#if !SPT5
            new() { Id = "spawn-29", Name = "PMC spawn sector 29", Kind = "Spawn", X = 292.442f, Y = 12.457f, Z = -558.904f, Radius = 30f, SearchSeconds = 20f },
#endif
            new() { Id = "spawn-30", Name = "PMC spawn sector 30", Kind = "Spawn", X = -256.11f, Y = 27.939f, Z = -203.921f, Radius = 30f, SearchSeconds = 20f },
#if SPT5
            new() { Id = "spawn-35", Name = "PMC spawn sector 35", Kind = "Spawn", X = -540.68f, Y = -1.057f, Z = 297.02f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-36", Name = "PMC spawn sector 36", Kind = "Spawn", X = -494.04f, Y = 20.589f, Z = -47.83f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-37", Name = "PMC spawn sector 37", Kind = "Spawn", X = 81.09f, Y = 10.505f, Z = -546.08f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-38", Name = "PMC spawn sector 38", Kind = "Spawn", X = 464.24f, Y = -14.951f, Z = 176.19f, Radius = 30f, SearchSeconds = 20f },
#else
            new() { Id = "spawn-31", Name = "PMC spawn sector 31", Kind = "Spawn", X = 293.83f, Y = 13.969f, Z = -702.96f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-32", Name = "PMC spawn sector 32", Kind = "Spawn", X = -164.88f, Y = -3.56f, Z = 336.23f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-33", Name = "PMC spawn sector 33", Kind = "Spawn", X = 271.81f, Y = -8.931f, Z = 267.5f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-34", Name = "PMC spawn sector 34", Kind = "Spawn", X = 302.13f, Y = 15.059f, Z = -389.42f, Radius = 30f, SearchSeconds = 20f },
#endif
        },
        ["TarkovStreets"] = new()
        {
            new() { Id = "bossBoar-ZoneCarShowroom-1", Name = "ZoneCarShowroom 1", Kind = "Boss", Boss = "bossBoar", X = 95.922f, Y = 2.684f, Z = 306.475f, Radius = 40f, SearchSeconds = 30f },
            new() { Id = "bossKolontay-ZoneClimova-1", Name = "ZoneClimova 1", Kind = "Boss", Boss = "bossKolontay", X = -123.55f, Y = 5.103f, Z = -31.51f, Radius = 40f, SearchSeconds = 30f },
            new() { Id = "bossKolontay-ZoneMvd-1", Name = "ZoneMvd 1", Kind = "Boss", Boss = "bossKolontay", X = -253.99f, Y = 3.09f, Z = 125.36f, Radius = 40f, SearchSeconds = 30f },
            new() { Id = "door_City_SE_02_Nikitskaya_6_indoor_00010", Name = "Abandoned factory", Kind = "Marked", DoorId = "door_City_SE_02_Nikitskaya_6_indoor_00010", X = -132.729f, Y = 8.873f, Z = 271.698f, LootX = -134.329f, LootY = 8.873f, LootZ = 272.448f, Radius = 6f, SearchSeconds = 60f },
            new() { Id = "door_City_SW_01_B_Chekannaya_13_indoor_00000", Name = "Mysterious room", Kind = "Marked", Enabled = false, DoorId = "door_City_SW_01_B_Chekannaya_13_indoor_00000", X = 186.14f, Y = 0.83f, Z = 228.248f, LootX = 186.29f, LootY = 0.83f, LootZ = 228.248f, Radius = 6f, SearchSeconds = 60f },
            new() { Id = "spawn-1", Name = "PMC spawn sector 1", Kind = "Spawn", X = -178.507f, Y = 2.451f, Z = 415.023f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-2", Name = "PMC spawn sector 2", Kind = "Spawn", X = 184.824f, Y = 2.528f, Z = 186.987f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-3", Name = "PMC spawn sector 3", Kind = "Spawn", X = 100.71f, Y = -1.854f, Z = -162.53f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-4", Name = "PMC spawn sector 4", Kind = "Spawn", X = 53.182f, Y = 4.531f, Z = -138.587f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-5", Name = "PMC spawn sector 5", Kind = "Spawn", X = 232.64f, Y = 3.49f, Z = 409.53f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-6", Name = "PMC spawn sector 6", Kind = "Spawn", X = -134.814f, Y = 3.058f, Z = 399.605f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-7", Name = "PMC spawn sector 7", Kind = "Spawn", X = -163.933f, Y = 3.158f, Z = 183.069f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-8", Name = "PMC spawn sector 8", Kind = "Spawn", X = -59.838f, Y = 3.202f, Z = -147.273f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-9", Name = "PMC spawn sector 9", Kind = "Spawn", X = 211.142f, Y = -1.221f, Z = 341.592f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-10", Name = "PMC spawn sector 10", Kind = "Spawn", X = -231.978f, Y = 2.312f, Z = 344.996f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-11", Name = "PMC spawn sector 11", Kind = "Spawn", X = 228.885f, Y = 4.007f, Z = 176.279f, Radius = 30f, SearchSeconds = 20f },
#if !SPT5
            new() { Id = "spawn-12", Name = "PMC spawn sector 12", Kind = "Spawn", X = 118.4f, Y = 3.57f, Z = 425.68f, Radius = 30f, SearchSeconds = 20f },
#endif
            new() { Id = "spawn-13", Name = "PMC spawn sector 13", Kind = "Spawn", X = 208.555f, Y = 3.935f, Z = 296.639f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-14", Name = "PMC spawn sector 14", Kind = "Spawn", X = 186.85f, Y = 3.529f, Z = 460.53f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-15", Name = "PMC spawn sector 15", Kind = "Spawn", X = -227.329f, Y = 5.26f, Z = 277.332f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-16", Name = "PMC spawn sector 16", Kind = "Spawn", X = -16.305f, Y = 2.763f, Z = -133.662f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-17", Name = "PMC spawn sector 17", Kind = "Spawn", X = 232.682f, Y = -2.049f, Z = -103.148f, Radius = 30f, SearchSeconds = 20f },
#if !SPT5
            new() { Id = "spawn-18", Name = "PMC spawn sector 18", Kind = "Spawn", X = 158.93f, Y = 3f, Z = 233.74f, Radius = 30f, SearchSeconds = 20f },
#endif
            new() { Id = "spawn-19", Name = "PMC spawn sector 19", Kind = "Spawn", X = -176.75f, Y = 1.218f, Z = 105.23f, Radius = 30f, SearchSeconds = 20f },
#if !SPT5
            new() { Id = "spawn-20", Name = "PMC spawn sector 20", Kind = "Spawn", X = 153.43f, Y = -1.3f, Z = -64.16f, Radius = 30f, SearchSeconds = 20f },
#endif
            new() { Id = "spawn-21", Name = "PMC spawn sector 21", Kind = "Spawn", X = 261.511f, Y = -5.94f, Z = 49.977f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-22", Name = "PMC spawn sector 22", Kind = "Spawn", X = -176.596f, Y = 2.455f, Z = 466.984f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-23", Name = "PMC spawn sector 23", Kind = "Spawn", X = 271.36f, Y = -1.16f, Z = 376.28f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-24", Name = "PMC spawn sector 24", Kind = "Spawn", X = -111.692f, Y = 0.659f, Z = -28.424f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-25", Name = "PMC spawn sector 25", Kind = "Spawn", X = -157.899f, Y = 9.627f, Z = -25.343f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-26", Name = "PMC spawn sector 26", Kind = "Spawn", X = -50.879f, Y = 0.668f, Z = -67.271f, Radius = 30f, SearchSeconds = 20f },
#if !SPT5
            new() { Id = "spawn-27", Name = "PMC spawn sector 27", Kind = "Spawn", X = 51.26f, Y = 2.71f, Z = 419.42f, Radius = 30f, SearchSeconds = 20f },
#endif
            new() { Id = "spawn-28", Name = "PMC spawn sector 28", Kind = "Spawn", X = -65.996f, Y = 2.699f, Z = 459.747f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-29", Name = "PMC spawn sector 29", Kind = "Spawn", X = 244.71f, Y = -3.21f, Z = -36.95f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-30", Name = "PMC spawn sector 30", Kind = "Spawn", X = 170.335f, Y = -1.451f, Z = -129.286f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-31", Name = "PMC spawn sector 31", Kind = "Spawn", X = 274.053f, Y = 4.782f, Z = 518.326f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-32", Name = "PMC spawn sector 32", Kind = "Spawn", X = -77.602f, Y = 3.235f, Z = 336.713f, Radius = 30f, SearchSeconds = 20f },
#if SPT5
            new() { Id = "spawn-36", Name = "PMC spawn sector 36", Kind = "Spawn", X = 43.754f, Y = 2.717f, Z = 416.533f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-37", Name = "PMC spawn sector 37", Kind = "Spawn", X = 93.93f, Y = 2.579f, Z = 451.26f, Radius = 30f, SearchSeconds = 20f },
#else
            new() { Id = "spawn-33", Name = "PMC spawn sector 33", Kind = "Spawn", X = 92.25f, Y = -1.638f, Z = -70.25f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-34", Name = "PMC spawn sector 34", Kind = "Spawn", X = -194.165f, Y = 2.34f, Z = 371.84f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-35", Name = "PMC spawn sector 35", Kind = "Spawn", X = -249.92f, Y = 2.32f, Z = 232.53f, Radius = 30f, SearchSeconds = 20f },
#endif
        },
        ["Sandbox"] = new()
        {
            new() { Id = "spawn-1", Name = "PMC spawn sector 1", Kind = "Spawn", X = 109.432f, Y = 23.193f, Z = 176.401f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-2", Name = "PMC spawn sector 2", Kind = "Spawn", X = 72.81f, Y = 14.18f, Z = 5.446f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-3", Name = "PMC spawn sector 3", Kind = "Spawn", X = 65.03f, Y = 14.722f, Z = 161.741f, Radius = 30f, SearchSeconds = 20f },
#if !SPT5
            new() { Id = "spawn-4", Name = "PMC spawn sector 4", Kind = "Spawn", X = 117.507f, Y = 22.89f, Z = -8.844f, Radius = 30f, SearchSeconds = 20f },
#endif
            new() { Id = "spawn-5", Name = "PMC spawn sector 5", Kind = "Spawn", X = 67.59f, Y = 14.18f, Z = 104.54f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-6", Name = "PMC spawn sector 6", Kind = "Spawn", X = 137.37f, Y = 22.74f, Z = -70.18f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-7", Name = "PMC spawn sector 7", Kind = "Spawn", X = 180.9f, Y = 16.27f, Z = 114.89f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-8", Name = "PMC spawn sector 8", Kind = "Spawn", X = 184.961f, Y = 17.209f, Z = -8.589f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-9", Name = "PMC spawn sector 9", Kind = "Spawn", X = 2.935f, Y = 23.832f, Z = -58.936f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-10", Name = "PMC spawn sector 10", Kind = "Spawn", X = 143.1f, Y = 23.3f, Z = 248.83f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-11", Name = "PMC spawn sector 11", Kind = "Spawn", X = -8.02f, Y = 23.86f, Z = -4.96f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-12", Name = "PMC spawn sector 12", Kind = "Spawn", X = 73.09f, Y = 14.147f, Z = -56.52f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-13", Name = "PMC spawn sector 13", Kind = "Spawn", X = 139.255f, Y = 14.088f, Z = 65.609f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-14", Name = "PMC spawn sector 14", Kind = "Spawn", X = 44.67f, Y = 23.276f, Z = -102.55f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-15", Name = "PMC spawn sector 15", Kind = "Spawn", X = 102.15f, Y = 28.142f, Z = 311.83f, Radius = 30f, SearchSeconds = 20f },
        },
        ["Sandbox_high"] = new()
        {
            new() { Id = "bossKolontay-ZoneSandbox-1", Name = "ZoneSandbox 1", Kind = "Boss", Boss = "bossKolontay", X = 109.397f, Y = 22.689f, Z = 239.436f, Radius = 40f, SearchSeconds = 30f },
            new() { Id = "bossKolontay-ZoneSandbox-2", Name = "ZoneSandbox 2", Kind = "Boss", Boss = "bossKolontay", X = 22.287f, Y = 23.539f, Z = 255.131f, Radius = 40f, SearchSeconds = 30f },
            new() { Id = "bossKolontay-ZoneSandbox-3", Name = "ZoneSandbox 3", Kind = "Boss", Boss = "bossKolontay", X = -60.111f, Y = 24.195f, Z = 37.582f, Radius = 40f, SearchSeconds = 30f },
            new() { Id = "bossKolontay-ZoneSandbox-4", Name = "ZoneSandbox 4", Kind = "Boss", Boss = "bossKolontay", X = 55.267f, Y = 14.069f, Z = -32.354f, Radius = 40f, SearchSeconds = 30f },
            new() { Id = "bossKolontay-ZoneSandbox-5", Name = "ZoneSandbox 5", Kind = "Boss", Boss = "bossKolontay", X = 72.227f, Y = 13.959f, Z = 159.386f, Radius = 40f, SearchSeconds = 30f },
            new() { Id = "bossKolontay-ZoneSandbox-6", Name = "ZoneSandbox 6", Kind = "Boss", Boss = "bossKolontay", X = 32.777f, Y = 22.669f, Z = 335.656f, Radius = 40f, SearchSeconds = 30f },
            new() { Id = "bossKolontay-ZoneSandbox-7", Name = "ZoneSandbox 7", Kind = "Boss", Boss = "bossKolontay", X = 98.95f, Y = 22.879f, Z = -85.031f, Radius = 40f, SearchSeconds = 30f },
            new() { Id = "bossKolontay-ZoneSandbox-8", Name = "ZoneSandbox 8", Kind = "Boss", Boss = "bossKolontay", X = 164.697f, Y = 22.769f, Z = -85.884f, Radius = 40f, SearchSeconds = 30f },
            new() { Id = "bossKolontay-ZoneSandbox-9", Name = "ZoneSandbox 9", Kind = "Boss", Boss = "bossKolontay", X = -15.647f, Y = 23.876f, Z = 101.717f, Radius = 40f, SearchSeconds = 30f },
            new() { Id = "bossKolontay-ZoneSandbox-10", Name = "ZoneSandbox 10", Kind = "Boss", Boss = "bossKolontay", X = 11.521f, Y = 23.49f, Z = 156.329f, Radius = 40f, SearchSeconds = 30f },
            new() { Id = "bossKolontay-ZoneSandbox-11", Name = "ZoneSandbox 11", Kind = "Boss", Boss = "bossKolontay", X = 172.247f, Y = 16.989f, Z = 9.426f, Radius = 40f, SearchSeconds = 30f },
            new() { Id = "bossKolontay-ZoneSandbox-12", Name = "ZoneSandbox 12", Kind = "Boss", Boss = "bossKolontay", X = 137.567f, Y = 14.113f, Z = 61.816f, Radius = 40f, SearchSeconds = 30f },
            new() { Id = "bossKolontay-ZoneSandbox-13", Name = "ZoneSandbox 13", Kind = "Boss", Boss = "bossKolontay", X = -12.644f, Y = 23.819f, Z = -59.954f, Radius = 40f, SearchSeconds = 30f },
            new() { Id = "bossKolontay-ZoneSandbox-14", Name = "ZoneSandbox 14", Kind = "Boss", Boss = "bossKolontay", X = 73.881f, Y = 14.139f, Z = 37.233f, Radius = 40f, SearchSeconds = 30f },
            new() { Id = "bossKolontay-ZoneSandbox-15", Name = "ZoneSandbox 15", Kind = "Boss", Boss = "bossKolontay", X = 180.187f, Y = 16.219f, Z = 128.166f, Radius = 40f, SearchSeconds = 30f },
            new() { Id = "spawn-1", Name = "PMC spawn sector 1", Kind = "Spawn", X = 109.432f, Y = 23.193f, Z = 176.401f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-2", Name = "PMC spawn sector 2", Kind = "Spawn", X = 72.81f, Y = 14.18f, Z = 5.446f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-3", Name = "PMC spawn sector 3", Kind = "Spawn", X = 65.03f, Y = 14.722f, Z = 161.741f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-4", Name = "PMC spawn sector 4", Kind = "Spawn", X = -10.443f, Y = 23.913f, Z = -8.214f, Radius = 30f, SearchSeconds = 20f },
#if !SPT5
            new() { Id = "spawn-5", Name = "PMC spawn sector 5", Kind = "Spawn", X = 117.507f, Y = 22.89f, Z = -8.844f, Radius = 30f, SearchSeconds = 20f },
#endif
            new() { Id = "spawn-6", Name = "PMC spawn sector 6", Kind = "Spawn", X = 67.59f, Y = 14.18f, Z = 104.54f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-7", Name = "PMC spawn sector 7", Kind = "Spawn", X = 137.37f, Y = 22.74f, Z = -70.18f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-8", Name = "PMC spawn sector 8", Kind = "Spawn", X = 180.9f, Y = 16.27f, Z = 114.89f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-9", Name = "PMC spawn sector 9", Kind = "Spawn", X = 184.961f, Y = 17.209f, Z = -8.589f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-10", Name = "PMC spawn sector 10", Kind = "Spawn", X = 143.1f, Y = 23.3f, Z = 248.83f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-11", Name = "PMC spawn sector 11", Kind = "Spawn", X = 1.43f, Y = 23.89f, Z = -60.42f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-12", Name = "PMC spawn sector 12", Kind = "Spawn", X = 73.09f, Y = 14.147f, Z = -56.52f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-13", Name = "PMC spawn sector 13", Kind = "Spawn", X = 139.255f, Y = 14.088f, Z = 65.609f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-14", Name = "PMC spawn sector 14", Kind = "Spawn", X = 44.67f, Y = 23.276f, Z = -102.55f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-15", Name = "PMC spawn sector 15", Kind = "Spawn", X = 102.15f, Y = 28.142f, Z = 311.83f, Radius = 30f, SearchSeconds = 20f },
        },
        ["Lighthouse"] = new()
        {
            new() { Id = "bossZryachiy-Zone_Island-1", Name = "Zone_Island 1", Kind = "Boss", Enabled = false, Boss = "bossZryachiy", X = 356.39f, Y = 15.519f, Z = 553.695f, Radius = 30f, SearchSeconds = 30f },
#if SPT5
            new() { Id = "spawn-16", Name = "PMC spawn sector 16", Kind = "Spawn", X = -448.232f, Y = 28.162f, Z = -339.618f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-17", Name = "PMC spawn sector 17", Kind = "Spawn", X = -316.977f, Y = 27.169f, Z = -654.299f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-18", Name = "PMC spawn sector 18", Kind = "Spawn", X = -230.614f, Y = 12.426f, Z = -183.103f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-19", Name = "PMC spawn sector 19", Kind = "Spawn", X = -196.125f, Y = 5.186f, Z = -454.369f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-20", Name = "PMC spawn sector 20", Kind = "Spawn", X = -149.977f, Y = 23.612f, Z = 310.841f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-21", Name = "PMC spawn sector 21", Kind = "Spawn", X = -134.438f, Y = 6.125f, Z = 465.492f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-22", Name = "PMC spawn sector 22", Kind = "Spawn", X = -129.464f, Y = 10.725f, Z = -806.939f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-23", Name = "PMC spawn sector 23", Kind = "Spawn", X = 47.256f, Y = 1.072f, Z = -235.397f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-24", Name = "PMC spawn sector 24", Kind = "Spawn", X = 62.493f, Y = 10.67f, Z = -942.289f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-25", Name = "PMC spawn sector 25", Kind = "Spawn", X = 81.213f, Y = 5.485f, Z = 257.571f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-26", Name = "PMC spawn sector 26", Kind = "Spawn", X = 111.283f, Y = 2.732f, Z = 3.981f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-27", Name = "PMC spawn sector 27", Kind = "Spawn", X = 125.793f, Y = 0.481f, Z = -520.469f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-28", Name = "PMC spawn sector 28", Kind = "Spawn", X = 170.333f, Y = 1.629f, Z = -728.929f, Radius = 30f, SearchSeconds = 20f },
#else
            new() { Id = "door_Lighthouse_Complex_00009", Name = "Shared bedroom", Kind = "Marked", DoorId = "door_Lighthouse_Complex_00009", X = 327.197f, Y = 5.032f, Z = 487.072f, LootX = 328.422f, LootY = 5.032f, LootZ = 487.934f, Radius = 6f, SearchSeconds = 60f },
            new() { Id = "spawn-1", Name = "PMC spawn sector 1", Kind = "Spawn", X = 113.113f, Y = 4.995f, Z = 104.741f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-2", Name = "PMC spawn sector 2", Kind = "Spawn", X = 75.29f, Y = 9.556f, Z = 394.98f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-3", Name = "PMC spawn sector 3", Kind = "Spawn", X = 105.923f, Y = 0.805f, Z = 427.295f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-4", Name = "PMC spawn sector 4", Kind = "Spawn", X = -444.616f, Y = 28.865f, Z = -372.493f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-5", Name = "PMC spawn sector 5", Kind = "Spawn", X = -134.977f, Y = 6.025f, Z = 482.101f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-6", Name = "PMC spawn sector 6", Kind = "Spawn", X = -59.777f, Y = 5.991f, Z = 332.251f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-7", Name = "PMC spawn sector 7", Kind = "Spawn", X = -221.127f, Y = 13.225f, Z = -186.749f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-8", Name = "PMC spawn sector 8", Kind = "Spawn", X = -10.61f, Y = 1.496f, Z = -119.47f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-9", Name = "PMC spawn sector 9", Kind = "Spawn", X = 111.743f, Y = 0.384f, Z = -161.499f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-10", Name = "PMC spawn sector 10", Kind = "Spawn", X = 75.353f, Y = 8.805f, Z = 226.641f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-11", Name = "PMC spawn sector 11", Kind = "Spawn", X = -168.237f, Y = 30.415f, Z = -65.029f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-12", Name = "PMC spawn sector 12", Kind = "Spawn", X = -385.147f, Y = 24.925f, Z = -509.979f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-13", Name = "PMC spawn sector 13", Kind = "Spawn", X = -159.287f, Y = 30.365f, Z = 260.931f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-14", Name = "PMC spawn sector 14", Kind = "Spawn", X = -315.82f, Y = 0.226f, Z = -345.76f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-15", Name = "PMC spawn sector 15", Kind = "Spawn", X = -100.1f, Y = 0.676f, Z = 544.86f, Radius = 30f, SearchSeconds = 20f },
        },
        ["Interchange@rework"] = new()
        {
            new() {
                Id = "a57b7c8c88974bb5a6a0e1b6e90d28e8", Name = "Techlight loot rush", Kind = "Custom",
                Boss = "bossKilla", X = 94.004036f, Y = 36.735f, Z = 52.243095f,
                LootX = 94.004036f, LootY = 36.735f, LootZ = 52.243095f,
                Radius = 20f, SearchSeconds = 25f, CustomMode = "Loot", CampSeconds = 60f,
                LootRadius = 20f, LootSeconds = 120f, FloorId = "3rd-floor"
            },
            new() { Id = "bossKilla-ZoneCenterBot-1", Name = "ZoneCenterBot 1", Kind = "Boss", Boss = "bossKilla", X = -27.08f, Y = 27.119f, Z = -2.07f, Radius = 40f, SearchSeconds = 30f },
            new() { Id = "bossKilla-ZoneCenterBot-2", Name = "ZoneCenterBot 2", Kind = "Boss", Boss = "bossKilla", X = 20.18f, Y = 36.625f, Z = -80.62f, Radius = 40f, SearchSeconds = 30f },
            new() { Id = "bossKilla-ZoneCenterBot-3", Name = "ZoneCenterBot 3", Kind = "Boss", Boss = "bossKilla", X = 56.58f, Y = 27.06f, Z = -11.05f, Radius = 40f, SearchSeconds = 30f },
            new() { Id = "bossKilla-ZoneCenter-1", Name = "ZoneCenter 1", Kind = "Boss", Boss = "bossKilla", X = 60.467f, Y = 36.735f, Z = -29.253f, Radius = 40f, SearchSeconds = 30f },
            new() { Id = "bossKilla-ZoneOLI-1", Name = "ZoneOLI 1", Kind = "Boss", Boss = "bossKilla", X = -76.799f, Y = 27.12f, Z = 83.478f, Radius = 40f, SearchSeconds = 30f },
            new() { Id = "bossKilla-ZoneIDEA-1", Name = "ZoneIDEA 1", Kind = "Boss", Boss = "bossKilla", X = -65.831f, Y = 27.27f, Z = -275.619f, Radius = 40f, SearchSeconds = 30f },
            new() { Id = "bossKilla-ZoneIDEA-2", Name = "ZoneIDEA 2", Kind = "Boss", Boss = "bossKilla", X = -35.646f, Y = 27.3f, Z = -194.558f, Radius = 40f, SearchSeconds = 30f },
            new() { Id = "bossKilla-ZoneGoshan-1", Name = "ZoneGoshan 1", Kind = "Boss", Boss = "bossKilla", X = -157.41f, Y = 27.12f, Z = -72.74f, Radius = 40f, SearchSeconds = 30f },
            new() { Id = "spawn-1", Name = "PMC spawn sector 1", Kind = "Spawn", X = -182.89f, Y = 21.452f, Z = 133.53f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-2", Name = "PMC spawn sector 2", Kind = "Spawn", X = -337.664f, Y = 21.492f, Z = 261.536f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-3", Name = "PMC spawn sector 3", Kind = "Spawn", X = -252.88f, Y = 21.452f, Z = 57.74f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-4", Name = "PMC spawn sector 4", Kind = "Spawn", X = 110.49f, Y = 20.062f, Z = -353.2f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-5", Name = "PMC spawn sector 5", Kind = "Spawn", X = -203.93f, Y = 21.452f, Z = -77.83f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-6", Name = "PMC spawn sector 6", Kind = "Spawn", X = 367.557f, Y = 16.802f, Z = -188.871f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-7", Name = "PMC spawn sector 7", Kind = "Spawn", X = 234.23f, Y = 19.812f, Z = -288.46f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-8", Name = "PMC spawn sector 8", Kind = "Spawn", X = 298.75f, Y = 21.662f, Z = -423.15f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-9", Name = "PMC spawn sector 9", Kind = "Spawn", X = 273.33f, Y = 21.46f, Z = -46f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-10", Name = "PMC spawn sector 10", Kind = "Spawn", X = 149.89f, Y = 20.032f, Z = -412.26f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-11", Name = "PMC spawn sector 11", Kind = "Spawn", X = -198.6f, Y = 25.112f, Z = 273.88f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-12", Name = "PMC spawn sector 12", Kind = "Spawn", X = -78.72f, Y = 22.662f, Z = 288.95f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-13", Name = "PMC spawn sector 13", Kind = "Spawn", X = 278.444f, Y = 21.412f, Z = 333.002f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-14", Name = "PMC spawn sector 14", Kind = "Spawn", X = 398.5f, Y = 18.25f, Z = -393f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-15", Name = "PMC spawn sector 15", Kind = "Spawn", X = -64.834f, Y = 21.381f, Z = 196.823f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-16", Name = "PMC spawn sector 16", Kind = "Spawn", X = 314.933f, Y = 17.042f, Z = -137.221f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-17", Name = "PMC spawn sector 17", Kind = "Spawn", X = 384.959f, Y = 15.122f, Z = -294.962f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-18", Name = "PMC spawn sector 18", Kind = "Spawn", X = 59.11f, Y = 21.452f, Z = 269.98f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-19", Name = "PMC spawn sector 19", Kind = "Spawn", X = -218.2f, Y = 21.452f, Z = 5.43f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-20", Name = "PMC spawn sector 20", Kind = "Spawn", X = -320.802f, Y = 23.393f, Z = 143.043f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-21", Name = "PMC spawn sector 21", Kind = "Spawn", X = 284.123f, Y = 20.983f, Z = -195.844f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-22", Name = "PMC spawn sector 22", Kind = "Spawn", X = 4.96f, Y = 21.452f, Z = 253.92f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-23", Name = "PMC spawn sector 23", Kind = "Spawn", X = -134.85f, Y = 27.232f, Z = 199.64f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-24", Name = "PMC spawn sector 24", Kind = "Spawn", X = -167.013f, Y = 21.452f, Z = -389.174f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-25", Name = "PMC spawn sector 25", Kind = "Spawn", X = -22.916f, Y = 20.448f, Z = -348.08f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-26", Name = "PMC spawn sector 26", Kind = "Spawn", X = 0.61f, Y = 21.46f, Z = -404.91f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-27", Name = "PMC spawn sector 27", Kind = "Spawn", X = 434.9f, Y = 16.88f, Z = -258.8f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-28", Name = "PMC spawn sector 28", Kind = "Spawn", X = -260.36f, Y = 21.43f, Z = 219.11f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-29", Name = "PMC spawn sector 29", Kind = "Spawn", X = -256.85f, Y = 21.6f, Z = 131.94f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-30", Name = "PMC spawn sector 30", Kind = "Spawn", X = 94.07f, Y = 21.642f, Z = -412.13f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-31", Name = "PMC spawn sector 31", Kind = "Spawn", X = 167.432f, Y = 22.952f, Z = 385.537f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-32", Name = "PMC spawn sector 32", Kind = "Spawn", X = 242.69f, Y = 19.914f, Z = 94.02f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-33", Name = "PMC spawn sector 33", Kind = "Spawn", X = 164.577f, Y = 21.4f, Z = -69.529f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-34", Name = "PMC spawn sector 34", Kind = "Spawn", X = -245.08f, Y = 21.34f, Z = -269.19f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-35", Name = "PMC spawn sector 35", Kind = "Spawn", X = 37.958f, Y = 21.445f, Z = 193.436f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-36", Name = "PMC spawn sector 36", Kind = "Spawn", X = 201.6f, Y = 19.35f, Z = -389.19f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-37", Name = "PMC spawn sector 37", Kind = "Spawn", X = 304.99f, Y = 18.88f, Z = -302.77f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "bossTagilla-ZoneTagilla-1", Name = "ZoneTagilla 1", Kind = "Boss", Enabled = false, Boss = "bossTagilla", Radius = 30f, SearchSeconds = 30f, X = -155.04f, Y = 21.38f, Z = -176.31f },
            new() { Id = "bossTagilla-ZoneTagilla-2", Name = "ZoneTagilla 2", Kind = "Boss", Enabled = false, Boss = "bossTagilla", Radius = 30f, SearchSeconds = 30f, X = -183.057f, Y = 21.373f, Z = -130.534f },
            new() { Id = "bossTagilla-ZoneTagilla-3", Name = "ZoneTagilla 3", Kind = "Boss", Enabled = false, Boss = "bossTagilla", Radius = 30f, SearchSeconds = 30f, X = -138.05f, Y = 21.37f, Z = -124.74f },
        },
        ["Lighthouse@rework"] = new()
        {
            new() { Id = "bossZryachiy-Zone_Island-1", Name = "Zone_Island 1", Kind = "Boss", Enabled = false, Boss = "bossZryachiy", X = 356.39f, Y = 15.519f, Z = 553.695f, Radius = 30f, SearchSeconds = 30f },
#endif
            new() { Id = "door_ADD_Replace_Marked_room_EFT-58431_00001", Name = "Water treatment marked room", Kind = "Marked", DoorId = "door_ADD_Replace_Marked_room_EFT-58431_00001", X = -51.06758068026822f, Y = 2.049008533260272f, Z = -647.3886761022774f, LootX = -45.6285f, LootY = 2.0490084378928337f, LootZ = -650.142f, Radius = 6f, SearchSeconds = 60f },
#if !SPT5
            new() { Id = "spawn-1", Name = "PMC spawn sector 1", Kind = "Spawn", X = 113.113f, Y = 4.995f, Z = 104.741f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-2", Name = "PMC spawn sector 2", Kind = "Spawn", X = 75.29f, Y = 9.556f, Z = 394.98f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-3", Name = "PMC spawn sector 3", Kind = "Spawn", X = 105.923f, Y = 0.805f, Z = 427.295f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-4", Name = "PMC spawn sector 4", Kind = "Spawn", X = -444.616f, Y = 28.865f, Z = -372.493f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-5", Name = "PMC spawn sector 5", Kind = "Spawn", X = -134.977f, Y = 6.025f, Z = 482.101f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-6", Name = "PMC spawn sector 6", Kind = "Spawn", X = -59.777f, Y = 5.991f, Z = 332.251f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-7", Name = "PMC spawn sector 7", Kind = "Spawn", X = -221.127f, Y = 13.225f, Z = -186.749f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-8", Name = "PMC spawn sector 8", Kind = "Spawn", X = -10.61f, Y = 1.496f, Z = -119.47f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-9", Name = "PMC spawn sector 9", Kind = "Spawn", X = 111.743f, Y = 0.384f, Z = -161.499f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-10", Name = "PMC spawn sector 10", Kind = "Spawn", X = 75.353f, Y = 8.805f, Z = 226.641f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-11", Name = "PMC spawn sector 11", Kind = "Spawn", X = -168.237f, Y = 30.415f, Z = -65.029f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-12", Name = "PMC spawn sector 12", Kind = "Spawn", X = -385.147f, Y = 24.925f, Z = -509.979f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-13", Name = "PMC spawn sector 13", Kind = "Spawn", X = -159.287f, Y = 30.365f, Z = 260.931f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-14", Name = "PMC spawn sector 14", Kind = "Spawn", X = -315.82f, Y = 0.226f, Z = -345.76f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "spawn-15", Name = "PMC spawn sector 15", Kind = "Spawn", X = -100.1f, Y = 0.676f, Z = 544.86f, Radius = 30f, SearchSeconds = 20f },
            new() { Id = "bossGluhar-Zone_Hellicopter-1", Name = "Zone_Hellicopter 1", Kind = "Boss", Boss = "bossGluhar", Radius = 30f, SearchSeconds = 30f, X = 14.1499939f, Y = 4.627964f, Z = -452.15f },
            new() { Id = "bossGluhar-Zone_Hellicopter-2", Name = "Zone_Hellicopter 2", Kind = "Boss", Boss = "bossGluhar", Radius = 30f, SearchSeconds = 30f, X = -176.88f, Y = 4.625f, Z = -489.48f },
            new() { Id = "bossGluhar-Zone_Hellicopter-3", Name = "Zone_Hellicopter 3", Kind = "Boss", Boss = "bossGluhar", Radius = 30f, SearchSeconds = 30f, X = 39.3989868f, Y = 4.94000244f, Z = -592.805054f },
            new() { Id = "bossGluhar-Zone_Hellicopter-4", Name = "Zone_Hellicopter 4", Kind = "Boss", Boss = "bossGluhar", Radius = 30f, SearchSeconds = 30f, X = -90.1000061f, Y = 1.73189163f, Z = -577.300049f },
            new() { Id = "bossGluhar-Zone_Hellicopter-5", Name = "Zone_Hellicopter 5", Kind = "Boss", Boss = "bossGluhar", Radius = 30f, SearchSeconds = 30f, X = -70.444f, Y = 4.94000244f, Z = -744.8469f },
            new() { Id = "bossGluhar-Zone_Hellicopter-6", Name = "Zone_Hellicopter 6", Kind = "Boss", Boss = "bossGluhar", Radius = 30f, SearchSeconds = 30f, X = -195.178009f, Y = 4.94000244f, Z = -680.558f },
            new() { Id = "bossGluhar-Zone_Hellicopter-7", Name = "Zone_Hellicopter 7", Kind = "Boss", Boss = "bossGluhar", Radius = 30f, SearchSeconds = 30f, X = -130.75f, Y = 4.94000244f, Z = -738.22f },
#endif
        },
        ["laboratory"] = new()
        {
            new() { Id = "spawn-sector-1", Name = "PMC spawn sector 1", Kind = "Spawn", SearchSeconds = 20f, X = -118.336f, Y = -4.025f, Z = -403.071f },
#if !SPT5
            new() { Id = "spawn-sector-2", Name = "PMC spawn sector 2", Kind = "Spawn", SearchSeconds = 20f, X = -279.05f, Y = 0.06f, Z = -338.94f },
#endif
            new() { Id = "spawn-sector-3", Name = "PMC spawn sector 3", Kind = "Spawn", SearchSeconds = 20f, X = -115.37f, Y = -4.015f, Z = -321.759f },
            new() { Id = "spawn-sector-4", Name = "PMC spawn sector 4", Kind = "Spawn", SearchSeconds = 20f, X = -116.55f, Y = 0.01f, Z = -253.94f },
            new() { Id = "spawn-sector-5", Name = "PMC spawn sector 5", Kind = "Spawn", SearchSeconds = 20f, X = -276.03f, Y = -3.99f, Z = -358.44f },
#if !SPT5
            new() { Id = "spawn-sector-6", Name = "PMC spawn sector 6", Kind = "Spawn", SearchSeconds = 20f, X = -156.94f, Y = 0.06f, Z = -418.27f },
#endif
            new() { Id = "spawn-sector-7", Name = "PMC spawn sector 7", Kind = "Spawn", SearchSeconds = 20f, X = -209.891f, Y = 4.207f, Z = -297.27f },
            new() { Id = "spawn-sector-8", Name = "PMC spawn sector 8", Kind = "Spawn", SearchSeconds = 20f, X = -254.79f, Y = -4.03f, Z = -298.46f },
#if !SPT5
            new() { Id = "spawn-sector-9", Name = "PMC spawn sector 9", Kind = "Spawn", SearchSeconds = 20f, X = -117.229f, Y = 4.181f, Z = -335.658f },
#endif
            new() { Id = "spawn-sector-10", Name = "PMC spawn sector 10", Kind = "Spawn", SearchSeconds = 20f, X = -250.87f, Y = 4.14f, Z = -281.79f },
            new() { Id = "spawn-sector-11", Name = "PMC spawn sector 11", Kind = "Spawn", SearchSeconds = 20f, X = -170.74f, Y = -3.99f, Z = -344.55f },
#if !SPT5
            new() { Id = "spawn-sector-12", Name = "PMC spawn sector 12", Kind = "Spawn", SearchSeconds = 20f, X = -119.386f, Y = 4.181f, Z = -363.961f },
#endif
            new() { Id = "spawn-sector-13", Name = "PMC spawn sector 13", Kind = "Spawn", SearchSeconds = 20f, X = -216.856f, Y = -3.997f, Z = -386.666f },
            new() { Id = "spawn-sector-14", Name = "PMC spawn sector 14", Kind = "Spawn", SearchSeconds = 20f, X = -126.86f, Y = -4.97f, Z = -266.17f },
            new() { Id = "spawn-sector-15", Name = "PMC spawn sector 15", Kind = "Spawn", SearchSeconds = 20f, X = -110.12f, Y = 4.2f, Z = -413.71f },
            new() { Id = "spawn-sector-16", Name = "PMC spawn sector 16", Kind = "Spawn", SearchSeconds = 20f, X = -264.74f, Y = -3.99f, Z = -390.32f },
            new() { Id = "spawn-sector-17", Name = "PMC spawn sector 17", Kind = "Spawn", SearchSeconds = 20f, X = -122.74f, Y = 8.16f, Z = -333.35f },
            new() { Id = "spawn-sector-18", Name = "PMC spawn sector 18", Kind = "Spawn", SearchSeconds = 20f, X = -263.359f, Y = 0.04f, Z = -392.009979f },
#if SPT5
            new() { Id = "spawn-sector-20", Name = "PMC spawn sector 20", Kind = "Spawn", SearchSeconds = 20f, X = -170.58f, Y = 0.06f, Z = -416.83f },
#else
            new() { Id = "spawn-sector-19", Name = "PMC spawn sector 19", Kind = "Spawn", SearchSeconds = 20f, X = -169.698f, Y = -3.981f, Z = -295.891f },
#endif
        },
        ["Labyrinth"] = new()
        {
            new() { Id = "spawn-sector-1", Name = "PMC spawn sector 1", Kind = "Spawn", SearchSeconds = 20f, X = 23.366436f, Y = 0.0740000457f, Z = 51.8831444f },
            new() { Id = "spawn-sector-2", Name = "PMC spawn sector 2", Kind = "Spawn", SearchSeconds = 20f, X = 5.97543669f, Y = 0.567000031f, Z = -33.4708557f },
            new() { Id = "spawn-sector-3", Name = "PMC spawn sector 3", Kind = "Spawn", SearchSeconds = 20f, X = -50.2755623f, Y = 0.594000041f, Z = -15.8988571f },
            new() { Id = "spawn-sector-4", Name = "PMC spawn sector 4", Kind = "Spawn", SearchSeconds = 20f, X = 42.8534355f, Y = -0.133999944f, Z = 31.4581432f },
            new() { Id = "spawn-sector-5", Name = "PMC spawn sector 5", Kind = "Spawn", SearchSeconds = 20f, X = -37.4425621f, Y = 0.5400001f, Z = 73.79514f },
            new() { Id = "bossKillaAgro-sector-1", Name = "PMC spawn sector 1", Kind = "Boss", Boss = "bossKillaAgro", Radius = 30f, SearchSeconds = 30f, X = 7.54f, Y = 0.11f, Z = 36.93f },
            new() { Id = "bossKillaAgro-sector-2", Name = "PMC spawn sector 2", Kind = "Boss", Boss = "bossKillaAgro", Radius = 30f, SearchSeconds = 30f, X = -23.83f, Y = 0.11f, Z = 20.08f },
            new() { Id = "bossKillaAgro-sector-3", Name = "PMC spawn sector 3", Kind = "Boss", Boss = "bossKillaAgro", Radius = 30f, SearchSeconds = 30f, X = 19f, Y = 0.11f, Z = 10.91f },
            new() { Id = "bossKillaAgro-sector-4", Name = "PMC spawn sector 4", Kind = "Boss", Boss = "bossKillaAgro", Radius = 30f, SearchSeconds = 30f, X = 5.92f, Y = 0.14f, Z = 20.22f },
            new() { Id = "bossKillaAgro-sector-5", Name = "PMC spawn sector 5", Kind = "Boss", Boss = "bossKillaAgro", Radius = 30f, SearchSeconds = 30f, X = -10.91f, Y = 0.082f, Z = 6.08f },
            new() { Id = "bossKillaAgro-sector-6", Name = "PMC spawn sector 6", Kind = "Boss", Boss = "bossKillaAgro", Radius = 30f, SearchSeconds = 30f, X = -11.18f, Y = 0.095f, Z = 35.7f },
            new() { Id = "bossTagillaAgro-sector-1", Name = "PMC spawn sector 1", Kind = "Boss", Boss = "bossTagillaAgro", Radius = 30f, SearchSeconds = 30f, X = 7.54f, Y = 0.11f, Z = 36.93f },
            new() { Id = "bossTagillaAgro-sector-2", Name = "PMC spawn sector 2", Kind = "Boss", Boss = "bossTagillaAgro", Radius = 30f, SearchSeconds = 30f, X = -23.83f, Y = 0.11f, Z = 20.08f },
            new() { Id = "bossTagillaAgro-sector-3", Name = "PMC spawn sector 3", Kind = "Boss", Boss = "bossTagillaAgro", Radius = 30f, SearchSeconds = 30f, X = 19f, Y = 0.11f, Z = 10.91f },
            new() { Id = "bossTagillaAgro-sector-4", Name = "PMC spawn sector 4", Kind = "Boss", Boss = "bossTagillaAgro", Radius = 30f, SearchSeconds = 30f, X = 5.92f, Y = 0.14f, Z = 20.22f },
            new() { Id = "bossTagillaAgro-sector-5", Name = "PMC spawn sector 5", Kind = "Boss", Boss = "bossTagillaAgro", Radius = 30f, SearchSeconds = 30f, X = -10.91f, Y = 0.082f, Z = 6.08f },
            new() { Id = "bossTagillaAgro-sector-6", Name = "PMC spawn sector 6", Kind = "Boss", Boss = "bossTagillaAgro", Radius = 30f, SearchSeconds = 30f, X = -11.18f, Y = 0.095f, Z = 35.7f },
        },
    };
}
