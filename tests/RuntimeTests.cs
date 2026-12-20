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
    new[] { "hallowMid" }, new[] { "LMRK_BELLTOWER" }, 0.5, 0.5, 1);

// First connection: map_assets + map_asset + map_landmarks + map_landmark + map_state are sent.
using (var socket = await listener.AcceptTcpClientAsync().WaitAsync(TimeSpan.FromSeconds(8)))
using (var reader = new StreamReader(socket.GetStream(), new UTF8Encoding(false, true)))
{
    Check(await Line(reader) == token, "token must be first");
    using var state = JsonDocument.Parse(await Line(reader));
    Check(state.RootElement.GetProperty("type").GetString() == "dd_state", "dd_state must follow token");
    runtime.PublishMap(snapshot);
    var types = new List<string>();
    for (int i = 0; i < 5; i++) { using var doc = JsonDocument.Parse(await Line(reader)); types.Add(doc.RootElement.GetProperty("type").GetString()!); }
    Check(types.Contains("map_assets"), "map_assets must be sent");
    Check(types.Contains("map_asset"), "map_asset must be sent");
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
    for (int i = 0; i < 5; i++) { using var doc = JsonDocument.Parse(await Line(reader)); types.Add(doc.RootElement.GetProperty("type").GetString()!); }
    Check(types.Contains("map_assets"), "map_assets must be re-sent after reconnect");
    Check(types.Contains("map_landmarks"), "map_landmarks must be re-sent after reconnect");
    Check(types.Contains("map_landmark"), "map_landmark must be re-sent after reconnect");
    Check(types.Contains("map_state"), "map_state must be re-sent after reconnect");
}
Console.WriteLine("PASS: map_assets, map_landmarks and map_state are re-sent after a reconnect");
