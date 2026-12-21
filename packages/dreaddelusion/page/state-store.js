(function (root) {
  "use strict";
  // command_result: the game's reply to a command ({requestId, ok, reason}). It is not part of the
  // state protocol (protocol.js ignores it), so it is parsed here: the page uses it to roll back an
  // optimistic highlight when the game rejects a command.
  function parseCommandResult(line) {
    let message;
    try { message = JSON.parse(line); } catch (_) { return null; }
    if (!message || typeof message !== "object" || message.v !== 1 || message.type !== "command_result") return null;
    if (typeof message.requestId !== "string" || typeof message.ok !== "boolean") return null;
    return { requestId: message.requestId, ok: message.ok, reason: typeof message.reason === "string" ? message.reason : "" };
  }
  function create(render) {
    let connected = false;
    let seq = -1;
    let onCommandResult = null;
    // Map data is kept separately from the resource snapshot: the layout, the sprites and the
    // open/position state arrive as independent messages (in any order), so they are merged into
    // one object that every published state points at.
    const map = { width: 0, height: 0, regions: [], sprites: {}, open: [], player: null, hasCompass: 0, landmarks: [], landmarkSprites: {}, openLandmarks: [], background: "", playerIcon: null };
    // The background data URL may arrive split into ordered chunks; parts are buffered here until
    // the last one lands, then joined into map.background.
    let backgroundParts = null, backgroundTotal = 0, backgroundReceived = 0;
    // Journal UI assets (frame + tab icons) are likewise merged from independent messages: the
    // layout (frame aspect ratio + tab ids) and one message per sprite, in any order.
    const journal = { frameWidth: 0, frameHeight: 0, tabs: [], sprites: {} };
    // Card UI sprites (the slot background) are likewise merged from independent messages: the
    // layout (card_assets) and one message per sprite (card_asset), in any order.
    const cards = { sprites: {} };
    let state = { status: "waiting", quickSlots: null, spellSlots: null, reason: "", map: map, journal: journal, cards: cards };
    function publish(status, quickSlots, spellSlots, reason) {
      state = { status: status, quickSlots: quickSlots || null, spellSlots: spellSlots || null, reason: reason || "", map: map, journal: journal, cards: cards };
      render(state);
    }
    function republish() { render(state); }
    // The page no longer consumes health/magic/stamina, so readiness is derived from the quick-slot
    // snapshot: a play state with available slots is "ready", otherwise "unavailable".
    function readyStatus(quickSlots) { return !quickSlots ? "loading" : quickSlots.available ? "ready" : "unavailable"; }
    return {
      // The page registers here to be told about the game's replies to commands (command_result), so
      // it can roll back an optimistic highlight when the game rejects a command.
      onCommandResult: function (handler) { onCommandResult = handler; },
      bridgeStatus: function (status) {
        if (status !== "connected") {
          connected = false; seq = -1;
          publish("waiting", null, null, status === "port_busy" ? "Порт занят" : "");
        } else if (!connected) {
          connected = true; seq = -1; publish("loading", null);
        }
      },
      message: function (line) {
        const msg = root.DDProtocol.parse(line);
        if (msg.kind === "ignore") {
          // command_result is the game's reply to a command; surface it so the page can roll back an
          // optimistic highlight when the game rejects the command.
          const result = parseCommandResult(line);
          if (result && onCommandResult) onCommandResult(result);
          return;
        }
        if (msg.kind === "error") { publish("protocol_error", null, null); return; }
        if (msg.kind === "map_assets") {
          map.width = msg.width; map.height = msg.height; map.regions = msg.regions;
          republish(); return;
        }
        if (msg.kind === "map_asset") { map.sprites[msg.id] = msg.icon; republish(); return; }
        if (msg.kind === "map_background") {
          // Reassemble the chunked background: reset on a fresh transfer (index 0) or a changed
          // total, buffer each part once, and assign only after the full data URL is complete.
          if (msg.index === 0 || backgroundParts === null || backgroundTotal !== msg.total) {
            backgroundParts = new Array(msg.total); backgroundTotal = msg.total; backgroundReceived = 0;
          }
          if (backgroundParts[msg.index] === undefined) { backgroundParts[msg.index] = msg.data; backgroundReceived++; }
          if (backgroundReceived === backgroundTotal) {
            const assembled = backgroundParts.join("");
            if (/^data:image\/png;base64,[A-Za-z0-9+/]+={0,2}$/.test(assembled)) map.background = assembled;
            backgroundParts = null; backgroundTotal = 0; backgroundReceived = 0;
          }
          republish(); return;
        }
        // Landmark layout and sprites are keyed independently, so they merge in any order: a sprite
        // that arrives before its layout entry is simply stored by id and picked up on the next draw.
        if (msg.kind === "map_landmarks") { map.landmarks = msg.landmarks; republish(); return; }
        if (msg.kind === "map_landmark") { map.landmarkSprites[msg.id] = msg.icon; republish(); return; }
        // The player marker sprite + size arrive independently of the layout/state, so they are
        // stored on their own and picked up on the next draw.
        if (msg.kind === "map_player_icon") { map.playerIcon = { icon: msg.icon, w: msg.w, h: msg.h }; republish(); return; }
        if (msg.kind === "map_state") {
          map.open = msg.open; map.openLandmarks = msg.openLandmarks; map.player = msg.player; map.hasCompass = msg.hasCompass;
          republish(); return;
        }
        // Journal layout and sprites are keyed independently, so they merge in any order: a sprite
        // that arrives before its layout entry is stored by id and picked up on the next draw.
        if (msg.kind === "journal_assets") { journal.frameWidth = msg.frameWidth; journal.frameHeight = msg.frameHeight; journal.tabs = msg.tabs; republish(); return; }
        if (msg.kind === "journal_asset") { journal.sprites[msg.id] = msg.icon; republish(); return; }
        // Card layout and sprites are keyed independently, so they merge in any order: a sprite that
        // arrives before its layout entry is stored by id and picked up on the next draw.
        if (msg.kind === "card_assets") { republish(); return; }
        if (msg.kind === "card_asset") { cards.sprites[msg.id] = msg.icon; republish(); return; }
        if (msg.kind === "status") {
          if (msg.status === "ready") publish(readyStatus(state.quickSlots), state.quickSlots, state.spellSlots);
          else publish(msg.status, null, null, msg.reason);
          return;
        }
        if (!connected || msg.seq <= seq) return;
        seq = msg.seq;
        if (!msg.play) { publish("loading", null, null); return; }
        publish(readyStatus(msg.quickSlots), msg.quickSlots, msg.spellSlots);
      }
    };
  }
  root.DDStore = { create: create };
})(window);
