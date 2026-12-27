namespace DreadDelusionCompanion.Domain;

/// <summary>
/// Structural comparison for inventory snapshots, so the runtime only sends
/// <c>inventory_state</c> when availability, reason or item content actually changes. The
/// published <see cref="InventorySnapshot.Version"/> is ignored.
/// </summary>
public static class InventorySnapshotComparer
{
    public static bool StructuralEquals(InventorySnapshot? left, InventorySnapshot? right)
    {
        if (ReferenceEquals(left, right)) return true;
        if (left is null || right is null) return false;
        if (left.Available != right.Available) return false;
        if (!string.Equals(left.Reason, right.Reason, StringComparison.Ordinal)) return false;
        return ItemsEqual(left.Items, right.Items);
    }

    private static bool ItemsEqual(IReadOnlyList<InventoryItem>? left, IReadOnlyList<InventoryItem>? right)
    {
        int leftCount = left?.Count ?? 0;
        int rightCount = right?.Count ?? 0;
        if (leftCount != rightCount) return false;
        for (int i = 0; i < leftCount; i++)
        {
            var a = left![i];
            var b = right![i];
            if (a == null || b == null) { if (!ReferenceEquals(a, b)) return false; continue; }
            if (!string.Equals(a.InstanceId, b.InstanceId, StringComparison.Ordinal)) return false;
            if (!string.Equals(a.ItemId, b.ItemId, StringComparison.Ordinal)) return false;
            if (!string.Equals(a.Name, b.Name, StringComparison.Ordinal)) return false;
            if (!string.Equals(a.Description, b.Description, StringComparison.Ordinal)) return false;
            if (!string.Equals(a.Rarity, b.Rarity, StringComparison.Ordinal)) return false;
            if (a.Amount != b.Amount) return false;
            if (a.Stackable != b.Stackable) return false;
            if (!string.Equals(a.Icon, b.Icon, StringComparison.Ordinal)) return false;
        }
        return true;
    }
}
