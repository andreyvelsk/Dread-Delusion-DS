using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using DreadDelusionCompanion.Transport;

static void Check(bool value, string message) { if (!value) throw new Exception(message); }
static async Task<string> Line(StreamReader reader) => await reader.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(8)) ?? throw new Exception("connection closed");
using var listener = new TcpListener(IPAddress.Loopback, 0);
listener.Start();
int port = ((IPEndPoint)listener.LocalEndpoint).Port;
const string token = "real-token-é";
using var client = new TcpLineClient(port, token, _ => { });
client.Publish("{\"v\":1,\"type\":\"dd_state\",\"seq\":1,\"play\":false}");
client.Start();
using (var socket = await listener.AcceptTcpClientAsync().WaitAsync(TimeSpan.FromSeconds(8)))
using (var reader = new StreamReader(socket.GetStream(), new UTF8Encoding(false, true)))
{
    Check(await Line(reader) == token, "token must be first and UTF-8");
    using var state = JsonDocument.Parse(await Line(reader));
    Check(state.RootElement.GetProperty("type").GetString() == "dd_state", "snapshot must follow token");
    socket.Client.LingerState = new LingerOption(true, 0);
}
using (var socket = await listener.AcceptTcpClientAsync().WaitAsync(TimeSpan.FromSeconds(8)))
using (var reader = new StreamReader(socket.GetStream(), new UTF8Encoding(false, true)))
{
    Check(await Line(reader) == token, "token must be first after reconnect");
    using var state = JsonDocument.Parse(await Line(reader));
    Check(state.RootElement.GetProperty("seq").GetInt32() == 1, "reconnect must replay latest snapshot");
    client.Publish("{\"v\":1,\"type\":\"dd_state\",\"seq\":2,\"play\":false}");
    using var next = JsonDocument.Parse(await Line(reader));
    Check(next.RootElement.GetProperty("seq").GetInt32() == 2, "changed snapshot not delivered");
}
var sw = Stopwatch.StartNew();
for (int i = 0; i < 10000; i++) client.Publish("{}");
Check(sw.Elapsed < TimeSpan.FromSeconds(2), "publish blocks game thread");
try { _ = new TcpLineClient(port, "", _ => { }); throw new Exception("empty token accepted"); } catch (ArgumentException) { }
try { client.Publish("bad\nline"); throw new Exception("multiline accepted"); } catch (ArgumentException) { }
Console.WriteLine("PASS: token, UTF-8, full snapshot, reconnect, changed snapshot, nonblocking publish, validation");
