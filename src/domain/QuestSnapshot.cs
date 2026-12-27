namespace DreadDelusionCompanion.Domain;

/// <summary>
/// One active quest: its stable id, title, raw stage description (may contain TMP markup) and the
/// PNG data URL of its quest icon (empty when the icon sprite is unavailable).
/// </summary>
public sealed record QuestItem(string Id, string Title, string Description, string Icon);

/// <summary>
/// Active quest log snapshot: the incomplete quests in the game's journal order. When the quest
/// data cannot be read (<see cref="Available"/> is false) the quest list is empty and
/// <see cref="Reason"/> explains why.
/// </summary>
public sealed record QuestSnapshot(bool Available, IReadOnlyList<QuestItem> Quests, string? Reason = null)
{
    public static QuestSnapshot Unavailable(string? reason = null) => new(false, Array.Empty<QuestItem>(), reason);
}
