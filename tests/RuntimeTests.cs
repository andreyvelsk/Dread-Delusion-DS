using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using DreadDelusionCompanion.Application;
using DreadDelusionCompanion.Domain;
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
var landmark = new MapLandmarkAsset("LMRK_BELLTOWER", "Колокольня", "data:image/png;base64,AAAA", 5, 6, 7, 8, 0, 1, 1);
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
var spellItem = new QuickSlotItem("spell-home", "SPELL_HOME", "Возвращение домой", "Rare", 1, false, null);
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
    Check(firstSpells.GetProperty("slots")[0].GetProperty("name").GetString() == "Возвращение домой", "the spell name must be published");
    long version = firstSpells.GetProperty("version").GetInt64();

    // A change that does not touch the spells must not bump the spell version.
    runtime.Publish(spellSnapshot with { Health = new(9, 20) });
    using var resourceChange = JsonDocument.Parse(await Line(reader));
    Check(resourceChange.RootElement.GetProperty("spellSlots").GetProperty("version").GetInt64() == version,
        "a resource change must not bump the spell version");

    // A change to the spells must bump the spell version.
    runtime.Publish(spellSnapshot with { SpellSlots = spellsB });
    using var spellChange = JsonDocument.Parse(await Line(reader));
    Check(spellChange.RootElement.GetProperty("spellSlots").GetProperty("version").GetInt64() == version + 1,
        "a spell change must bump the spell version");
    Check(spellChange.RootElement.GetProperty("spellSlots").GetProperty("activeIndex").GetInt32() == 1,
        "the changed active spell index must be published");

    // The same snapshot must not be re-published. The read times out, so it is the last read here
    // (a timed-out read leaves the stream busy, so no further read may follow it).
    runtime.Publish(spellSnapshot with { SpellSlots = spellsB });
    string? quiet = null;
    try { quiet = await reader.ReadLineAsync().WaitAsync(TimeSpan.FromMilliseconds(300)); } catch (TimeoutException) { }
    Check(quiet == null, "an unchanged snapshot must not be re-published");
    socket.Client.LingerState = new LingerOption(true, 0);
}
Console.WriteLine("PASS: spellSlots version grows only on a spell change and the snapshot is published");
