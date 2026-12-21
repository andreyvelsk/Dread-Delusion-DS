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
  let latest = { status: "waiting", reason: "", map: null };
  const store = window.DDStore.create(function (state) {
    latest = state;
    window.DDView.render(state, use);
    window.DDInventoryView.render(state, use, select, spellSelect);
    window.DDMapView.render(state.map);
    window.DDJournalView.render(state.journal);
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
  // The game's own font is read from the game files at runtime; when it lands, redraw the map so
  // its canvas label uses it too (the DOM texts pick it up through the CSS variable).
  if (window.DDFont) window.DDFont.load().then(function () { window.DDMapView.render(latest.map); });
  // Tab switching (highlight + visible section) lives in the journal view, which owns the frame.
  window.DDBridge.connect(store);
})();
