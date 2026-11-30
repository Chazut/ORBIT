using System.Text.Json;
using Path = System.IO.Path;
using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;

namespace Orbit.Server;

// The live quest table includes trader mods. Use SPT's shipped IDs so edits to an
// existing quest, including its trader or localized name, do not change its origin.
[Injectable(InjectionType.Singleton)]
public sealed class VanillaQuestCatalogue
{
    private readonly HashSet<string> _quests = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _repeatableTemplates = new(StringComparer.OrdinalIgnoreCase);

    public VanillaQuestCatalogue(ISptLogger<VanillaQuestCatalogue> logger)
        : this("SPT_Data", message => logger.Warning(message)) { }

    internal VanillaQuestCatalogue(string dataDirectory, Action<string> warn)
    {
        foreach (var file in new[] { "quests.json", "archivedQuests.json" })
            Read(Path.Combine(dataDirectory, "database", "templates", file), root =>
            {
                foreach (var quest in root.EnumerateObject()) _quests.Add(quest.Name);
            });

        // SPT assigns a fresh quest ID to every daily/weekly, but keeps its template ID.
        Read(Path.Combine(dataDirectory, "configs", "quest.json"), root =>
        {
            foreach (var side in root.GetProperty("repeatableQuestTemplateIds").EnumerateObject())
                foreach (var type in side.Value.EnumerateObject())
                    if (type.Value.GetString() is { Length: > 0 } id) _repeatableTemplates.Add(id);
        });

        void Read(string path, Action<JsonElement> collect)
        {
            try
            {
                using var stream = File.OpenRead(path);
                using var document = JsonDocument.Parse(stream, new JsonDocumentOptions
                    { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
                collect(document.RootElement);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException
                                      or InvalidOperationException or KeyNotFoundException)
            {
                warn($"[ORBIT] Could not identify base quests from {path}: {e.Message}. Unknown quests require Include modded quests.");
            }
        }
    }

    internal bool Contains(Quest quest) => _quests.Contains(quest.Id.ToString())
        || quest is RepeatableQuest && quest.TemplateId != null && _repeatableTemplates.Contains(quest.TemplateId);
}
