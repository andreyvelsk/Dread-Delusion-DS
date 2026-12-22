(function (root) {
  "use strict";
  // connect(store, getHello): getHello is optional and, when provided, is called once per connection
  // on the "connected" status to build the assets_hello handshake ({ cacheKey, have }) that tells the
  // game which static assets the page already has cached. connect(store) keeps working as before (no
  // handshake is sent). The flag resets whenever the status leaves "connected", so a new connection
  // gets a fresh handshake. This module carries no cache logic of its own.
  function connect(store, getHello) {
    if (!root.droiddeck) return;
    let helloSent = false;
    root.droiddeck.onMessage(function (line) { store.message(line); });
    root.droiddeck.onStatus(function (status) {
      store.bridgeStatus(status);
      if (status !== "connected") { helloSent = false; return; }
      if (helloSent || !getHello || typeof root.droiddeck.send !== "function") return;
      helloSent = true;
      // getHello is best-effort: a throwing or null-returning provider must not break the handshake
      // (an empty hello is sent instead, so the game falls back to sending the assets).
      let hello = null;
      try { hello = getHello(); } catch (e) { hello = null; }
      const cacheKey = hello && typeof hello.cacheKey === "string" ? hello.cacheKey : "";
      const have = hello && Array.isArray(hello.have) ? hello.have : [];
      root.droiddeck.send(JSON.stringify({ v: 1, type: "assets_hello", cacheKey: cacheKey, have: have }));
    });
  }
  root.DDBridge = { connect: connect, send: function (line) { return !!root.droiddeck && root.droiddeck.send(line); } };
})(window);
