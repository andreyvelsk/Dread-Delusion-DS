// Run with: dotnet run --project companion/tests/AssetHandshakeTests.csproj -c Release
// Covers the CompanionRuntime asset handshake: when the page announces a matching cache key and
// already holds a group, the runtime must not send that group's static assets (but must keep sending
// the dynamic map_state); a mismatched key, a partial `have`, the grace period for old pages and a
// reconnect must all fall back to a full resend. A real socket is used for the game -> page
// direction (the page -> game direction is a direct Receive call, so it is deterministic).
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using DreadDelusionCompanion.Application;
using DreadDelusionCompanion.Domain;
using DreadDelusionCompanion.Transport;

static void Check(bool value, string message) { if (!value) throw new Exception(message); }
static async Task<string> Line(StreamReader reader) => await reader.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(8)) ?? throw new Exception("connection closed");

const string Key = "dd-assets-1:0.5.0";
const string Token = "handshake-token";

var mapRegion = new MapRegionAsset("hallowMid", "data:image/png;base64,AAAA", 1, 2, 3, 4, 0, 1, 1);
var mapLandmark = new MapLandmarkAsset("LMRK_BELLTOWER", "Belltower", "data:image/png;base64,AAAA", 5, 6, 7, 8, 0, 1, 1);
var mapSnapshot = new MapSnapshot(4500, 4500, new[] { mapRegion }, new[] { mapLandmark },
    new[] { "hallowMid" }, new[] { "LMRK_BELLTOWER" }, 0.5, 0.5, 1);
var journalSnapshot = new JournalSnapshot("data:image/png;base64,FRAME", 413, 336,
    new[] { new JournalTabAsset("inventory", "data:image/png;base64,BAG") });
var cardSnapshot = new CardSnapshot(new[] { new CardAsset("slot", "data:image/png;base64,SLOT") });

string Hello(string key, params string[] have) =>
    "{\"v\":1,\"type\":\"assets_hello\",\"cacheKey\":\"" + key + "\",\"have\":[" + string.Join(",", have.Select(kind => "\"" + kind + "\"")) + "]}";

// Opens a fresh listener/client/runtime, reads the token + dd_state, optionally feeds an
// assets_hello, runs the publish action and returns the message types that followed (plus one quiet
// read to catch anything extra). The page -> game hello is delivered by a direct Receive call.
async Task<(List<string> types, string? quiet)> RunHandshake(string assetKey, int grace, string? hello, Func<CompanionRuntime, Task> publish, int readCount)
{
    using var listener = new TcpListener(IPAddress.Loopback, 0);
    listener.Start();
    int port = ((IPEndPoint)listener.LocalEndpoint).Port;
    CompanionRuntime? runtime = null;
    using var client = new TcpLineClient(port, Token, line => runtime!.Receive(line));
    runtime = new CompanionRuntime(client, assetKey, grace);
    client.Start();
    using var socket = await listener.AcceptTcpClientAsync().WaitAsync(TimeSpan.FromSeconds(8));
    using var reader = new StreamReader(socket.GetStream(), new UTF8Encoding(false, true));
    Check(await Line(reader) == Token, "token must be first");
    using (var state = JsonDocument.Parse(await Line(reader))) Check(state.RootElement.GetProperty("type").GetString() == "dd_state", "dd_state must follow the token");
    if (hello != null) runtime.Receive(hello);
    await publish(runtime);
    var types = new List<string>();
    for (int i = 0; i < readCount; i++) { using var doc = JsonDocument.Parse(await Line(reader)); types.Add(doc.RootElement.GetProperty("type").GetString()!); }
    string? quiet = null;
    try { quiet = await reader.ReadLineAsync().WaitAsync(TimeSpan.FromMilliseconds(300)); } catch (TimeoutException) { }
    socket.Client.LingerState = new LingerOption(true, 0);
    return (types, quiet);
}

// 20a. A matching key with a full have suppresses every static asset; only map_state is sent, and the
// hello is not queued as a command (Process finds an empty queue and sends nothing).
{
    using var listener = new TcpListener(IPAddress.Loopback, 0);
    listener.Start();
    int port = ((IPEndPoint)listener.LocalEndpoint).Port;
    CompanionRuntime? runtime = null;
    using var client = new TcpLineClient(port, Token, line => runtime!.Receive(line));
    runtime = new CompanionRuntime(client, Key, 0);
    client.Start();
    using var socket = await listener.AcceptTcpClientAsync().WaitAsync(TimeSpan.FromSeconds(8));
    using var reader = new StreamReader(socket.GetStream(), new UTF8Encoding(false, true));
    Check(await Line(reader) == Token, "token must be first");
    using (var state = JsonDocument.Parse(await Line(reader))) Check(state.RootElement.GetProperty("type").GetString() == "dd_state", "dd_state must follow the token");

    runtime.Receive(Hello(Key, "map", "journal", "cards"));
    Check(!runtime.ShouldSendAssets("map") && !runtime.ShouldSendAssets("journal") && !runtime.ShouldSendAssets("cards"),
        "a matching hello must suppress every group");

    runtime.PublishMap(mapSnapshot);
    runtime.PublishJournal(journalSnapshot);
    runtime.PublishCards(cardSnapshot);
    using (var state = JsonDocument.Parse(await Line(reader))) Check(state.RootElement.GetProperty("type").GetString() == "map_state", "only map_state must be sent for a matching key");

    // The hello is not a command: Process() must find nothing and send nothing.
    runtime.Process(_ => true);
    string? quiet = null;
    try { quiet = await reader.ReadLineAsync().WaitAsync(TimeSpan.FromMilliseconds(300)); } catch (TimeoutException) { }
    Check(quiet == null, "no static assets and no command_result must follow map_state");
    socket.Client.LingerState = new LingerOption(true, 0);
}
Console.WriteLine("PASS: a matching assets_hello suppresses every static asset and is not queued as a command");

// 20b. A mismatched key falls back to a full resend of the static assets.
{
    var (types, quiet) = await RunHandshake(Key, 0, Hello("dd-assets-1:0.0.1", "map", "journal", "cards"),
        rt => { rt.PublishMap(mapSnapshot); return Task.CompletedTask; }, 5);
    Check(types.Contains("map_assets") && types.Contains("map_asset") && types.Contains("map_landmarks") && types.Contains("map_landmark") && types.Contains("map_state"),
        "a mismatched key must resend all map assets");
    Check(quiet == null, "nothing extra after a mismatched-key resend");
}
Console.WriteLine("PASS: a mismatched assets_hello falls back to a full resend");

// 20c. A partial have (only map) suppresses the map but resends the journal and cards.
{
    var (types, quiet) = await RunHandshake(Key, 0, Hello(Key, "map"),
        rt => { rt.PublishMap(mapSnapshot); rt.PublishJournal(journalSnapshot); rt.PublishCards(cardSnapshot); return Task.CompletedTask; }, 6);
    Check(types[0] == "map_state", "the suppressed map still publishes map_state");
    Check(!types.Contains("map_assets") && !types.Contains("map_asset") && !types.Contains("map_landmarks") && !types.Contains("map_landmark"),
        "the announced map group must not be resent");
    Check(types.Contains("journal_assets") && types.Contains("card_assets"), "the missing journal and card groups must be resent");
    Check(quiet == null, "nothing extra after a partial-have resend");
}
Console.WriteLine("PASS: a partial have suppresses only the announced groups");

// 20d. Without an assets_hello and with a zero grace the previous behaviour is kept (full resend).
{
    var (types, quiet) = await RunHandshake(Key, 0, null,
        rt => { rt.PublishMap(mapSnapshot); rt.PublishJournal(journalSnapshot); rt.PublishCards(cardSnapshot); return Task.CompletedTask; }, 10);
    Check(types.Contains("map_assets") && types.Contains("map_state") && types.Contains("journal_assets") && types.Contains("card_assets"),
        "no hello with a zero grace must send everything as before");
    Check(quiet == null, "nothing extra without a hello");
}
Console.WriteLine("PASS: no assets_hello with a zero grace keeps the previous full resend");

// 20e. The grace period: without a hello the assets wait for the grace, then are sent.
{
    var (types, quiet) = await RunHandshake(Key, 300, null,
        async rt => { rt.PublishMap(mapSnapshot); await Task.Delay(400); rt.PublishMap(mapSnapshot); }, 5);
    Check(types[0] == "map_state", "the dynamic state is sent immediately during the grace");
    Check(!types.Take(1).Contains("map_assets"), "the assets must not be sent during the grace");
    Check(types.Contains("map_assets") && types.Contains("map_asset") && types.Contains("map_landmarks") && types.Contains("map_landmark"),
        "the assets must be sent after the grace");
    Check(quiet == null, "nothing extra after the grace");
}
Console.WriteLine("PASS: without a hello the static assets wait for the grace period and are then sent");

// 20f. A reconnect (new ConnectionEpoch) resets the handshake, so the assets are sent again.
{
    using var listener = new TcpListener(IPAddress.Loopback, 0);
    listener.Start();
    int port = ((IPEndPoint)listener.LocalEndpoint).Port;
    CompanionRuntime? runtime = null;
    using var client = new TcpLineClient(port, Token, line => runtime!.Receive(line));
    runtime = new CompanionRuntime(client, Key, 0);
    client.Start();

    var firstSocket = await listener.AcceptTcpClientAsync().WaitAsync(TimeSpan.FromSeconds(8));
    var firstReader = new StreamReader(firstSocket.GetStream(), new UTF8Encoding(false, true));
    Check(await Line(firstReader) == Token, "token must be first");
    using (var state = JsonDocument.Parse(await Line(firstReader))) Check(state.RootElement.GetProperty("type").GetString() == "dd_state", "dd_state must follow the token");
    runtime.Receive(Hello(Key, "map", "journal", "cards"));
    Check(!runtime.ShouldSendAssets("map"), "a matching hello must suppress the map assets");

    // Force a reconnect by closing the connection.
    firstSocket.Client.LingerState = new LingerOption(true, 0);
    firstSocket.Dispose();
    int epoch = client.ConnectionEpoch;
    var deadline = DateTime.UtcNow.AddSeconds(8);
    while (client.ConnectionEpoch == epoch && DateTime.UtcNow < deadline) await Task.Delay(20);
    Check(client.ConnectionEpoch != epoch, "the client must reconnect");

    using var secondSocket = await listener.AcceptTcpClientAsync().WaitAsync(TimeSpan.FromSeconds(8));
    using var secondReader = new StreamReader(secondSocket.GetStream(), new UTF8Encoding(false, true));
    Check(await Line(secondReader) == Token, "token must be first after the reconnect");
    using (var state = JsonDocument.Parse(await Line(secondReader))) Check(state.RootElement.GetProperty("type").GetString() == "dd_state", "dd_state must be replayed after the reconnect");
    Check(runtime.ShouldSendAssets("map"), "a reconnect must reset the handshake");
    runtime.PublishMap(mapSnapshot);
    var types = new List<string>();
    for (int i = 0; i < 5; i++) { using var doc = JsonDocument.Parse(await Line(secondReader)); types.Add(doc.RootElement.GetProperty("type").GetString()!); }
    Check(types.Contains("map_assets"), "the assets must be sent again after a reconnect");
    secondSocket.Client.LingerState = new LingerOption(true, 0);
}
Console.WriteLine("PASS: a reconnect resets the handshake and the assets are sent again");

// 20g. PublishQuests has no asset-group gating: a matching assets_hello that suppresses every
// static group must not suppress quest_state.
{
    var questSnapshot = new QuestSnapshot(true, new[]
    {
        new QuestItem("q1", "First", "Desc", "data:image/png;base64,ICON")
    });
    var (types, quiet) = await RunHandshake(Key, 0, Hello(Key, "map", "journal", "cards"),
        rt => { rt.PublishQuests(questSnapshot); return Task.CompletedTask; }, 1);
    Check(types.Count == 1 && types[0] == "quest_state",
        "PublishQuests must ignore the assets_hello asset-group gating");
    Check(quiet == null, "nothing extra after quest_state");
}
Console.WriteLine("PASS: PublishQuests ignores assets_hello gating and still sends quest_state");

// 20g2. Journal labels are dynamic too: a matching assets_hello that suppresses journal_assets
// must not suppress journal_labels, and a language change sends a new journal_labels.
{
    var labels = new JournalLabels("Spells", "Usables");
    var (types, quiet) = await RunHandshake(Key, 0, Hello(Key, "map", "journal", "cards"),
        rt => { rt.PublishJournal(journalSnapshot, labels); return Task.CompletedTask; }, 1);
    Check(types.Count == 1 && types[0] == "journal_labels",
        "PublishJournal must send journal_labels even when journal assets are cached");
    Check(quiet == null, "nothing extra after journal_labels");

    using var listener = new TcpListener(IPAddress.Loopback, 0);
    listener.Start();
    int port = ((IPEndPoint)listener.LocalEndpoint).Port;
    CompanionRuntime? runtime = null;
    using var client = new TcpLineClient(port, Token, line => runtime!.Receive(line));
    runtime = new CompanionRuntime(client, Key, 0);
    client.Start();
    using var socket = await listener.AcceptTcpClientAsync().WaitAsync(TimeSpan.FromSeconds(8));
    using var reader = new StreamReader(socket.GetStream(), new UTF8Encoding(false, true));
    Check(await Line(reader) == Token, "token must be first for journal label changes");
    using (var state = JsonDocument.Parse(await Line(reader))) Check(state.RootElement.GetProperty("type").GetString() == "dd_state", "dd_state must follow the token");
    runtime.Receive(Hello(Key, "map", "journal", "cards"));
    runtime.PublishJournal(journalSnapshot, labels);
    using (var first = JsonDocument.Parse(await Line(reader)))
        Check(first.RootElement.GetProperty("type").GetString() == "journal_labels" && first.RootElement.GetProperty("labels").GetProperty("spells").GetString() == "Spells",
            "first journal_labels must be sent");
    runtime.PublishJournal(journalSnapshot, new JournalLabels("Заклинания", "Расходники"));
    using (var changed = JsonDocument.Parse(await Line(reader)))
    {
        Check(changed.RootElement.GetProperty("type").GetString() == "journal_labels", "language change must send journal_labels");
        Check(changed.RootElement.GetProperty("labels").GetProperty("spells").GetString() == "Заклинания", "changed spells caption");
        Check(changed.RootElement.GetProperty("labels").GetProperty("usables").GetString() == "Расходники", "changed usables caption");
    }
    Check(runtime.ShouldSendAssets("journal") == false, "journal static assets must remain suppressed after a label-only update");
    socket.Client.LingerState = new LingerOption(true, 0);
}
Console.WriteLine("PASS: journal_labels ignore the static asset cache and follow language changes");

#if DEBUG
// 20h. A repeated assets_hello on the same bridge connection means the page reloaded while the game
// link stayed up (hot reload): dynamic state must be re-sent on the next publish, while announced
// static asset groups stay suppressed.
{
    var quickSlots = QuickSlotSnapshot.Create(new QuickSlotItem?[6], null, 1);
    var resource = new ResourceSnapshot(true, null, null, null, quickSlots, null);
    var questSnapshot = new QuestSnapshot(true, new[]
    {
        new QuestItem("q1", "First", "Desc", "data:image/png;base64,ICON")
    });
    var inventorySnapshot = new InventorySnapshot(true, new[]
    {
        new InventoryItem("inst-1", "ITEM_A", "Item A", "", "Fine", 1, true, null)
    });
    using var listener = new TcpListener(IPAddress.Loopback, 0);
    listener.Start();
    int port = ((IPEndPoint)listener.LocalEndpoint).Port;
    CompanionRuntime? runtime = null;
    using var client = new TcpLineClient(port, Token, line => runtime!.Receive(line));
    runtime = new CompanionRuntime(client, Key, 0);
    client.Start();
    using var socket = await listener.AcceptTcpClientAsync().WaitAsync(TimeSpan.FromSeconds(8));
    using var reader = new StreamReader(socket.GetStream(), new UTF8Encoding(false, true));
    Check(await Line(reader) == Token, "token must be first");
    using (var state = JsonDocument.Parse(await Line(reader))) Check(state.RootElement.GetProperty("type").GetString() == "dd_state", "dd_state must follow the token");

    runtime.Receive(Hello(Key, "map", "journal", "cards"));
    runtime.Publish(resource);
    using (var state = JsonDocument.Parse(await Line(reader))) Check(state.RootElement.GetProperty("type").GetString() == "dd_state", "first publish must send dd_state");
    runtime.PublishMap(mapSnapshot);
    using (var mapState = JsonDocument.Parse(await Line(reader))) Check(mapState.RootElement.GetProperty("type").GetString() == "map_state", "first map publish must send map_state");
    runtime.PublishQuests(questSnapshot);
    using (var quests = JsonDocument.Parse(await Line(reader))) Check(quests.RootElement.GetProperty("type").GetString() == "quest_state", "first quest publish must send quest_state");
    runtime.PublishInventory(inventorySnapshot);
    using (var inventory = JsonDocument.Parse(await Line(reader))) Check(inventory.RootElement.GetProperty("type").GetString() == "inventory_state", "first inventory publish must send inventory_state");

    // A second hello on the same connection (page reload with the bridge still connected) drops
    // the dynamic publish caches; the next tick resends dd_state, map_state, quest_state and
    // inventory_state.
    runtime.Receive(Hello(Key, "map", "journal", "cards"));
    runtime.Publish(resource);
    runtime.PublishMap(mapSnapshot);
    runtime.PublishQuests(questSnapshot);
    runtime.PublishInventory(inventorySnapshot);
    var resent = new List<string>();
    for (int i = 0; i < 4; i++) { using var doc = JsonDocument.Parse(await Line(reader)); resent.Add(doc.RootElement.GetProperty("type").GetString()!); }
    Check(resent.Contains("dd_state") && resent.Contains("map_state") && resent.Contains("quest_state") && resent.Contains("inventory_state"),
        "a repeated hello must resend dd_state, map_state, quest_state and inventory_state");
    Check(!resent.Contains("map_assets") && !resent.Contains("journal_assets") && !resent.Contains("card_assets"),
        "a repeated hello must not resend the announced static assets");
    socket.Client.LingerState = new LingerOption(true, 0);
}
Console.WriteLine("PASS: a repeated assets_hello (page reload on the same connection) resends dynamic state");

#endif

// Positive control for the "hello is not queued" check: a real command does enter the queue and
// produces a command_result.
{
    using var listener = new TcpListener(IPAddress.Loopback, 0);
    listener.Start();
    int port = ((IPEndPoint)listener.LocalEndpoint).Port;
    CompanionRuntime? runtime = null;
    using var client = new TcpLineClient(port, Token, line => runtime!.Receive(line));
    runtime = new CompanionRuntime(client, Key, 0);
    client.Start();
    using var socket = await listener.AcceptTcpClientAsync().WaitAsync(TimeSpan.FromSeconds(8));
    using var reader = new StreamReader(socket.GetStream(), new UTF8Encoding(false, true));
    Check(await Line(reader) == Token, "token must be first");
    using (var state = JsonDocument.Parse(await Line(reader))) Check(state.RootElement.GetProperty("type").GetString() == "dd_state", "dd_state must follow the token");

    long expires = DateTimeOffset.UtcNow.AddSeconds(5).ToUnixTimeMilliseconds();
    runtime.Receive("{\"v\":1,\"type\":\"command\",\"command\":\"quick_use\",\"requestId\":\"req-1\",\"index\":0,\"itemId\":\"potion\",\"instanceId\":\"one\",\"stateVersion\":1,\"expiresAtMs\":" + expires + "}");
    runtime.Process(_ => true);
    using (var result = JsonDocument.Parse(await Line(reader)))
    {
        Check(result.RootElement.GetProperty("type").GetString() == "command_result", "a real command must produce a command_result");
        Check(result.RootElement.GetProperty("requestId").GetString() == "req-1", "the command_result must echo the request id");
    }
    socket.Client.LingerState = new LingerOption(true, 0);
}
Console.WriteLine("PASS: a real command enters the queue and produces a command_result");
