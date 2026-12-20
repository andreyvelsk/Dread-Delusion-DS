(function (root) {
  "use strict";
  function create(render) {
    let connected = false;
    let seq = -1;
    let state = { status: "waiting", resources: null, quickSlots: null, reason: "" };
    function publish(status, resources, reason, quickSlots) {
      state = { status: status, resources: resources, quickSlots: quickSlots || null, reason: reason || "" };
      render(state);
    }
    return {
      bridgeStatus: function (status) {
        if (status !== "connected") {
          connected = false; seq = -1;
          publish("waiting", null, status === "port_busy" ? "Порт занят" : "");
        } else if (!connected) {
          connected = true; seq = -1; publish("loading", null);
        }
      },
      message: function (line) {
        const msg = root.DDProtocol.parse(line);
        if (msg.kind === "ignore") return;
        if (msg.kind === "error") { publish("protocol_error", null); return; }
        if (msg.kind === "status") {
          if (msg.status === "ready") {
            if (state.resources) publish(Object.values(state.resources).some(function (v) { return v === null; }) ? "unavailable" : "ready", state.resources, "", state.quickSlots);
            else publish("loading", null);
          } else publish(msg.status, null, msg.reason);
          return;
        }
        if (!connected || msg.seq <= seq) return;
        seq = msg.seq;
        if (!msg.play) { publish("loading", null); return; }
        publish(Object.values(msg.resources).some(function (v) { return v === null; }) ? "unavailable" : "ready", msg.resources, "", msg.quickSlots);
      }
    };
  }
  root.DDStore = { create: create };
})(window);
