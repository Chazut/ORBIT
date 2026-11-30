namespace Orbit.Quests;

// A finish condition can have several destinations, possibly restricted to specific maps.
public sealed class QuestDestination
{
    public string QuestId { get; set; } = "";
    public bool IsVanilla { get; set; }
    public string Title { get; set; } = "";
    public int Level { get; set; }
    public string ConditionId { get; set; } = "";
    public string[] Targets { get; set; } = System.Array.Empty<string>();
    public string[] Maps { get; set; } = System.Array.Empty<string>();

    public static string ItemKey(string templateId) => "item:" + templateId;
}
