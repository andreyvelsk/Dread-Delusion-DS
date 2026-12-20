using System.Collections.Concurrent;
using System.Text.Json;
using DreadDelusionCompanion.Domain;
using DreadDelusionCompanion.Protocol;
using DreadDelusionCompanion.Transport;

namespace DreadDelusionCompanion.Application;

internal sealed class CompanionRuntime
{
    private readonly TcpLineClient _transport;
    private readonly ConcurrentQueue<UseCommand> _commands = new();
    private readonly CommandDeduplicator _dedup = new(32, TimeSpan.FromSeconds(10));
    private ResourceSnapshot? _last;
    private long _sequence;
    private long _version;
    private volatile bool _dirty;
    public ResourceSnapshot? Last => _last;
    public bool Dirty => _dirty;
    public void ClearDirty() => _dirty = false;
    public CompanionRuntime(TcpLineClient transport) { _transport = transport; Publish(ResourceSnapshot.Unavailable); }
    public void Receive(string line)
    {
        if (!UseCommand.TryParse(line, out var command) || command!.ExpiresAtMs < DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()) return;
        if (_commands.Count < 32 && _dedup.TryAccept(command.RequestId, DateTimeOffset.UtcNow)) _commands.Enqueue(command);
    }
    public void Process(Func<UseCommand, bool> handler)
    {
        if (!_commands.TryDequeue(out var command)) return;
        bool ok = false;
        try { ok = handler(command); } catch { }
        // Force the next read so the page sees the result of the command without waiting for the read window.
        _dirty = true;
        _transport.Send(JsonSerializer.Serialize(new { v = 1, type = "command_result", requestId = command.RequestId, ok, reason = ok ? (string?)null : "rejected" }));
    }
    public void Publish(ResourceSnapshot snapshot)
    {
        if (ResourceSnapshotComparer.StructuralEquals(snapshot, _last)) return;
        if (_last == null || !ResourceSnapshotComparer.QuickSlotsEqual(snapshot.QuickSlots, _last.QuickSlots)) _version++;
        snapshot = snapshot with { QuickSlots = snapshot.QuickSlots with { Version = _version } };
        _last = snapshot;
        _transport.Publish(StateSerializer.Serialize(snapshot, ++_sequence));
    }
}
