namespace DreadDelusionCompanion.Domain;

/// <summary>
/// One journal tab: a stable <see cref="Id"/> and the PNG data URLs of its icon sprites. The id is
/// the page's own tab key (e.g. <c>inventory</c>, <c>quest</c>), used to match the sprite with the
/// tab button; <see cref="Icon"/> is the game's neutral (<c>* neutral</c>) sprite and
/// <see cref="ActiveIcon"/> its active (<c>* selected</c>) sprite, null when the game has no
/// separate active art (the page then falls back to the neutral sprite).
/// </summary>
public sealed record JournalTabAsset(string Id, string Icon, string? ActiveIcon = null)
{
    /// <summary>Suffix of the <c>journal_asset</c> id carrying the active-tab sprite.</summary>
    public const string ActiveSuffix = "-active";

    /// <summary>The <c>journal_asset</c> id of this tab's active sprite (e.g. <c>inventory-active</c>).</summary>
    public string ActiveId => Id + ActiveSuffix;
}

/// <summary>
/// Static journal UI assets: the gothic frame sprite (<c>Main-Journal-Panel</c>, 413x336) plus the
/// top-row tab icon sprites that sit in its top windows. The frame is drawn as the container
/// background and the page positions the tabs and the content in percentages of it, so
/// <see cref="FrameWidth"/>/<see cref="FrameHeight"/> give the container's aspect ratio.
/// <para>
/// <see cref="SubTabs"/> are the journal sub-tab icons (<c>IconQuest</c>,
/// <c>IconQuestComplete</c>, <c>IconMap</c>) that sit in the row under the main tabs; the selected
/// and unselected sub-tab backgrounds travel with <see cref="Decor"/>.
/// </para>
/// <para>
/// The assets are static for a given game context (the art never changes), so the provider extracts
/// them once and caches them; the page consumes <c>journal_assets</c> (layout) followed by one
/// <c>journal_asset</c> message per sprite.
/// </para>
/// </summary>
public sealed record JournalSnapshot(
    string Frame,
    int FrameWidth,
    int FrameHeight,
    IReadOnlyList<JournalTabAsset> Tabs,
    IReadOnlyList<JournalTabAsset>? Decor = null,
    IReadOnlyList<JournalTabAsset>? SubTabs = null)
{
    public static JournalSnapshot Unavailable =>
        new("", 0, 0, Array.Empty<JournalTabAsset>());
}

/// <summary>
/// Localized captions for the two sections of the companion's first tab. The strings are read from
/// the game's own localization (<c>LocalisedMenuText</c> keys <c>SPELLS</c> / <c>USEABLES</c> resolved
/// through <c>DelusionTextFiles.GetText</c>), so the page shows the same language as the game.
/// Empty strings mean "no data, use the page's English fallback".
/// </summary>
public sealed record JournalLabels(string Spells, string Usables)
{
    public static JournalLabels Unavailable => new("", "");
}
