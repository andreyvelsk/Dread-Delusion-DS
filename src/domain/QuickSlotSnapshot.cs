namespace DreadDelusionCompanion.Domain;

public sealed record QuickSlotItem(
    string InstanceId,
    string ItemId,
    string Name,
    string Rarity,
    int Amount,
    bool Stackable,
    string? Icon);

public sealed record QuickSlotSnapshot(
    bool Available,
    IReadOnlyList<QuickSlotItem?> Slots,
    int? ActiveIndex,
    long Version,
    string? Reason)
{
    public static QuickSlotSnapshot Unavailable(long version, string reason) =>
        new(false, Array.Empty<QuickSlotItem?>(), null, version, reason);

    public static QuickSlotSnapshot Create(
        IReadOnlyList<QuickSlotItem?> slots,
        int? activeIndex,
        long version) =>
        slots.Count == 6 && (activeIndex is null or >= 0 and < 6)
            ? new(true, slots, activeIndex, version, null)
            : Unavailable(version, "invalid quick-slot state");
}
