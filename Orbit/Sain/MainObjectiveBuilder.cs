using System.Collections.Generic;
using System.Text;
using Orbit.Entities;
using Orbit.Helpers;
using Orbit.Navigation;
using Orbit.Systems;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Orbit.Sain;

/// <summary>
/// Rolls a squad's <see cref="Squad.MainObjectives"/> list at creation time. Quest weights use active quest IDs, without reading
/// <c>MainPlayer.Position</c>. Anchors come from static map data (positive-Force
/// zones for <see cref="MainObjectiveType.Kills"/>; top-quartile loot cells for <see
/// cref="MainObjectiveType.LootValue"/>;
/// <c>TriggerWithId</c> POI positions for
/// <see cref="MainObjectiveType.Quest"/>).
///
/// Only PMCs and PlayerScavs receive main objectives. Bot scavs, bosses, raiders, goons, cultists,
/// bloodhounds skip the system entirely.
/// </summary>
public static class MainObjectiveBuilder
{
    public static void Generate(Squad squad, WaypointSystem waypointSystem, ISet<int> reachableQuests = null)
    {
        foreach (var _ in GenerateSteps(squad, waypointSystem, reachableQuests)) { }
    }

    internal static IEnumerable<bool> GenerateSteps(Squad squad, WaypointSystem waypointSystem, ISet<int> reachableQuests)
    {
        if (squad?.Leader?.Bot?.Profile?.Info?.Settings == null) yield break;
        if (!ServerConfig.MainObjectives.Enabled)
        {
            Log.Debug($"{squad} skipping main objectives — master toggle OFF");
            yield break;
        }
        var role = squad.Leader.Bot.Profile.Info.Settings.Role;

        var isPmc = role.IsPMC();
        var isPlayerScav = squad.Leader.Bot.Profile.WillBeAPlayerScav();

        if (!isPmc && !isPlayerScav)
        {
            Log.Info($"{squad} skipping main objectives — role {role} is not PMC or PlayerScav");
            yield break;
        }
        if (isPmc && !ServerConfig.MainObjectives.EnabledForPmc)
        {
            Log.Debug($"{squad} skipping main objectives — PMC opt-out toggle");
            yield break;
        }
        if (isPlayerScav && !ServerConfig.PlayerScav.Enabled)
        {
            Log.Debug($"{squad} skipping main objectives — PlayerScav opt-out toggle");
            yield break;
        }

        // Per-squad count source. PMC with SAIN personality → already rolled into
        // squad.Personality.MainCount. Otherwise (PlayerScav or PMC with master toggle OFF) → use the global
        // F12 range.
        int count;
        if (squad.Personality != null)
        {
            count = Mathf.Max(1, squad.Personality.MainCount);
        }
        else
        {
            var rawMin = isPmc ? PersonalityFallback.PmcMainCountMin : ServerConfig.PlayerScav.MainCountMin;
            var rawMax = isPmc ? PersonalityFallback.PmcMainCountMax : ServerConfig.PlayerScav.MainCountMax;
            var minCount = Mathf.Max(1, rawMin);
            var maxCount = Mathf.Max(minCount, rawMax);
            count = Random.Range(minCount, maxCount + 1);
        }
        var draft = new List<MainObjective>(count);

        // Lazy pools — only compute the ones we need.
        List<Vector2Int> topLootCells = null;
        List<WaypointSystem.ZoneAnchor> killZoneAnchors = null;
        QuestMainPool questPool = null;
        int questCount = 0;

        // Resolve mix weights — PMC with SAIN personality uses archetype-specific weights, PlayerScav and
        // personality-OFF PMCs fall back to the global F12 weights. Auto-normalised.
        float wQuest, wKills, wLootValue;
        if (squad.Personality != null)
        {
            wQuest = Mathf.Max(0f, squad.Personality.MainMixQuestWeight);
            wKills = Mathf.Max(0f, squad.Personality.MainMixKillsWeight);
            wLootValue = Mathf.Max(0f, squad.Personality.MainMixLootValueWeight);
        }
        else if (isPmc)
        {
            wQuest = Mathf.Max(0f, PersonalityFallback.PmcMixQuest);
            wKills = Mathf.Max(0f, PersonalityFallback.PmcMixKills);
            wLootValue = Mathf.Max(0f, PersonalityFallback.PmcMixLootValue);
        }
        else
        {
            wQuest = Mathf.Max(0f, ServerConfig.PlayerScav.MainMixQuest);
            wKills = Mathf.Max(0f, ServerConfig.PlayerScav.MainMixKills);
            wLootValue = Mathf.Max(0f, ServerConfig.PlayerScav.MainMixLootValue);
        }
        wQuest *= ServerConfig.MainObjectives.QuestWeightScale;
        wKills *= ServerConfig.MainObjectives.KillsWeightScale;
        wLootValue *= ServerConfig.MainObjectives.LootWeightScale;
        var wSum = wQuest + wKills + wLootValue;
        if (wSum < 0.0001f) { wLootValue = 1f; wSum = 1f; } // degenerate: default LootValue
        var thQuest = wQuest / wSum;
        var thKills = thQuest + wKills / wSum;

        // Per-squad cell-use tracking. Without this, two RollKills or RollLootValue calls can land on the
        // same anchor cell because the underlying pools (positive-Force zones, top-loot cells) are small. A
        // duplicate is redundant (the squad would do the same thing twice) and inflates the count toward the
        // timeout fallback. Each roll retries up to MaxRolls times against this set; if every retry collides
        // we accept the duplicate as a last resort rather than dropping the main entirely.
        var usedCells = new HashSet<(Vector2Int Cell, string Floor, string Operation)>();
        const int MaxRetriesOnDuplicate = 6;

        var ambush = ServerConfig.Ambush;
        var style = AmbushDirector.Style(squad);
        var extractChance = ambush.Allows(squad.Leader.BotCategory) && ambush.Extracts.Enabled ? style.ExtractMainChance : 0f;
        var rush = isPmc && !isPlayerScav ? waypointSystem.RollRushMain(squad) : null;
        if (rush != null) draft.Add(rush);
        for (var i = rush == null ? 0 : 1; i < count; i++)
        {
            var roll = Random.value;
            MainObjectiveType type;
            // Extract camp reserves its configured percentage; the existing mix divides the remainder.
            if (roll < extractChance) type = MainObjectiveType.ExtractCamp;
            else if ((roll = (roll - extractChance) / Mathf.Max(.0001f, 1f - extractChance)) < thQuest) type = MainObjectiveType.Quest;
            else if (roll < thKills) type = MainObjectiveType.Kills;
            else type = MainObjectiveType.LootValue;

            var operationRoll = type == MainObjectiveType.LootValue
                && ServerConfig.MultiStep.Allows(squad.Leader.BotCategory)
                && Random.value < WaypointSystem.OperationStyle(squad).LootMainChance;
            MainObjective main = null;
            for (var attempt = 0; attempt < MaxRetriesOnDuplicate && main == null; attempt++)
            {
                MainObjective candidate = null;
                switch (type)
                {
                    case MainObjectiveType.LootValue:
                        if (operationRoll)
                            candidate = waypointSystem.RollOperationMain(squad);
                        break;
                    case MainObjectiveType.ExtractCamp:
                        candidate = waypointSystem.RollExtractCampMain(squad, style);
                        break;
                    case MainObjectiveType.Quest:
                        if (questPool == null)
                        {
                            var points = BuildQuestPool(waypointSystem);
                            questCount = points.Count;
                            questPool = waypointSystem.BuildQuestDraw(squad, points, reachableQuests);
                        }
                        foreach (var step in RollQuest(questPool, waypointSystem, squad, draft, usedCells))
                        {
                            candidate = step;
                            yield return candidate != null;
                        }
                        break;
                    case MainObjectiveType.Kills:
                        if (killZoneAnchors == null)
                        {
                            killZoneAnchors = new List<WaypointSystem.ZoneAnchor>();
                            foreach (var step in waypointSystem.ProbeZoneAnchors(squad, killZoneAnchors))
                                yield return step;
                        }
                        candidate = RollKills(killZoneAnchors, waypointSystem, squad);
                        break;
                }

                // LootValue path. Used both for explicit LootValue rolls and as a fallback when Quest/Kills
                // couldn't find an anchor (questPool exhausted for this squad, or map has no PvP zones).
                // Loops here too so a duplicate LootValue cell gets retried against `usedCells`.
                if (candidate == null)
                {
                    topLootCells ??= waypointSystem.GetTopLootCells();
                    candidate = RollLootValue(topLootCells, waypointSystem, squad);
                }
                if (candidate == null) break; // pool empty, give up on this slot

                if (!usedCells.Contains(Anchor(candidate)))
                    main = candidate;
                // else: collision with an existing cell within THIS squad — retry the same type. Cross-squad
                // collisions are intentional (multiple squads can target the same Quest / Kills / LootValue
                // cell, which is exactly how friction points emerge in PvP).
            }

            if (main != null)
            {
                if (main.Type == MainObjectiveType.LootValue)
                {
                    var chance = ServerConfig.MainObjectives.FullLootSweepChance;
                    main.FullLootSweep = chance >= 1f || chance > 0f && Random.value < chance;
                }
                draft.Add(main);
                // One final camp can last until departure; additional camps could never be pursued.
                if (main.Type == MainObjectiveType.ExtractCamp) extractChance = 0f;
                usedCells.Add(Anchor(main));
            }
        }

        Log.Info($"MAIN GENERATION: {squad} quests={questCount} positions={questPool?.Probes ?? 0} reachable={questPool?.Reachable ?? 0}");
        squad.MainObjectives = draft;
        if (squad.MainObjectives.Count == 0)
        {
            squad.MainObjectives = null;
            Log.Warning($"{squad} generated zero main objectives (no eligible anchors); will behave like baseline dispatch");
            yield break;
        }

        for (var i = 0; i < squad.MainObjectives.Count - 1; i++)
            if (squad.MainObjectives[i].Type == MainObjectiveType.ExtractCamp)
            {
                var camp = squad.MainObjectives[i];
                squad.MainObjectives.RemoveAt(i);
                squad.MainObjectives.Add(camp);
                break;
            }

        var summary = new StringBuilder();
        for (var i = 0; i < squad.MainObjectives.Count; i++)
        {
            if (i > 0) summary.Append(", ");
            var m = squad.MainObjectives[i];
            if (m.Type == MainObjectiveType.Quest)
                summary.Append($"Quest:{m.QuestTriggerId}@{m.CellCoords}");
            else if (m.FullLootSweep)
                summary.Append($"LootValue(full search)@{m.CellCoords}");
            else if (m.KillAmbush)
                summary.Append($"Kills(ambush)@{m.CellCoords}");
            else
                summary.Append($"{m.Type}@{m.CellCoords}");
        }
        Log.Info($"{squad} role={role} mains[{squad.MainObjectives.Count}]: {summary}");
    }

    private static MainObjective RollKills(List<WaypointSystem.ZoneAnchor> anchors, WaypointSystem waypointSystem, Squad squad)
    {
        if (anchors.Count == 0) return null;
        var anchor = anchors[Random.Range(0, anchors.Count)];
        var pos = anchor.Position;
        // Per-archetype roam-duration range if the squad has a SAIN personality; falls back to the global F12
        // range for PlayerScavs and personality-OFF PMCs.
        var roamRange = squad.Personality != null
            ? squad.Personality.KillsRoamDuration
            : PersonalityFallback.KillsRoamDuration;
        return new MainObjective
        {
            Type = MainObjectiveType.Kills,
            ZoneFloorId = anchor.FloorId,
            Position = pos,
            CellCoords = waypointSystem.WorldToCell(pos),
            KillsRoamTargetDuration = Random.Range(roamRange.x, roamRange.y),
            KillZoneRadius = anchor.Radius,
            KillZoneCenter = anchor.Center,
            KillAmbush = ServerConfig.Ambush.Allows(squad.Leader.BotCategory) && ServerConfig.Ambush.Hotspots.Enabled
                && Random.value < AmbushDirector.Style(squad).KillAmbushChance,
        };
    }

    private static MainObjective RollLootValue(List<Vector2Int> topCells, WaypointSystem waypointSystem, Squad squad)
    {
        if (topCells.Count == 0) return null;
        // Per-archetype slice of the global top-loot pool. PMC with SAIN personality restricts to the first N
        // entries (e.g. top-3 for VeryAggressive, top-10 for Cautious). PlayerScav / OFF uses the full pool.
        var slice = squad.Personality != null
            ? Mathf.Clamp(squad.Personality.TopLootCellsMax, 1, topCells.Count)
            : topCells.Count;
        var cell = topCells[Random.Range(0, slice)];
        return new MainObjective
        {
            Type = MainObjectiveType.LootValue,
            CellCoords = cell,
            Position = waypointSystem.CellToWorld(cell),
            // One-shot rouble-value compute for the raid-review viz tooltip / sidebar label. Static — the
            // cell's loot doesn't get richer over the raid.
            LootValueTotal = waypointSystem.SumCellLootValue(cell),
        };
    }

    private static (Vector2Int, string, string) Anchor(MainObjective main)
        => main.Operation?.Definition.Id is { } operation ? (default, null, operation)
            : (main.CellCoords, main.ZoneFloorId ?? "", null);

    private static IEnumerable<MainObjective> RollQuest(QuestMainPool pool, WaypointSystem waypoints, Squad squad, List<MainObjective> draft,
        HashSet<(Vector2Int Cell, string Floor, string Operation)> usedCells)
    {
        int level = squad.Leader.Bot.Profile.Info.Level;
        foreach (var quest in pool.PickSteps(level, p =>
            !SquadAlreadyHasQuest(draft, p.Name) && (usedCells.Count == 0 || !usedCells.Contains((waypoints.WorldToCell(p.Position), "", null))),
            () => Random.value))
        {
            var point = quest.Point;
            if (point == null) { yield return null; continue; }
            Log.Debug($"QUEST DRAW: {squad} botLevel={level} questLevel={quest.Level} activeStep={quest.Active} target={point.Name} quest={quest.Title}");
            yield return new MainObjective {
                Type = MainObjectiveType.Quest, QuestTriggerId = point.Name, QuestTitle = quest.Title,
                Position = point.Position, CellCoords = waypoints.WorldToCell(point.Position)
            };
        }
    }

    private static bool SquadAlreadyHasQuest(List<MainObjective> draft, string triggerId)
    {
        for (var i = 0; i < draft.Count; i++)
        {
            var m = draft[i];
            if (m.Type == MainObjectiveType.Quest && m.QuestTriggerId == triggerId) return true;
        }
        return false;
    }

    internal static bool NeedsQuestReachability(Squad squad)
    {
        if (squad?.Leader?.Bot?.Profile?.Info?.Settings == null || !ServerConfig.MainObjectives.Enabled
            || ServerConfig.MainObjectives.QuestWeightScale <= 0 || squad.SpawnPosition == Vector3.zero) return false;
        var pmc = squad.Leader.Bot.Profile.Info.Settings.Role.IsPMC();
        var scav = squad.Leader.Bot.Profile.WillBeAPlayerScav();
        if (!pmc && !scav || pmc && !ServerConfig.MainObjectives.EnabledForPmc
            || scav && !ServerConfig.PlayerScav.Enabled) return false;
        return (squad.Personality?.MainMixQuestWeight
            ?? (pmc ? PersonalityFallback.PmcMixQuest : ServerConfig.PlayerScav.MainMixQuest)) > 0;
    }

    internal static List<Waypoint> BuildQuestPool(WaypointSystem waypointSystem)
    {
        var pool = new List<Waypoint>();
        var cells = waypointSystem.Cells;
        var size = waypointSystem.GridSize;
        for (var x = 0; x < size.x; x++)
        {
            for (var y = 0; y < size.y; y++)
            {
                ref var cell = ref cells[x, y];
                if (!cell.HasWaypoints) continue;
                for (var k = 0; k < cell.Waypoints.Count; k++)
                {
                    var loc = cell.Waypoints[k];
                    if (loc.Category == WaypointCategory.Quest) pool.Add(loc);
                }
            }
        }
        return pool;
    }
}
