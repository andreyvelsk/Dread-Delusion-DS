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
    private MapSnapshot? _lastMapAssets;
    private MapSnapshot? _lastMapState;
    private int _mapEpoch = -1;
    private int _mapStateEpoch = -1;
    private bool _mapStateLogged;
    private bool _mapOpenLogged;
    private string? _lastPublishMapSignature;
    private bool _publishMapNullLogged;
    private long _sequence;
    private long _version;
    public ResourceSnapshot? Last => _last;

    /// <summary>Optional one-shot diagnostic sink (set by the plugin) for confirming map sends.</summary>
    internal static System.Action<string>? Log;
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

    /// <summary>
    /// Publishes the map snapshot. The static assets (<c>map_assets</c>) are sent once (and again
    /// after a reconnect); the dynamic state (<c>map_state</c>) is sent when it changes and is also
    /// re-sent after a reconnect, so a reloaded page restores the open regions and player position
    /// instead of showing "open the map in game". Both use the outgoing queue so they never clobber
    /// the latest <c>dd_state</c> snapshot.
    /// </summary>
    public void PublishMap(MapSnapshot? snapshot)
    {
        if (snapshot == null || snapshot.Regions.Count == 0)
        {
            LogPublishMap(null, false, false);
            return;
        }
        int epoch = _transport.ConnectionEpoch;
        bool assetsSent = false;
        if (_lastMapAssets == null || epoch != _mapEpoch || !MapSnapshotComparer.AssetsEqual(snapshot, _lastMapAssets))
        {
            _lastMapAssets = snapshot;
            _mapEpoch = epoch;
            var assetsMessage = StateSerializer.SerializeMapAssets(snapshot);
            _transport.Send(assetsMessage);
            long assetsTotal = 0;
            foreach (var region in snapshot.Regions)
            {
                var assetMessage = StateSerializer.SerializeMapAsset(region.Id, region.Icon);
                assetsTotal += assetMessage.Length;
                _transport.Send(assetMessage);
            }
            assetsSent = true;
            Log?.Invoke($"[MAPSEND] map_assets len={assetsMessage.Length} regions={snapshot.Regions.Count} assetsTotal={assetsTotal} epoch={epoch}");
        }
        bool stateChanged = !MapSnapshotComparer.StateEquals(snapshot, _lastMapState);
        bool stateReconnect = _lastMapState != null && epoch != _mapStateEpoch;
        bool stateSent = false;
        if (stateChanged || stateReconnect)
        {
            _lastMapState = snapshot;
            _mapStateEpoch = epoch;
            var stateMessage = StateSerializer.SerializeMapState(snapshot);
            _transport.Send(stateMessage);
            stateSent = true;
            if (stateReconnect) Log?.Invoke($"[MAPSEND] map_state resend epoch={epoch} open={snapshot.Open.Count}");
            else if (!_mapStateLogged) { _mapStateLogged = true; Log?.Invoke($"[MAPSEND] map_state len={stateMessage.Length} open={snapshot.Open.Count}"); }
            else if (!_mapOpenLogged && snapshot.Open.Count > 0) { _mapOpenLogged = true; Log?.Invoke($"[MAPSEND] map_state open={string.Join(",", snapshot.Open)}"); }
        }
        LogPublishMap(snapshot, assetsSent, stateSent);
    }

    /// <summary>
    /// One-shot diagnostic: logs the map publish state when it changes (or when assets/state are
    /// actually sent), so the "before/after opening the map" transition is visible without
    /// flooding the log on every tick.
    /// </summary>
    private void LogPublishMap(MapSnapshot? snapshot, bool assetsSent, bool stateSent)
    {
        if (snapshot == null)
        {
            if (_publishMapNullLogged) return;
            _publishMapNullLogged = true;
            Log?.Invoke("[MAPDIAG] publishMap snapshot=null assetsSent=False assetsRegions=0 stateSent=False open=[]");
            return;
        }
        _publishMapNullLogged = false;
        var signature = $"{string.Join(",", snapshot.Open)}|{snapshot.Regions.Count}";
        bool changed = signature != _lastPublishMapSignature;
        if (!changed && !assetsSent && !stateSent) return;
        _lastPublishMapSignature = signature;
        Log?.Invoke($"[MAPDIAG] publishMap assetsSent={assetsSent} assetsRegions={snapshot.Regions.Count} stateSent={stateSent} open=[{string.Join(",", snapshot.Open)}]");
    }
}
