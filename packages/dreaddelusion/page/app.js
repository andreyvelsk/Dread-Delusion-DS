(function () {
  "use strict";
  function use(index, item, stateVersion) {
    const requestId = (window.crypto && window.crypto.randomUUID) ? window.crypto.randomUUID() : Date.now().toString(36) + Math.random().toString(36).slice(2);
    window.DDBridge.send(JSON.stringify({v: 1, type: "command", command: "quick_use", requestId, index, itemId: item.itemId, instanceId: item.instanceId, stateVersion, expiresAtMs: Date.now() + 5000}));
  }
  let latest = { status: "waiting", reason: "", map: null };
  const store = window.DDStore.create(function (state) {
    latest = state;
    window.DDView.render(state, use);
    window.DDInventoryView.render(state, use);
    window.DDMapView.render(state.map);
    window.DDJournalView.render(state.journal);
  });
  window.DDView.render({ status: "waiting", quickSlots: null });
  window.DDInventoryView.render({ status: "waiting", quickSlots: null, cards: null });
  // The game's own font is read from the game files at runtime; when it lands, redraw the map so
  // its canvas label uses it too (the DOM texts pick it up through the CSS variable).
  if (window.DDFont) window.DDFont.load().then(function () { window.DDMapView.render(latest.map); });
  // Tab switching (highlight + visible section) lives in the journal view, which owns the frame.
  window.DDBridge.connect(store);
})();
