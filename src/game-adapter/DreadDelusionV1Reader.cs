using DreadDelusionCompanion.Domain;

namespace DreadDelusionCompanion.GameAdapter;

internal sealed class DreadDelusionV1Reader
{
    private readonly QuickSlotSpriteProvider _sprites = new();
    private readonly MapSpriteProvider _mapSprites = new();
    private readonly MapLandmarkProvider _mapLandmarks = new();
    private readonly JournalSpriteProvider _journalSprites = new();
    private readonly JournalLabelProvider _journalLabels = new();
    private readonly CardSpriteProvider _cardSprites = new();
    private readonly QuestSnapshotProvider _quests = new();
    private readonly InventorySnapshotProvider _inventory = new();
    private readonly PlayerSnapshotProvider _player = new();
    private GetPlayerMapPos? _playerMapPos;
    private long _version;
    private int _contextId;
    private int _mapContextId;
    private int _journalContextId;
    private int _cardContextId;
    private bool _mapRefreshed;
    private int _mapRefreshAttempts;
    private string? _lastMapOpenSignature;
    private int _lastMapCompass = -1;
    private bool _mapReadLogged;

    public void ClearContext() { _sprites.Clear(); _mapSprites.Clear(); _mapLandmarks.Clear(); _journalSprites.Clear(); _journalLabels.Clear(); _cardSprites.Clear(); _quests.Clear(); _inventory.Clear(); _player.Clear(); _playerMapPos = null; _contextId = 0; _mapContextId = 0; _journalContextId = 0; _cardContextId = 0; _mapRefreshed = false; _mapRefreshAttempts = 0; }

    /// <summary>
    /// Drops the per-context quick-slot icon cache when the region is not loaded yet. The map
    /// sprite cache is deliberately kept: it is static for the game context and is only cleared on
    /// a real context change or an explicit reset (<see cref="ClearContext"/>). Clearing it here
    /// would re-extract every region sprite on every tick before the save is loaded.
    /// </summary>
    private void ClearQuickSlots() { _sprites.Clear(); }
    public bool Use(DelusionStats component, Protocol.UseCommand command, ResourceSnapshot? current, InventorySnapshot? currentInventory = null)
    {
        var stats = component.characterStats;
        var actions = DelusionPlayerActions.instance;
        var regions = DelusionRegions.instance;
        if (stats == null || actions == null || regions == null || (int)regions.currentMasterRegion == 0 || !actions.CheckIfPlayerActive() || UnityEngine.Time.timeScale == 0f || command.ExpiresAtMs < DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()) return false;
        // "inventory_use" uses a Useables item from the inventory list by its snapshot index
        // (the game's own ConfirmPanel_UseItem -> ConfirmJournalItem -> UseItemFromInv path,
        // called directly without the confirmation panels).
        if (command.Command == Protocol.UseCommand.InventoryUse) return UseInventory(command, currentInventory);
        // "spell_select" is the spell-row equivalent of "quick_select": it only makes the requested
        // spell slot the game's current spell quick slot (no cast).
        if (command.Command == Protocol.UseCommand.SpellSelect) return SelectSpell(stats, command, current);
        var slots = DelusionEquipment.instance?.eqpUseables;
        if (slots == null || slots.Length != 6 || current?.QuickSlots is not { Available: true } state || state.Version != command.StateVersion) return false;
        var item = slots[command.Index];
        if (item == null || item.itemInstanceID != command.InstanceId || item.item?.itemID != command.ItemId) return false;
        if ((int)stats.itemQuickSlot != command.Index)
        {
            var switchMethod = HarmonyLib.AccessTools.Method(typeof(DelusionEquipment), "SwitchItem", Type.EmptyTypes);
            if (switchMethod == null || DelusionEquipment.instance == null) return false;
            for (int i = 0; i < 6 && (int)stats.itemQuickSlot != command.Index; i++) switchMethod.Invoke(DelusionEquipment.instance, null);
        }
        if ((int)stats.itemQuickSlot != command.Index || slots[command.Index]?.itemInstanceID != command.InstanceId || slots[command.Index]?.item?.itemID != command.ItemId) return false;
        // "quick_select" stops here: the slot is now the game's current quick slot (the first tap of a
        // card). "quick_use" additionally uses the item in it (the second tap of the active card).
        if (command.Command == Protocol.UseCommand.Select) return true;
        var use = HarmonyLib.AccessTools.Method(typeof(DelusionPlayerActions), "QuickUseItem", Type.EmptyTypes);
        if (use == null || actions == null) return false;
        use.Invoke(actions, null);
        return true;
    }

    /// <summary>
    /// "spell_select" makes the requested spell slot the game's current spell quick slot
    /// (<c>CharacterStats.spellQuickSlot</c>), mirroring "quick_select" for items: the slot is
    /// switched through <c>DelusionEquipment.SwitchSpell</c> (at most six times) until it matches the
    /// requested index. The command is rejected when the spell snapshot is unavailable, its version
    /// does not match the command's, or the target slot does not hold the expected spell.
    /// </summary>
    private bool SelectSpell(CharacterStats stats, Protocol.UseCommand command, ResourceSnapshot? current)
    {
        var slots = DelusionEquipment.instance?.eqpSpells;
        if (slots == null || slots.Length != SpellSlotSnapshot.SlotCount || current?.SpellSlots is not { Available: true } state || state.Version != command.StateVersion) return false;
        var item = slots[command.Index];
        if (item == null || item.itemInstanceID != command.InstanceId || item.item?.itemID != command.ItemId) return false;
        if ((int)stats.spellQuickSlot != command.Index)
        {
            var switchMethod = HarmonyLib.AccessTools.Method(typeof(DelusionEquipment), "SwitchSpell", Type.EmptyTypes);
            if (switchMethod == null || DelusionEquipment.instance == null) return false;
            for (int i = 0; i < SpellSlotSnapshot.SlotCount && (int)stats.spellQuickSlot != command.Index; i++) switchMethod.Invoke(DelusionEquipment.instance, null);
        }
        return (int)stats.spellQuickSlot == command.Index && slots[command.Index]?.itemInstanceID == command.InstanceId && slots[command.Index]?.item?.itemID == command.ItemId;
    }

    /// <summary>
    /// Uses a Useables inventory item by its snapshot index. Validates the command against the
    /// inventory snapshot version the page sent, then re-reads the live ordered list and checks
    /// the same index still holds the same item id/instance id (index + version, never an
    /// instance-id lookup: distinct stacks share both ids). Calls
    /// <c>DelusionPlayerActions.UseItemFromInv</c> directly, matching the game's confirmed
    /// inventory use without touching the confirmation panels or journal helpers.
    /// </summary>
    private static bool UseInventory(Protocol.UseCommand command, InventorySnapshot? currentInventory)
    {
        try
        {
            if (currentInventory is not { Available: true } state || state.Version != command.StateVersion) return false;
            if (command.Index < 0 || command.Index >= state.Items.Count) return false;
            var expected = state.Items[command.Index];
            if (expected == null || expected.InstanceId != command.InstanceId || expected.ItemId != command.ItemId) return false;
            var live = InventorySnapshotProvider.OrderedUseables(DelusionInventory.instance);
            if (live == null || command.Index >= live.Count) return false;
            var liveItem = live[command.Index];
            if (liveItem == null || liveItem.itemInstanceID != command.InstanceId || liveItem.item?.itemID != command.ItemId) return false;
            var actions = DelusionPlayerActions.instance;
            return actions != null && actions.UseItemFromInv(liveItem);
        }
        catch { return false; }
    }

    public ResourceSnapshot Read(DelusionStats component)
    {
        var stats = component?.characterStats;
        var regions = DelusionRegions.instance;
        if (stats == null || regions == null || (int)regions.currentMasterRegion == 0)
        {
            ClearQuickSlots();
            return ResourceSnapshot.Unavailable;
        }
        int contextId = component!.GetInstanceID();
        if (_contextId != contextId) { _sprites.Clear(); _contextId = contextId; }

        return new ResourceSnapshot(true,
            Value(stats.currentHealth, stats.maxHealth),
            Value(stats.currentMana, stats.maxMana),
            Value(stats.currentStamina, stats.maxStamina),
            ReadSlots(stats),
            ReadSpells(stats));
    }

    private QuickSlotSnapshot ReadSlots(CharacterStats stats)
    {
        try
        {
            var slots = DelusionEquipment.instance?.eqpUseables;
            if (slots == null || slots.Length != 6)
                return QuickSlotSnapshot.Unavailable(++_version, "quick-slot array unavailable");
            var items = new QuickSlotItem?[6];
            for (int i = 0; i < items.Length; i++)
            {
                var item = slots[i];
                if (item == null) continue;
                items[i] = new QuickSlotItem(item.itemInstanceID ?? "", item.item?.itemID ?? "",
                    item.ReturnItemName() ?? "", item.rarity.ToString(), item.amount, item.item?.isStackable ?? false, _sprites.TryGetDataUrl(item));
            }
            int active = (int)stats.itemQuickSlot;
            return QuickSlotSnapshot.Create(items, active is >= 0 and < 6 ? active : null, ++_version);
        }
        catch (Exception)
        {
            return QuickSlotSnapshot.Unavailable(++_version, "quick-slot read failed");
        }
    }

    /// <summary>
    /// Reads the six spell cards (<c>DelusionEquipment.eqpSpells</c>), the active spell quick-slot
    /// (<c>CharacterStats.spellQuickSlot</c>) and the number of slots unlocked by the "Casting"
    /// skill (<c>CharacterStats.casting</c>). The available count follows the game's
    /// <c>CalculateSpellSlots()</c> thresholds: <c>1 + clamp(floor(casting / 10) - 1, 0, 5)</c>
    /// (slot 0 is always open). Icons are read through <see cref="QuickSlotSpriteProvider"/>. Every
    /// game field read is guarded by <c>try/catch</c>; a missing array or a read failure degrades to
    /// <see cref="SpellSlotSnapshot.Unavailable"/>.
    /// </summary>
    private SpellSlotSnapshot ReadSpells(CharacterStats stats)
    {
        try
        {
            var slots = DelusionEquipment.instance?.eqpSpells;
            if (slots == null || slots.Length != SpellSlotSnapshot.SlotCount)
                return SpellSlotSnapshot.Unavailable("spell-slot array unavailable", ++_version);
            var items = new QuickSlotItem?[SpellSlotSnapshot.SlotCount];
            for (int i = 0; i < items.Length; i++)
            {
                var item = slots[i];
                if (item == null) continue;
                items[i] = new QuickSlotItem(item.itemInstanceID ?? "", item.item?.itemID ?? "",
                    item.ReturnItemName() ?? "", item.rarity.ToString(), item.amount, item.item?.isStackable ?? false, _sprites.TryGetDataUrl(item));
            }
            int active = (int)stats.spellQuickSlot;
            float casting = stats.casting?.GetValue() ?? 0f;
            int availableCount = 1 + Math.Clamp((int)Math.Floor(casting / 10f) - 1, 0, 5);
            return SpellSlotSnapshot.Create(items, active, availableCount, ++_version);
        }
        catch (Exception)
        {
            return SpellSlotSnapshot.Unavailable("spell-slot read failed", ++_version);
        }
    }

    private static ResourceValue? Value(float current, Stat maximum)
    {
        if (maximum == null) return null;
        var max = maximum.GetValue();
        return max > 0 && float.IsFinite(current)
            ? new ResourceValue(current, max)
            : null;
    }

    /// <summary>
    /// Reads the map snapshot: cached region sprites + layout, the open/closed state of each
    /// region, the player position and the compass flag. Returns <c>null</c> when the map UI is
    /// unavailable. Every game field read is guarded by <c>try/catch</c>.
    /// </summary>
    /// <param name="includeAssets">
    /// When <c>false</c> (the page already holds the assets for the current cache key) the region and
    /// landmark sprites are not extracted and the provider caches are not touched: only the dynamic
    /// state (open regions/landmarks, player position, compass) is read.
    /// </param>
    public MapSnapshot? ReadMap(DelusionStats component, bool includeAssets = true)
    {
        try
        {
            var mapUI = DelusionBooks.instance?.mapUI;
            if (mapUI == null) return null;
            int contextId = component?.GetInstanceID() ?? 0;
            if (_mapContextId != contextId) { _mapContextId = contextId; _mapRefreshed = false; _mapRefreshAttempts = 0; }
            var snapshot = includeAssets ? _mapSprites.TryRead(mapUI, contextId) : null;
            if (includeAssets && snapshot == null) return null;
            var open = includeAssets ? snapshot!.Open : _mapSprites.ReadOpenState(mapUI);
            // The game only activates the discovered region GameObjects when the map is opened
            // (MapUserInterface.OnEnable -> RefreshData), so before the first open every region is
            // inactive and the page shows "open the map in game". Call RefreshData once per
            // context, as soon as the save is loaded, so the discovered regions are activated
            // without opening the in-game map. Retry a few times while the open list is still empty
            // (the save/map data may not be fully loaded on the first tick). Guarded by try/catch:
            // if the game method is unavailable the previous behaviour (regions appear after the
            // map is opened) is kept.
            var regions = DelusionRegions.instance;
            if (regions != null && (int)regions.currentMasterRegion != 0 && _mapRefreshAttempts < 3
                && (!_mapRefreshed || open.Count == 0))
            {
                _mapRefreshAttempts++;
                try { mapUI.RefreshData(); _mapRefreshed = true; } catch { }
                if (includeAssets)
                {
                    snapshot = _mapSprites.TryRead(mapUI, contextId);
                    if (snapshot == null) return null;
                    open = snapshot.Open;
                }
                else open = _mapSprites.ReadOpenState(mapUI);
            }
            // Landmarks are extracted once per context (after RefreshData has activated the
            // discovered ones) and cached; only their open state is re-read every tick.
            var landmarks = includeAssets
                ? _mapLandmarks.TryRead(mapUI, contextId) ?? Array.Empty<MapLandmarkAsset>()
                : Array.Empty<MapLandmarkAsset>();
            var openLandmarks = _mapLandmarks.ReadOpen(mapUI);
            if (_playerMapPos == null) _playerMapPos = UnityEngine.Object.FindObjectOfType<GetPlayerMapPos>();
            double south = _playerMapPos != null ? _playerMapPos.southPercentage : 0;
            double west = _playerMapPos != null ? _playerMapPos.westPercentage : 0;
            int hasCompass = mapUI.hasCompass;
            MapSnapshot result;
            if (includeAssets)
            {
                result = snapshot! with
                {
                    Landmarks = landmarks,
                    OpenLandmarks = openLandmarks,
                    South = south,
                    West = west,
                    HasCompass = hasCompass
                };
            }
            else
            {
                // No assets to send: an asset-less snapshot still carries the dynamic state, so the
                // runtime keeps publishing map_state (the page draws it over its cached assets).
                result = new MapSnapshot(0, 0, Array.Empty<MapRegionAsset>(), Array.Empty<MapLandmarkAsset>(),
                    open, openLandmarks, south, west, hasCompass);
            }
            var openSignature = string.Join(",", result.Open);
            var landmarkSignature = string.Join(",", result.OpenLandmarks);
            if (!_mapReadLogged || openSignature != _lastMapOpenSignature || hasCompass != _lastMapCompass)
            {
                _mapReadLogged = true;
                _lastMapOpenSignature = openSignature;
                _lastMapCompass = hasCompass;
                MapSpriteProvider.Log?.Invoke($"[MAPDIAG] readMap regions={result.Regions.Count} open=[{openSignature}] landmarks={result.Landmarks.Count} openLandmarks=[{landmarkSignature}] south={south:0.####} west={west:0.####} hasCompass={hasCompass}");
            }
            return result;
        }
        catch { return null; }
    }

    /// <summary>
    /// Reads the journal UI assets (the gothic frame + the two tab icons). The art is static for a
    /// game context, so the provider extracts and caches it once; only a real context change (a new
    /// <see cref="DelusionStats"/> instance) re-extracts. Returns <c>null</c> while the journal
    /// panels are unavailable.
    /// </summary>
    public JournalSnapshot? ReadJournal(DelusionStats component, bool includeAssets = true)
    {
        try
        {
            var panels = DelusionCharPanels.instance;
            if (panels == null) return null;
            int contextId = component?.GetInstanceID() ?? 0;
            if (_journalContextId != contextId) _journalContextId = contextId;
            // The page already holds the assets: no extraction, so the provider cache stays untouched.
            if (!includeAssets) return null;
            return _journalSprites.TryRead(panels, contextId);
        }
        catch { return null; }
    }

    /// <summary>
    /// Reads the localized captions of the companion's first tab ("Spells" / "Usables") from the
    /// game's own localization. The strings are static for a game context, so the provider extracts
    /// and caches them once; only a real context change re-extracts. Returns <c>null</c> while the
    /// equipment panel or the localization table is unavailable (the page keeps its English
    /// fallback).
    /// </summary>
    public JournalLabels? ReadJournalLabels(DelusionStats component, bool includeAssets = true)
    {
        try
        {
            var panels = DelusionCharPanels.instance;
            if (panels == null) return null;
            int contextId = component?.GetInstanceID() ?? 0;
            // The page already holds the labels: no extraction, so the provider cache stays untouched.
            if (!includeAssets) return null;
            return _journalLabels.TryRead(panels, contextId);
        }
        catch { return null; }
    }

    /// <summary>
    /// Reads the inventory-card UI assets (the inventory-page card border <c>DarkPaperHighlight</c>,
    /// the active highlight <c>testButton_Selected</c> and the empty placeholder <c>IconUsable</c>).
    /// The art is static for a game context, so the provider extracts and caches it once; only a
    /// real context change (a new <see cref="DelusionStats"/> instance) re-extracts. Returns
    /// <c>null</c> while the inventory panel is unavailable.
    /// </summary>
    public CardSnapshot? ReadCards(DelusionStats component, bool includeAssets = true)
    {
        try
        {
            var panels = DelusionCharPanels.instance;
            if (panels == null) return null;
            int contextId = component?.GetInstanceID() ?? 0;
            if (_cardContextId != contextId) _cardContextId = contextId;
            // The page already holds the assets: no extraction, so the provider cache stays untouched.
            if (!includeAssets) return null;
            return _cardSprites.TryRead(panels, contextId);
        }
        catch { return null; }
    }

    /// <summary>
    /// Reads the active (incomplete) quests from the game journal. The quest icon cache is managed
    /// by the provider per game context (the reader context reset clears it).
    /// </summary>
    public QuestSnapshot ReadQuests(DelusionStats component) => _quests.Read(component);

    /// <summary>
    /// Reads the Useables inventory items (game order) and their icons through the shared
    /// quick-slot sprite cache.
    /// </summary>
    public InventorySnapshot ReadInventory(DelusionStats component) => _inventory.Read(component, _sprites);

    /// <summary>
    /// Reads the Character stats page (3 top cards + 8 skill stat rows). The provider refreshes the
    /// 11 game slots once per context and manages its own per-context cache; icons go through the
    /// shared quick-slot sprite cache.
    /// </summary>
    public PlayerSnapshot ReadPlayer(DelusionStats component) => _player.Read(component, _sprites);

    /// <summary>
    /// One-shot diagnostic used to derive the (southPercentage, westPercentage) to container
    /// coordinate mapping. Returns <c>null</c> until the map has been opened at least once
    /// (before that the percentages are 0 and the icon is not positioned).
    /// </summary>
    public string? MapDiagnostics(DelusionStats component)
    {
        try
        {
            var mapUI = DelusionBooks.instance?.mapUI;
            if (mapUI == null) return null;
            if (_playerMapPos == null) _playerMapPos = UnityEngine.Object.FindObjectOfType<GetPlayerMapPos>();
            var pos = _playerMapPos;
            if (pos == null) return null;
            if (pos.southPercentage == 0 && pos.westPercentage == 0) return null;
            var sb = new System.Text.StringBuilder();
            sb.Append($"[MAPDIAG] south={pos.southPercentage} west={pos.westPercentage}");
            sb.Append($" playerWorld={Fmt(pos.playerPosWorld)} playerLocal={Fmt(pos.playerPosLocal)}");
            var icon = mapUI.playerIconRect;
            if (icon != null)
            {
                sb.Append($" iconPos={Fmt(icon.anchoredPosition)} iconAnchorMin={Fmt(icon.anchorMin)} iconAnchorMax={Fmt(icon.anchorMax)}");
                sb.Append($" iconPivot={Fmt(icon.pivot)} iconSize={Fmt(icon.sizeDelta)}");
                sb.Append($" iconParent={(icon.parent != null ? icon.parent.name : "<null>")}");
            }
            var container = mapUI.mapFullTransform;
            if (container != null) sb.Append($" containerRect={Fmt(container.rect)} containerSize={Fmt(container.sizeDelta)}");
            foreach (var name in new[] { "North_MapBounds", "South_MapBounds", "West_MapBounds", "East_MapBounds" })
            {
                var go = GetMember(pos, name) as UnityEngine.GameObject;
                if (go != null) sb.Append($" {name}={Fmt(go.transform.position)}");
            }
            // Region layout: the regions may be children of intermediate containers, so log the
            // parent chain and the region centre in Map_Full's local space.
            foreach (var name in new[] { "hallow", "endless", "clockwork", "other" })
            {
                var go = GetMember(mapUI, name) as UnityEngine.GameObject;
                var rt = go?.GetComponent<UnityEngine.RectTransform>();
                if (rt != null) sb.Append($" {name}:parent={(rt.parent != null ? rt.parent.name : "<null>")} rect={Fmt(rt.rect)} pos={Fmt(rt.anchoredPosition)} size={Fmt(rt.sizeDelta)} scale={Fmt(rt.localScale)}");
            }
            foreach (var name in new[] { "hallowMid", "hallowSouth" })
            {
                var go = GetMember(mapUI, name) as UnityEngine.GameObject;
                var rt = go?.GetComponent<UnityEngine.RectTransform>();
                if (rt == null) continue;
                sb.Append($" {name}:parent={(rt.parent != null ? rt.parent.name : "<null>")} world={Fmt(rt.position)}");
                if (container != null) sb.Append($" localInContainer={Fmt(container.InverseTransformPoint(rt.position))}");
            }
            return sb.ToString();
        }
        catch { return null; }
    }

    private static object? GetMember(object obj, string name)
    {
        var type = obj.GetType();
        var property = type.GetProperty(name, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
        if (property != null) return property.GetValue(obj);
        var field = type.GetField(name, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
        return field?.GetValue(obj);
    }

    private static string Fmt(UnityEngine.Vector2 v) => $"({v.x:0.###},{v.y:0.###})";
    private static string Fmt(UnityEngine.Vector3 v) => $"({v.x:0.###},{v.y:0.###},{v.z:0.###})";
    private static string Fmt(UnityEngine.Rect r) => $"({r.x:0.###},{r.y:0.###},{r.width:0.###},{r.height:0.###})";
}
