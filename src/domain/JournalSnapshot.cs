namespace DreadDelusionCompanion.Domain;

/// <summary>
/// One journal tab: a stable <see cref="Id"/> and the PNG data URL of its icon sprite. The id is
/// the page's own tab key (e.g. <c>inventory</c>, <c>quest</c>), used to match the sprite with the
/// tab button; the icon is the game's <c>* neutral</c> sprite (bag / goblet).
/// </summary>
public sealed record JournalTabAsset(string Id, string Icon);

/// <summary>
/// Static journal UI assets: the gothic frame sprite (<c>Main-Journal-Panel</c>, 413x336) plus the
/// tab icon sprites that sit in its top windows. The frame is drawn as the container background and
/// the page positions the tabs and the content in percentages of it, so
/// <see cref="FrameWidth"/>/<see cref="FrameHeight"/> give the container's aspect ratio.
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
    IReadOnlyList<JournalTabAsset> Tabs)
{
    public static JournalSnapshot Unavailable =>
        new("", 0, 0, Array.Empty<JournalTabAsset>());
}
