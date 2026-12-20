(function () {
  "use strict";
  function use(index, item, stateVersion) {
    const requestId = (window.crypto && window.crypto.randomUUID) ? window.crypto.randomUUID() : Date.now().toString(36) + Math.random().toString(36).slice(2);
    window.DDBridge.send(JSON.stringify({v: 1, type: "command", command: "quick_use", requestId, index, itemId: item.itemId, instanceId: item.instanceId, stateVersion, expiresAtMs: Date.now() + 5000}));
  }
  let latest = { status: "waiting", resources: null, reason: "", map: null };
  const store = window.DDStore.create(function (state) {
    latest = state;
    window.DDView.render(state, use);
    window.DDMapView.render(state.map);
  });
  window.DDView.render({ status: "waiting", resources: null, reason: "" });
  // The game's own font is read from the game files at runtime; when it lands, redraw the map so
  // its canvas label uses it too (the DOM texts pick it up through the CSS variable).
  if (window.DDFont) window.DDFont.load().then(function () { window.DDMapView.render(latest.map); });
  const tabs = document.querySelectorAll("#tabs button");
  for (const tab of tabs) {
    tab.addEventListener("click", function () {
      for (const other of tabs) other.classList.toggle("on", other === tab);
      for (const panel of document.querySelectorAll(".tab")) panel.hidden = panel.id !== tab.dataset.tab;
      // The canvas has no size while its tab is hidden, so re-render once it becomes visible.
      if (tab.dataset.tab === "map") window.DDMapView.render(latest.map);
    });
  }
  window.DDBridge.connect(store);
})();
