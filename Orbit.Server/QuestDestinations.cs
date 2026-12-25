using Orbit.Quests;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Enums;
using SPTarkov.Server.Core.Utils.Json;

namespace Orbit.Server;

internal static class QuestDestinations
{
    internal static List<QuestDestination> Build(IEnumerable<Quest> quests, IEnumerable<string> specialItems,
        IReadOnlyDictionary<string, string> locales, Func<Quest, bool> isVanilla)
    {
        var byId = quests.ToDictionary(q => q.Id.ToString(), StringComparer.OrdinalIgnoreCase);
        var items = specialItems.ToHashSet(StringComparer.OrdinalIgnoreCase);
        // Propagate minimum levels through required quest chains. Starting at the explicit floor
        // also bounds circular references from addons without depending on their load order.
        var levels = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var dependencies = new List<(string Id, string[] Alternatives)>();
        foreach (var (id, quest) in byId)
        {
            // A quest without a level gate is available from level one. Prerequisites
            // can still raise this floor, including chains added by trader mods.
            var floor = 1;
            foreach (var start in quest.Conditions?.AvailableForStart ?? [])
            {
                if (start.ConditionType == "Level" && start.Value is > 0 and <= int.MaxValue - 1)
                {
                    var value = start.Value.Value;
                    var minimum = start.CompareMethod switch {
                        ">" => (int)Math.Floor(value) + 1,
                        ">=" or "=" or "==" => (int)Math.Ceiling(value),
                        _ => 0
                    };
                    floor = Math.Max(floor, minimum);
                }
                if (start.ConditionType == "Quest" && start.Status is { Count: > 0 } statuses
                    && statuses.All(s => s is QuestStatusEnum.Started or QuestStatusEnum.AvailableForFinish or QuestStatusEnum.Success))
                {
                    var prior = Values(start.Target).ToArray();
                    if (prior.Length > 0) dependencies.Add((id, prior));
                }
            }
            levels[id] = floor;
        }
        bool changed;
        do
        {
            changed = false;
            foreach (var (id, prior) in dependencies)
            {
                int floor = prior.Min(p => levels.GetValueOrDefault(p));
                if (floor <= levels[id]) continue;
                levels[id] = floor;
                changed = true;
            }
        } while (changed);

        var result = new List<QuestDestination>();
        foreach (var (id, quest) in byId)
        {
            var vanilla = isVanilla(quest);
            foreach (var condition in quest.Conditions?.AvailableForFinish ?? [])
            {
                var targets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var maps = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                if (!string.IsNullOrWhiteSpace(condition.ZoneId)) targets.Add(condition.ZoneId);
                if (condition.ConditionType is "VisitPlace" or "LaunchFlare")
                    targets.UnionWith(Values(condition.Target));
                if (condition.ConditionType == "FindItem")
                    foreach (var item in Values(condition.Target).Where(items.Contains))
                        targets.Add(QuestDestination.ItemKey(item));
                foreach (var sub in condition.Counter?.Conditions ?? [])
                {
                    if (sub.ConditionType == "Location") maps.UnionWith(Values(sub.Target));
                    if (sub.ConditionType is "VisitPlace" or "LaunchFlare") targets.UnionWith(Values(sub.Target));
                    if (sub.ConditionType == "InZone" && sub.Zones != null) targets.UnionWith(sub.Zones);
                }
                targets.RemoveWhere(string.IsNullOrWhiteSpace);
                if (targets.Count == 0) continue;
                result.Add(new QuestDestination {
                    QuestId = id, IsVanilla = vanilla, ConditionId = condition.Id.ToString(), Level = levels[id],
#if SPT5
                    // SPT 5.0: Quest.QuestName is gone; a quest without a global locale entry carries its own (Localization["en"]).
                    Title = locales.GetValueOrDefault(quest.Name ?? "") ?? quest.Localization?.GetValueOrDefault("en")?.GetValueOrDefault($"{id} name") ?? id,
#else
                    Title = locales.GetValueOrDefault(quest.Name ?? "") ?? quest.QuestName ?? id,
#endif
                    Targets = targets.ToArray(), Maps = maps.ToArray()
                });
            }
        }
        return result;
    }

    private static IEnumerable<string> Values(ListOrT<string>? target) =>
        target?.List?.Where(s => !string.IsNullOrWhiteSpace(s))
        ?? (string.IsNullOrWhiteSpace(target?.Item) ? [] : [target.Item]);
}
