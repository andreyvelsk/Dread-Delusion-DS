namespace DreadDelusionCompanion.Domain;

public static class ResourceSnapshotComparer
{
    /// <summary>
    /// Whether the page-relevant state changed: play flag, quick slots and spell slots. The page
    /// ignores health/magic/stamina (see docs/protocol.md and page/protocol.js), so a resource-only
    /// change must not trigger a <c>dd_state</c> publication; the runtime keeps the fresh resource
    /// values and they travel with the next real change.
    /// </summary>
    public static bool StructuralEquals(ResourceSnapshot? left, ResourceSnapshot? right)
    {
        if (ReferenceEquals(left, right)) return true;
        if (left is null || right is null || left.Play != right.Play) return false;
        return QuickSlotsEqual(left.QuickSlots, right.QuickSlots)
            && SpellSlotsEqual(left.SpellSlots, right.SpellSlots);
    }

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
