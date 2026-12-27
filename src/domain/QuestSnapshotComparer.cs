namespace DreadDelusionCompanion.Domain;

/// <summary>
/// Structural comparison for quest snapshots, so the runtime only sends <c>quest_state</c> when
/// availability, reason or quest content actually changes.
/// </summary>
public static class QuestSnapshotComparer
{
    public static bool StructuralEquals(QuestSnapshot? left, QuestSnapshot? right)
    {
        if (ReferenceEquals(left, right)) return true;
        if (left is null || right is null) return false;
        if (left.Available != right.Available) return false;
        if (!string.Equals(left.Reason, right.Reason, StringComparison.Ordinal)) return false;
        return ItemsEqual(left.Quests, right.Quests) && ItemsEqual(left.Completed, right.Completed);
    }

    private static bool ItemsEqual(IReadOnlyList<QuestItem>? left, IReadOnlyList<QuestItem>? right)
    {
        int leftCount = left?.Count ?? 0;
        int rightCount = right?.Count ?? 0;
        if (leftCount != rightCount) return false;
        for (int i = 0; i < leftCount; i++)
        {
            var a = left![i];
            var b = right![i];
            if (!string.Equals(a.Id, b.Id, StringComparison.Ordinal)) return false;
            if (!string.Equals(a.Title, b.Title, StringComparison.Ordinal)) return false;
            if (!string.Equals(a.Description, b.Description, StringComparison.Ordinal)) return false;
            if (!string.Equals(a.Icon, b.Icon, StringComparison.Ordinal)) return false;
        }
        return true;
    }
}
