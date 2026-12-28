using System.Reflection;
using BepInEx;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using DreadDelusionCompanion.Application;
using DreadDelusionCompanion.GameAdapter;
using DreadDelusionCompanion.Protocol;
using DreadDelusionCompanion.Transport;

namespace DreadDelusionCompanion;

[BepInPlugin(PluginId, PluginName, PluginVersion)]
public sealed class CompanionPlugin : BasePlugin
{
    public const string PluginId = "dreaddelusion.companion";
    public const string PluginName = "Dread Delusion Companion";

    /// <summary>
    /// Plugin version. It is part of the static-asset cache key (<see cref="AssetCache"/>), so a
    /// companion update invalidates the page's IndexedDB cache instead of piling new groups on top
    /// of the old ones.
    /// </summary>
    public const string PluginVersion = "0.10.0";

    private static CompanionPlugin? _instance;
    private TcpLineClient? _transport;
    private CompanionRuntime? _runtime;
    private readonly DreadDelusionV1Reader _reader = new();
    private bool _errorLogged;
    private bool _mapErrorLogged;
    private bool _mapDiagLogged;
    private bool _mapAssetsLogged;
    private bool _journalErrorLogged;
    private bool _cardErrorLogged;
    private bool _questErrorLogged;
    private bool _inventoryErrorLogged;
    private bool _playerErrorLogged;
    public override void Load()
    {
        string? token = Environment.GetEnvironmentVariable("DROIDDECK_COMPANION_TOKEN");
        string? portText = Environment.GetEnvironmentVariable("DROIDDECK_COMPANION_PORT");
        if (string.IsNullOrEmpty(token) || token.Contains('\r') || token.Contains('\n')) { Log.LogError("Companion token missing or invalid; transport disabled."); return; }
        int port = 20001;
        if (!string.IsNullOrEmpty(portText) && (!int.TryParse(portText, out port) || port < 1 || port > 65535)) { Log.LogError("Companion port invalid; transport disabled."); return; }
        _transport = new TcpLineClient(port, token, line => _runtime?.Receive(line));
        AssetCache.Current = AssetCache.Key(PluginVersion);
        _runtime = new CompanionRuntime(_transport, AssetCache.Current, assetsGraceMs: 1500);
        _transport.Start();
        _instance = this;
        MapSpriteProvider.Log = message => Log.LogInfo(message);
        JournalSpriteProvider.Log = message => Log.LogInfo(message);
        JournalLabelProvider.Log = message => Log.LogInfo(message);
        CardSpriteProvider.Log = message => Log.LogInfo(message);
        PlayerSnapshotProvider.Log = message => Log.LogInfo(message);
        CompanionRuntime.Log = message => Log.LogInfo(message);
        try
        {
            var method = AccessTools.Method(typeof(DelusionStats), "SlowUpdate") ?? throw new MissingMethodException("DelusionStats.SlowUpdate");
            new Harmony("dreaddelusion.companion").Patch(method, postfix: new HarmonyMethod(typeof(CompanionPlugin).GetMethod(nameof(OnStats), BindingFlags.Static | BindingFlags.NonPublic)));
            var update = AccessTools.Method(typeof(DelusionPlayerActions), "Update") ?? throw new MissingMethodException("DelusionPlayerActions.Update");
            new Harmony("dreaddelusion.companion.commands").Patch(update, postfix: new HarmonyMethod(typeof(CompanionPlugin).GetMethod(nameof(OnUpdate), BindingFlags.Static | BindingFlags.NonPublic)));
            Log.LogInfo("Resource adapter installed; waiting for a loaded region.");
        }
        catch (Exception e) { Log.LogError("Cannot install game adapter: " + e); }
    }
    private static void OnStats(DelusionStats __instance)
    {
        var self = _instance;
        if (self?._runtime == null) return;
        // Decide once per tick whether the page needs each static-asset group: when it announced a
        // matching cache key the sprites are not even extracted (only the dynamic state is read).
        var sendMapAssets = self._runtime.ShouldSendAssets("map");
        var sendJournalAssets = self._runtime.ShouldSendAssets("journal");
        var sendCardAssets = self._runtime.ShouldSendAssets("cards");
        // Read on every game tick so the page always has the freshest values to interpolate.
        // The read is cheap: icons are cached and identical snapshots are not serialized or sent.
        try { self._runtime.Publish(self._reader.Read(__instance)); }
        catch (Exception e) { self._reader.ClearContext(); self._runtime.Publish(DreadDelusionCompanion.Domain.ResourceSnapshot.Unavailable); if (!self._errorLogged) { self.Log.LogError("Game state unavailable: " + e); self._errorLogged = true; } }
        // Map: assets are extracted once and cached; only the open state and player position are
        // re-read each tick. The snapshot is sent only when it changes.
        try
        {
            var map = self._reader.ReadMap(__instance, includeAssets: sendMapAssets);
            self._runtime.PublishMap(map);
            if (!self._mapAssetsLogged && map != null && map.Regions.Count > 0)
            {
                self._mapAssetsLogged = true;
                long total = 0;
                foreach (var region in map.Regions) total += region.Icon.Length;
                self.Log.LogInfo($"[MAPASSETS] regions={map.Regions.Count} container={map.Width}x{map.Height} totalBase64={total}");
            }
        }
        catch (Exception e) { if (!self._mapErrorLogged) { self.Log.LogError("Map state unavailable: " + e); self._mapErrorLogged = true; } }
        // Journal UI assets: the gothic frame and the two tab icons are static, so they are
        // extracted once and only re-sent after a reconnect (the runtime tracks the epoch). The
        // localized section captions ("Spells" / "Usables") are dynamic (they change with the game
        // language), so they are read on every tick and published independently of the asset cache.
        try
        {
            var journal = self._reader.ReadJournal(__instance, includeAssets: sendJournalAssets);
            var labels = self._reader.ReadJournalLabels(__instance);
            self._runtime.PublishJournal(journal, labels);
        }
        catch (Exception e) { if (!self._journalErrorLogged) { self.Log.LogError("Journal assets unavailable: " + e); self._journalErrorLogged = true; } }
        // Inventory-card UI assets: the slot background sprite is static too, so it is extracted
        // once and only re-sent after a reconnect (the runtime tracks the epoch).
        try { self._runtime.PublishCards(self._reader.ReadCards(__instance, includeAssets: sendCardAssets)); }
        catch (Exception e) { if (!self._cardErrorLogged) { self.Log.LogError("Card assets unavailable: " + e); self._cardErrorLogged = true; } }
        // Active quest log state: read on every tick, sent only when it changes (or on reconnect).
        try
        {
            var quests = self._reader.ReadQuests(__instance);
            self._runtime.PublishQuests(quests);
        }
        catch (Exception e) { if (!self._questErrorLogged) { self.Log.LogError("Quest state unavailable: " + e); self._questErrorLogged = true; } }
        // Useables inventory state: read on every tick, sent only when it changes (or on reconnect).
        try
        {
            var inventory = self._reader.ReadInventory(__instance);
            self._runtime.PublishInventory(inventory);
        }
        catch (Exception e) { if (!self._inventoryErrorLogged) { self.Log.LogError("Inventory state unavailable: " + e); self._inventoryErrorLogged = true; } }
        // Character stats page state: read on every tick, sent only when it changes (or on reconnect).
        try
        {
            var player = self._reader.ReadPlayer(__instance);
            self._runtime.PublishPlayer(player);
        }
        catch (Exception e) { if (!self._playerErrorLogged) { self.Log.LogError("Player stats unavailable: " + e); self._playerErrorLogged = true; } }
        if (!self._mapDiagLogged)
        {
            var diag = self._reader.MapDiagnostics(__instance);
            if (diag != null) { self.Log.LogInfo(diag); self._mapDiagLogged = true; }
        }
    }
    private static void OnUpdate()
    {
        var self = _instance;
        if (self?._runtime == null) return;
        var stats = DelusionStats.instance;
        if (stats != null) self._runtime.Process(command => self._reader.Use(stats, command, self._runtime.Last, self._runtime.LastInventory));
    }
    public override bool Unload() { _reader.ClearContext(); _transport?.Dispose(); _instance = null; return true; }
}
