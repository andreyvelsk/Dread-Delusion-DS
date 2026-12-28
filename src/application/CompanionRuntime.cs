using System.Collections.Concurrent;
using System.Collections.Generic;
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
    private JournalLabels? _lastJournalLabels;
    private CardSnapshot? _lastCards;
    private QuestSnapshot? _lastQuests;
    private InventorySnapshot? _lastInventory;
    private PlayerSnapshot? _lastPlayer;
    private int _mapEpoch = -1;
    private int _mapStateEpoch = -1;
    private int _journalEpoch = -1;
    private int _journalLabelsEpoch = -1;
    private int _cardsEpoch = -1;
    private int _questsEpoch = -1;
    private int _inventoryEpoch = -1;
    private int _playerEpoch = -1;
    private bool _publishJournalNullLogged;
    private bool _publishCardsNullLogged;
    private bool _mapStateLogged;
    private bool _mapOpenLogged;
    private string? _lastPublishMapSignature;
    private bool _publishMapNullLogged;
    private long _sequence;
    private long _version;
    private long _spellVersion;
    private long _inventoryVersion;
    private long _playerVersion;
    private readonly string _assetCacheKey;
    private readonly int _assetsGraceMs;
    private readonly object _assetsGate = new();
    private readonly HashSet<string> _pageHave = new(StringComparer.Ordinal);
    private string? _pageCacheKey;
    private bool _assetsHelloReceived;
    private int _assetsEpoch = -1;
    private long _connectedAtMs;
    public ResourceSnapshot? Last => _last;
    public InventorySnapshot? LastInventory => _lastInventory;
    public PlayerSnapshot? LastPlayer => _lastPlayer;

    /// <summary>Optional one-shot diagnostic sink (set by the plugin) for confirming map sends.</summary>
    internal static System.Action<string>? Log;
    /// <param name="assetCacheKey">Static-asset cache key advertised to the page; defaults to <see cref="AssetCache.Current"/>.</param>
    /// <param name="assetsGraceMs">
    /// How long to wait for the page's <c>assets_hello</c> after a (re)connect before sending the
    /// assets anyway (old pages do not send it). Zero by default, so callers that never see a hello
    /// keep the previous behaviour.
    /// </param>
    public CompanionRuntime(TcpLineClient transport, string? assetCacheKey = null, int assetsGraceMs = 0)
    {
        _transport = transport;
        _assetCacheKey = assetCacheKey ?? AssetCache.Current;
        _assetsGraceMs = assetsGraceMs > 0 ? assetsGraceMs : 0;
        _connectedAtMs = Environment.TickCount64;
        Publish(ResourceSnapshot.Unavailable);
    }
    public void Receive(string line)
    {
        try
        {
            if (AssetsHello.TryParse(line, out var hello) && hello != null)
            {
#if DEBUG
                bool pageReloaded;
#endif
                lock (_assetsGate)
                {
                    EnsureAssetConnectionStateLocked();
#if DEBUG
                    // DEBUG-only development aid: a second hello on the same bridge connection means
                    // the WebView reloaded its page while the game link stayed up
                    // (tools/hot-reload-companion.sh). The new page has empty in-memory state, so
                    // forget the dynamic publish caches and let the next tick re-send dd_state,
                    // map_state and quest_state. Static assets stay gated by assets_hello (the page
                    // hydrates them from IndexedDB). Release builds do not include this path.
                    pageReloaded = _assetsHelloReceived;
#endif
                    _pageCacheKey = hello.CacheKey;
                    _pageHave.Clear();
                    foreach (var kind in hello.Have) _pageHave.Add(kind);
                    _assetsHelloReceived = true;
                }
#if DEBUG
                if (pageReloaded)
                {
                    _last = null;
                    _lastMapState = null;
                    _lastQuests = null;
                    _lastInventory = null;
                    _lastPlayer = null;
                    _lastJournalLabels = null;
                    Log?.Invoke("[HOTRELOAD] assets_hello on the same connection: dynamic state will be resent");
                }
#endif
                return;
            }
        }
        catch { }
        if (!UseCommand.TryParse(line, out var command) || command!.ExpiresAtMs < DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()) return;
        if (_commands.Count < 32 && _dedup.TryAccept(command.RequestId, DateTimeOffset.UtcNow)) _commands.Enqueue(command);
    }

    /// <summary>
    /// Drops the handshake state when the transport reconnects (a reloaded page must announce
    /// itself again). Idempotent; publishing is not affected.
    /// </summary>
    private void EnsureAssetConnectionState()
    {
        lock (_assetsGate) EnsureAssetConnectionStateLocked();
    }

    private void EnsureAssetConnectionStateLocked()
    {
        int epoch = _transport.ConnectionEpoch;
        if (epoch == _assetsEpoch) return;
        _assetsEpoch = epoch;
        _assetsHelloReceived = false;
        _pageCacheKey = null;
        _pageHave.Clear();
        _connectedAtMs = Environment.TickCount64;
    }

    /// <summary>
    /// Whether the static assets of the given group (<c>map</c>/<c>journal</c>/<c>cards</c>) must be
    /// extracted and sent to the page. When the page announced a matching key and already holds the
    /// group they are skipped; when it has not announced itself yet the assets wait for the grace
    /// period and then are sent (old pages never send <c>assets_hello</c>). Unknown groups are
    /// always sent.
    /// </summary>
    public bool ShouldSendAssets(string kind)
    {
        string? normalized = kind switch
        {
            "map" => "map",
            "journal" => "journal",
            "cards" => "cards",
            _ => null
        };
        if (normalized == null) return true;
        lock (_assetsGate)
        {
            EnsureAssetConnectionStateLocked();
            if (_assetsHelloReceived)
                return !(string.Equals(_pageCacheKey, _assetCacheKey, StringComparison.Ordinal) && _pageHave.Contains(normalized));
            return Environment.TickCount64 - _connectedAtMs >= _assetsGraceMs;
        }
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
        if (ResourceSnapshotComparer.StructuralEquals(snapshot, _last))
        {
            // Slots (and play) are unchanged: nothing is serialized or sent. A resource-only
            // change (health/magic/stamina) is still remembered so the next real change publishes
            // the freshest values, but the published slot versions stay untouched.
            if (_last != null && !ReferenceEquals(_last, snapshot))
                _last = snapshot with { QuickSlots = _last.QuickSlots, SpellSlots = _last.SpellSlots };
            return;
        }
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
        int epoch = _transport.ConnectionEpoch;
        // The page may already hold the static assets for this key: then nothing is extracted (the
        // reader is called with includeAssets=false) or sent, but map_state below is still published.
        bool sendAssets = ShouldSendAssets("map");
        if (snapshot == null || (snapshot.Regions.Count == 0 && sendAssets))
        {
            LogPublishMap(null, false, false);
            return;
        }
        bool assetsSent = false;
        if (sendAssets && (_lastMapAssets == null || epoch != _mapEpoch || !MapSnapshotComparer.AssetsEqual(snapshot, _lastMapAssets)))
        {
            _lastMapAssets = snapshot;
            _mapEpoch = epoch;
            var assetsMessage = StateSerializer.SerializeMapAssets(snapshot, _assetCacheKey);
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
    /// Publishes the journal UI assets (the gothic frame + the two tab icons) and the localized
    /// section captions. The sprites are static, so they are sent once and re-sent after a reconnect
    /// (so a reloaded page restores the frame) and are gated by the page's static-asset cache. The
    /// captions are dynamic: they are sent in a separate <c>journal_labels</c> message whenever the
    /// strings change (a language switch in the game menu) and after a reconnect, even when the
    /// static journal sprites are skipped because the page already has them cached. Both are sent
    /// through the outgoing queue like the map assets, so they never clobber the latest
    /// <c>dd_state</c> snapshot.
    /// </summary>
    public void PublishJournal(JournalSnapshot? snapshot, JournalLabels? labels = null)
    {
        int epoch = _transport.ConnectionEpoch;
        if (labels != null)
        {
            bool labelsChanged = !LabelsEqual(labels, _lastJournalLabels);
            bool labelsReconnect = _lastJournalLabels != null && epoch != _journalLabelsEpoch;
            if (labelsChanged || labelsReconnect)
            {
                _lastJournalLabels = labels;
                _journalLabelsEpoch = epoch;
                _transport.Send(StateSerializer.SerializeJournalLabels(labels));
            }
        }
        if (snapshot == null || snapshot.Frame.Length == 0 || snapshot.Tabs.Count == 0)
        {
            if (_publishJournalNullLogged) return;
            _publishJournalNullLogged = true;
            Log?.Invoke("[JOURNALDIAG] publishJournal snapshot=null");
            return;
        }
        _publishJournalNullLogged = false;
        if (_lastJournal != null && epoch == _journalEpoch) return;
        if (!ShouldSendAssets("journal")) return;
        _lastJournal = snapshot;
        _journalEpoch = epoch;
        var assetsMessage = StateSerializer.SerializeJournalAssets(snapshot, _assetCacheKey, labels ?? _lastJournalLabels);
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
            if (string.IsNullOrEmpty(tab.ActiveIcon)) continue;
            var activeMessage = StateSerializer.SerializeJournalAsset(tab.ActiveId, tab.ActiveIcon);
            total += activeMessage.Length;
            _transport.Send(activeMessage);
        }
        var sentIds = new HashSet<string>(StringComparer.Ordinal) { "frame" };
        foreach (var tab in snapshot.Tabs)
        {
            sentIds.Add(tab.Id);
            if (!string.IsNullOrEmpty(tab.ActiveIcon)) sentIds.Add(tab.ActiveId);
        }
        var subTabs = snapshot.SubTabs ?? Array.Empty<JournalTabAsset>();
        foreach (var subTab in subTabs)
        {
            if (subTab == null || string.IsNullOrEmpty(subTab.Id) || !sentIds.Add(subTab.Id)) continue;
            var subTabMessage = StateSerializer.SerializeJournalAsset(subTab.Id, subTab.Icon);
            total += subTabMessage.Length;
            _transport.Send(subTabMessage);
        }
        var decor = snapshot.Decor ?? Array.Empty<JournalTabAsset>();
        if (decor.Count > 0)
        {
            foreach (var asset in decor)
            {
                if (asset == null || string.IsNullOrEmpty(asset.Id) || !sentIds.Add(asset.Id)) continue;
                var decorMessage = StateSerializer.SerializeJournalAsset(asset.Id, asset.Icon);
                total += decorMessage.Length;
                _transport.Send(decorMessage);
            }
        }
        Log?.Invoke($"[JOURNALSEND] journal_assets frame={snapshot.FrameWidth}x{snapshot.FrameHeight} tabs={snapshot.Tabs.Count} subtabs={subTabs.Count} total={total} epoch={epoch}");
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
        if (!ShouldSendAssets("cards")) return;
        _lastCards = snapshot;
        _cardsEpoch = epoch;
        var assetsMessage = StateSerializer.SerializeCardAssets(snapshot, _assetCacheKey);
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
    /// Publishes the active quest log state. Sent when the structural snapshot changes and re-sent
    /// after a reconnect; the first call always sends. There is no asset-group gating.
    /// </summary>
    public void PublishQuests(QuestSnapshot? snapshot)
    {
        snapshot ??= QuestSnapshot.Unavailable("quest state unavailable");
        int epoch = _transport.ConnectionEpoch;
        bool changed = !QuestSnapshotComparer.StructuralEquals(snapshot, _lastQuests);
        bool reconnect = _lastQuests != null && epoch != _questsEpoch;
        if (!changed && !reconnect) return;
        bool first = _lastQuests == null;
        _lastQuests = snapshot;
        _questsEpoch = epoch;
        var message = StateSerializer.SerializeQuestState(snapshot);
        _transport.Send(message);
        if (reconnect) Log?.Invoke($"[QUESTSEND] quest_state resend epoch={epoch} available={snapshot.Available} quests={snapshot.Quests.Count} len={message.Length}");
        else if (first) Log?.Invoke($"[QUESTSEND] quest_state len={message.Length} available={snapshot.Available} quests={snapshot.Quests.Count} epoch={epoch}");
    }

    /// <summary>
    /// Publishes the Useables inventory state. Sent when the structural snapshot changes and
    /// re-sent after a reconnect; the first call always sends. The published version grows only
    /// when the snapshot first appears or its content changes, so a reconnect resends the same
    /// version. There is no asset-group gating.
    /// </summary>
    public void PublishInventory(InventorySnapshot? snapshot)
    {
        snapshot ??= InventorySnapshot.Unavailable("inventory unavailable");
        int epoch = _transport.ConnectionEpoch;
        bool changed = !InventorySnapshotComparer.StructuralEquals(snapshot, _lastInventory);
        bool reconnect = _lastInventory != null && epoch != _inventoryEpoch;
        if (!changed && !reconnect) return;
        bool first = _lastInventory == null;
        if (_lastInventory == null || changed) _inventoryVersion++;
        var published = snapshot with { Version = _inventoryVersion };
        _lastInventory = published;
        _inventoryEpoch = epoch;
        var message = StateSerializer.SerializeInventoryState(published);
        _transport.Send(message);
        if (reconnect) Log?.Invoke($"[INVSEND] inventory_state resend epoch={epoch} available={published.Available} version={published.Version} items={published.Items.Count} len={message.Length}");
        else if (first) Log?.Invoke($"[INVSEND] inventory_state len={message.Length} available={published.Available} version={published.Version} items={published.Items.Count} epoch={epoch}");
        else Log?.Invoke($"[INVSEND] inventory_state changed version={published.Version} available={published.Available} items={published.Items.Count} len={message.Length}");
    }

    /// <summary>
    /// Publishes the Character stats page state. Sent when the structural snapshot changes and
    /// re-sent after a reconnect; the first call always sends. The published version grows only
    /// when the snapshot first appears or its content changes, so a reconnect resends the same
    /// version. There is no asset-group gating.
    /// </summary>
    public void PublishPlayer(PlayerSnapshot? snapshot)
    {
        snapshot ??= PlayerSnapshot.Unavailable("player stats unavailable");
        int epoch = _transport.ConnectionEpoch;
        bool changed = !PlayerSnapshotComparer.StructuralEquals(snapshot, _lastPlayer);
        bool reconnect = _lastPlayer != null && epoch != _playerEpoch;
        if (!changed && !reconnect) return;
        bool first = _lastPlayer == null;
        if (_lastPlayer == null || changed) _playerVersion++;
        var published = snapshot with { Version = _playerVersion };
        _lastPlayer = published;
        _playerEpoch = epoch;
        var message = StateSerializer.SerializePlayerState(published);
        _transport.Send(message);
        if (reconnect) Log?.Invoke($"[PLAYERSEND] player_state resend epoch={epoch} available={published.Available} version={published.Version} cards={published.Cards.Count} stats={published.Stats.Count} len={message.Length}");
        else if (first) Log?.Invoke($"[PLAYERSEND] player_state len={message.Length} available={published.Available} version={published.Version} cards={published.Cards.Count} stats={published.Stats.Count} epoch={epoch}");
        else Log?.Invoke($"[PLAYERSEND] player_state changed version={published.Version} available={published.Available} cards={published.Cards.Count} stats={published.Stats.Count} len={message.Length}");
    }

    private static bool LabelsEqual(JournalLabels a, JournalLabels? b) =>
        b != null && string.Equals(a.Spells, b.Spells, StringComparison.Ordinal) && string.Equals(a.Usables, b.Usables, StringComparison.Ordinal);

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
