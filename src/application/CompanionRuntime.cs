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
    private JournalSnapshot? _lastJournal;
    private CardSnapshot? _lastCards;
    private int _mapEpoch = -1;
    private int _mapStateEpoch = -1;
    private int _journalEpoch = -1;
    private int _cardsEpoch = -1;
    private bool _publishJournalNullLogged;
    private bool _publishCardsNullLogged;
    private bool _mapStateLogged;
    private bool _mapOpenLogged;
    private string? _lastPublishMapSignature;
    private bool _publishMapNullLogged;
    private long _sequence;
    private long _version;
    private long _spellVersion;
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
        if (_last == null || !ResourceSnapshotComparer.SpellSlotsEqual(snapshot.SpellSlots, _last.SpellSlots)) _spellVersion++;
        snapshot = snapshot with
        {
            QuickSlots = snapshot.QuickSlots with { Version = _version },
            SpellSlots = snapshot.SpellSlots is { } spells ? spells with { Version = _spellVersion } : null
        };
        _last = snapshot;
        _transport.Publish(StateSerializer.Serialize(snapshot, ++_sequence));
    }

    /// <summary>
    /// Publishes the map snapshot. The static assets (<c>map_assets</c> + <c>map_landmarks</c>) are
    /// sent once (and again after a reconnect); the dynamic state (<c>map_state</c>) is sent when it
    /// changes and is also re-sent after a reconnect, so a reloaded page restores the open
    /// regions/landmarks and player position instead of showing "open the map in game". Both use
    /// the outgoing queue so they never clobber the latest <c>dd_state</c> snapshot.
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
            // The parchment background is static too; sent once with the other map assets. It is
            // sent at full resolution, so it is split into ordered chunks (each below the transport
            // line limit) that the page reassembles. Skipped when the sprite is unavailable (the
            // page then falls back to the design-token colour).
            long backgroundLength = 0;
            if (snapshot.Background.Length > 0)
            {
                foreach (var backgroundMessage in StateSerializer.SerializeMapBackgroundChunks(snapshot.Background))
                {
                    backgroundLength += backgroundMessage.Length;
                    _transport.Send(backgroundMessage);
                }
            }
            // The player marker sprite is static too; sent once with the other map assets. Skipped
            // when the sprite is unavailable (the page then keeps its fallback circle).
            long playerIconLength = 0;
            if (snapshot.PlayerIcon.Length > 0)
            {
                var playerIconMessage = StateSerializer.SerializeMapPlayerIcon(snapshot.PlayerIcon, snapshot.PlayerIconW, snapshot.PlayerIconH);
                playerIconLength = playerIconMessage.Length;
                _transport.Send(playerIconMessage);
            }
            // Landmark layout first, then one sprite message per landmark (same split as regions).
            var landmarksMessage = StateSerializer.SerializeMapLandmarks(snapshot);
            _transport.Send(landmarksMessage);
            long landmarksTotal = 0;
            foreach (var landmark in snapshot.Landmarks)
            {
                var landmarkMessage = StateSerializer.SerializeMapLandmark(landmark.Id, landmark.Icon);
                landmarksTotal += landmarkMessage.Length;
                _transport.Send(landmarkMessage);
            }
            assetsSent = true;
            Log?.Invoke($"[MAPSEND] map_assets len={assetsMessage.Length} regions={snapshot.Regions.Count} assetsTotal={assetsTotal} map_background={backgroundLength} map_player_icon={playerIconLength} map_landmarks len={landmarksMessage.Length} landmarks={snapshot.Landmarks.Count} landmarksTotal={landmarksTotal} epoch={epoch}");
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
            if (stateReconnect) Log?.Invoke($"[MAPSEND] map_state resend epoch={epoch} open={snapshot.Open.Count} openLandmarks={snapshot.OpenLandmarks.Count}");
            else if (!_mapStateLogged) { _mapStateLogged = true; Log?.Invoke($"[MAPSEND] map_state len={stateMessage.Length} open={snapshot.Open.Count} openLandmarks={snapshot.OpenLandmarks.Count}"); }
            else if (!_mapOpenLogged && (snapshot.Open.Count > 0 || snapshot.OpenLandmarks.Count > 0)) { _mapOpenLogged = true; Log?.Invoke($"[MAPSEND] map_state open={string.Join(",", snapshot.Open)} openLandmarks={string.Join(",", snapshot.OpenLandmarks)}"); }
        }
        LogPublishMap(snapshot, assetsSent, stateSent);
    }

    /// <summary>
    /// Publishes the journal UI assets (the gothic frame + the two tab icons). They are static, so
    /// they are sent once and re-sent after a reconnect (so a reloaded page restores the frame).
    /// Sent through the outgoing queue like the map assets, so they never clobber the latest
    /// <c>dd_state</c> snapshot.
    /// </summary>
    public void PublishJournal(JournalSnapshot? snapshot)
    {
        if (snapshot == null || snapshot.Frame.Length == 0 || snapshot.Tabs.Count == 0)
        {
            if (_publishJournalNullLogged) return;
            _publishJournalNullLogged = true;
            Log?.Invoke("[JOURNALDIAG] publishJournal snapshot=null");
            return;
        }
        _publishJournalNullLogged = false;
        int epoch = _transport.ConnectionEpoch;
        if (_lastJournal != null && epoch == _journalEpoch) return;
        _lastJournal = snapshot;
        _journalEpoch = epoch;
        var assetsMessage = StateSerializer.SerializeJournalAssets(snapshot);
        _transport.Send(assetsMessage);
        long total = 0;
        var frameMessage = StateSerializer.SerializeJournalAsset("frame", snapshot.Frame);
        total += frameMessage.Length;
        _transport.Send(frameMessage);
        foreach (var tab in snapshot.Tabs)
        {
            var tabMessage = StateSerializer.SerializeJournalAsset(tab.Id, tab.Icon);
            total += tabMessage.Length;
            _transport.Send(tabMessage);
        }
        Log?.Invoke($"[JOURNALSEND] journal_assets frame={snapshot.FrameWidth}x{snapshot.FrameHeight} tabs={snapshot.Tabs.Count} total={total} epoch={epoch}");
    }

    /// <summary>
    /// Publishes the inventory-card UI assets (the slot background sprite). They are static, so they
    /// are sent once and re-sent after a reconnect (so a reloaded page restores the slot
    /// background). Sent through the outgoing queue like the map/journal assets, so they never
    /// clobber the latest <c>dd_state</c> snapshot.
    /// </summary>
    public void PublishCards(CardSnapshot? snapshot)
    {
        if (snapshot == null || snapshot.Sprites.Count == 0)
        {
            if (_publishCardsNullLogged) return;
            _publishCardsNullLogged = true;
            Log?.Invoke("[CARDDIAG] publishCards snapshot=null");
            return;
        }
        _publishCardsNullLogged = false;
        int epoch = _transport.ConnectionEpoch;
        if (_lastCards != null && epoch == _cardsEpoch) return;
        _lastCards = snapshot;
        _cardsEpoch = epoch;
        var assetsMessage = StateSerializer.SerializeCardAssets(snapshot);
        _transport.Send(assetsMessage);
        long total = 0;
        foreach (var asset in snapshot.Sprites)
        {
            var assetMessage = StateSerializer.SerializeCardAsset(asset.Id, asset.Icon);
            total += assetMessage.Length;
            _transport.Send(assetMessage);
        }
        Log?.Invoke($"[CARDSEND] card_assets sprites={snapshot.Sprites.Count} total={total} epoch={epoch}");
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
        var signature = $"{string.Join(",", snapshot.Open)}|{snapshot.Regions.Count}|{snapshot.Landmarks.Count}|{string.Join(",", snapshot.OpenLandmarks)}";
        bool changed = signature != _lastPublishMapSignature;
        if (!changed && !assetsSent && !stateSent) return;
        _lastPublishMapSignature = signature;
        Log?.Invoke($"[MAPDIAG] publishMap assetsSent={assetsSent} assetsRegions={snapshot.Regions.Count} landmarkAssets={snapshot.Landmarks.Count} stateSent={stateSent} open=[{string.Join(",", snapshot.Open)}] openLandmarks=[{string.Join(",", snapshot.OpenLandmarks)}]");
    }
}
