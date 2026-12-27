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
  // v3: glyph outlines repaired (touching scanline rectangles merged into clean contours).
  const DB_KEY = "alagard-lt-v3";
  const DB_LEGACY_KEYS = ["alagard-v1", "alagard-lt-v2"];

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

  // --- Outline repair ---
  // Alagard LT is a pixel font whose glyphs are stored as one 4-point rectangle per 128-unit
  // scanline of the glyph's pixel grid. Adjacent scanline rectangles only touch along a shared
  // horizontal edge. At the page's fractional device scale (16 CSS px at DPR ~2.3 makes one font
  // pixel 2.17 device px) Skia/FreeType antialiasing leaves a translucent seam along those
  // internal edges: every letter gets a thin horizontal stripe. Merge the touching rectangles
  // into the union outline by tracing the 128-unit cell grid; the glyph shape is unchanged, only
  // the internal shared edges disappear.
  const GLYPH_UNIT = 128;

  function glyphVKey(x, y) { return x + "," + y; }
  function glyphDir(x1, y1, x2, y2) {
    if (x2 > x1) return 0; // east
    if (y2 < y1) return 1; // south
    if (x2 < x1) return 2; // west
    return 3;              // north
  }

  function parseRectContours(buf, dv, start, end) {
    if (end - start < 10) return null;
    const contourCount = dv.getInt16(start);
    if (contourCount <= 0) return null;
    let p = start + 10;
    if (p + contourCount * 2 > end) return null;
    const ends = [];
    for (let i = 0; i < contourCount; i++) ends.push(dv.getUint16(p + i * 2));
    const pointCount = ends[contourCount - 1] + 1;
    p += contourCount * 2;
    if (pointCount <= 0 || p + 2 > end) return null;
    const instructionLen = dv.getUint16(p);
    p += 2 + instructionLen;
    if (p > end) return null;

    const flags = [];
    while (flags.length < pointCount) {
      if (p >= end) return null;
      const f = buf[p++];
      flags.push(f);
      if (f & 8) {
        if (p >= end) return null;
        const repeat = buf[p++];
        for (let k = 0; k < repeat; k++) flags.push(f);
      }
    }
    if (flags.length !== pointCount) return null;

    const xs = [], ys = [];
    let x = 0, y = 0;
    for (let i = 0; i < pointCount; i++) {
      const f = flags[i];
      if (f & 2) {
        if (p >= end) return null;
        let dx = buf[p++];
        if (!(f & 16)) dx = -dx;
        x += dx;
      } else if (!(f & 16)) {
        if (p + 2 > end) return null;
        x += dv.getInt16(p); p += 2;
      }
      xs.push(x);
    }
    for (let i = 0; i < pointCount; i++) {
      const f = flags[i];
      if (f & 4) {
        if (p >= end) return null;
        let dy = buf[p++];
        if (!(f & 32)) dy = -dy;
        y += dy;
      } else if (!(f & 32)) {
        if (p + 2 > end) return null;
        y += dv.getInt16(p); p += 2;
      }
      ys.push(y);
    }

    const rects = [];
    let first = 0;
    for (let c = 0; c < contourCount; c++) {
      const last = ends[c];
      if (last < first || last - first + 1 !== 4) return null;
      let x0 = Infinity, y0 = Infinity, x1 = -Infinity, y1 = -Infinity;
      for (let i = first; i <= last; i++) {
        if (!(flags[i] & 1)) return null;
        if (xs[i] % GLYPH_UNIT !== 0 || ys[i] % GLYPH_UNIT !== 0) return null;
        if (xs[i] < x0) x0 = xs[i];
        if (xs[i] > x1) x1 = xs[i];
        if (ys[i] < y0) y0 = ys[i];
        if (ys[i] > y1) y1 = ys[i];
      }
      if (!(x1 > x0) || !(y1 > y0)) return null;
      // All 4 points must be the corners of the rectangle (not an arbitrary 4-point shape).
      for (let i = first; i <= last; i++) {
        if ((xs[i] !== x0 && xs[i] !== x1) || (ys[i] !== y0 && ys[i] !== y1)) return null;
      }
      rects.push([x0 / GLYPH_UNIT, y0 / GLYPH_UNIT, x1 / GLYPH_UNIT, y1 / GLYPH_UNIT]);
      first = last + 1;
    }
    return rects;
  }

  function traceGlyphOutlines(rects) {
    const cells = new Set();
    for (let r = 0; r < rects.length; r++) {
      const rect = rects[r];
      for (let ix = rect[0]; ix < rect[2]; ix++) {
        for (let iy = rect[1]; iy < rect[3]; iy++) cells.add(glyphVKey(ix, iy));
      }
    }
    // Each cell contributes a clockwise square; shared edges cancel in opposite directions.
    const edgeMap = new Map();
    function addEdge(x1, y1, x2, y2) {
      const key = glyphVKey(x1, y1) + ">" + glyphVKey(x2, y2);
      const rev = glyphVKey(x2, y2) + ">" + glyphVKey(x1, y1);
      if (edgeMap.has(rev)) edgeMap.delete(rev);
      else edgeMap.set(key, { x1: x1, y1: y1, x2: x2, y2: y2 });
    }
    cells.forEach(function (key) {
      const comma = key.indexOf(",");
      const ix = parseInt(key.slice(0, comma), 10);
      const iy = parseInt(key.slice(comma + 1), 10);
      addEdge(ix, iy, ix, iy + 1);
      addEdge(ix, iy + 1, ix + 1, iy + 1);
      addEdge(ix + 1, iy + 1, ix + 1, iy);
      addEdge(ix + 1, iy, ix, iy);
    });

    const outgoing = new Map();
    edgeMap.forEach(function (e) {
      const key = glyphVKey(e.x1, e.y1);
      if (!outgoing.has(key)) outgoing.set(key, []);
      outgoing.get(key).push(e);
    });

    function takeEdge(list, index) {
      const edge = list.splice(index, 1)[0];
      return edge;
    }

    const loops = [];
    while (outgoing.size) {
      const firstKey = outgoing.keys().next().value;
      const firstList = outgoing.get(firstKey);
      const first = firstList.pop();
      if (!firstList.length) outgoing.delete(firstKey);

      const loop = [[first.x1, first.y1]];
      let cx = first.x2, cy = first.y2;
      let inDir = glyphDir(first.x1, first.y1, first.x2, first.y2);
      while (cx !== first.x1 || cy !== first.y1) {
        loop.push([cx, cy]);
        const key = glyphVKey(cx, cy);
        const list = outgoing.get(key);
        if (!list || !list.length) return null;
        let next = null;
        if (list.length === 1) {
          next = takeEdge(list, 0);
          outgoing.delete(key);
        } else {
          // At a corner where two cells only touch diagonally, keep the loop on its own cell:
          // prefer the right turn, then straight, left.
          const preferences = [1, 0, 3, 2];
          for (let q = 0; q < preferences.length && !next; q++) {
            const want = (inDir + preferences[q]) % 4;
            for (let i = 0; i < list.length; i++) {
              if (glyphDir(cx, cy, list[i].x2, list[i].y2) === want) {
                next = takeEdge(list, i);
                break;
              }
            }
          }
          if (!next) return null;
          if (!list.length) outgoing.delete(key);
        }
        inDir = glyphDir(cx, cy, next.x2, next.y2);
        cx = next.x2; cy = next.y2;
      }

      // Drop collinear grid vertices so each loop is a compact polygon.
      const simple = [];
      const n = loop.length;
      for (let i = 0; i < n; i++) {
        const a = loop[(i + n - 1) % n], b = loop[i], c = loop[(i + 1) % n];
        if ((b[0] - a[0]) * (c[1] - b[1]) - (b[1] - a[1]) * (c[0] - b[0]) !== 0) {
          simple.push([b[0] * GLYPH_UNIT, b[1] * GLYPH_UNIT]);
        }
      }
      if (!simple.length) return null;
      loops.push(simple);
    }
    return loops;
  }

  function encodeSimpleGlyph(loops) {
    let points = 0;
    for (let i = 0; i < loops.length; i++) points += loops[i].length;
    if (!loops.length || !points) return null;
    const size = 12 + loops.length * 2 + points * 5;
    const bytes = new Uint8Array(size);
    const dv = new DataView(bytes.buffer);
    let xMin = Infinity, yMin = Infinity, xMax = -Infinity, yMax = -Infinity;
    for (let l = 0; l < loops.length; l++) {
      for (let i = 0; i < loops[l].length; i++) {
        const pt = loops[l][i];
        if (pt[0] < xMin) xMin = pt[0];
        if (pt[0] > xMax) xMax = pt[0];
        if (pt[1] < yMin) yMin = pt[1];
        if (pt[1] > yMax) yMax = pt[1];
      }
    }
    dv.setInt16(0, loops.length);
    dv.setInt16(2, xMin); dv.setInt16(4, yMin);
    dv.setInt16(6, xMax); dv.setInt16(8, yMax);
    let pos = 10;
    let end = -1;
    for (let l = 0; l < loops.length; l++) {
      end += loops[l].length;
      dv.setUint16(pos, end); pos += 2;
    }
    dv.setUint16(pos, 0); pos += 2; // instructionLength = 0
    for (let i = 0; i < points; i++) bytes[pos + i] = 0x01; // on-curve, int16 deltas
    pos += points;
    let prev = 0;
    for (let l = 0; l < loops.length; l++) {
      for (let i = 0; i < loops[l].length; i++) {
        const x = loops[l][i][0];
        const dx = x - prev;
        if (dx < -32768 || dx > 32767) return null;
        dv.setInt16(pos, dx); pos += 2; prev = x;
      }
    }
    prev = 0;
    for (let l = 0; l < loops.length; l++) {
      for (let i = 0; i < loops[l].length; i++) {
        const y = loops[l][i][1];
        const dy = y - prev;
        if (dy < -32768 || dy > 32767) return null;
        dv.setInt16(pos, dy); pos += 2; prev = y;
      }
    }
    return bytes;
  }

  function sfntChecksum(bytes) {
    let sum = 0;
    const full = bytes.length & ~3;
    for (let i = 0; i < full; i += 4) {
      sum = (sum + (((bytes[i] << 24) | (bytes[i + 1] << 16) | (bytes[i + 2] << 8) | bytes[i + 3]) >>> 0)) >>> 0;
    }
    if (full < bytes.length) {
      let word = 0;
      for (let k = 0; k < 4; k++) word = (word << 8) | (full + k < bytes.length ? bytes[full + k] : 0);
      sum = (sum + (word >>> 0)) >>> 0;
    }
    return sum >>> 0;
  }

  function repairFont(buf) {
    try {
      if (!buf || buf.length < 12) return buf;
      const dv = new DataView(buf.buffer, buf.byteOffset, buf.byteLength);
      if (buf[0] !== 0 || buf[1] !== 1 || buf[2] !== 0 || buf[3] !== 0) return buf;
      const numTables = dv.getUint16(4);
      if (numTables < 1 || numTables > 40 || 12 + numTables * 16 > buf.length) return buf;
      const records = [];
      const tables = {};
      for (let t = 0; t < numTables; t++) {
        const rec = 12 + t * 16;
        const tag = String.fromCharCode(buf[rec], buf[rec + 1], buf[rec + 2], buf[rec + 3]);
        const off = dv.getUint32(rec + 8), len = dv.getUint32(rec + 12);
        if (off + len > buf.length) return buf;
        tables[tag] = { off: off, len: len };
        records.push({ tag: tag, off: off, len: len });
      }
      if (!tables["glyf"] || !tables["loca"] || !tables["head"] || !tables["maxp"]) return buf;
      const head = tables["head"], maxp = tables["maxp"];
      if (head.len < 54 || maxp.len < 10) return buf;
      const numGlyphs = dv.getUint16(maxp.off + 4);
      const locaFormat = dv.getInt16(head.off + 50);
      if (locaFormat !== 0 && locaFormat !== 1) return buf;
      const locaEntry = locaFormat === 0 ? 2 : 4;
      if (tables["loca"].len < (numGlyphs + 1) * locaEntry) return buf;
      const offsets = new Array(numGlyphs + 1);
      for (let g = 0; g <= numGlyphs; g++) {
        offsets[g] = locaFormat === 0
          ? dv.getUint16(tables["loca"].off + g * 2) * 2
          : dv.getUint32(tables["loca"].off + g * 4);
        if (offsets[g] > tables["glyf"].len) return buf;
      }

      const glyf = tables["glyf"];
      const chunks = [];
      const newOffsets = new Array(numGlyphs + 1);
      let total = 0;
      function pushChunk(chunk) {
        chunks.push(chunk);
        total += chunk.length;
        const pad = (4 - total % 4) % 4;
        if (pad) { chunks.push(new Uint8Array(pad)); total += pad; }
      }
      for (let g = 0; g < numGlyphs; g++) {
        newOffsets[g] = total;
        const start = offsets[g], end = offsets[g + 1];
        if (end <= start) continue;
        const rects = parseRectContours(buf, dv, glyf.off + start, glyf.off + end);
        let repaired = null;
        if (rects && rects.length) {
          const loops = traceGlyphOutlines(rects);
          if (loops) repaired = encodeSimpleGlyph(loops);
        }
        pushChunk(repaired || buf.subarray(glyf.off + start, glyf.off + end));
      }
      newOffsets[numGlyphs] = total;

      const shortLoca = total <= 0x1FFFE;
      const newLoca = new Uint8Array((numGlyphs + 1) * (shortLoca ? 2 : 4));
      const locaDv = new DataView(newLoca.buffer);
      for (let g = 0; g <= numGlyphs; g++) {
        if (shortLoca) locaDv.setUint16(g * 2, newOffsets[g] / 2);
        else locaDv.setUint32(g * 4, newOffsets[g]);
      }
      const newGlyf = new Uint8Array(total);
      let glyphPos = 0;
      for (let i = 0; i < chunks.length; i++) {
        newGlyf.set(chunks[i], glyphPos);
        glyphPos += chunks[i].length;
      }
      const newHead = buf.slice(head.off, head.off + head.len);
      const headDv = new DataView(newHead.buffer);
      headDv.setUint32(8, 0); // checkSumAdjustment, recomputed below
      headDv.setInt16(50, shortLoca ? 0 : 1);
      const replacements = { glyf: newGlyf, loca: newLoca, head: newHead };

      const layout = [];
      let pos = (12 + numTables * 16 + 3) & ~3;
      for (let i = 0; i < records.length; i++) {
        const rec = records[i];
        const blob = replacements[rec.tag] || buf.subarray(rec.off, rec.off + rec.len);
        layout.push({ tag: rec.tag, blob: blob, off: pos, len: blob.length, checksum: sfntChecksum(blob) });
        pos += blob.length;
        pos = (pos + 3) & ~3;
      }
      const out = new Uint8Array(pos);
      out.set(buf.subarray(0, 12), 0);
      const outDv = new DataView(out.buffer);
      let headOut = -1;
      for (let i = 0; i < layout.length; i++) {
        const item = layout[i];
        const rec = 12 + i * 16;
        for (let k = 0; k < 4; k++) out[rec + k] = item.tag.charCodeAt(k);
        outDv.setUint32(rec + 4, item.checksum);
        outDv.setUint32(rec + 8, item.off);
        outDv.setUint32(rec + 12, item.len);
        out.set(item.blob, item.off);
        if (item.tag === "head") headOut = item.off;
      }
      if (headOut < 0) return buf;
      let sum = 0;
      for (let i = 0; i < out.length; i += 4) sum = (sum + outDv.getUint32(i)) >>> 0;
      outDv.setUint32(headOut + 8, (0xB1B0AFBA - sum) >>> 0);
      return out;
    } catch (e) {
      return buf;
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
    return repairFont(buf.slice(alagard.off, alagard.off + alagard.size));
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
