using System;
using System.Collections.Generic;
using Orbit.Navigation;
using Orbit.Quests;

namespace Orbit.Sain;

internal sealed class QuestMainPool(float activeMultiplier)
{
    private sealed class Group(string title, int level)
    {
        internal readonly string Title = title;
        internal readonly int Level = level;
        internal readonly Dictionary<Waypoint, bool> Points = new();
    }

    private readonly Dictionary<string, Group> _groups = new(StringComparer.OrdinalIgnoreCase);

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

    // Draw once per quest, independently of how many colliders or destinations it has.
    // An active quest only gets its bonus on objectives that still need a visit.
    internal Waypoint Pick(int botLevel, Predicate<Waypoint> eligible, Func<float> draw,
        out (string Title, int Level, bool Active) selected)
    {
        selected = default;
        Waypoint pick = null;
        float total = 0f;
        foreach (var group in _groups.Values)
        {
            Waypoint candidate = null;
            bool active = false;
            int count = 0;
            foreach (var pair in group.Points)
            {
                if (active && !pair.Value || !eligible(pair.Key)) continue;
                if (pair.Value && !active) { active = true; count = 0; }
                if (++count == 1 || draw() < 1f / count) candidate = pair.Key;
            }
            if (candidate == null) continue;
            float weight = Weight(botLevel, group.Level, active);
            total += weight;
            if (pick == null || draw() < weight / total)
            {
                pick = candidate;
                selected = (group.Title, group.Level, active);
            }
        }
        return pick;
    }
}
