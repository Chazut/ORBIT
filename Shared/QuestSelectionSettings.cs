namespace Orbit.Quests;

public class QuestSelectionSettings
{
    public bool IncludeModdedQuests { get; set; } = true;
    public bool BoostActivePlayerQuests { get; set; } = true;
    public float ActivePlayerQuestMultiplier { get; set; } = 4f;
}
