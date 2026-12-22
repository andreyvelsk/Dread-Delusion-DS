(function (root) {
  "use strict";
  // IndexedDB cache of the companion's static UI assets (map / journal / cards), so a page reload
  // renders immediately without waiting for the multi-megabyte TCP transfer. The cache stores exactly
  // one record under the fixed key "current": it is overwritten with put, never appended to, so the
  // store cannot grow across companion/game updates or repeated reloads. The game owns the cacheKey
  // (sent in every *_assets message); when it changes, the old groups are discarded entirely.
  var DB_NAME = "dd-companion-assets";
  var DB_STORE = "assets";
  var DB_VERSION = 1;
  var RECORD_KEY = "current";
  var GROUPS = ["map", "journal", "cards"];
  // Sanity guard: the map group is ~4 MB of Base64, so this is well above a healthy cache; if the
  // serialized groups exceed it, the (largest) map group is dropped before writing.
  var MAX_TOTAL_CHARS = 20 * 1024 * 1024;

  var dbPromise = null;
  function db() {
    if (dbPromise) return dbPromise;
    dbPromise = new Promise(function (resolve) {
      if (!root.indexedDB) { resolve(null); return; }
      var req;
      try { req = root.indexedDB.open(DB_NAME, DB_VERSION); } catch (e) { resolve(null); return; }
      req.onupgradeneeded = function () { req.result.createObjectStore(DB_STORE); };
      req.onsuccess = function () { resolve(req.result); };
      req.onerror = function () { resolve(null); };
    });
    return dbPromise;
  }

  function normalizeKey(value) { return value == null ? "" : String(value); }

  // Keep only the known group names whose value is a plain object; everything else is dropped.
  function pickGroups(source) {
    var out = {};
    if (!source || typeof source !== "object" || Array.isArray(source)) return out;
    for (var i = 0; i < GROUPS.length; i++) {
      var name = GROUPS[i];
      var group = source[name];
      if (group && typeof group === "object" && !Array.isArray(group)) out[name] = group;
    }
    return out;
  }

  // Merge the source groups into the target (source values win); the source is left untouched.
  function mergeGroups(target, source) {
    for (var i = 0; i < GROUPS.length; i++) {
      var name = GROUPS[i];
      if (source[name]) target[name] = source[name];
    }
    return target;
  }

  function jsonSize(groups) {
    try { return JSON.stringify(groups).length; } catch (e) { return 0; }
  }

  function getRecord(d) {
    return new Promise(function (resolve) {
      try {
        var req = d.transaction(DB_STORE, "readonly").objectStore(DB_STORE).get(RECORD_KEY);
        req.onsuccess = function () { resolve(req.result || null); };
        req.onerror = function () { resolve(null); };
      } catch (e) { resolve(null); }
    });
  }

  // Overwrite the single "current" record. Resolves true on success, "quota" on a QuotaExceededError
  // (so the caller can clear and retry once) and false on any other failure.
  function putRecord(d, record) {
    return new Promise(function (resolve) {
      try {
        var tx = d.transaction(DB_STORE, "readwrite");
        tx.objectStore(DB_STORE).put(record, RECORD_KEY);
        tx.oncomplete = function () { resolve(true); };
        tx.onabort = tx.onerror = function () {
          resolve(tx.error && tx.error.name === "QuotaExceededError" ? "quota" : false);
        };
      } catch (e) { resolve(false); }
    });
  }

  // Defensive cleanup: delete any record whose key is not "current" (leftovers from old/broken
  // schemas or manual experiments). Best-effort.
  function cleanup(d) {
    return new Promise(function (resolve) {
      try {
        var tx = d.transaction(DB_STORE, "readwrite");
        var req = tx.objectStore(DB_STORE).openCursor();
        req.onsuccess = function () {
          var cursor = req.result;
          if (!cursor) return;
          if (cursor.key !== RECORD_KEY) { try { cursor.delete(); } catch (e) { /* best-effort */ } }
          cursor.continue();
        };
        tx.oncomplete = function () { resolve(); };
        tx.onabort = tx.onerror = function () { resolve(); };
      } catch (e) { resolve(); }
    });
  }

  function clearStore(d) {
    return new Promise(function (resolve) {
      try {
        var tx = d.transaction(DB_STORE, "readwrite");
        tx.objectStore(DB_STORE).clear();
        tx.oncomplete = function () { resolve(); };
        tx.onabort = tx.onerror = function () { resolve(); };
      } catch (e) { resolve(); }
    });
  }

  // load() -> { cacheKey, groups } | null. Reads "current", prunes stray keys and validates the shape.
  function load() {
    return db().then(function (d) {
      if (!d) return null;
      return getRecord(d).then(function (record) {
        return cleanup(d).then(function () {
          if (!record || typeof record !== "object") return null;
          return { cacheKey: normalizeKey(record.key), groups: pickGroups(record.groups) };
        });
      });
    }).catch(function () { return null; });
  }

  // save(cacheKey, groups) -> boolean. One record under "current": merged on a matching key, replaced
  // wholesale on a different one. Unknown/empty groups are dropped; the map group is sacrificed first
  // if the serialized size is absurd; a QuotaExceededError triggers one clear-and-retry.
  function save(cacheKey, groups) {
    return db().then(function (d) {
      if (!d) return false;
      var key = normalizeKey(cacheKey);
      var incoming = pickGroups(groups);
      return getRecord(d).then(function (existing) {
        var merged = {};
        if (existing && typeof existing === "object" && normalizeKey(existing.key) === key) {
          mergeGroups(merged, pickGroups(existing.groups));
        }
        mergeGroups(merged, incoming);
        if (jsonSize(merged) > MAX_TOTAL_CHARS) delete merged.map;
        // Nothing to store (an empty/unknown group set, or everything dropped by the size guard):
        // leave the cache as it is instead of writing an empty record, so an empty save never grows
        // or clobbers the cache.
        if (Object.keys(merged).length === 0) return true;
        var record = { key: key, groups: merged, savedAt: Date.now() };
        return putRecord(d, record).then(function (result) {
          if (result === true) return true;
          if (result !== "quota") { warn(); return false; }
          return clearStore(d).then(function () { return putRecord(d, record); }).then(function (retry) {
            if (retry === true) return true;
            warn();
            return false;
          });
        });
      });
    }).catch(function () { warn(); return false; });
  }

  function warn() { if (root.console && root.console.warn) root.console.warn("DDAssetCache: write failed (best-effort)"); }

  function clear() {
    return db().then(function (d) { if (!d) return; return clearStore(d); }).catch(function () { /* best-effort */ });
  }

  root.DDAssetCache = { load: load, save: save, clear: clear };
})(window);
