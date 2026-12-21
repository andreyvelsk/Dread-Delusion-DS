namespace DreadDelusionCompanion.Domain;

/// <summary>
/// One map region: its PNG data URL and its on-screen rectangle inside the map container.
/// <para>
/// <see cref="X"/>/<see cref="Y"/>/<see cref="W"/>/<see cref="H"/> are the rectangle where the
/// region's sprite is drawn, in a top-left-origin container coordinate system (x grows right, y
/// grows down), in the same units as <see cref="MapSnapshot.Width"/>/<see cref="MapSnapshot.Height"/>.
/// </para>
/// <para>
/// The sprite is a sub-rectangle (<c>textureRect</c>) of a larger texture and the game maps the
/// whole texture onto the region's <c>RectTransform</c> slot (<c>sizeDelta = textureSize * 1.5</c>),
/// so the sprite is drawn at <c>textureRect * 1.5</c> at its position within the texture — NOT
/// centred in the slot. The page draws the sprite to fill this rectangle exactly; fitting it into
/// the slot preserving aspect (the previous behaviour) scaled each region differently (their
/// <c>textureRect</c> aspects differ) and misplaced regions whose <c>textureRect</c> is off-centre,
/// so roads and the river did not meet at region borders.
/// </para>
/// </summary>
public sealed record MapRegionAsset(
    string Id,
    string Icon,
    double X,
    double Y,
    double W,
    double H,
    double Rotation,
    double ScaleX,
    double ScaleY);

/// <summary>
/// One location landmark: its localized name, PNG data URL and on-screen rectangle inside the map
/// container. <see cref="Id"/> is the stable tooltip key (e.g. <c>LMRK_BELLTOWER</c>) used to match
/// the layout with its sprite and with the open/closed state; <see cref="Name"/> is the localized
/// title shown by the page. The rectangle uses the same top-left-origin container coordinate
/// system as <see cref="MapRegionAsset"/>.
/// </summary>
public sealed record MapLandmarkAsset(
    string Id,
    string Name,
    string Icon,
    double X,
    double Y,
    double W,
    double H,
    double Rotation,
    double ScaleX,
    double ScaleY);

/// <summary>
/// Full map snapshot: the static assets (region + landmark sprites, layout, container size) plus
/// the dynamic state (which regions and landmarks are open, the player position and whether a
/// compass is owned). The static part is sent once as <c>map_assets</c>/<c>map_landmarks</c>; the
/// dynamic part is sent on change as <c>map_state</c>.
/// </summary>
/// <param name="Background">
/// PNG data URL of the map's parchment background (<c>map_incomplete</c>, the <c>Map_Full</c>
/// image). The page draws it in container coordinates under the region sprites, so the revealed
/// regions sit on the same parchment as in the game. Empty when the sprite is unavailable; sent
/// once as <c>map_background</c>.
/// </param>
/// <param name="PlayerIcon">
/// PNG data URL of the player marker sprite (<c>MapUserInterface.playerIcon</c>, the red square
/// with a cross). The page draws it centred on the player position instead of the fallback circle.
/// Empty when the sprite is unavailable; sent once as <c>map_player_icon</c>.
/// </param>
/// <param name="PlayerIconW">
/// Width of the player marker in container coordinates (<c>playerIconRect.sizeDelta.x</c>), so the
/// marker keeps the same scale as the map and the location landmarks. Zero when unavailable.
/// </param>
/// <param name="PlayerIconH">
/// Height of the player marker in container coordinates (<c>playerIconRect.sizeDelta.y</c>). Zero
/// when unavailable.
/// </param>
public sealed record MapSnapshot(
    int Width,
    int Height,
    IReadOnlyList<MapRegionAsset> Regions,
    IReadOnlyList<MapLandmarkAsset> Landmarks,
    IReadOnlyList<string> Open,
    IReadOnlyList<string> OpenLandmarks,
    double South,
    double West,
    int HasCompass,
    string Background = "",
    string PlayerIcon = "",
    double PlayerIconW = 0,
    double PlayerIconH = 0)
{
    public static MapSnapshot Unavailable =>
        new(0, 0, Array.Empty<MapRegionAsset>(), Array.Empty<MapLandmarkAsset>(),
            Array.Empty<string>(), Array.Empty<string>(), 0, 0, 0);
}
