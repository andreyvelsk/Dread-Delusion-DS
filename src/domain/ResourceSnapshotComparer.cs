namespace DreadDelusionCompanion.Domain;

public static class ResourceSnapshotComparer
{
    public static bool StructuralEquals(ResourceSnapshot? left, ResourceSnapshot? right)
    {
        if (ReferenceEquals(left, right)) return true;
        if (left is null || right is null || left.Play != right.Play) return false;
        return ValueEquals(left.Health, right.Health)
            && ValueEquals(left.Magic, right.Magic)
            && ValueEquals(left.Stamina, right.Stamina)
            && QuickSlotsEqual(left.QuickSlots, right.QuickSlots)
            && SpellSlotsEqual(left.SpellSlots, right.SpellSlots);
    }

    private static bool ValueEquals(ResourceValue? left, ResourceValue? right) => left.Equals(right);

    public static bool QuickSlotsEqual(QuickSlotSnapshot left, QuickSlotSnapshot right)
    {
        if (left.Available != right.Available || left.ActiveIndex != right.ActiveIndex || left.Reason != right.Reason)
            return false;
        if (left.Slots.Count != right.Slots.Count) return false;
        for (int i = 0; i < left.Slots.Count; i++)
            if (left.Slots[i] != right.Slots[i]) return false;
        return true;
    }

    public static bool SpellSlotsEqual(SpellSlotSnapshot? left, SpellSlotSnapshot? right)
    {
        if (ReferenceEquals(left, right)) return true;
        if (left is null || right is null) return false;
        if (left.Available != right.Available || left.ActiveIndex != right.ActiveIndex
            || left.AvailableCount != right.AvailableCount || left.Reason != right.Reason)
            return false;
        if (left.Slots.Count != right.Slots.Count) return false;
        for (int i = 0; i < left.Slots.Count; i++)
            if (left.Slots[i] != right.Slots[i]) return false;
        return true;
    }
}
