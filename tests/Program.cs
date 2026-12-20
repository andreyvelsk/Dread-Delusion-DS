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
var received = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
using var client = new TcpLineClient(port, token, line => received.TrySetResult(line));
client.Publish("{\"v\":1,\"type\":\"dd_state\",\"seq\":1,\"play\":false}");
client.Start();
using (var socket = await listener.AcceptTcpClientAsync().WaitAsync(TimeSpan.FromSeconds(8)))
using (var reader = new StreamReader(socket.GetStream(), new UTF8Encoding(false, true)))
{
    Check(await Line(reader) == token, "token must be first and UTF-8");
    using var state = JsonDocument.Parse(await Line(reader));
    Check(state.RootElement.GetProperty("type").GetString() == "dd_state", "snapshot must follow token");
    byte[] incomingBytes = Encoding.UTF8.GetBytes("{\"type\":\"command\",\"text\":\"é\"}\n");
    await socket.GetStream().WriteAsync(incomingBytes.AsMemory(0, 5));
    await Task.Delay(20);
    await socket.GetStream().WriteAsync(incomingBytes.AsMemory(5));
    Check(await received.Task.WaitAsync(TimeSpan.FromSeconds(2)) == "{\"type\":\"command\",\"text\":\"é\"}", "fragmented UTF-8 incoming command must be delivered");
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
Console.WriteLine("PASS: token, UTF-8, full snapshot, reconnect, changed snapshot, fragmented incoming, nonblocking publish, validation");

// Rate limit: state snapshots are delivered at most 30 Hz and coalesced to the latest.
using var rateListener = new TcpListener(IPAddress.Loopback, 0);
rateListener.Start();
int ratePort = ((IPEndPoint)rateListener.LocalEndpoint).Port;
using var rateClient = new TcpLineClient(ratePort, "rate-token", _ => { });
rateClient.Start();
using (var socket = await rateListener.AcceptTcpClientAsync().WaitAsync(TimeSpan.FromSeconds(8)))
using (var reader = new StreamReader(socket.GetStream(), new UTF8Encoding(false, true)))
{
    Check(await Line(reader) == "rate-token", "rate token must be first");
    rateClient.Publish("{\"v\":1,\"type\":\"dd_state\",\"seq\":1}");
    using var first = JsonDocument.Parse(await Line(reader));
    Check(first.RootElement.GetProperty("seq").GetInt32() == 1, "first snapshot must be delivered");
    var window = Stopwatch.StartNew();
    rateClient.Publish("{\"v\":1,\"type\":\"dd_state\",\"seq\":2}");
    rateClient.Publish("{\"v\":1,\"type\":\"dd_state\",\"seq\":3}");
    rateClient.Publish("{\"v\":1,\"type\":\"dd_state\",\"seq\":4}");
    using var coalesced = JsonDocument.Parse(await Line(reader));
    Check(coalesced.RootElement.GetProperty("seq").GetInt32() == 4, "coalescing must deliver the latest snapshot");
    Check(window.Elapsed >= TimeSpan.FromMilliseconds(20), "rate limit must delay the next snapshot");
}
Console.WriteLine("PASS: 30 Hz rate limit and latest-wins coalescing");

var now = DateTimeOffset.UtcNow;
var json = "{\"v\":1,\"type\":\"command\",\"command\":\"quick_use\",\"requestId\":\"r1\",\"index\":2,\"itemId\":\"potion\",\"instanceId\":\"instance\",\"stateVersion\":4}";
Check(DreadDelusionCompanion.Protocol.UseCommand.TryParse(json, out var command), "valid command rejected");
Check(command!.Index == 2 && command.StateVersion == 4, "command fields lost");
Check(!DreadDelusionCompanion.Protocol.UseCommand.TryParse(json.Replace("\"index\":2", "\"index\":6"), out _), "bad index accepted");
var dedup = new DreadDelusionCompanion.Protocol.CommandDeduplicator(2, TimeSpan.FromSeconds(10));
Check(dedup.TryAccept("r1", now), "first request rejected");
Check(!dedup.TryAccept("r1", now.AddSeconds(1)), "duplicate accepted");
Check(dedup.TryAccept("r2", now), "second request rejected");
Check(!dedup.TryAccept("r3", now), "dedup limit not enforced");
Check(dedup.TryAccept("r1", now.AddSeconds(11)), "expired request not released");
Console.WriteLine("PASS: command protocol and bounded TTL dedup");

var item = new DreadDelusionCompanion.Domain.QuickSlotItem("instance", "item", "Potion", "Common", 2, "icon");
var slotsA = DreadDelusionCompanion.Domain.QuickSlotSnapshot.Create(new DreadDelusionCompanion.Domain.QuickSlotItem?[] { item, null, null, null, null, null }, 0, 1);
var slotsB = DreadDelusionCompanion.Domain.QuickSlotSnapshot.Create(new DreadDelusionCompanion.Domain.QuickSlotItem?[] { item with { }, null, null, null, null, null }, 0, 99);
var snapshotA = new DreadDelusionCompanion.Domain.ResourceSnapshot(true, new(10, 20), null, null, slotsA);
var snapshotB = snapshotA with { QuickSlots = slotsB };
Check(DreadDelusionCompanion.Domain.ResourceSnapshotComparer.StructuralEquals(snapshotA, snapshotB), "equal slot contents must compare equal regardless of array and version");
Check(!DreadDelusionCompanion.Domain.ResourceSnapshotComparer.StructuralEquals(snapshotA, snapshotB with { Health = new(9, 20) }), "resource change missed");
Check(!DreadDelusionCompanion.Domain.ResourceSnapshotComparer.StructuralEquals(snapshotA, snapshotB with { QuickSlots = slotsB with { ActiveIndex = 1 } }), "active slot change missed");
Check(!DreadDelusionCompanion.Domain.ResourceSnapshotComparer.StructuralEquals(snapshotA, snapshotB with { QuickSlots = DreadDelusionCompanion.Domain.QuickSlotSnapshot.Create(new DreadDelusionCompanion.Domain.QuickSlotItem?[] { item with { Amount = 1 }, null, null, null, null, null }, 0, 99) }), "item change missed");
Console.WriteLine("PASS: structural snapshot comparison");
