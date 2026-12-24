using System;
using System.Collections.Generic;
using Orbit.Navigation;
using Orbit.Quests;
using UnityEngine;

namespace Orbit.Sain;

internal sealed class QuestMainPool(float activeMultiplier, Predicate<Vector3> hasPath = null)
{
    private sealed class Group(string title, int level)
    {
        internal readonly string Title = title;
        internal readonly int Level = level;
        internal readonly Dictionary<Waypoint, bool> Points = new();
    }

    private readonly Dictionary<string, Group> _groups = new(StringComparer.OrdinalIgnoreCase);

    // Reachability belongs to one generation and one spawn. Triggers sharing
    // coordinates reuse the result, including across different quest rolls.
    private readonly Dictionary<Vector3, bool> _paths = new();
    internal int Probes => _paths.Count;
    internal int Reachable { get; private set; }

    internal void Add(Waypoint point, QuestDestination quest, bool active)
    {
        // Keep an unmatched scene trigger available with neutral weight.
        string key = quest?.QuestId ?? "trigger:" + point.Name;
        if (!_groups.TryGetValue(key, out var group))
            _groups[key] = group = new Group(quest?.Title ?? point.Name, quest?.Level ?? 0);
        group.Points[point] = active || group.Points.TryGetValue(point, out bool previous) && previous;
    }

    internal float Weight(int botLevel, int questLevel, bool active)
    {
        float levelWeight = botLevel > 0 && questLevel > 0
            ? 1f + 3f / (1f + Math.Abs(botLevel - questLevel) / 5f) : 1f;
        return active ? activeMultiplier * levelWeight : levelWeight;
    }

    private Waypoint ChoosePoint(Group group, Predicate<Waypoint> eligible, Func<float> draw, out bool active)
    {
        Waypoint candidate = null;
        active = false;
        int count = 0;
        foreach (var pair in group.Points)
        {
            if (active && !pair.Value || _paths.TryGetValue(pair.Key.Position, out var known) && !known
                || !eligible(pair.Key)) continue;
            if (pair.Value && !active) { active = true; count = 0; }
            if (++count == 1 || draw() < 1f / count) candidate = pair.Key;
        }
        return candidate;
    }

    // One ticket per quest, regardless of its collider count. A failed path
    // yields control before any further probe, including retries in this group.
    internal IEnumerable<(Waypoint Point, string Title, int Level, bool Active)> PickSteps(
        int botLevel, Predicate<Waypoint> eligible, Func<float> draw)
    {
        while (true)
        {
            Group winning = null;
            Waypoint pick = null;
            bool active = false;
            float total = 0f;
            foreach (var group in _groups.Values)
            {
                var candidate = ChoosePoint(group, eligible, draw, out var bonus);
                if (candidate == null) continue;
                float weight = Weight(botLevel, group.Level, bonus);
                total += weight;
                if (pick == null || draw() < weight / total)
                {
                    pick = candidate;
                    winning = group;
                    active = bonus;
                }
            }
            if (pick == null) yield break;

            while (pick != null)
            {
                if (hasPath != null && !_paths.ContainsKey(pick.Position))
                {
                    bool reachable = hasPath(pick.Position);
                    _paths.Add(pick.Position, reachable);
                    if (!reachable)
                    {
                        yield return default;
                        // Retry within the winning quest. Redrawing globally on every
                        // miss would favor quests with more reachable colliders.
                        bool boosted = active;
                        pick = ChoosePoint(winning, eligible, draw, out active);
                        // If all active steps proved unreachable, retain only the
                        // neutral share of the old ticket and redraw the excess.
                        if (boosted && !active && pick != null && draw() >= 1f / activeMultiplier) break;
                        continue;
                    }
                    Reachable++;
                }
                yield return (pick, winning.Title, winning.Level, active);
                yield break;
            }
        }
    }

    internal Waypoint Pick(int botLevel, Predicate<Waypoint> eligible, Func<float> draw,
        out (string Title, int Level, bool Active) selected)
    {
        foreach (var choice in PickSteps(botLevel, eligible, draw))
        {
            if (choice.Point == null) continue;
            selected = (choice.Title, choice.Level, choice.Active);
            return choice.Point;
        }
        selected = default;
        return null;
    }
}
