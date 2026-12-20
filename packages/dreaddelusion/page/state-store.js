(function (root) {
  "use strict";
  function create(render) {
    let connected = false;
    let seq = -1;
    // Map data is kept separately from the resource snapshot: the layout, the sprites and the
    // open/position state arrive as independent messages (in any order), so they are merged into
    // one object that every published state points at.
    const map = { width: 0, height: 0, regions: [], sprites: {}, open: [], player: null, hasCompass: 0, landmarks: [], landmarkSprites: {}, openLandmarks: [] };
    // Journal UI assets (frame + tab icons) are likewise merged from independent messages: the
    // layout (frame aspect ratio + tab ids) and one message per sprite, in any order.
    const journal = { frameWidth: 0, frameHeight: 0, tabs: [], sprites: {} };
    let state = { status: "waiting", resources: null, quickSlots: null, reason: "", map: map, journal: journal };
    function publish(status, resources, reason, quickSlots) {
      state = { status: status, resources: resources, quickSlots: quickSlots || null, reason: reason || "", map: map, journal: journal };
      render(state);
    }
    function republish() { render(state); }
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
        if (msg.kind === "map_assets") {
          map.width = msg.width; map.height = msg.height; map.regions = msg.regions;
          republish(); return;
        }
        if (msg.kind === "map_asset") { map.sprites[msg.id] = msg.icon; republish(); return; }
        // Landmark layout and sprites are keyed independently, so they merge in any order: a sprite
        // that arrives before its layout entry is simply stored by id and picked up on the next draw.
        if (msg.kind === "map_landmarks") { map.landmarks = msg.landmarks; republish(); return; }
        if (msg.kind === "map_landmark") { map.landmarkSprites[msg.id] = msg.icon; republish(); return; }
        if (msg.kind === "map_state") {
          map.open = msg.open; map.openLandmarks = msg.openLandmarks; map.player = msg.player; map.hasCompass = msg.hasCompass;
          republish(); return;
        }
        // Journal layout and sprites are keyed independently, so they merge in any order: a sprite
        // that arrives before its layout entry is stored by id and picked up on the next draw.
        if (msg.kind === "journal_assets") { journal.frameWidth = msg.frameWidth; journal.frameHeight = msg.frameHeight; journal.tabs = msg.tabs; republish(); return; }
        if (msg.kind === "journal_asset") { journal.sprites[msg.id] = msg.icon; republish(); return; }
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
