namespace DreadDelusionCompanion.Domain;

/// <summary>
/// One inventory-card UI sprite: a stable <see cref="Id"/> and the PNG data URL of the sprite. The
/// id is the page's own key (<c>slot</c>, <c>slot-active</c>, <c>placeholder</c>,
/// <c>spell-placeholder</c>, <c>spell-locked</c>), used to match the sprite with the card element;
/// the icon is the game's static UI sprite from the inventory page (<c>DarkPaperHighlight</c>) and
/// the equipment page (<c>testButton_Selected</c>, <c>IconUsable</c>, <c>IconSpells</c>,
/// <c>EmblemCross</c>).
/// </summary>
public sealed record CardAsset(string Id, string Icon);

/// <summary>
/// Static inventory-card UI assets, keyed by id, read from the game's inventory page
/// (<c>inventoryPanel</c>, cells <c>invSlot_*</c>) and equipment page (<c>equipmentPanel</c>):
/// <list type="bullet">
/// <item><description><c>slot</c> — the inventory-card border <c>DarkPaperHighlight</c> (70x70, Sliced, transparent interior).</description></item>
/// <item><description><c>slot-active</c> — the active-cell highlight <c>testButton_Selected</c> (70x70, Sliced).</description></item>
/// <item><description><c>placeholder</c> — the empty-cell placeholder <c>IconUsable</c> (sub-category tab icon).</description></item>
/// <item><description><c>spell-placeholder</c> — the empty unlocked spell cell's placeholder <c>IconSpells</c> (spell grid).</description></item>
/// <item><description><c>spell-locked</c> — the locked spell cell's cross <c>EmblemCross</c> (spell grid).</description></item>
/// </list>
/// The art is static for a given game context (it never changes), so the provider extracts it once
/// and caches it; the page consumes <c>card_assets</c> (the id list) followed by one
/// <c>card_asset</c> message per sprite.
/// </summary>
public sealed record CardSnapshot(IReadOnlyList<CardAsset> Sprites)
{
    public static CardSnapshot Unavailable => new(Array.Empty<CardAsset>());
}
