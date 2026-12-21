namespace DreadDelusionCompanion.Domain;

/// <summary>
/// State of the six spell cards (<c>DelusionEquipment.eqpSpells</c>) and the active quick-slot index
/// (<c>CharacterStats.spellQuickSlot</c>). <see cref="AvailableCount"/> is how many of the six slots
/// the casting skill has unlocked (1..6, slot 0 is always open); <see cref="ActiveIndex"/> points at
/// the slot the game currently has selected (0..5). The page renders the first
/// <see cref="AvailableCount"/> cells as usable and the rest as locked.
/// </summary>
public sealed record SpellSlotSnapshot(
    bool Available,
    IReadOnlyList<QuickSlotItem?> Slots,
    int ActiveIndex,
    int AvailableCount,
    long Version,
    string? Reason)
{
    /// <summary>Number of spell slots the game always exposes (<c>eqpSpells</c> length).</summary>
    public const int SlotCount = 6;

    /// <summary>
    /// Snapshot used when the spell grid cannot be read (no equipment page, no spell stats, read
    /// failure). The version is carried so the page can still order snapshots.
    /// </summary>
    public static SpellSlotSnapshot Unavailable(string reason, long version = 0) =>
        new(false, Array.Empty<QuickSlotItem?>(), 0, 0, version, reason);

    /// <summary>
    /// Builds an available snapshot, validating the game invariants: exactly <see cref="SlotCount"/>
    /// slots, an in-range active index, and an available count between 0 and <see cref="SlotCount"/>.
    /// An invalid state degrades to <see cref="Unavailable"/> instead of throwing.
    /// </summary>
    public static SpellSlotSnapshot Create(
        IReadOnlyList<QuickSlotItem?> slots,
        int activeIndex,
        int availableCount,
        long version) =>
        slots.Count == SlotCount
            && activeIndex is >= 0 and < SlotCount
            && availableCount is >= 0 and <= SlotCount
                ? new(true, slots, activeIndex, availableCount, version, null)
                : Unavailable("invalid spell-slot state", version);
}