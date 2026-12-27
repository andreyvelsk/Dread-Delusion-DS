namespace DreadDelusionCompanion.Domain;

/// <summary>
/// One inventory item: its game instance id and item-definition id (several stacks of the same
/// item share both; uniqueness is given by the position in <see cref="InventorySnapshot.Items"/>),
/// display name, raw description (may contain line breaks and TMP markup), rarity name, stack
/// amount, stackability and the PNG data URL of its icon (null when unavailable).
/// </summary>
public sealed record InventoryItem(
    string InstanceId,
    string ItemId,
    string Name,
    string Description,
    string Rarity,
    int Amount,
    bool Stackable,
    string? Icon);

/// <summary>
/// The inventory's useable items in the same order the game's inventory UI shows them
/// (filtered to <c>ItemCategory.USEABLE</c> and sorted by rarity descending with the game's
/// <c>List.Sort</c>). Version grows whenever the published inventory content changes.
/// </summary>
public sealed record InventorySnapshot(
    bool Available,
    IReadOnlyList<InventoryItem> Items,
    long Version = 0,
    string? Reason = null)
{
    public static InventorySnapshot Unavailable(string reason) =>
        new(false, Array.Empty<InventoryItem>(), 0, reason);
}
