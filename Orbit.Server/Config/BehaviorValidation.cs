using Orbit.Settings;
using Orbit.Server.Zones;

namespace Orbit.Server.Config;

public static class BehaviorValidation
{
    public static MapBehaviorOverride Global(OrbitServerConfig c) => new()
    {
        SleepDistance = c.GhostMode.SleepDistance, WakeDistance = c.GhostMode.WakeDistance,
        HostileWakeDistance = c.GhostMode.HostileWakeDistance, ScopedWakeMaxDistance = c.GhostMode.ScopedWakeMaxDistance,
        GuardDurationMin = c.PoiGuard.GuardDurationMin, GuardDurationMax = c.PoiGuard.GuardDurationMax,
        SyntheticGuardDurationMin = c.PoiGuard.SyntheticGuardDurationMin, SyntheticGuardDurationMax = c.PoiGuard.SyntheticGuardDurationMax,
        QuestWeightScale = c.MainObjectives.QuestWeightScale, KillsWeightScale = c.MainObjectives.KillsWeightScale,
        LootWeightScale = c.MainObjectives.LootWeightScale,
    };

    public static void Validate(OrbitServerConfig c)
    {
        if (c.Ambush == null) throw new InvalidDataException("Ambush settings must be an object.");
        c.Ambush.Validate();
        MapBehaviorOverride.Range(c.GhostMode.MaxAwakeBots, 0, 100, "Maximum awake bots");
        if (c.MultiStep == null) throw new InvalidDataException("Multi-step settings must be an object.");
        c.MultiStep.Validate();
        if (c.Rush == null) throw new InvalidDataException("Rush settings must be an object.");
        c.Rush.Validate();
        foreach (var style in new[] { c.Personalities?.Timmy, c.Personalities?.Cautious, c.Personalities?.Average,
                     c.Personalities?.Aggressive, c.Personalities?.VeryAggressive })
        {
            (style?.Travel ?? throw new InvalidDataException("Travel styles must be objects.")).Validate();
            (style.SquadLootWait ?? throw new InvalidDataException("Squad loot waiting settings must be objects.")).Validate();
        }
        if (c.Movement?.SprintByType == null || c.MapOverrides == null)
            throw new InvalidDataException("Movement and map overrides must be objects.");
        foreach (var pair in c.Movement.SprintByType)
        {
            if (pair.Key == "PMC" || !Orbit.Zones.ZoneBotTypes.Keys.Contains(pair.Key))
                throw new InvalidDataException($"Unknown sprint category: {pair.Key}");
            MapBehaviorOverride.Range(pair.Value, 0, 1, $"{pair.Key} sprint propensity");
        }
        MapBehaviorOverride.Range(c.MainObjectives.QuestWeightScale, 0, 5, "Quest weight scale");
        MapBehaviorOverride.Range(c.MainObjectives.ActivePlayerQuestMultiplier, 1, 10, "Active player quest multiplier");
        MapBehaviorOverride.Range(c.MainObjectives.KillsWeightScale, 0, 5, "Kills weight scale");
        MapBehaviorOverride.Range(c.MainObjectives.LootWeightScale, 0, 5, "Loot weight scale");
        MapBehaviorOverride.Range(c.MainObjectives.FullLootSweepChance, 0, 1, "Full area search chance");
        foreach (var pair in c.MapOverrides)
        {
            if (!ZoneStoreService.MapIds.Contains(pair.Key) || pair.Value == null)
                throw new InvalidDataException($"Unknown or empty map override: {pair.Key}");
            pair.Value.Validate();
#if SPT5
            // Validate the combined values too: a map can override only one side of a pair.
            MapBehaviorOverride.Resolve(c.MapOverrides, pair.Key, Global(c)).Validate();
#else
            // Validate inherited pairs too, including changes to a base map used by a variant.
            MapBehaviorOverride.Resolve(c.MapOverrides, ZoneStoreService.BaseMapId(pair.Key), pair.Key, Global(c)).Validate();
#endif
        }
    }
}
