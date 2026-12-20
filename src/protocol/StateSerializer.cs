using System.Text.Json;
using DreadDelusionCompanion.Domain;

namespace DreadDelusionCompanion.Protocol;

internal static class StateSerializer
{
    private static object? Resource(ResourceValue? value) => value is { } v ? new { current = v.Current, max = v.Max } : null;
    public static string Serialize(ResourceSnapshot snapshot, long seq) => JsonSerializer.Serialize(new
    {
        v = 1, type = "dd_state", seq, play = snapshot.Play,
        resources = new { health = Resource(snapshot.Health), magic = Resource(snapshot.Magic), stamina = Resource(snapshot.Stamina) },
        quickSlots = new
        {
            available = snapshot.QuickSlots.Available,
            activeIndex = snapshot.QuickSlots.ActiveIndex,
            version = snapshot.QuickSlots.Version,
            reason = snapshot.QuickSlots.Reason,
            slots = snapshot.QuickSlots.Available ? snapshot.QuickSlots.Slots.Select(item => item == null ? null : new
            {
                instanceId = item.InstanceId, itemId = item.ItemId, name = item.Name, rarity = item.Rarity, amount = item.Amount, icon = item.Icon
            }).ToArray() : null
        }
    });

    /// <summary>
    /// Static map layout: container size and the rectangle of every region (no sprites). Sent
    /// once, when the map becomes available. The sprites follow as separate <c>map_asset</c>
    /// messages because the combined payload exceeds the transport line limit.
    /// </summary>
    public static string SerializeMapAssets(MapSnapshot snapshot) => JsonSerializer.Serialize(new
    {
        v = 1, type = "map_assets",
        width = snapshot.Width, height = snapshot.Height,
        regions = snapshot.Regions.Select(region => new
        {
            id = region.Id,
            x = region.X, y = region.Y, w = region.W, h = region.H,
            rotation = region.Rotation, scaleX = region.ScaleX, scaleY = region.ScaleY
        }).ToArray()
    });

    /// <summary>
    /// One region's PNG data URL. Sent once per region (the sprite is too large to share a line
    /// with the others).
    /// </summary>
    public static string SerializeMapAsset(string id, string icon) => JsonSerializer.Serialize(new
    {
        v = 1, type = "map_asset", id, icon
    });

    /// <summary>
    /// Static landmark layout: id, localized name and rectangle of every landmark (no sprites).
    /// Sent once, when the map becomes available. The sprites follow as separate
    /// <c>map_landmark</c> messages because the combined payload exceeds the transport line limit.
    /// </summary>
    public static string SerializeMapLandmarks(MapSnapshot snapshot) => JsonSerializer.Serialize(new
    {
        v = 1, type = "map_landmarks",
        landmarks = snapshot.Landmarks.Select(landmark => new
        {
            id = landmark.Id,
            name = landmark.Name,
            x = landmark.X, y = landmark.Y, w = landmark.W, h = landmark.H,
            rotation = landmark.Rotation, scaleX = landmark.ScaleX, scaleY = landmark.ScaleY
        }).ToArray()
    });

    /// <summary>
    /// One landmark's PNG data URL. Sent once per landmark (the sprite is too large to share a
    /// line with the others).
    /// </summary>
    public static string SerializeMapLandmark(string id, string icon) => JsonSerializer.Serialize(new
    {
        v = 1, type = "map_landmark", id, icon
    });

    /// <summary>
    /// Dynamic map state (open regions/landmarks + player position + compass). Sent on change.
    /// </summary>
    public static string SerializeMapState(MapSnapshot snapshot) => JsonSerializer.Serialize(new
    {
        v = 1, type = "map_state",
        open = snapshot.Open.ToArray(),
        openLandmarks = snapshot.OpenLandmarks.ToArray(),
        player = new { south = snapshot.South, west = snapshot.West },
        hasCompass = snapshot.HasCompass
    });

    /// <summary>
    /// Static journal layout: the frame's aspect ratio and the tab ids (no sprites). Sent once when
    /// the journal assets become available. The frame and tab icons follow as separate
    /// <c>journal_asset</c> messages.
    /// </summary>
    public static string SerializeJournalAssets(JournalSnapshot snapshot) => JsonSerializer.Serialize(new
    {
        v = 1, type = "journal_assets",
        frameWidth = snapshot.FrameWidth, frameHeight = snapshot.FrameHeight,
        tabs = snapshot.Tabs.Select(tab => new { id = tab.Id }).ToArray()
    });

    /// <summary>
    /// One journal sprite's PNG data URL, keyed by id (<c>frame</c> or a tab id). Sent once per
    /// sprite.
    /// </summary>
    public static string SerializeJournalAsset(string id, string icon) => JsonSerializer.Serialize(new
    {
        v = 1, type = "journal_asset", id, icon
    });
}
