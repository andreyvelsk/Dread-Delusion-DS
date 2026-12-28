using System.Text.Json;
using DreadDelusionCompanion.Domain;

namespace DreadDelusionCompanion.Protocol;

internal static class StateSerializer
{
    private static object? Resource(ResourceValue? value) => value is { } v ? new { current = v.Current, max = v.Max } : null;

    private static object SpellSlots(SpellSlotSnapshot? value)
    {
        var slots = value ?? SpellSlotSnapshot.Unavailable("game state unavailable");
        return new
        {
            available = slots.Available,
            activeIndex = slots.ActiveIndex,
            availableCount = slots.AvailableCount,
            version = slots.Version,
            reason = slots.Reason,
            slots = slots.Available ? slots.Slots.Select(item => item == null ? null : new
            {
                instanceId = item.InstanceId, itemId = item.ItemId, name = item.Name, rarity = item.Rarity, amount = item.Amount, stackable = item.Stackable, icon = item.Icon
            }).ToArray() : null
        };
    }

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
                instanceId = item.InstanceId, itemId = item.ItemId, name = item.Name, rarity = item.Rarity, amount = item.Amount, stackable = item.Stackable, icon = item.Icon
            }).ToArray() : null
        },
        spellSlots = SpellSlots(snapshot.SpellSlots)
    });

    /// <summary>
    /// Static map layout: container size and the rectangle of every region (no sprites). Sent
    /// once, when the map becomes available. The sprites follow as separate <c>map_asset</c>
    /// messages because the combined payload exceeds the transport line limit.
    /// </summary>
    public static string SerializeMapAssets(MapSnapshot snapshot, string cacheKey = "") => JsonSerializer.Serialize(new
    {
        v = 1, type = "map_assets",
        cacheKey = cacheKey ?? "",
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
    /// Maximum number of characters of the background PNG data URL carried by a single
    /// <c>map_background</c> chunk. Kept well below DroidDeck's 1 MiB line limit so the whole JSON
    /// message fits with room to spare.
    /// </summary>
    public const int MapBackgroundChunkSize = 800_000;

    /// <summary>
    /// One chunk of the map's parchment background PNG data URL (<c>map_incomplete</c> on
    /// <c>Map_Full</c>). The background is sent at full resolution, so its data URL can exceed a
    /// single transport line; it is split into <paramref name="total"/> ordered chunks that the page
    /// reassembles. Sent once (and after a reconnect) together with the other static map assets.
    /// </summary>
    public static string SerializeMapBackgroundChunk(string data, int index, int total) => JsonSerializer.Serialize(new
    {
        v = 1, type = "map_background", index, total, data
    });

    /// <summary>
    /// Splits the full-resolution background PNG data URL into ordered <c>map_background</c> chunk
    /// messages (each at most <see cref="MapBackgroundChunkSize"/> characters). Returns nothing for
    /// an empty data URL (the background is unavailable and the page keeps its token fallback).
    /// </summary>
    public static IEnumerable<string> SerializeMapBackgroundChunks(string dataUrl)
    {
        if (string.IsNullOrEmpty(dataUrl)) yield break;
        int total = Math.Max(1, (dataUrl.Length + MapBackgroundChunkSize - 1) / MapBackgroundChunkSize);
        for (int index = 0; index < total; index++)
        {
            int start = index * MapBackgroundChunkSize;
            int length = Math.Min(MapBackgroundChunkSize, dataUrl.Length - start);
            yield return SerializeMapBackgroundChunk(dataUrl.Substring(start, length), index, total);
        }
    }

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
    /// The player marker sprite (<c>MapUserInterface.playerIcon</c>) and its on-screen size in
    /// container coordinates. Sent once with the other static map assets (and after a reconnect);
    /// the page draws it centred on the player position instead of the fallback circle. The size
    /// keeps the marker at the same scale as the map and the location landmarks.
    /// </summary>
    public static string SerializeMapPlayerIcon(string icon, double w, double h) => JsonSerializer.Serialize(new
    {
        v = 1, type = "map_player_icon", icon, w, h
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
    /// <c>journal_asset</c> messages. The localized section captions are also included for older
    /// pages, but current pages receive them dynamically via <c>journal_labels</c> and do not cache
    /// them with the static assets. Empty caption strings mean "no data, use the page's English
    /// fallback".
    /// </summary>
    public static string SerializeJournalAssets(JournalSnapshot snapshot, string cacheKey = "", JournalLabels? labels = null) => JsonSerializer.Serialize(new
    {
        v = 1, type = "journal_assets",
        cacheKey = cacheKey ?? "",
        frameWidth = snapshot.FrameWidth, frameHeight = snapshot.FrameHeight,
        tabs = snapshot.Tabs.Select(tab => new { id = tab.Id }).ToArray(),
        subtabs = (snapshot.SubTabs ?? Array.Empty<JournalTabAsset>()).Select(tab => new { id = tab.Id }).ToArray(),
        labels = new { spells = labels?.Spells ?? "", usables = labels?.Usables ?? "" }
    });

    /// <summary>
    /// Dynamic localized section captions (<c>Spells</c> / <c>Usables</c>). Sent whenever the
    /// strings change (a game language switch) and after a reconnect, independently of the static
    /// journal asset cache, so the page never keeps captions from a previous language.
    /// </summary>
    public static string SerializeJournalLabels(JournalLabels labels) => JsonSerializer.Serialize(new
    {
        v = 1, type = "journal_labels",
        labels = new { spells = labels.Spells ?? "", usables = labels.Usables ?? "" }
    });

    /// <summary>
    /// One journal sprite's PNG data URL, keyed by id (<c>frame</c> or a tab id). Sent once per
    /// sprite.
    /// </summary>
    public static string SerializeJournalAsset(string id, string icon) => JsonSerializer.Serialize(new
    {
        v = 1, type = "journal_asset", id, icon
    });

    /// <summary>
    /// Active quest log state: availability, optional reason and the incomplete quests in journal
    /// order with their icon data URLs. Sent on change (and after a reconnect).
    /// </summary>
    public static string SerializeQuestState(QuestSnapshot snapshot) => JsonSerializer.Serialize(new
    {
        v = 1, type = "quest_state",
        available = snapshot.Available,
        reason = snapshot.Reason,
        quests = snapshot.Available
            ? snapshot.Quests.Select(quest => new
            {
                id = quest.Id,
                title = quest.Title,
                description = quest.Description,
                icon = quest.Icon
            }).ToArray()
            : Array.Empty<object>(),
        completed = snapshot.Available
            ? (snapshot.Completed ?? Array.Empty<QuestItem>()).Select(quest => new
            {
                id = quest.Id,
                title = quest.Title,
                description = quest.Description,
                icon = quest.Icon
            }).ToArray()
            : Array.Empty<object>()
    });

    /// <summary>
    /// Useables inventory state: availability, optional reason, version and the items in the
    /// game's displayed order with their icon data URLs (raw descriptions kept verbatim). Sent on
    /// change and after a reconnect.
    /// </summary>
    public static string SerializeInventoryState(InventorySnapshot snapshot) => JsonSerializer.Serialize(new
    {
        v = 1, type = "inventory_state",
        available = snapshot.Available,
        reason = snapshot.Reason,
        version = snapshot.Version,
        items = snapshot.Available && snapshot.Items != null
            ? snapshot.Items.Select(item => new
            {
                instanceId = item.InstanceId,
                itemId = item.ItemId,
                name = item.Name,
                description = item.Description,
                rarity = item.Rarity,
                amount = item.Amount,
                stackable = item.Stackable,
                icon = item.Icon
            }).ToArray()
            : Array.Empty<object>()
    });

    /// <summary>
    /// Player Character stats state: availability, optional reason, version, the three top cards
    /// (armour, weapon1, weapon2 in that order) and the eight skill stat rows in the game's visual
    /// row-major order, each with localized name, raw description, integer value, <c>#RRGGBB</c>
    /// colour and PNG icon data URL. Unavailable snapshots serialize both arrays as empty.
    /// </summary>
    public static string SerializePlayerState(PlayerSnapshot snapshot) => JsonSerializer.Serialize(new
    {
        v = 1, type = "player_state",
        available = snapshot.Available,
        reason = snapshot.Reason,
        version = snapshot.Version,
        cards = snapshot.Available && snapshot.Cards != null
            ? snapshot.Cards.Select(item => new
            {
                id = item.Id,
                name = item.Name,
                description = item.Description,
                value = item.Value,
                color = item.Color,
                icon = item.Icon
            }).ToArray()
            : Array.Empty<object>(),
        stats = snapshot.Available && snapshot.Stats != null
            ? snapshot.Stats.Select(item => new
            {
                id = item.Id,
                name = item.Name,
                description = item.Description,
                value = item.Value,
                color = item.Color,
                icon = item.Icon
            }).ToArray()
            : Array.Empty<object>()
    });

    /// <summary>
    /// Static inventory-card layout: the ids of the card sprites (no sprites). Sent once when the
    /// card assets become available. The sprites follow as separate <c>card_asset</c> messages.
    /// </summary>
    public static string SerializeCardAssets(CardSnapshot snapshot, string cacheKey = "") => JsonSerializer.Serialize(new
    {
        v = 1, type = "card_assets",
        cacheKey = cacheKey ?? "",
        sprites = snapshot.Sprites.Select(asset => new { id = asset.Id }).ToArray()
    });

    /// <summary>
    /// One card sprite's PNG data URL, keyed by id (e.g. <c>slot</c>). Sent once per sprite.
    /// </summary>
    public static string SerializeCardAsset(string id, string icon) => JsonSerializer.Serialize(new
    {
        v = 1, type = "card_asset", id, icon
    });
}
