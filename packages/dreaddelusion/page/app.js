(function () {
  "use strict";
  // The inventory cards are two-step: the first tap on a non-active card selects it (quick_select,
  // which makes it the game's current quick slot), the second tap on the active card uses the item
  // (quick_use). The spell row is one-step for now: a tap on a spell card selects it (spell_select,
  // which makes it the game's current spell quick slot). All carry the same identity/version guard
  // so a stale tap is rejected.
  function command(name, index, item, stateVersion) {
    const requestId = (window.crypto && window.crypto.randomUUID) ? window.crypto.randomUUID() : Date.now().toString(36) + Math.random().toString(36).slice(2);
    window.DDBridge.send(JSON.stringify({v: 1, type: "command", command: name, requestId, index, itemId: item.itemId, instanceId: item.instanceId, stateVersion, expiresAtMs: Date.now() + 5000}));
    return requestId;
  }
  function use(index, item, stateVersion) { command("quick_use", index, item, stateVersion); }
  // The first tap on a non-active card selects the slot optimistically. The requestId of the last
  // quick_select is kept so a rejected command (command_result ok:false) can roll the highlight back
  // to the game's actual active slot.
  let pendingSelect = null;
  function select(index, item, stateVersion) { pendingSelect = command("quick_select", index, item, stateVersion); }
  // The spell row is one-step: a tap selects the slot optimistically. The requestId of the last
  // spell_select is kept so a rejected command (command_result ok:false) can roll the highlight back
  // to the game's actual active slot.
  let pendingSpellSelect = null;
  function spellSelect(index, item, stateVersion) { pendingSpellSelect = command("spell_select", index, item, stateVersion); }
  // Inventory -> Useables: the second tap on the already-active card uses the item
  // (inventory_use, carrying the inventory version as the state guard).
  function inventoryUse(index, item, stateVersion) { command("inventory_use", index, item, stateVersion); }
  let latest = { status: "waiting", reason: "", map: null };
  const store = window.DDStore.create(function (state) {
    latest = state;
    window.DDView.render(state, use);
    window.DDInventoryView.render(state, use, select, spellSelect);
    window.DDMapView.render(state.map);
    window.DDJournalView.render(state.journal);
    window.DDQuestView.render(state.quests, state.journal);
    if (window.DDInventoryItemsView) window.DDInventoryItemsView.render(state.inventory, state.journal, inventoryUse);
    if (window.DDPlayerView) window.DDPlayerView.render(state.player, state.journal);
  });
  // A rejected command (command_result ok:false) means the game did not apply it: roll the optimistic
  // highlight back to the game's actual active slot so the row never stays out of sync. Both the
  // equipment row (quick_select) and the spell row (spell_select) carry this fallback.
  store.onCommandResult(function (result) {
    if (result.requestId === pendingSelect) {
      pendingSelect = null;
      if (!result.ok) window.DDInventoryView.rollbackSelection();
      return;
    }
    if (result.requestId !== pendingSpellSelect) return;
    pendingSpellSelect = null;
    if (!result.ok) window.DDInventoryView.rollbackSpellSelection();
  });
  window.DDView.render({ status: "waiting", quickSlots: null });
  window.DDInventoryView.render({ status: "waiting", quickSlots: null, spellSlots: null, cards: null }, use, select, spellSelect);
  window.DDQuestView.render({ available: false, reason: "", quests: [], completed: [] }, null);
  if (window.DDInventoryItemsView) window.DDInventoryItemsView.render({ available: false, reason: "", version: 0, items: [] }, null, inventoryUse);
  if (window.DDPlayerView) window.DDPlayerView.render({ available: false, reason: "", version: 0, cards: [], stats: [] }, null);
  // The game's own font is read from the game files at runtime; when it lands, redraw the map so
  // its canvas label uses it too (the DOM texts pick it up through the CSS variable).
  if (window.DDFont) window.DDFont.load().then(function () { window.DDMapView.render(latest.map); });
  // Static assets (map/journal/cards) are cached in IndexedDB: persist the present groups after a
  // quiet period (a burst of map messages collapses into a single put), and flush immediately when
  // the page is being unloaded. All cache access is best-effort: a missing IndexedDB must not break
  // the page.
  let dirty = false, saveTimer = null;
  function saveNow() {
    if (!dirty || !window.DDAssetCache) return;
    dirty = false;
    const snapshot = store.assetsSnapshot();
    window.DDAssetCache.save(snapshot.cacheKey, snapshot.groups);
  }
  function flushAssets() {
    if (saveTimer) { clearTimeout(saveTimer); saveTimer = null; }
    saveNow();
  }
  store.onAssets(function () {
    dirty = true;
    if (saveTimer) clearTimeout(saveTimer);
    saveTimer = setTimeout(function () { saveTimer = null; saveNow(); }, 750);
  });
  window.addEventListener("pagehide", flushAssets);
  // Read the cache before connecting so the first paint is instant, then hydrate. The chain is
  // resilient to a missing module or IndexedDB (Promise.resolve(null)) and to a failing load. A
  // safety timeout guarantees the connection is opened even if IndexedDB hangs: a blocked open never
  // fires onsuccess/onerror, so without it a stuck cache would leave the page permanently
  // disconnected. The timer is cleared as soon as the load settles, so it never lingers.
  const CACHE_LOAD_TIMEOUT_MS = 2000;
  function loadCacheWithTimeout() {
    const load = (window.DDAssetCache && typeof window.DDAssetCache.load === "function") ? window.DDAssetCache.load() : Promise.resolve(null);
    return new Promise(function (resolve) {
      let settled = false;
      const timer = setTimeout(function () { if (!settled) { settled = true; resolve(null); } }, CACHE_LOAD_TIMEOUT_MS);
      Promise.resolve(load).then(function (cached) {
        if (settled) return;
        settled = true;
        clearTimeout(timer);
        resolve(cached);
      }, function () {
        if (settled) return;
        settled = true;
        clearTimeout(timer);
        resolve(null);
      });
    });
  }
  loadCacheWithTimeout().then(function (cached) {
    if (cached) store.hydrate(cached);
  }).then(function () {
    // Tab switching (highlight + visible section) lives in the journal view, which owns the frame.
    // The hello hands the game the cacheKey and the groups already present, so it can skip resending.
    window.DDBridge.connect(store, function () {
      const snapshot = store.assetsSnapshot();
      return { cacheKey: snapshot.cacheKey, have: store.cacheHave() };
    });
  });
})();
