namespace DreadDelusionCompanion.Domain;

/// <summary>
/// One entry of the Character stats page: a top card (armour / weapon damage) or a skill stat
/// row. Carries the game's localized name, raw description (may contain TMP markup), integer
/// value, value colour (<c>#RRGGBB</c>) and the PNG data URL of its icon (null when unavailable).
/// </summary>
public sealed record PlayerStatItem(
    string Id,
    string Name,
    string Description,
    int Value,
    string Color,
    string? Icon);

/// <summary>
/// Player Character stats page snapshot: the three top cards (armour, weapon1, weapon2) and the
/// eight skill stat rows in the game's visual row-major order. Version grows whenever the
/// published content changes; when the game data cannot be read both lists are empty and
/// <see cref="Reason"/> explains why.
/// </summary>
public sealed record PlayerSnapshot(
    bool Available,
    IReadOnlyList<PlayerStatItem> Cards,
    IReadOnlyList<PlayerStatItem> Stats,
    long Version = 0,
    string? Reason = null)
{
    public static PlayerSnapshot Unavailable(string? reason = null) =>
        new(false, Array.Empty<PlayerStatItem>(), Array.Empty<PlayerStatItem>(), 0, reason);
}
