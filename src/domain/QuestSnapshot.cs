namespace DreadDelusionCompanion.Domain;

/// <summary>
/// One active quest: its stable id, title, raw stage description (may contain TMP markup) and the
/// PNG data URL of its quest icon (empty when the icon sprite is unavailable).
/// </summary>
public sealed record QuestItem(string Id, string Title, string Description, string Icon);

/// <summary>
/// Quest journal snapshot: the incomplete (active) quests and the completed quests, each list in
/// the game's journal order. When the quest data cannot be read (<see cref="Available"/> is false)
/// both lists are empty and <see cref="Reason"/> explains why.
/// </summary>
public sealed record QuestSnapshot(
    bool Available,
    IReadOnlyList<QuestItem> Quests,
    string? Reason = null,
    IReadOnlyList<QuestItem>? Completed = null)
{
    public static QuestSnapshot Unavailable(string? reason = null) =>
        new(false, Array.Empty<QuestItem>(), reason, Array.Empty<QuestItem>());
}
