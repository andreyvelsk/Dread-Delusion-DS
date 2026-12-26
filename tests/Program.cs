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

var now = DateTimeOffset.UtcNow;
var json = "{\"v\":1,\"type\":\"command\",\"command\":\"quick_use\",\"requestId\":\"r1\",\"index\":2,\"itemId\":\"potion\",\"instanceId\":\"instance\",\"stateVersion\":4}";
Check(DreadDelusionCompanion.Protocol.UseCommand.TryParse(json, out var command), "valid command rejected");
Check(command!.Command == "quick_use" && command.Index == 2 && command.StateVersion == 4, "command fields lost");
Check(!DreadDelusionCompanion.Protocol.UseCommand.TryParse(json.Replace("\"index\":2", "\"index\":6"), out _), "bad index accepted");
// The two-step interaction sends "quick_select" (make the slot active) and "quick_use" (use it).
var selectJson = json.Replace("\"quick_use\"", "\"quick_select\"");
Check(DreadDelusionCompanion.Protocol.UseCommand.TryParse(selectJson, out var selectCommand), "quick_select rejected");
Check(selectCommand!.Command == "quick_select" && selectCommand.Index == 2, "quick_select fields lost");
// The spell row sends "spell_select" (make the spell slot active) with the same guard.
var spellJson = json.Replace("\"quick_use\"", "\"spell_select\"");
Check(DreadDelusionCompanion.Protocol.UseCommand.TryParse(spellJson, out var spellCommand), "spell_select rejected");
Check(spellCommand!.Command == "spell_select" && spellCommand.Index == 2, "spell_select fields lost");
Check(!DreadDelusionCompanion.Protocol.UseCommand.TryParse(json.Replace("\"quick_use\"", "\"quick_drop\""), out _), "unknown command accepted");
var dedup = new DreadDelusionCompanion.Protocol.CommandDeduplicator(2, TimeSpan.FromSeconds(10));
Check(dedup.TryAccept("r1", now), "first request rejected");
Check(!dedup.TryAccept("r1", now.AddSeconds(1)), "duplicate accepted");
Check(dedup.TryAccept("r2", now), "second request rejected");
Check(!dedup.TryAccept("r3", now), "dedup limit not enforced");
Check(dedup.TryAccept("r1", now.AddSeconds(11)), "expired request not released");
Console.WriteLine("PASS: command protocol and bounded TTL dedup");

var item = new DreadDelusionCompanion.Domain.QuickSlotItem("instance", "item", "Potion", "Common", 2, true, "icon");
var slotsA = DreadDelusionCompanion.Domain.QuickSlotSnapshot.Create(new DreadDelusionCompanion.Domain.QuickSlotItem?[] { item, null, null, null, null, null }, 0, 1);
var slotsB = DreadDelusionCompanion.Domain.QuickSlotSnapshot.Create(new DreadDelusionCompanion.Domain.QuickSlotItem?[] { item with { }, null, null, null, null, null }, 0, 99);
var snapshotA = new DreadDelusionCompanion.Domain.ResourceSnapshot(true, new(10, 20), null, null, slotsA);
var snapshotB = snapshotA with { QuickSlots = slotsB };
Check(DreadDelusionCompanion.Domain.ResourceSnapshotComparer.StructuralEquals(snapshotA, snapshotB), "equal slot contents must compare equal regardless of array and version");
Check(DreadDelusionCompanion.Domain.ResourceSnapshotComparer.StructuralEquals(snapshotA, snapshotB with { Health = new(9, 20) }), "a health-only change must not require a publication");
Check(DreadDelusionCompanion.Domain.ResourceSnapshotComparer.StructuralEquals(snapshotA, snapshotB with { Magic = new(3, 20), Stamina = new(1, 20) }), "a magic/stamina-only change must not require a publication");
Check(!DreadDelusionCompanion.Domain.ResourceSnapshotComparer.StructuralEquals(snapshotA, snapshotB with { QuickSlots = slotsB with { ActiveIndex = 1 } }), "active slot change missed");
Check(!DreadDelusionCompanion.Domain.ResourceSnapshotComparer.StructuralEquals(snapshotA, snapshotB with { QuickSlots = DreadDelusionCompanion.Domain.QuickSlotSnapshot.Create(new DreadDelusionCompanion.Domain.QuickSlotItem?[] { item with { Amount = 1 }, null, null, null, null, null }, 0, 99) }), "item change missed");
Console.WriteLine("PASS: structural snapshot comparison");
