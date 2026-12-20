(function (root) {
  "use strict";
  function parse(line) {
    let message;
    try { message = JSON.parse(line); } catch (_) { return { kind: "error" }; }
    if (!message || typeof message !== "object" || Array.isArray(message)) return { kind: "error" };
    if (message.v !== 1) return { kind: "error" };
    if (message.type === "dd_status") {
      if (!["loading", "ready", "unavailable"].includes(message.status)) return { kind: "ignore" };
      return { kind: "status", status: message.status, reason: typeof message.reason === "string" ? message.reason : "" };
    }
    if (message.type !== "dd_state") return { kind: "ignore" };
    if (!Number.isSafeInteger(message.seq) || message.seq < 0 || typeof message.play !== "boolean") return { kind: "error" };
    if (!message.play) return { kind: "state", seq: message.seq, play: false, resources: null, quickSlots: null };
    const resources = message.resources;
    if (!resources || typeof resources !== "object" || Array.isArray(resources)) return { kind: "error" };
    const result = {};
    for (const name of ["health", "magic", "stamina"]) {
      const value = resources[name];
      if (value === null) { result[name] = null; continue; }
      if (!value || typeof value !== "object" || !Number.isFinite(value.current) || !Number.isFinite(value.max) || value.current < 0 || value.max <= 0) return { kind: "error" };
      result[name] = { current: value.current, max: value.max };
    }
    const quickSlots = message.quickSlots;
    if (quickSlots === undefined) return { kind: "state", seq: message.seq, play: true, resources: result, quickSlots: { available: false, reason: "old game plugin" } };
    if (!quickSlots || typeof quickSlots !== "object" || typeof quickSlots.available !== "boolean" || !Number.isSafeInteger(quickSlots.version)) return { kind: "error" };
    if (!quickSlots.available) return { kind: "state", seq: message.seq, play: true, resources: result, quickSlots: { available: false, reason: quickSlots.reason || "" } };
    if (!Array.isArray(quickSlots.slots) || quickSlots.slots.length !== 6) return { kind: "error" };
    const slots = quickSlots.slots.map(item => item === null ? null :
      item && typeof item === "object" && typeof item.instanceId === "string" && typeof item.name === "string" && Number.isSafeInteger(item.amount)
        ? { instanceId: item.instanceId, itemId: String(item.itemId || ""), name: item.name, rarity: String(item.rarity || ""), amount: item.amount, icon: typeof item.icon === "string" && item.icon.length <= 350000 && /^data:image\/png;base64,[A-Za-z0-9+/]+={0,2}$/.test(item.icon) ? item.icon : null }
        : null);
    if (slots.some((item, i) => quickSlots.slots[i] !== null && item === null)) return { kind: "error" };
    if (quickSlots.activeIndex !== null && (!Number.isSafeInteger(quickSlots.activeIndex) || quickSlots.activeIndex < 0 || quickSlots.activeIndex >= 6)) return { kind: "error" };
    return { kind: "state", seq: message.seq, play: true, resources: result, quickSlots: { available: true, slots, activeIndex: quickSlots.activeIndex, version: quickSlots.version } };
  }
  root.DDProtocol = { parse: parse };
})(window);
