(function () {
  "use strict";
  function use(index, item, stateVersion) {
    const requestId = (window.crypto && window.crypto.randomUUID) ? window.crypto.randomUUID() : Date.now().toString(36) + Math.random().toString(36).slice(2);
    window.DDBridge.send(JSON.stringify({v: 1, type: "command", command: "quick_use", requestId, index, itemId: item.itemId, instanceId: item.instanceId, stateVersion, expiresAtMs: Date.now() + 5000}));
  }
  const store = window.DDStore.create(function (state) { window.DDView.render(state, use); });
  window.DDView.render({ status: "waiting", resources: null, reason: "" });
  window.DDBridge.connect(store);
})();
