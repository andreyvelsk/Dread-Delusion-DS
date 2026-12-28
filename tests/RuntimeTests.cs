using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using DreadDelusionCompanion.Application;
using DreadDelusionCompanion.Domain;
using DreadDelusionCompanion.Protocol;
using DreadDelusionCompanion.Transport;

static void Check(bool value, string message) { if (!value) throw new Exception(message); }
static async Task<string> Line(StreamReader reader) => await reader.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(8)) ?? throw new Exception("connection closed");

using var listener = new TcpListener(IPAddress.Loopback, 0);
listener.Start();
int port = ((IPEndPoint)listener.LocalEndpoint).Port;
const string token = "runtime-token";
using var client = new TcpLineClient(port, token, _ => { });
var runtime = new CompanionRuntime(client);
client.Start();

var region = new MapRegionAsset("hallowMid", "data:image/png;base64,AAAA", 1, 2, 3, 4, 0, 1, 1);
var landmark = new MapLandmarkAsset("LMRK_BELLTOWER", "Belltower", "data:image/png;base64,AAAA", 5, 6, 7, 8, 0, 1, 1);
var snapshot = new MapSnapshot(4500, 4500, new[] { region }, new[] { landmark },
    new[] { "hallowMid" }, new[] { "LMRK_BELLTOWER" }, 0.5, 0.5, 1, "data:image/png;base64,BG");

// First connection: map_assets + map_asset + map_background + map_landmarks + map_landmark +
// map_state are sent.
using (var socket = await listener.AcceptTcpClientAsync().WaitAsync(TimeSpan.FromSeconds(8)))
using (var reader = new StreamReader(socket.GetStream(), new UTF8Encoding(false, true)))
{
    Check(await Line(reader) == token, "token must be first");
    using var state = JsonDocument.Parse(await Line(reader));
    Check(state.RootElement.GetProperty("type").GetString() == "dd_state", "dd_state must follow token");
    runtime.PublishMap(snapshot);
    var types = new List<string>();
    for (int i = 0; i < 6; i++) { using var doc = JsonDocument.Parse(await Line(reader)); types.Add(doc.RootElement.GetProperty("type").GetString()!); }
    Check(types.Contains("map_assets"), "map_assets must be sent");
    Check(types.Contains("map_asset"), "map_asset must be sent");
    Check(types.Contains("map_background"), "map_background must be sent");
    Check(types.Contains("map_landmarks"), "map_landmarks must be sent");
    Check(types.Contains("map_landmark"), "map_landmark must be sent");
    Check(types.Contains("map_state"), "map_state must be sent");
    socket.Client.LingerState = new LingerOption(true, 0);
}

// Defect 2: after a reconnect (page reload) the same snapshot must re-send map_assets, map_landmarks
// and map_state, so the reloaded page restores the open regions/landmarks instead of showing
// "open the map in game".
int epoch = client.ConnectionEpoch;
var deadline = DateTime.UtcNow.AddSeconds(8);
while (client.ConnectionEpoch == epoch && DateTime.UtcNow < deadline) await Task.Delay(20);
Check(client.ConnectionEpoch != epoch, "client must reconnect");
using (var socket = await listener.AcceptTcpClientAsync().WaitAsync(TimeSpan.FromSeconds(8)))
using (var reader = new StreamReader(socket.GetStream(), new UTF8Encoding(false, true)))
{
    Check(await Line(reader) == token, "token must be first after reconnect");
    using var replay = JsonDocument.Parse(await Line(reader));
    Check(replay.RootElement.GetProperty("type").GetString() == "dd_state", "dd_state must be replayed");
    runtime.PublishMap(snapshot);
    var types = new List<string>();
    for (int i = 0; i < 6; i++) { using var doc = JsonDocument.Parse(await Line(reader)); types.Add(doc.RootElement.GetProperty("type").GetString()!); }
    Check(types.Contains("map_assets"), "map_assets must be re-sent after reconnect");
    Check(types.Contains("map_background"), "map_background must be re-sent after reconnect");
    Check(types.Contains("map_landmarks"), "map_landmarks must be re-sent after reconnect");
    Check(types.Contains("map_landmark"), "map_landmark must be re-sent after reconnect");
    Check(types.Contains("map_state"), "map_state must be re-sent after reconnect");
}
Console.WriteLine("PASS: map_assets, map_background, map_landmarks and map_state are re-sent after a reconnect");

// Journal UI assets: the gothic frame + the two tab icons are static, so they are sent once per
// connection and re-sent after a reconnect (so a reloaded page restores the frame). The client
// reconnects on its own; accepting the next connection blocks until it does, so no epoch polling
// (which races with the reconnect) is needed.
var journal = new JournalSnapshot("data:image/png;base64,FRAME", 413, 336,
    new[] { new JournalTabAsset("inventory", "data:image/png;base64,BAG"), new JournalTabAsset("quest", "data:image/png;base64,GOBLET") });
using (var socket = await listener.AcceptTcpClientAsync().WaitAsync(TimeSpan.FromSeconds(8)))
using (var reader = new StreamReader(socket.GetStream(), new UTF8Encoding(false, true)))
{
    Check(await Line(reader) == token, "token must be first for journal");
    using var replay = JsonDocument.Parse(await Line(reader));
    Check(replay.RootElement.GetProperty("type").GetString() == "dd_state", "dd_state must be replayed for journal");
    runtime.PublishJournal(journal);
    var types = new List<string>();
    for (int i = 0; i < 4; i++) { using var doc = JsonDocument.Parse(await Line(reader)); types.Add(doc.RootElement.GetProperty("type").GetString()!); }
    Check(types[0] == "journal_assets", "journal_assets must be sent first");
    Check(types.Count(t => t == "journal_asset") == 3, "frame + two tab icons must be sent");
    // Static assets: a second publish on the same connection must not re-send.
    runtime.PublishJournal(journal);
    string? quiet = null;
    try { quiet = await reader.ReadLineAsync().WaitAsync(TimeSpan.FromMilliseconds(300)); } catch (TimeoutException) { }
    Check(quiet == null, "journal assets must be sent once per connection");
    socket.Client.LingerState = new LingerOption(true, 0);
}

// After a reconnect the static journal assets must be re-sent.
using (var socket = await listener.AcceptTcpClientAsync().WaitAsync(TimeSpan.FromSeconds(8)))
using (var reader = new StreamReader(socket.GetStream(), new UTF8Encoding(false, true)))
{
    Check(await Line(reader) == token, "token must be first after journal reconnect");
    using var replay = JsonDocument.Parse(await Line(reader));
    Check(replay.RootElement.GetProperty("type").GetString() == "dd_state", "dd_state must be replayed after journal reconnect");
    runtime.PublishJournal(journal);
    var types = new List<string>();
    for (int i = 0; i < 4; i++) { using var doc = JsonDocument.Parse(await Line(reader)); types.Add(doc.RootElement.GetProperty("type").GetString()!); }
    Check(types[0] == "journal_assets", "journal_assets must be re-sent after reconnect");
    Check(types.Count(t => t == "journal_asset") == 3, "frame + two tab icons must be re-sent after reconnect");
}
Console.WriteLine("PASS: journal_assets and journal_asset are sent once and re-sent after a reconnect");

// Journal labels are dynamic: they are sent even when the static journal assets are suppressed by a
// matching assets_hello, re-sent when the language changes, deduplicated on the same connection
// and re-sent after a reconnect (so a cached page never keeps captions in the old language).
using (var socket = await listener.AcceptTcpClientAsync().WaitAsync(TimeSpan.FromSeconds(8)))
using (var reader = new StreamReader(socket.GetStream(), new UTF8Encoding(false, true)))
{
    Check(await Line(reader) == token, "token must be first for journal labels");
    using var replay = JsonDocument.Parse(await Line(reader));
    Check(replay.RootElement.GetProperty("type").GetString() == "dd_state", "dd_state must be replayed for journal labels");
    runtime.Receive("{\"v\":1,\"type\":\"assets_hello\",\"cacheKey\":\"" + AssetCache.Current + "\",\"have\":[\"journal\"]}");

    var labelsEnglish = new JournalLabels("Spells", "Usables");
    runtime.PublishJournal(null, labelsEnglish);
    using (var msg = JsonDocument.Parse(await Line(reader)))
    {
        Check(msg.RootElement.GetProperty("type").GetString() == "journal_labels", "journal_labels must be sent even when journal assets are cached");
        Check(msg.RootElement.GetProperty("labels").GetProperty("spells").GetString() == "Spells", "journal_labels spells");
        Check(msg.RootElement.GetProperty("labels").GetProperty("usables").GetString() == "Usables", "journal_labels usables");
    }
    // Same labels on the same connection: no resend (the next line below is the language change,
    // so any duplicate here would fail that assertion).
    runtime.PublishJournal(journal, labelsEnglish);
    var labelsRussian = new JournalLabels("Заклинания", "Расходники");
    runtime.PublishJournal(journal, labelsRussian);
    using (var msg = JsonDocument.Parse(await Line(reader)))
    {
        Check(msg.RootElement.GetProperty("type").GetString() == "journal_labels", "a language change must send journal_labels");
        Check(msg.RootElement.GetProperty("labels").GetProperty("spells").GetString() == "Заклинания", "journal_labels must carry the new spells caption");
        Check(msg.RootElement.GetProperty("labels").GetProperty("usables").GetString() == "Расходники", "journal_labels must carry the new usables caption");
    }
    socket.Client.LingerState = new LingerOption(true, 0);
}
using (var socket = await listener.AcceptTcpClientAsync().WaitAsync(TimeSpan.FromSeconds(8)))
using (var reader = new StreamReader(socket.GetStream(), new UTF8Encoding(false, true)))
{
    Check(await Line(reader) == token, "token must be first after journal labels reconnect");
    using var replay = JsonDocument.Parse(await Line(reader));
    Check(replay.RootElement.GetProperty("type").GetString() == "dd_state", "dd_state must be replayed after journal labels reconnect");
    runtime.PublishJournal(journal, new JournalLabels("Заклинания", "Расходники"));
    var types = new List<string>();
    for (int i = 0; i < 4; i++) { using var doc = JsonDocument.Parse(await Line(reader)); types.Add(doc.RootElement.GetProperty("type").GetString()!); }
    Check(types[0] == "journal_labels", "journal_labels must be re-sent first after a reconnect");
    Check(types.Contains("journal_assets") && types.Count(t => t == "journal_asset") == 2,
        "static journal assets must still be sent when the page did not announce a cache");
    socket.Client.LingerState = new LingerOption(true, 0);
}
Console.WriteLine("PASS: journal_labels are sent dynamically, follow language changes and are re-sent after a reconnect");

// Inventory-card UI assets: the three equipment-page sprites (slot background, active highlight and
// empty placeholder) are static, so they are sent once per connection and re-sent after a reconnect
// (so a reloaded page restores the card art). The client reconnects on its own; accepting the next
// connection blocks until it does.
var cards = new CardSnapshot(new[]
{
    new CardAsset("slot", "data:image/png;base64,SLOT"),
    new CardAsset("slot-active", "data:image/png;base64,SLOTACTIVE"),
    new CardAsset("placeholder", "data:image/png;base64,PLACEHOLDER")
});
using (var socket = await listener.AcceptTcpClientAsync().WaitAsync(TimeSpan.FromSeconds(8)))
using (var reader = new StreamReader(socket.GetStream(), new UTF8Encoding(false, true)))
{
    Check(await Line(reader) == token, "token must be first for cards");
    using var replay = JsonDocument.Parse(await Line(reader));
    Check(replay.RootElement.GetProperty("type").GetString() == "dd_state", "dd_state must be replayed for cards");
    runtime.PublishCards(cards);
    var types = new List<string>();
    for (int i = 0; i < 4; i++) { using var doc = JsonDocument.Parse(await Line(reader)); types.Add(doc.RootElement.GetProperty("type").GetString()!); }
    Check(types[0] == "card_assets", "card_assets must be sent first");
    Check(types.Count(t => t == "card_asset") == 3, "the three card sprites must be sent");
    // Static assets: a second publish on the same connection must not re-send.
    runtime.PublishCards(cards);
    string? quiet = null;
    try { quiet = await reader.ReadLineAsync().WaitAsync(TimeSpan.FromMilliseconds(300)); } catch (TimeoutException) { }
    Check(quiet == null, "card assets must be sent once per connection");
    socket.Client.LingerState = new LingerOption(true, 0);
}

// After a reconnect the static card assets must be re-sent.
using (var socket = await listener.AcceptTcpClientAsync().WaitAsync(TimeSpan.FromSeconds(8)))
using (var reader = new StreamReader(socket.GetStream(), new UTF8Encoding(false, true)))
{
    Check(await Line(reader) == token, "token must be first after card reconnect");
    using var replay = JsonDocument.Parse(await Line(reader));
    Check(replay.RootElement.GetProperty("type").GetString() == "dd_state", "dd_state must be replayed after card reconnect");
    runtime.PublishCards(cards);
    var types = new List<string>();
    for (int i = 0; i < 4; i++) { using var doc = JsonDocument.Parse(await Line(reader)); types.Add(doc.RootElement.GetProperty("type").GetString()!); }
    Check(types[0] == "card_assets", "card_assets must be re-sent after reconnect");
    Check(types.Count(t => t == "card_asset") == 3, "the three card sprites must be re-sent after reconnect");
}
Console.WriteLine("PASS: card_assets and card_asset are sent once and re-sent after a reconnect");

// ST-17: the spell-slot version grows only when the spell snapshot changes, and the snapshot is
// published through ResourceSnapshot.SpellSlots. The client reconnects on its own after the card
// block, so accepting the next connection blocks until it does.
var spellItem = new QuickSlotItem("spell-home", "SPELL_HOME", "Return Home", "Rare", 1, false, null);
var spellsA = SpellSlotSnapshot.Create(new QuickSlotItem?[] { spellItem, null, null, null, null, null }, 0, 4, 0);
var spellsB = spellsA with { ActiveIndex = 1 };
var emptySlots = QuickSlotSnapshot.Create(new QuickSlotItem?[6], null, 0);
var spellSnapshot = new ResourceSnapshot(true, new(10, 20), null, null, emptySlots, spellsA);
using (var socket = await listener.AcceptTcpClientAsync().WaitAsync(TimeSpan.FromSeconds(8)))
using (var reader = new StreamReader(socket.GetStream(), new UTF8Encoding(false, true)))
{
    Check(await Line(reader) == token, "token must be first for spells");
    using var replay = JsonDocument.Parse(await Line(reader));
    Check(replay.RootElement.GetProperty("type").GetString() == "dd_state", "dd_state must be replayed for spells");

    runtime.Publish(spellSnapshot);
    using var first = JsonDocument.Parse(await Line(reader));
    var firstSpells = first.RootElement.GetProperty("spellSlots");
    Check(firstSpells.GetProperty("available").GetBoolean(), "spell slots must be published");
    Check(firstSpells.GetProperty("activeIndex").GetInt32() == 0, "the active spell index must be published");
    Check(firstSpells.GetProperty("availableCount").GetInt32() == 4, "the available spell count must be published");
    Check(firstSpells.GetProperty("slots").GetArrayLength() == 6, "six spell slots must be published");
    Check(firstSpells.GetProperty("slots")[0].GetProperty("name").GetString() == "Return Home", "the spell name must be published");
    long version = firstSpells.GetProperty("version").GetInt64();

    // Resource-only changes must not publish anything: the page ignores health/magic/stamina, so no
    // dd_state may leave the runtime. The freshest resource value must instead travel with the next
    // real spell change (and the spell version must stay untouched until then).
    runtime.Publish(spellSnapshot with { Health = new(9, 20) });
    runtime.Publish(spellSnapshot with { Health = new(8, 20) });
    runtime.Publish(spellSnapshot with { Health = new(8, 20), SpellSlots = spellsB });
    using var spellChange = JsonDocument.Parse(await Line(reader));
    Check(spellChange.RootElement.GetProperty("spellSlots").GetProperty("activeIndex").GetInt32() == 1,
        "resource-only changes must not be published; the next line is the real spell change");
    Check(spellChange.RootElement.GetProperty("spellSlots").GetProperty("version").GetInt64() == version + 1,
        "a spell change must bump the spell version");
    Check(spellChange.RootElement.GetProperty("resources").GetProperty("health").GetProperty("current").GetDouble() == 8,
        "the freshest resource values must travel with the next real change");

    // The same snapshot must not be re-published. The read times out, so it is the last read here
    // (a timed-out read leaves the stream busy, so no further read may follow it).
    runtime.Publish(spellSnapshot with { SpellSlots = spellsB });
    string? quiet = null;
    try { quiet = await reader.ReadLineAsync().WaitAsync(TimeSpan.FromMilliseconds(300)); } catch (TimeoutException) { }
    Check(quiet == null, "an unchanged snapshot must not be re-published");
    socket.Client.LingerState = new LingerOption(true, 0);
}
Console.WriteLine("PASS: spellSlots version grows only on a spell change and the snapshot is published");

// --- AssetsHello.TryParse (scenario 17) ---
Check(AssetsHello.TryParse("{\"v\":1,\"type\":\"assets_hello\"}", out var minimalHello) && minimalHello != null, "a minimal hello must parse");
Check(minimalHello!.CacheKey == "", "a minimal hello has an empty cache key");
Check(minimalHello.Have.Count == 0, "a minimal hello has an empty have");
const string fullHello = "{ \"type\" : \"assets_hello\" , \"extra\" : {\"a\":[1,2]} , \"have\" : [\"map\",\"journal\"] , \"v\" : 1 , \"cacheKey\" : \"dd-assets-1:0.5.0\" }";
Check(AssetsHello.TryParse(fullHello, out var parsedHello) && parsedHello != null, "a full hello must parse (any field order, unknown fields, whitespace)");
Check(parsedHello!.CacheKey == "dd-assets-1:0.5.0", "the cache key must be read");
Check(parsedHello.Have.Count == 2, "two have entries must be read");
Check(parsedHello.Has("map") && parsedHello.Has("journal") && !parsedHello.Has("cards"), "Has must match exactly");
Check(!AssetsHello.TryParse("{\"v\":2,\"type\":\"assets_hello\"}", out _), "v:2 must be refused");
Check(!AssetsHello.TryParse("{\"v\":1}", out _), "a missing type must be refused");
Check(!AssetsHello.TryParse("{\"v\":1,\"type\":\"other\"}", out _), "a wrong type must be refused");
Check(!AssetsHello.TryParse("[{\"v\":1,\"type\":\"assets_hello\"}]", out _), "a JSON array must be refused");
Check(!AssetsHello.TryParse("{", out _), "broken JSON must be refused");
Check(!AssetsHello.TryParse("{\"v\":1,\"type\":\"assets_hello\",\"cacheKey\":5}", out _), "a numeric cache key must be refused");
Check(!AssetsHello.TryParse("{\"v\":1,\"type\":\"assets_hello\",\"have\":\"map\"}", out _), "a string have must be refused");
Check(!AssetsHello.TryParse("{\"v\":1,\"type\":\"assets_hello\",\"have\":[\"map\",5]}", out _), "a non-string have element must be refused");
Check(!AssetsHello.TryParse("{\"v\":1,\"type\":\"assets_hello\",\"have\":[" + string.Join(",", Enumerable.Repeat("\"a\"", 17)) + "]}", out _), "more than 16 have entries must be refused");
Check(!AssetsHello.TryParse("{\"v\":1,\"type\":\"assets_hello\",\"have\":[\"" + new string('a', 33) + "\"]}", out _), "a have element over 32 characters must be refused");
Check(!AssetsHello.TryParse("{\"v\":1,\"type\":\"assets_hello\",\"cacheKey\":\"" + new string('a', 4097) + "\"}", out _), "a line over 4096 characters must be refused");
Check(!AssetsHello.TryParse("{\"v\":1,\"type\":\"assets_hello\"} garbage", out _), "trailing garbage must be refused");
Console.WriteLine("PASS: assets_hello parsing accepts valid hellos and refuses malformed ones");

// --- AssetCache.Key (scenario 18) ---
Check(AssetCache.Key(null) == AssetCache.Generation + ":unknown", "a null version degrades to unknown");
Check(AssetCache.Key("") == AssetCache.Generation + ":unknown", "an empty version degrades to unknown");
Check(AssetCache.Key("  ") == AssetCache.Generation + ":unknown", "a blank version degrades to unknown");
Check(AssetCache.Key("0.5.0") == AssetCache.Generation + ":0.5.0", "a version is appended to the generation");
Check(AssetCache.Key(null) != AssetCache.Generation, "the key is never just the generation");
Console.WriteLine("PASS: AssetCache.Key degrades a missing version to unknown and never returns the bare generation");

// --- StateSerializer carries the cacheKey (scenario 19) ---
var helloRegion = new MapRegionAsset("hallowMid", "data:image/png;base64,AAAA", 1, 2, 3, 4, 0, 1, 1);
var helloMapSnapshot = new MapSnapshot(4500, 4500, new[] { helloRegion }, Array.Empty<MapLandmarkAsset>(), new[] { "hallowMid" }, Array.Empty<string>(), 0.5, 0.5, 1);
Check(StateSerializer.SerializeMapAssets(helloMapSnapshot, "dd-assets-1:0.5.0").Contains("\"cacheKey\":\"dd-assets-1:0.5.0\""), "map_assets must carry the cache key");
Check(StateSerializer.SerializeMapAssets(helloMapSnapshot).Contains("\"cacheKey\":\"\""), "map_assets must default to an empty cache key");
var helloJournalSnapshot = new JournalSnapshot("data:image/png;base64,FRAME", 413, 336, new[] { new JournalTabAsset("inventory", "data:image/png;base64,BAG") });
Check(StateSerializer.SerializeJournalAssets(helloJournalSnapshot, "k").Contains("\"cacheKey\":\"k\""), "journal_assets must carry the cache key");
Check(StateSerializer.SerializeJournalAssets(helloJournalSnapshot).Contains("\"cacheKey\":\"\""), "journal_assets must default to an empty cache key");
var helloCardSnapshot = new CardSnapshot(new[] { new CardAsset("slot", "data:image/png;base64,SLOT") });
Check(StateSerializer.SerializeCardAssets(helloCardSnapshot, "k").Contains("\"cacheKey\":\"k\""), "card_assets must carry the cache key");
Check(StateSerializer.SerializeCardAssets(helloCardSnapshot).Contains("\"cacheKey\":\"\""), "card_assets must default to an empty cache key");
Console.WriteLine("PASS: *_assets serializers carry the cacheKey and default it to empty");

// Journal decor assets: besides the frame and tabs, the five decor sprites are sent as extra
// journal_asset messages after the tabs (skipping ids already sent for frame/tabs), are cached per
// connection and are re-sent after a reconnect.
var decorJournal = new JournalSnapshot("data:image/png;base64,FRAME", 413, 336,
    new[]
    {
        new JournalTabAsset("inventory", "data:image/png;base64,BAG", "data:image/png;base64,BAG_ACTIVE"),
        new JournalTabAsset("quest", "data:image/png;base64,GOBLET", "data:image/png;base64,GOBLET_ACTIVE")
    },
    new[]
    {
        new JournalTabAsset("frame", "data:image/png;base64,DUPE_FRAME"),
        new JournalTabAsset("inventory", "data:image/png;base64,DUPE_TAB"),
        new JournalTabAsset("inventory-active", "data:image/png;base64,DUPE_ACTIVE_TAB"),
        new JournalTabAsset("subtab-active", "data:image/png;base64,DUPE_SUBTAB"),
        new JournalTabAsset("panel", "data:image/png;base64,PANEL"),
        new JournalTabAsset("side-panel", "data:image/png;base64,SIDEPANEL"),
        new JournalTabAsset("title-bar", "data:image/png;base64,TITLEBAR"),
        new JournalTabAsset("highlight", "data:image/png;base64,HIGHLIGHT"),
        new JournalTabAsset("row", "data:image/png;base64,ROW"),
        new JournalTabAsset("subtab-highlight", "data:image/png;base64,SUBTABHIGHLIGHT"),
        new JournalTabAsset("panel", "data:image/png;base64,DUPE_PANEL")
    },
    new[]
    {
        new JournalTabAsset("subtab-active", "data:image/png;base64,SUBTABACTIVE"),
        new JournalTabAsset("subtab-completed", "data:image/png;base64,SUBTABCOMPLETED"),
        new JournalTabAsset("subtab-map", "data:image/png;base64,SUBTABMAP")
    });
const string expectedDecorIds = "frame,inventory,inventory-active,quest,quest-active,subtab-active,subtab-completed,subtab-map,panel,side-panel,title-bar,highlight,row,subtab-highlight";
async Task<string> ReadDecorIdsAndCheck(StreamReader rd)
{
    var ids = new List<string>();
    var types = new List<string>();
    for (int i = 0; i < 15; i++)
    {
        using var doc = JsonDocument.Parse(await Line(rd));
        types.Add(doc.RootElement.GetProperty("type").GetString()!);
        if (doc.RootElement.GetProperty("type").GetString() == "journal_asset")
            ids.Add(doc.RootElement.GetProperty("id").GetString()!);
        if (i == 0)
        {
            Check(doc.RootElement.GetProperty("type").GetString() == "journal_assets", "journal_assets must be sent first");
            Check(doc.RootElement.GetProperty("tabs").GetArrayLength() == 2, "journal_assets must list the two top tabs");
            Check(doc.RootElement.GetProperty("subtabs").GetArrayLength() == 3, "journal_assets must list the three sub-tabs");
        }
        else
        {
            Check(doc.RootElement.GetProperty("type").GetString() == "journal_asset", "sprite messages must be journal_asset");
        }
    }
    Check(types.Count(t => t == "journal_asset") == 14, "frame + 2 tabs + 2 active tabs + 3 sub-tabs + 6 decor sprites must be sent");
    Check(ids.Count == 14 && ids.Distinct().Count() == 14, "journal_asset ids must not contain duplicates");
    Check(string.Join(",", ids) == expectedDecorIds, "decor assets must follow the tabs with duplicates skipped");
    Check(ids.SequenceEqual(new[] { "frame", "inventory", "inventory-active", "quest", "quest-active", "subtab-active", "subtab-completed", "subtab-map", "panel", "side-panel", "title-bar", "highlight", "row", "subtab-highlight" }),
        "journal ids must be frame, tabs, active tabs, sub-tab icons, then decor");
    return string.Join(",", ids);
}
using (var socket = await listener.AcceptTcpClientAsync().WaitAsync(TimeSpan.FromSeconds(8)))
using (var reader = new StreamReader(socket.GetStream(), new UTF8Encoding(false, true)))
{
    Check(await Line(reader) == token, "token must be first for journal decor");
    using var replay = JsonDocument.Parse(await Line(reader));
    Check(replay.RootElement.GetProperty("type").GetString() == "dd_state", "dd_state must be replayed for journal decor");
    runtime.PublishJournal(decorJournal);
    await ReadDecorIdsAndCheck(reader);
    // Cached per connection: publishing the same journal again sends nothing.
    runtime.PublishJournal(decorJournal);
    string? quiet = null;
    try { quiet = await reader.ReadLineAsync().WaitAsync(TimeSpan.FromMilliseconds(300)); } catch (TimeoutException) { }
    Check(quiet == null, "cached journal decor snapshot must be sent once per connection");
    socket.Client.LingerState = new LingerOption(true, 0);
}
using (var socket = await listener.AcceptTcpClientAsync().WaitAsync(TimeSpan.FromSeconds(8)))
using (var reader = new StreamReader(socket.GetStream(), new UTF8Encoding(false, true)))
{
    Check(await Line(reader) == token, "token must be first after journal decor reconnect");
    using var replay = JsonDocument.Parse(await Line(reader));
    Check(replay.RootElement.GetProperty("type").GetString() == "dd_state", "dd_state must be replayed after journal decor reconnect");
    runtime.PublishJournal(decorJournal);
    await ReadDecorIdsAndCheck(reader);
    socket.Client.LingerState = new LingerOption(true, 0);
}
Console.WriteLine("PASS: journal decor assets are sent after tabs, skip duplicate ids, cache per connection and resend after reconnect");

// Quests: PublishQuests sends quest_state on the first call, structurally equal snapshots are not
// re-sent, every content/availability change is sent, null is normalized to unavailable and a
// reconnect resends even an unchanged snapshot.
var questBase = new QuestSnapshot(true, new[]
{
    new QuestItem("q2", "Second", "Desc B", "data:image/png;base64,BB"),
    new QuestItem("q1", "First", "Desc A", "data:image/png;base64,AA")
});
using (var socket = await listener.AcceptTcpClientAsync().WaitAsync(TimeSpan.FromSeconds(8)))
using (var reader = new StreamReader(socket.GetStream(), new UTF8Encoding(false, true)))
{
    Check(await Line(reader) == token, "token must be first for quests");
    using var replay = JsonDocument.Parse(await Line(reader));
    Check(replay.RootElement.GetProperty("type").GetString() == "dd_state", "dd_state must be replayed for quests");

    runtime.PublishQuests(questBase);
    using (var first = JsonDocument.Parse(await Line(reader)))
    {
        var root = first.RootElement;
        Check(root.GetProperty("v").GetInt32() == 1, "quest_state v must be 1");
        Check(root.GetProperty("type").GetString() == "quest_state", "first PublishQuests must send quest_state");
        Check(root.GetProperty("available").GetBoolean(), "quest_state must be available");
        Check(root.TryGetProperty("reason", out var reason) && reason.ValueKind == JsonValueKind.Null,
            "available quest_state must serialize a null reason");
        var quests = root.GetProperty("quests");
        Check(quests.GetArrayLength() == 2, "both quests must be published");
        Check(quests[0].GetProperty("id").GetString() == "q2" && quests[0].GetProperty("title").GetString() == "Second"
            && quests[0].GetProperty("description").GetString() == "Desc B"
            && quests[0].GetProperty("icon").GetString() == "data:image/png;base64,BB",
            "first quest fields/order must be published");
        Check(quests[1].GetProperty("id").GetString() == "q1" && quests[1].GetProperty("title").GetString() == "First"
            && quests[1].GetProperty("description").GetString() == "Desc A"
            && quests[1].GetProperty("icon").GetString() == "data:image/png;base64,AA",
            "second quest fields/order must be published");
    }

    // Structurally identical snapshot with new lists must not be re-sent.
    var questEqual = new QuestSnapshot(true, new[]
    {
        new QuestItem("q2", "Second", "Desc B", "data:image/png;base64,BB"),
        new QuestItem("q1", "First", "Desc A", "data:image/png;base64,AA")
    });
    runtime.PublishQuests(questEqual);
    string? quiet = null;
    try { quiet = await reader.ReadLineAsync().WaitAsync(TimeSpan.FromMilliseconds(300)); } catch (TimeoutException) { }
    Check(quiet == null, "an unchanged quest snapshot must not be re-published");
    socket.Client.LingerState = new LingerOption(true, 0);
}

using (var socket = await listener.AcceptTcpClientAsync().WaitAsync(TimeSpan.FromSeconds(8)))
using (var reader = new StreamReader(socket.GetStream(), new UTF8Encoding(false, true)))
{
    Check(await Line(reader) == token, "token must be first for quest changes");
    using var replay = JsonDocument.Parse(await Line(reader));
    Check(replay.RootElement.GetProperty("type").GetString() == "dd_state", "dd_state must be replayed for quest changes");

    var changedQuests = new QuestSnapshot(true, new[]
    {
        new QuestItem("q2", "Second", "Desc B", "data:image/png;base64,BB"),
        new QuestItem("q1-changed", "First", "Desc A", "data:image/png;base64,AA")
    });
    runtime.PublishQuests(changedQuests);
    using (var msg = JsonDocument.Parse(await Line(reader)))
        Check(msg.RootElement.GetProperty("quests")[1].GetProperty("id").GetString() == "q1-changed",
            "a changed quest list/id must be published");

    var changedTitle = new QuestSnapshot(true, new[]
    {
        new QuestItem("q2", "Second renamed", "Desc B", "data:image/png;base64,BB"),
        new QuestItem("q1-changed", "First", "Desc A", "data:image/png;base64,AA")
    });
    runtime.PublishQuests(changedTitle);
    using (var msg = JsonDocument.Parse(await Line(reader)))
        Check(msg.RootElement.GetProperty("quests")[0].GetProperty("title").GetString() == "Second renamed",
            "a changed quest title must be published");

    var changedDescription = new QuestSnapshot(true, new[]
    {
        new QuestItem("q2", "Second renamed", "Desc B2", "data:image/png;base64,BB"),
        new QuestItem("q1-changed", "First", "Desc A", "data:image/png;base64,AA")
    });
    runtime.PublishQuests(changedDescription);
    using (var msg = JsonDocument.Parse(await Line(reader)))
        Check(msg.RootElement.GetProperty("quests")[0].GetProperty("description").GetString() == "Desc B2",
            "a changed quest description must be published");

    var changedIcon = new QuestSnapshot(true, new[]
    {
        new QuestItem("q2", "Second renamed", "Desc B2", "data:image/png;base64,B2"),
        new QuestItem("q1-changed", "First", "Desc A", "data:image/png;base64,AA")
    });
    runtime.PublishQuests(changedIcon);
    using (var msg = JsonDocument.Parse(await Line(reader)))
        Check(msg.RootElement.GetProperty("quests")[0].GetProperty("icon").GetString() == "data:image/png;base64,B2",
            "a changed quest icon must be published");

    runtime.PublishQuests(QuestSnapshot.Unavailable("quest read failed"));
    using (var msg = JsonDocument.Parse(await Line(reader)))
    {
        var root = msg.RootElement;
        Check(!root.GetProperty("available").GetBoolean(), "an unavailable quest state must be published");
        Check(root.GetProperty("reason").GetString() == "quest read failed", "the unavailable reason must be published");
        Check(root.GetProperty("quests").GetArrayLength() == 0, "an unavailable quest state must publish quests []");
    }

    // null is normalized to Unavailable("quest state unavailable").
    runtime.PublishQuests(null);
    using (var msg = JsonDocument.Parse(await Line(reader)))
    {
        var root = msg.RootElement;
        Check(!root.GetProperty("available").GetBoolean(), "null quest snapshot must be published as unavailable");
        Check(root.GetProperty("reason").GetString() == "quest state unavailable", "null reason must be normalized");
        Check(root.GetProperty("quests").GetArrayLength() == 0, "null quest snapshot must publish quests []");
    }

    // Repeating the same null snapshot must not be sent again.
    runtime.PublishQuests(null);
    string? quiet = null;
    try { quiet = await reader.ReadLineAsync().WaitAsync(TimeSpan.FromMilliseconds(300)); } catch (TimeoutException) { }
    Check(quiet == null, "an unchanged normalized unavailable snapshot must not be re-published");
    socket.Client.LingerState = new LingerOption(true, 0);
}

using (var socket = await listener.AcceptTcpClientAsync().WaitAsync(TimeSpan.FromSeconds(8)))
using (var reader = new StreamReader(socket.GetStream(), new UTF8Encoding(false, true)))
{
    Check(await Line(reader) == token, "token must be first after quest reconnect");
    using var replay = JsonDocument.Parse(await Line(reader));
    Check(replay.RootElement.GetProperty("type").GetString() == "dd_state", "dd_state must be replayed after quest reconnect");

    // Unchanged snapshot must be re-sent after reconnect.
    runtime.PublishQuests(null);
    using (var msg = JsonDocument.Parse(await Line(reader)))
    {
        var root = msg.RootElement;
        Check(root.GetProperty("type").GetString() == "quest_state", "reconnect must resend quest_state");
        Check(!root.GetProperty("available").GetBoolean(), "reconnect must resend unchanged unavailable state");
        Check(root.GetProperty("reason").GetString() == "quest state unavailable", "reconnect must resend the reason");
        Check(root.GetProperty("quests").GetArrayLength() == 0, "reconnect must resend quests []");
    }
    socket.Client.LingerState = new LingerOption(true, 0);
}
Console.WriteLine("PASS: quest_state is sent on first publish/change, deduplicated, null-normalized and resent after reconnect");
