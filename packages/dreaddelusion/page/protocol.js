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
    if (!message.play) return { kind: "state", seq: message.seq, play: false, resources: null };
    const resources = message.resources;
    if (!resources || typeof resources !== "object" || Array.isArray(resources)) return { kind: "error" };
    const result = {};
    for (const name of ["health", "magic", "stamina"]) {
      const value = resources[name];
      if (value === null) { result[name] = null; continue; }
      if (!value || typeof value !== "object" || !Number.isFinite(value.current) || !Number.isFinite(value.max) || value.current < 0 || value.max <= 0) return { kind: "error" };
      result[name] = { current: value.current, max: value.max };
    }
    return { kind: "state", seq: message.seq, play: true, resources: result };
  }
  root.DDProtocol = { parse: parse };
})(window);
