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
    // Asset-cache bookkeeping: the game owns cacheKey (sent in every *_assets message) and the page
    // tracks which static asset groups are present, so it can echo them back in assets_hello and
    // persist the groups in IndexedDB. onAssets is notified after every asset message so the page can
    // debounce a save.
    let cacheKey = "";
    let groupsPresent = { map: false, journal: false, cards: false };
    let onAssets = null;
    // Map data is kept separately from the resource snapshot: the layout, the sprites and the
    // open/position state arrive as independent messages (in any order), so they are merged into
    // one object that every published state points at.
    const map = { width: 0, height: 0, regions: [], sprites: {}, open: [], player: null, hasCompass: 0, landmarks: [], landmarkSprites: {}, openLandmarks: [], background: "", playerIcon: null };
    // The background data URL may arrive split into ordered chunks; parts are buffered here until
    // the last one lands, then joined into map.background.
    let backgroundParts = null, backgroundTotal = 0, backgroundReceived = 0;
    // Journal UI assets (frame + tab icons) are likewise merged from independent messages: the
    // layout (frame aspect ratio + tab ids) and one message per sprite, in any order. The localized
    // section captions arrive separately (journal_labels) because they change with the game
    // language and must never be persisted in the static-asset cache. Empty caption strings mean
    // "no data, use the English fallback".
    const journal = { frameWidth: 0, frameHeight: 0, tabs: [], subtabs: [], sprites: {}, labels: { spells: "", usables: "" } };
    // Card UI sprites (the slot background) are likewise merged from independent messages: the
    // layout (card_assets) and one message per sprite (card_asset), in any order.
    const cards = { sprites: {} };
    // Active quests of the in-game journal: the list and description snapshot, replaced as a whole
    // whenever the game's active quests change.
    const quests = { available: false, reason: "", quests: [], completed: [] };
    // Inventory -> Useables list: replaced as a whole whenever the game's inventory changes. Older
    // plugins never send inventory_state, so the default is the unavailable snapshot.
    const inventory = { available: false, reason: "", version: 0, items: [] };
    // Character -> stats page: three cards + eight stats, replaced as a whole on player_state.
    // Older plugins never send player_state, so the default is the unavailable snapshot.
    const player = { available: false, reason: "", version: 0, cards: [], stats: [] };
    let state = { status: "waiting", quickSlots: null, spellSlots: null, reason: "", map: map, journal: journal, cards: cards, quests: quests, inventory: inventory, player: player };
    function publish(status, quickSlots, spellSlots, reason) {
      state = { status: status, quickSlots: quickSlots || null, spellSlots: spellSlots || null, reason: reason || "", map: map, journal: journal, cards: cards, quests: quests, inventory: inventory, player: player };
      render(state);
    }
    function republish() { render(state); }
    // The game owns cacheKey: a non-empty value that differs from the current one means the assets
    // were invalidated (companion/game update), so the present-group flags reset and are rebuilt as
    // the new assets arrive. Already-drawn data is kept (the assets will be re-sent anyway).
    function noteCacheKey(value) {
      if (typeof value === "string" && value && value !== cacheKey) {
        cacheKey = value;
        groupsPresent = { map: false, journal: false, cards: false };
      }
    }
    function notifyAssets() { if (onAssets) onAssets(); }
    // Fill the map/journal/cards objects from a cached snapshot ({ cacheKey, groups }) and republish;
    // no network activity. Missing groups/fields are simply left as they are.
    function hydrate(cached) {
      if (!cached || typeof cached !== "object") return;
      const groups = cached.groups && typeof cached.groups === "object" ? cached.groups : {};
      const present = { map: false, journal: false, cards: false };
      let group = groups.map;
      if (group && typeof group === "object") {
        if (typeof group.width === "number") map.width = group.width;
        if (typeof group.height === "number") map.height = group.height;
        if (Array.isArray(group.regions)) map.regions = group.regions;
        if (group.sprites && typeof group.sprites === "object") map.sprites = group.sprites;
        if (Array.isArray(group.landmarks)) map.landmarks = group.landmarks;
        if (group.landmarkSprites && typeof group.landmarkSprites === "object") map.landmarkSprites = group.landmarkSprites;
        if (typeof group.background === "string") map.background = group.background;
        if (group.playerIcon && typeof group.playerIcon === "object") map.playerIcon = group.playerIcon;
        present.map = true;
      }
      group = groups.journal;
      if (group && typeof group === "object") {
        if (typeof group.frameWidth === "number") journal.frameWidth = group.frameWidth;
        if (typeof group.frameHeight === "number") journal.frameHeight = group.frameHeight;
        if (Array.isArray(group.tabs)) journal.tabs = group.tabs;
        if (Array.isArray(group.subtabs)) journal.subtabs = group.subtabs;
        if (group.sprites && typeof group.sprites === "object") journal.sprites = group.sprites;
        // Deliberately ignore any labels stored by older page versions: cached captions can be in
        // the wrong language. The game sends the current language via journal_labels after connect.
        present.journal = true;
      }
      group = groups.cards;
      if (group && typeof group === "object") {
        if (group.sprites && typeof group.sprites === "object") cards.sprites = group.sprites;
        present.cards = true;
      }
      backgroundParts = null; backgroundTotal = 0; backgroundReceived = 0;
      cacheKey = typeof cached.cacheKey === "string" ? cached.cacheKey : "";
      groupsPresent = present;
      republish();
    }
    // A shallow snapshot of the present groups in the shape hydrate() accepts, for persistence.
    function assetsSnapshot() {
      const groups = {};
      if (groupsPresent.map) {
        groups.map = { width: map.width, height: map.height, regions: map.regions, sprites: map.sprites, landmarks: map.landmarks, landmarkSprites: map.landmarkSprites, background: map.background, playerIcon: map.playerIcon };
      }
      if (groupsPresent.journal) {
        groups.journal = { frameWidth: journal.frameWidth, frameHeight: journal.frameHeight, tabs: journal.tabs, subtabs: journal.subtabs, sprites: journal.sprites };
      }
      if (groupsPresent.cards) {
        groups.cards = { sprites: cards.sprites };
      }
      return { cacheKey: cacheKey, groups: groups };
    }
    function cacheHave() {
      const have = [];
      if (groupsPresent.map) have.push("map");
      if (groupsPresent.journal) have.push("journal");
      if (groupsPresent.cards) have.push("cards");
      return have;
    }
    // The page no longer consumes health/magic/stamina, so readiness is derived from the quick-slot
    // snapshot: a play state with available slots is "ready", otherwise "unavailable".
    function readyStatus(quickSlots) { return !quickSlots ? "loading" : quickSlots.available ? "ready" : "unavailable"; }
    return {
      // The page registers here to be told about the game's replies to commands (command_result), so
      // it can roll back an optimistic highlight when the game rejects a command.
      onCommandResult: function (handler) { onCommandResult = handler; },
      // The page registers here to be notified after every static-asset message, so it can debounce a
      // save of the current assets to IndexedDB.
      onAssets: function (handler) { onAssets = handler; },
      // Fill the map/journal/cards objects from a cached snapshot and republish (no network activity).
      hydrate: hydrate,
      // A snapshot of the present groups ({ cacheKey, groups }) for persistence.
      assetsSnapshot: assetsSnapshot,
      // The names of the asset groups currently present (for the assets_hello handshake).
      cacheHave: cacheHave,
      bridgeStatus: function (status) {
        if (status !== "connected") {
          connected = false; seq = -1;
          publish("waiting", null, null, status === "port_busy" ? "Port busy" : "");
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
          noteCacheKey(msg.cacheKey);
          map.width = msg.width; map.height = msg.height; map.regions = msg.regions;
          groupsPresent.map = true;
          republish(); notifyAssets(); return;
        }
        if (msg.kind === "map_asset") { map.sprites[msg.id] = msg.icon; republish(); notifyAssets(); return; }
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
          republish(); notifyAssets(); return;
        }
        // Landmark layout and sprites are keyed independently, so they merge in any order: a sprite
        // that arrives before its layout entry is simply stored by id and picked up on the next draw.
        if (msg.kind === "map_landmarks") { map.landmarks = msg.landmarks; republish(); notifyAssets(); return; }
        if (msg.kind === "map_landmark") { map.landmarkSprites[msg.id] = msg.icon; republish(); notifyAssets(); return; }
        // The player marker sprite + size arrive independently of the layout/state, so they are
        // stored on their own and picked up on the next draw.
        if (msg.kind === "map_player_icon") { map.playerIcon = { icon: msg.icon, w: msg.w, h: msg.h }; republish(); notifyAssets(); return; }
        if (msg.kind === "map_state") {
          map.open = msg.open; map.openLandmarks = msg.openLandmarks; map.player = msg.player; map.hasCompass = msg.hasCompass;
          republish(); return;
        }
        // Journal layout and sprites are keyed independently, so they merge in any order: a sprite
        // that arrives before its layout entry is stored by id and picked up on the next draw.
        if (msg.kind === "journal_assets") {
          noteCacheKey(msg.cacheKey);
          journal.frameWidth = msg.frameWidth; journal.frameHeight = msg.frameHeight; journal.tabs = msg.tabs;
          journal.subtabs = Array.isArray(msg.subtabs) ? msg.subtabs : [];
          if (msg.labels && typeof msg.labels === "object") {
            journal.labels = {
              spells: typeof msg.labels.spells === "string" ? msg.labels.spells : "",
              usables: typeof msg.labels.usables === "string" ? msg.labels.usables : ""
            };
          }
          groupsPresent.journal = true; republish(); notifyAssets(); return;
        }
        if (msg.kind === "journal_labels") {
          journal.labels = {
            spells: typeof msg.labels.spells === "string" ? msg.labels.spells : "",
            usables: typeof msg.labels.usables === "string" ? msg.labels.usables : ""
          };
          republish(); return;
        }
        if (msg.kind === "journal_asset") { journal.sprites[msg.id] = msg.icon; republish(); notifyAssets(); return; }
        // Card layout and sprites are keyed independently, so they merge in any order: a sprite that
        // arrives before its layout entry is stored by id and picked up on the next draw.
        if (msg.kind === "card_assets") { noteCacheKey(msg.cacheKey); groupsPresent.cards = true; republish(); notifyAssets(); return; }
        if (msg.kind === "card_asset") { cards.sprites[msg.id] = msg.icon; groupsPresent.cards = true; republish(); notifyAssets(); return; }
        if (msg.kind === "quest_state") {
          quests.available = msg.available;
          quests.reason = msg.reason || "";
          quests.quests = msg.quests || [];
          quests.completed = msg.completed || [];
          republish(); return;
        }
        if (msg.kind === "inventory_state") {
          inventory.available = msg.available;
          inventory.reason = msg.reason || "";
          inventory.version = msg.version || 0;
          inventory.items = msg.items || [];
          republish(); return;
        }
        if (msg.kind === "player_state") {
          player.available = msg.available;
          player.reason = msg.reason || "";
          player.version = msg.version || 0;
          player.cards = msg.cards || [];
          player.stats = msg.stats || [];
          republish(); return;
        }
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
