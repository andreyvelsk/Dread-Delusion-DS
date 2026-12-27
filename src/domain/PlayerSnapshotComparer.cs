namespace DreadDelusionCompanion.Domain;

/// <summary>
/// Structural comparison for player Character stats snapshots, so the runtime only sends
/// <c>player_state</c> when availability, reason, cards or stat rows actually change. The
/// published <see cref="PlayerSnapshot.Version"/> is ignored.
/// </summary>
public static class PlayerSnapshotComparer
{
    public static bool StructuralEquals(PlayerSnapshot? left, PlayerSnapshot? right)
    {
        if (ReferenceEquals(left, right)) return true;
        if (left is null || right is null) return false;
        if (left.Available != right.Available) return false;
        if (!string.Equals(left.Reason, right.Reason, StringComparison.Ordinal)) return false;
        return ItemsEqual(left.Cards, right.Cards) && ItemsEqual(left.Stats, right.Stats);
    }

    private static bool ItemsEqual(IReadOnlyList<PlayerStatItem>? left, IReadOnlyList<PlayerStatItem>? right)
    {
        int leftCount = left?.Count ?? 0;
        int rightCount = right?.Count ?? 0;
        if (leftCount != rightCount) return false;
        for (int i = 0; i < leftCount; i++)
        {
            var a = left![i];
            var b = right![i];
            if (a == null || b == null) { if (!ReferenceEquals(a, b)) return false; continue; }
            if (!string.Equals(a.Id, b.Id, StringComparison.Ordinal)) return false;
            if (!string.Equals(a.Name, b.Name, StringComparison.Ordinal)) return false;
            if (!string.Equals(a.Description, b.Description, StringComparison.Ordinal)) return false;
            if (a.Value != b.Value) return false;
            if (!string.Equals(a.Color, b.Color, StringComparison.Ordinal)) return false;
            if (!string.Equals(a.Icon, b.Icon, StringComparison.Ordinal)) return false;
        }
        return true;
    }
}
