(function (root) {
  "use strict";
  // Method B: use the game's own UI font (Alagard LT) for every text on the page, read straight
  // from the player's copy of the game at runtime. Nothing is redistributed, and the page switches
  // to the font only when the read succeeds; otherwise it keeps its fallback stack.
  const FAMILY = "Alagard";
  // The real asset is "Alagard LT" (the only pixel font in the game with Cyrillic). Older caches may
  // hold a Latin-only "Alagard" from a different source, so both extraction and cache validation
  // check the exact family name.
  const EXPECTED_FAMILY = /^Alagard LT$/i;
  const FALLBACK = "Georgia, serif";
  // The asset file that holds the TMP font. The path depends on the game build, so a few known
  // locations are tried in order; the scan itself is offset-independent.
  const ASSET_PATHS = [
    "windows_content/Dread Delusion_Data/resources.assets",
    "windows_content/resources.assets",
    "resources.assets",
  ];
  const DB_NAME = "dd-companion-fonts";
  const DB_STORE = "fonts";
  const DB_KEY = "alagard-lt-v2";
  const DB_LEGACY_KEYS = ["alagard-v1"];

  let family = null;
  let loadPromise = null;

  // --- TrueType scan (ported from the probe's extract-test.html) ---
  function readName(buf, dv, base, tables) {
    if (!tables["name"]) return "?";
    const b = base + tables["name"][0];
    const count = dv.getUint16(b + 2), strOff = dv.getUint16(b + 4);
    for (let i = 0; i < count; i++) {
      const rec = b + 6 + i * 12;
      const pID = dv.getUint16(rec), nID = dv.getUint16(rec + 6);
      const len = dv.getUint16(rec + 8), off = dv.getUint16(rec + 10);
      if (nID !== 1) continue;
      const s = b + strOff + off;
      let str = "";
      if (pID === 0 || pID === 3) { for (let k = 0; k < len; k += 2) str += String.fromCharCode((buf[s + k] << 8) | buf[s + k + 1]); }
      else { for (let k = 0; k < len; k++) str += String.fromCharCode(buf[s + k]); }
      if (str.trim()) return str;
    }
    return "?";
  }

  function findFonts(buf) {
    const dv = new DataView(buf.buffer, buf.byteOffset, buf.byteLength);
    const out = [];
    for (let i = 0; i < buf.length - 12; i++) {
      if (buf[i] !== 0 || buf[i + 1] !== 1 || buf[i + 2] !== 0 || buf[i + 3] !== 0) continue;
      const numTables = dv.getUint16(i + 4);
      if (numTables < 1 || numTables > 40) continue;
      if (i + 12 + numTables * 16 > buf.length) continue;
      let maxEnd = i + 12, ok = true;
      const tables = {};
      for (let t = 0; t < numTables; t++) {
        const rec = i + 12 + t * 16;
        const tag = String.fromCharCode(buf[rec], buf[rec + 1], buf[rec + 2], buf[rec + 3]);
        const off = dv.getUint32(rec + 8), len = dv.getUint32(rec + 12);
        if (off + len > buf.length - i) { ok = false; break; }
        tables[tag] = [off, len];
        maxEnd = Math.max(maxEnd, i + off + len);
      }
      if (!ok) continue;
      out.push({ off: i, size: maxEnd - i, family: readName(buf, dv, i, tables) });
    }
    return out;
  }

  // The family of a standalone font blob (base offset 0), or null when it is not a valid sfnt with
  // a readable name table. Used to reject stale/corrupt entries in the IndexedDB cache.
  function fontFamily(buf) {
    if (!buf || buf.length < 12) return null;
    try {
      const dv = new DataView(buf.buffer, buf.byteOffset, buf.byteLength);
      if (buf[0] !== 0 || buf[1] !== 1 || buf[2] !== 0 || buf[3] !== 0) return null;
      const numTables = dv.getUint16(4);
      if (numTables < 1 || numTables > 40 || 12 + numTables * 16 > buf.length) return null;
      const tables = {};
      for (let t = 0; t < numTables; t++) {
        const rec = 12 + t * 16;
        const tag = String.fromCharCode(buf[rec], buf[rec + 1], buf[rec + 2], buf[rec + 3]);
        const off = dv.getUint32(rec + 8), len = dv.getUint32(rec + 12);
        if (off + len > buf.length) return null;
        tables[tag] = [off, len];
      }
      if (!tables["name"]) return null;
      const family = readName(buf, dv, 0, tables);
      return family && family !== "?" ? family : null;
    } catch (e) {
      return null;
    }
  }

  function asBytes(value) {
    if (!value) return null;
    if (ArrayBuffer.isView(value)) return new Uint8Array(value.buffer, value.byteOffset, value.byteLength);
    if (value instanceof ArrayBuffer) return new Uint8Array(value);
    return null;
  }

  // --- IndexedDB cache of the extracted font, so later loads skip the multi-megabyte asset read ---
  let dbPromise = null;
  function db() {
    if (dbPromise) return dbPromise;
    dbPromise = new Promise(function (resolve) {
      if (!root.indexedDB) { resolve(null); return; }
      let req;
      try { req = root.indexedDB.open(DB_NAME, 1); } catch (e) { resolve(null); return; }
      req.onupgradeneeded = function () { req.result.createObjectStore(DB_STORE); };
      req.onsuccess = function () { resolve(req.result); };
      req.onerror = function () { resolve(null); };
    });
    return dbPromise;
  }
  function dbGet(key) {
    return db().then(function (d) {
      if (!d) return null;
      return new Promise(function (resolve) {
        try {
          const req = d.transaction(DB_STORE, "readonly").objectStore(DB_STORE).get(key);
          req.onsuccess = function () { resolve(req.result || null); };
          req.onerror = function () { resolve(null); };
        } catch (e) { resolve(null); }
      });
    });
  }
  function dbPut(key, value) {
    return db().then(function (d) {
      if (!d) return;
      try { d.transaction(DB_STORE, "readwrite").objectStore(DB_STORE).put(value, key); } catch (e) { /* cache is best-effort */ }
    });
  }
  function dbDelete(key) {
    return db().then(function (d) {
      if (!d) return;
      try { d.transaction(DB_STORE, "readwrite").objectStore(DB_STORE).delete(key); } catch (e) { /* cache is best-effort */ }
    });
  }

  async function fetchAsset() {
    for (const path of ASSET_PATHS) {
      try {
        const res = await fetch(root.droiddeck.gameFileUrl(path));
        if (res.ok) return new Uint8Array(await res.arrayBuffer());
      } catch (e) { /* try the next known location */ }
    }
    console.warn("[font-loader] Alagard asset not found in the game files");
    return null;
  }

  async function extract() {
    const buf = await fetchAsset();
    if (!buf) return null;
    const alagard = findFonts(buf).find(function (f) { return EXPECTED_FAMILY.test(f.family); });
    if (!alagard) return null;
    return buf.slice(alagard.off, alagard.off + alagard.size);
  }

  async function apply(bytes) {
    const url = URL.createObjectURL(new Blob([bytes], { type: "font/ttf" }));
    try {
      const face = new FontFace(FAMILY, "url(" + url + ")");
      await face.load();
      root.document.fonts.add(face);
    } finally {
      URL.revokeObjectURL(url);
    }
    root.document.documentElement.classList.add("game-font");
    family = FAMILY;
  }

  async function run() {
    if (!root.droiddeck || typeof root.droiddeck.gameFileUrl !== "function") return null;
    if (typeof root.FontFace !== "function" || !root.document || !root.document.fonts) return null;
    try {
      let cached = asBytes(await dbGet(DB_KEY));
      let fromCache = !!cached && EXPECTED_FAMILY.test(fontFamily(cached) || "");
      let bytes = fromCache ? cached : null;
      if (!fromCache) {
        if (cached) dbDelete(DB_KEY);
        for (const legacy of DB_LEGACY_KEYS) dbDelete(legacy);
        bytes = await extract();
        if (bytes) dbPut(DB_KEY, bytes);
      }
      if (!bytes) return null;
      try {
        await apply(bytes);
      } catch (e) {
        // A corrupt cache entry must not brick the font forever: drop it and extract once more.
        if (!fromCache) throw e;
        dbDelete(DB_KEY);
        bytes = await extract();
        if (!bytes) return null;
        dbPut(DB_KEY, bytes);
        await apply(bytes);
      }
      return family;
    } catch (e) {
      return null;
    }
  }

  function load() {
    if (!loadPromise) loadPromise = run();
    return loadPromise;
  }

  root.DDFont = { load: load, family: function () { return family; }, fallback: FALLBACK };
  load();
})(window);
