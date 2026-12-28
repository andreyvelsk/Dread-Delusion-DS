(function (root) {
  "use strict";
  const PNG_DATA_URL = /^data:image\/png;base64,[A-Za-z0-9+/]+={0,2}$/;
  // Must match the plugin's MapSpriteProvider.MaxAssetBase64 and stay below DroidDeck's 1 MiB
  // line limit. Raised from 350 000 so map region sprites are downscaled as little as possible.
  const MAX_ICON_LENGTH = 900000;

  function isObject(value) { return !!value && typeof value === "object" && !Array.isArray(value); }
  function isIcon(value) { return typeof value === "string" && value.length <= MAX_ICON_LENGTH && PNG_DATA_URL.test(value); }

  // map_assets: static layout (container size + region rectangles), no sprites.
  function parseMapAssets(message) {
    if (!Number.isFinite(message.width) || message.width <= 0 || !Number.isFinite(message.height) || message.height <= 0) return { kind: "error" };
    if (!Array.isArray(message.regions)) return { kind: "error" };
    const regions = [];
    for (const region of message.regions) {
      if (!isObject(region) || typeof region.id !== "string" || !region.id) return { kind: "error" };
      if (!Number.isFinite(region.x) || !Number.isFinite(region.y) || !Number.isFinite(region.w) || !Number.isFinite(region.h) || region.w <= 0 || region.h <= 0) return { kind: "error" };
      if (!Number.isFinite(region.rotation) || !Number.isFinite(region.scaleX) || !Number.isFinite(region.scaleY)) return { kind: "error" };
      regions.push({ id: region.id, x: region.x, y: region.y, w: region.w, h: region.h, rotation: region.rotation, scaleX: region.scaleX, scaleY: region.scaleY });
    }
    return { kind: "map_assets", width: message.width, height: message.height, regions: regions, cacheKey: typeof message.cacheKey === "string" ? message.cacheKey : "" };
  }

  // map_asset: one region's PNG data URL, keyed by id.
  function parseMapAsset(message) {
    if (typeof message.id !== "string" || !message.id) return { kind: "error" };
    if (!isIcon(message.icon)) return { kind: "error" };
    return { kind: "map_asset", id: message.id, icon: message.icon };
  }

  // map_landmarks: static landmark layout (id, localized name and rectangle), no sprites.
  // Validation is lenient: a malformed entry is skipped instead of failing the whole frame, and a
  // missing/empty list is treated as "no landmarks" so the page keeps working with older plugins.
  function parseMapLandmarks(message) {
    const landmarks = [];
    if (Array.isArray(message.landmarks)) {
      for (const landmark of message.landmarks) {
        if (!isObject(landmark) || typeof landmark.id !== "string" || !landmark.id) continue;
        if (!Number.isFinite(landmark.x) || !Number.isFinite(landmark.y) || !Number.isFinite(landmark.w) || !Number.isFinite(landmark.h) || landmark.w <= 0 || landmark.h <= 0) continue;
        if (!Number.isFinite(landmark.rotation) || !Number.isFinite(landmark.scaleX) || !Number.isFinite(landmark.scaleY)) continue;
        landmarks.push({ id: landmark.id, name: typeof landmark.name === "string" ? landmark.name : "", x: landmark.x, y: landmark.y, w: landmark.w, h: landmark.h, rotation: landmark.rotation, scaleX: landmark.scaleX, scaleY: landmark.scaleY });
      }
    }
    return { kind: "map_landmarks", landmarks: landmarks };
  }

  // map_landmark: one landmark's PNG data URL, keyed by id.
  function parseMapLandmark(message) {
    if (typeof message.id !== "string" || !message.id) return { kind: "error" };
    if (!isIcon(message.icon)) return { kind: "error" };
    return { kind: "map_landmark", id: message.id, icon: message.icon };
  }

  // map_player_icon: the player marker sprite (red square with a cross) and its on-screen size in
  // container coordinates. The page draws it centred on the player position instead of the fallback
  // circle; the size keeps the marker at the same scale as the map and the location landmarks.
  function parseMapPlayerIcon(message) {
    if (!isIcon(message.icon)) return { kind: "error" };
    if (!Number.isFinite(message.w) || message.w <= 0 || !Number.isFinite(message.h) || message.h <= 0) return { kind: "error" };
    return { kind: "map_player_icon", icon: message.icon, w: message.w, h: message.h };
  }

  // map_background: the map's parchment background PNG data URL (map_incomplete on Map_Full). At
  // full resolution the data URL can exceed a single transport line, so it is split into ordered
  // chunks ({index, total, data}) that the page reassembles; a legacy single message with `icon`
  // is still accepted. The page draws the background in container coordinates under the regions.
  function parseMapBackground(message) {
    if (typeof message.icon === "string") {
      if (!isIcon(message.icon)) return { kind: "error" };
      return { kind: "map_background", index: 0, total: 1, data: message.icon };
    }
    if (!Number.isSafeInteger(message.total) || message.total < 1) return { kind: "error" };
    if (!Number.isSafeInteger(message.index) || message.index < 0 || message.index >= message.total) return { kind: "error" };
    if (typeof message.data !== "string" || message.data.length === 0) return { kind: "error" };
    // Printable ASCII only (the data URL prefix and Base64 body); keeps control bytes out.
    if (!/^[\x20-\x7E]+$/.test(message.data)) return { kind: "error" };
    return { kind: "map_background", index: message.index, total: message.total, data: message.data };
  }

  // map_state: which regions/landmarks are open, the player position and the compass flag.
  function parseMapState(message) {
    if (!Array.isArray(message.open) || message.open.some(id => typeof id !== "string")) return { kind: "error" };
    // openLandmarks is optional (older plugins omit it) and lenient: non-string entries are dropped.
    const openLandmarks = Array.isArray(message.openLandmarks) ? message.openLandmarks.filter(id => typeof id === "string") : [];
    const player = message.player;
    if (!isObject(player)) return { kind: "error" };
    if (!Number.isFinite(player.south) || player.south < 0 || player.south > 1) return { kind: "error" };
    if (!Number.isFinite(player.west) || player.west < 0 || player.west > 1) return { kind: "error" };
    if (message.hasCompass !== 0 && message.hasCompass !== 1) return { kind: "error" };
    return { kind: "map_state", open: message.open.slice(), openLandmarks: openLandmarks, player: { south: player.south, west: player.west }, hasCompass: message.hasCompass };
  }

  // journal_labels: the localized section captions ("Spells" / "Usables"), sent dynamically whenever
  // the game language changes and after every reconnect. The shape is lenient: missing/non-string
  // values become empty strings, which the page treats as "use the English fallback".
  function parseJournalLabels(message) {
    const rawLabels = isObject(message.labels) ? message.labels : {};
    const labels = {
      spells: typeof rawLabels.spells === "string" ? rawLabels.spells : "",
      usables: typeof rawLabels.usables === "string" ? rawLabels.usables : ""
    };
    return { kind: "journal_labels", labels: labels };
  }

  // journal_assets: static layout (frame aspect ratio + tab ids), no sprites. The localized labels
  // are optional here for compatibility with older plugins; current plugins send them separately
  // via journal_labels so they are never frozen in the static-asset cache.
  function parseJournalAssets(message) {
    if (!Number.isFinite(message.frameWidth) || message.frameWidth <= 0 || !Number.isFinite(message.frameHeight) || message.frameHeight <= 0) return { kind: "error" };
    if (!Array.isArray(message.tabs)) return { kind: "error" };
    const tabs = [];
    for (const tab of message.tabs) {
      if (!isObject(tab) || typeof tab.id !== "string" || !tab.id) return { kind: "error" };
      tabs.push({ id: tab.id });
    }
    const rawSubTabs = message.subtabs === undefined ? [] : message.subtabs;
    if (!Array.isArray(rawSubTabs)) return { kind: "error" };
    const subtabs = [];
    for (const tab of rawSubTabs) {
      if (!isObject(tab) || typeof tab.id !== "string" || !tab.id) return { kind: "error" };
      subtabs.push({ id: tab.id });
    }
    const rawLabels = isObject(message.labels) ? message.labels : {};
    const labels = {
      spells: typeof rawLabels.spells === "string" ? rawLabels.spells : "",
      usables: typeof rawLabels.usables === "string" ? rawLabels.usables : ""
    };
    return { kind: "journal_assets", frameWidth: message.frameWidth, frameHeight: message.frameHeight, tabs: tabs, subtabs: subtabs, labels: labels, cacheKey: typeof message.cacheKey === "string" ? message.cacheKey : "" };
  }

  // journal_asset: one journal sprite's PNG data URL, keyed by id ("frame" or a tab id).
  function parseJournalAsset(message) {
    if (typeof message.id !== "string" || !message.id) return { kind: "error" };
    if (!isIcon(message.icon)) return { kind: "error" };
    return { kind: "journal_asset", id: message.id, icon: message.icon };
  }

  // card_assets: static card layout (the slot sprite ids), no sprites.
  function parseCardAssets(message) {
    if (!Array.isArray(message.sprites)) return { kind: "error" };
    const sprites = [];
    for (const sprite of message.sprites) {
      if (!isObject(sprite) || typeof sprite.id !== "string" || !sprite.id) return { kind: "error" };
      sprites.push({ id: sprite.id });
    }
    return { kind: "card_assets", sprites: sprites, cacheKey: typeof message.cacheKey === "string" ? message.cacheKey : "" };
  }

  // card_asset: one card sprite's PNG data URL, keyed by id ("slot").
  function parseCardAsset(message) {
    if (typeof message.id !== "string" || !message.id) return { kind: "error" };
    if (!isIcon(message.icon)) return { kind: "error" };
    return { kind: "card_asset", id: message.id, icon: message.icon };
  }

  // quest_state: the active and completed quests of the in-game journal. Unavailable snapshots
  // carry a reason and no quests; available snapshots carry both ordered lists (id, title,
  // description and a PNG icon data URL, empty when the icon sprite is unavailable). The completed
  // list is optional for older plugins (missing means empty).
  function parseQuestList(raw) {
    if (!Array.isArray(raw)) return null;
    const quests = [];
    for (const quest of raw) {
      if (!isObject(quest) || typeof quest.id !== "string" || !quest.id) return null;
      if (typeof quest.title !== "string" || typeof quest.description !== "string") return null;
      let icon = "";
      if (typeof quest.icon === "string" && quest.icon) {
        if (!isIcon(quest.icon)) return null;
        icon = quest.icon;
      }
      quests.push({ id: quest.id, title: quest.title, description: quest.description, icon: icon });
    }
    return quests;
  }
  function parseQuestState(message) {
    if (typeof message.available !== "boolean") return { kind: "error" };
    const reason = typeof message.reason === "string" ? message.reason : "";
    if (!message.available) return { kind: "quest_state", available: false, reason: reason, quests: [], completed: [] };
    const quests = parseQuestList(message.quests);
    if (!quests) return { kind: "error" };
    const completed = message.completed === undefined ? [] : parseQuestList(message.completed);
    if (!completed) return { kind: "error" };
    return { kind: "quest_state", available: true, reason: "", quests: quests, completed: completed };
  }

  // inventory_state: the in-game Inventory -> Useables list. Unavailable snapshots carry a reason
  // and no items (version is optional/0 for older plugins); available snapshots carry a version and
  // the item list (instanceId, itemId, name, description, rarity, amount, stackable and a PNG icon
  // data URL, normalized to null when missing/invalid like quickSlots).
  function parseInventoryItems(raw) {
    if (!Array.isArray(raw)) return null;
    const items = [];
    for (const item of raw) {
      if (!isObject(item)) return null;
      if (typeof item.instanceId !== "string" || typeof item.itemId !== "string") return null;
      if (typeof item.name !== "string" || typeof item.description !== "string" || typeof item.rarity !== "string") return null;
      if (!Number.isSafeInteger(item.amount)) return null;
      if (item.stackable !== undefined && typeof item.stackable !== "boolean") return null;
      items.push({
        instanceId: item.instanceId,
        itemId: item.itemId,
        name: item.name,
        description: item.description,
        rarity: item.rarity,
        amount: item.amount,
        stackable: item.stackable === true,
        icon: isIcon(item.icon) ? item.icon : null
      });
    }
    return items;
  }
  function parseInventoryState(message) {
    if (typeof message.available !== "boolean") return { kind: "error" };
    const reason = typeof message.reason === "string" ? message.reason : "";
    if (!message.available) {
      if (message.version !== undefined && (!Number.isSafeInteger(message.version) || message.version < 0)) return { kind: "error" };
      return { kind: "inventory_state", available: false, reason: reason, version: message.version === undefined ? 0 : message.version, items: [] };
    }
    if (!Number.isSafeInteger(message.version) || message.version < 0) return { kind: "error" };
    const items = parseInventoryItems(message.items);
    if (!items) return { kind: "error" };
    return { kind: "inventory_state", available: true, reason: "", version: message.version, items: items };
  }

  // player_state: the Character -> stats page: three top cards (armour, weapon1, weapon2) and eight
  // stat tiles (attack, defence, lockpick, agility, lore, casting, charm, barter). Unavailable
  // snapshots carry an optional non-negative version (default 0) and a reason; available snapshots
  // require version + the exact 3/8 shapes, per-item colour "#RRGGBB", safe integer values and PNG
  // icons normalized to null when missing/invalid (like inventory_state).
  const PLAYER_COLOR = /^#[0-9a-fA-F]{6}$/;
  function parsePlayerItems(raw, expectedLength) {
    if (!Array.isArray(raw) || raw.length !== expectedLength) return null;
    const items = [];
    for (const item of raw) {
      if (!isObject(item)) return null;
      if (typeof item.id !== "string" || !item.id) return null;
      if (typeof item.name !== "string" || typeof item.description !== "string") return null;
      if (!Number.isSafeInteger(item.value)) return null;
      if (typeof item.color !== "string" || !PLAYER_COLOR.test(item.color)) return null;
      items.push({
        id: item.id,
        name: item.name,
        description: item.description,
        value: item.value,
        color: item.color,
        icon: isIcon(item.icon) ? item.icon : null
      });
    }
    return items;
  }
  function parsePlayerState(message) {
    if (typeof message.available !== "boolean") return { kind: "error" };
    const reason = typeof message.reason === "string" ? message.reason : "";
    if (!message.available) {
      if (message.version !== undefined && (!Number.isSafeInteger(message.version) || message.version < 0)) return { kind: "error" };
      return { kind: "player_state", available: false, reason: reason, version: message.version === undefined ? 0 : message.version, cards: [], stats: [] };
    }
    if (!Number.isSafeInteger(message.version) || message.version < 0) return { kind: "error" };
    const cards = parsePlayerItems(message.cards, 3);
    if (!cards) return { kind: "error" };
    const stats = parsePlayerItems(message.stats, 8);
    if (!stats) return { kind: "error" };
    return { kind: "player_state", available: true, reason: "", version: message.version, cards: cards, stats: stats };
  }

  // spellSlots mirrors quickSlots: a fixed six-slot list of spell cards, the active slot, the number
  // of available slots and a version. It is validated the same way; a missing field is treated as
  // "old game plugin" (an unavailable snapshot) so the page keeps working with older plugins.
  function parseSpellSlots(raw) {
    if (raw === undefined) return { available: false, reason: "old game plugin" };
    if (!raw || typeof raw !== "object" || typeof raw.available !== "boolean" || !Number.isSafeInteger(raw.version)) return { kind: "error" };
    if (!raw.available) return { available: false, reason: raw.reason || "" };
    if (!Array.isArray(raw.slots) || raw.slots.length !== 6) return { kind: "error" };
    const slots = raw.slots.map(item => item === null ? null :
      item && typeof item === "object" && typeof item.instanceId === "string" && typeof item.name === "string" && Number.isSafeInteger(item.amount)
        ? { instanceId: item.instanceId, itemId: String(item.itemId || ""), name: item.name, rarity: String(item.rarity || ""), amount: item.amount, stackable: item.stackable === true, icon: isIcon(item.icon) ? item.icon : null }
        : null);
    if (slots.some((item, i) => raw.slots[i] !== null && item === null)) return { kind: "error" };
    if (raw.activeIndex !== null && (!Number.isSafeInteger(raw.activeIndex) || raw.activeIndex < 0 || raw.activeIndex >= 6)) return { kind: "error" };
    if (!Number.isSafeInteger(raw.availableCount) || raw.availableCount < 0 || raw.availableCount > 6) return { kind: "error" };
    return { available: true, slots, activeIndex: raw.activeIndex, availableCount: raw.availableCount, version: raw.version };
  }

  function parse(line) {
    let message;
    try { message = JSON.parse(line); } catch (_) { return { kind: "error" }; }
    if (!message || typeof message !== "object" || Array.isArray(message)) return { kind: "error" };
    if (message.v !== 1) return { kind: "error" };
    if (message.type === "dd_status") {
      if (!["loading", "ready", "unavailable"].includes(message.status)) return { kind: "ignore" };
      return { kind: "status", status: message.status, reason: typeof message.reason === "string" ? message.reason : "" };
    }
    if (message.type === "map_assets") return parseMapAssets(message);
    if (message.type === "map_asset") return parseMapAsset(message);
    if (message.type === "map_landmarks") return parseMapLandmarks(message);
    if (message.type === "map_landmark") return parseMapLandmark(message);
    if (message.type === "map_player_icon") return parseMapPlayerIcon(message);
    if (message.type === "map_background") return parseMapBackground(message);
    if (message.type === "map_state") return parseMapState(message);
    if (message.type === "journal_assets") return parseJournalAssets(message);
    if (message.type === "journal_labels") return parseJournalLabels(message);
    if (message.type === "journal_asset") return parseJournalAsset(message);
    if (message.type === "card_assets") return parseCardAssets(message);
    if (message.type === "card_asset") return parseCardAsset(message);
    if (message.type === "quest_state") return parseQuestState(message);
    if (message.type === "inventory_state") return parseInventoryState(message);
    if (message.type === "player_state") return parsePlayerState(message);
    if (message.type !== "dd_state") return { kind: "ignore" };
    if (!Number.isSafeInteger(message.seq) || message.seq < 0 || typeof message.play !== "boolean") return { kind: "error" };
    if (!message.play) return { kind: "state", seq: message.seq, play: false, quickSlots: null, spellSlots: null };
    // Health/magic/stamina are no longer consumed by the page (the first tab shows only the item
    // cards), so the `resources` field is ignored entirely.
    const quickSlots = message.quickSlots;
    const spellSlots = parseSpellSlots(message.spellSlots);
    if (spellSlots.kind === "error") return { kind: "error" };
    if (quickSlots === undefined) return { kind: "state", seq: message.seq, play: true, quickSlots: { available: false, reason: "old game plugin" }, spellSlots: spellSlots };
    if (!quickSlots || typeof quickSlots !== "object" || typeof quickSlots.available !== "boolean" || !Number.isSafeInteger(quickSlots.version)) return { kind: "error" };
    if (!quickSlots.available) return { kind: "state", seq: message.seq, play: true, quickSlots: { available: false, reason: quickSlots.reason || "" }, spellSlots: spellSlots };
    if (!Array.isArray(quickSlots.slots) || quickSlots.slots.length !== 6) return { kind: "error" };
    const slots = quickSlots.slots.map(item => item === null ? null :
      item && typeof item === "object" && typeof item.instanceId === "string" && typeof item.name === "string" && Number.isSafeInteger(item.amount)
        ? { instanceId: item.instanceId, itemId: String(item.itemId || ""), name: item.name, rarity: String(item.rarity || ""), amount: item.amount, stackable: item.stackable === true, icon: isIcon(item.icon) ? item.icon : null }
        : null);
    if (slots.some((item, i) => quickSlots.slots[i] !== null && item === null)) return { kind: "error" };
    if (quickSlots.activeIndex !== null && (!Number.isSafeInteger(quickSlots.activeIndex) || quickSlots.activeIndex < 0 || quickSlots.activeIndex >= 6)) return { kind: "error" };
    return { kind: "state", seq: message.seq, play: true, quickSlots: { available: true, slots, activeIndex: quickSlots.activeIndex, version: quickSlots.version }, spellSlots: spellSlots };
  }
  root.DDProtocol = { parse: parse };
})(window);
