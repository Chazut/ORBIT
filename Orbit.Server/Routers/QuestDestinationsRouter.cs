using System.Text.Json;
using Orbit.Quests;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Helpers.Profile;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Spt.Tables;
using SPTarkov.Server.Core.Services.Locales;
using SPTarkov.Server.Core.Utils;

namespace Orbit.Server.Routers;

[Injectable]
public sealed class QuestDestinationsRouter(JsonUtil json, TemplateTable templates, LocaleService locales, ProfileHelper profiles,
    VanillaQuestCatalogue vanilla, LocationTable locations) : StaticRouter(json, [
    new RouteAction<EmptyRequestData>("/orbit/quest-destinations", (_, _, session, _, _) =>
    {
        IEnumerable<Quest> quests = templates.Quests.Values;
        if (profiles.IsPlayer(session))
        {
            var personal = profiles.GetPmcProfile(session)?.RepeatableQuests;
            if (personal != null)
                quests = quests.Concat(personal.SelectMany(group => group.ActiveQuests ?? [])).DistinctBy(q => q.Id);
        }
        var maps = locations.GetDictionary().Values
            .Where(location => location?.Base != null)
            .Select(location => (location.Base.IdField.ToString(), location.Base.Id));
        return new ValueTask<string>(JsonSerializer.Serialize(QuestDestinations.Build(quests,
            templates.Items.Values.Where(i => i.Properties?.QuestItem == true).Select(i => i.Id.ToString()),
            locales.GetLocaleDb(), vanilla.Contains, maps)));
    })
])
{
}
