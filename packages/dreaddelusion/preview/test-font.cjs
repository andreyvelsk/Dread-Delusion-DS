// Run with: node packages/dreaddelusion/preview/test-font.cjs
// Covers font-loader.js: the game's UI font (Alagard LT) is read from the game files at runtime,
// applied through FontFace and cached in IndexedDB. The loader must stay defensive: without the
// bridge, or without IndexedDB, it resolves null (or still applies the font) and never breaks the
// page. This is the only place the IndexedDB path is exercised offline.
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const page = path.join(__dirname, '../page');
const source = fs.readFileSync(path.join(page, 'font-loader.js'), 'utf8');

// A minimal but valid TrueType blob: the loader scans for the 00 01 00 00 signature, walks the
// table directory and reads the name table (nameID 1) to find the family. One "name" table is
// enough for findFonts/readName to accept it.
function nameTable(family) {
  const name = Buffer.alloc(family.length * 2);
  for (let i = 0; i < family.length; i++) name.writeUInt16BE(family.charCodeAt(i), i * 2);
  const table = Buffer.alloc(6 + 12 + name.length);
  table.writeUInt16BE(0, 0);            // format
  table.writeUInt16BE(1, 2);            // count
  table.writeUInt16BE(6 + 12, 4);       // stringOffset
  table.writeUInt16BE(3, 6);            // platformID (Windows)
  table.writeUInt16BE(1, 8);            // encodingID
  table.writeUInt16BE(0x409, 10);       // languageID
  table.writeUInt16BE(1, 12);           // nameID (family)
  table.writeUInt16BE(name.length, 14); // length
  table.writeUInt16BE(0, 16);           // offset
  name.copy(table, 18);
  return table;
}

function buildSfnt(tables) {
  const records = Object.keys(tables).sort();
  const header = Buffer.alloc(12);
  header.writeUInt32BE(0x00010000, 0); // sfnt version
  header.writeUInt16BE(records.length, 4);
  const chunks = [];
  let offset = 12 + records.length * 16;
  for (const tag of records) {
    const record = Buffer.alloc(16);
    record.write(tag, 0, 'ascii');
    record.writeUInt32BE(offset, 8);
    record.writeUInt32BE(tables[tag].length, 12);
    chunks.push(record);
    offset += tables[tag].length;
  }
  for (const tag of records) chunks.push(tables[tag]);
  return Buffer.concat([header, ...chunks]);
}

function buildTtf(family) {
  return buildSfnt({ name: nameTable(family) });
}

// A minimal Alagard-like font holding one glyph made of two stacked 128-unit scanline rectangles
// that touch along a shared horizontal edge, the source of the antialiasing seam font-loader.js
// repairs. Only the tables readName/repairFont need are present.
function buildRepairTtf(family) {
  const pts = [[0, 0], [0, 128], [128, 128], [128, 0], [0, 128], [0, 256], [128, 256], [128, 128]];
  const glyf = Buffer.alloc(10 + 4 + 2 + 8 + 16 + 16);
  glyf.writeInt16BE(2, 0);              // numberOfContours
  glyf.writeInt16BE(0, 2);              // xMin
  glyf.writeInt16BE(0, 4);              // yMin
  glyf.writeInt16BE(128, 6);            // xMax
  glyf.writeInt16BE(256, 8);            // yMax
  glyf.writeUInt16BE(3, 10);            // endPtsOfContours[0]
  glyf.writeUInt16BE(7, 12);            // endPtsOfContours[1]
  glyf.writeUInt16BE(0, 14);            // instructionLength
  glyf.fill(0x01, 16, 24);              // 8 on-curve points, int16 deltas
  let prev = 0;
  for (let i = 0; i < pts.length; i++) { glyf.writeInt16BE(pts[i][0] - prev, 24 + i * 2); prev = pts[i][0]; }
  prev = 0;
  for (let i = 0; i < pts.length; i++) { glyf.writeInt16BE(pts[i][1] - prev, 40 + i * 2); prev = pts[i][1]; }

  const head = Buffer.alloc(54);
  head.writeInt16BE(0, 50);             // indexToLocFormat = short
  const maxp = Buffer.alloc(32);
  maxp.writeUInt32BE(0x00010000, 0);
  maxp.writeUInt16BE(1, 4);             // numGlyphs
  const loca = Buffer.alloc(4);
  loca.writeUInt16BE(0, 0);
  loca.writeUInt16BE(glyf.length / 2, 2);
  return buildSfnt({ glyf, head, loca, maxp, name: nameTable(family) });
}

function arrayBufferOf(buf) {
  return buf.buffer.slice(buf.byteOffset, buf.byteOffset + buf.byteLength);
}

// A fake IndexedDB backed by a Map, enough for the loader's get/put.
function fakeIndexedDB(cache) {
  const store = {
    get(key) { const req = {}; queueMicrotask(() => { req.result = cache.get(key) || null; if (req.onsuccess) req.onsuccess(); }); return req; },
    put(value, key) { cache.set(key, value); },
    delete(key) { cache.delete(key); },
  };
  return { open() { const req = {}; queueMicrotask(() => { req.result = { transaction: () => ({ objectStore: () => store }) }; if (req.onsuccess) req.onsuccess(); }); return req; } };
}

// The page's globals are the vm context itself (window === global), so bare URL/Blob/FontFace and
// root.FontFace resolve to the same stubs, exactly as in a browser.
function loadFontLoader(globals, fetchImpl) {
  const context = Object.assign({ console, fetch: fetchImpl }, globals);
  context.window = context;
  vm.createContext(context);
  vm.runInContext(source, context, { filename: 'font-loader.js' });
  return context.DDFont;
}

function fontGlobals(extra) {
  return Object.assign({
    droiddeck: { gameFileUrl: p => 'https://dreaddelusion.companion.droiddeck/game/' + p },
    FontFace: class { constructor(family, src) { this.family = family; this.src = src; } load() { return Promise.resolve(this); } },
    document: { fonts: { add: () => {} }, documentElement: { classList: { add: () => {} } } },
    URL: { createObjectURL: () => 'blob:fake', revokeObjectURL: () => {} },
    Blob: class { constructor(parts, opts) { this.parts = parts; this.type = opts && opts.type; } },
  }, extra);
}

(async () => {
  // 1. Without the bridge the loader resolves null and never touches the network.
  const bare = loadFontLoader({}, async () => { throw new Error('must not fetch'); });
  assert.equal(await bare.load(), null, 'no bridge -> null');

  // 2. With the bridge, the font is fetched from the game files, applied and cached in IndexedDB.
  const cache = new Map();
  const applied = [];
  const ttf = buildTtf('Alagard LT');
  let fetched = null;
  const font = loadFontLoader(fontGlobals({
    indexedDB: fakeIndexedDB(cache),
    document: { fonts: { add: f => applied.push(f) }, documentElement: { classList: { add: () => {} } } },
  }), async url => { fetched = url; return { ok: true, arrayBuffer: async () => arrayBufferOf(ttf) }; });
  assert.equal(await font.load(), 'Alagard', 'the game font is applied');
  assert.equal(fetched, 'https://dreaddelusion.companion.droiddeck/game/windows_content/Dread Delusion_Data/resources.assets', 'the asset is read from the game files');
  assert.equal(applied.length, 1, 'the FontFace is added');
  assert.ok(cache.has('alagard-lt-v3'), 'the font bytes are cached in IndexedDB');

  // 3. A second load uses the IndexedDB cache and does not fetch again.
  const applied2 = [];
  let fetched2 = 0;
  const font2 = loadFontLoader(fontGlobals({
    indexedDB: fakeIndexedDB(new Map(cache)),
    document: { fonts: { add: f => applied2.push(f) }, documentElement: { classList: { add: () => {} } } },
  }), async () => { fetched2++; return { ok: true, arrayBuffer: async () => arrayBufferOf(ttf) }; });
  assert.equal(await font2.load(), 'Alagard', 'the cached font is applied');
  assert.equal(fetched2, 0, 'the cache avoids the asset read');
  assert.equal(applied2.length, 1, 'the FontFace is added from the cache');

  // 4. Without IndexedDB the loader still works (the cache is best-effort).
  const applied3 = [];
  const font3 = loadFontLoader(fontGlobals({
    document: { fonts: { add: f => applied3.push(f) }, documentElement: { classList: { add: () => {} } } },
  }), async () => ({ ok: true, arrayBuffer: async () => arrayBufferOf(ttf) }));
  assert.equal(await font3.load(), 'Alagard', 'no IndexedDB -> still applies the font');
  assert.equal(applied3.length, 1, 'the FontFace is added without a cache');

  // 5. A stale cache entry (a different "Alagard" without the LT/Cyrillic family) and the legacy
  // keys are rejected: the loader extracts the real Alagard LT and replaces the cache entry.
  const staleCache = new Map([
    ['alagard-lt-v3', buildTtf('Alagard')],
    ['alagard-lt-v2', buildTtf('Alagard LT')],
    ['alagard-v1', buildTtf('Alagard')],
  ]);
  let fetched5 = 0;
  const applied5 = [];
  const font5 = loadFontLoader(fontGlobals({
    indexedDB: fakeIndexedDB(staleCache),
    document: { fonts: { add: f => applied5.push(f) }, documentElement: { classList: { add: () => {} } } },
  }), async () => { fetched5++; return { ok: true, arrayBuffer: async () => arrayBufferOf(ttf) }; });
  assert.equal(await font5.load(), 'Alagard', 'stale cache -> fresh font is applied');
  assert.equal(fetched5, 1, 'stale cache forces a fresh extraction');
  assert.equal(applied5.length, 1, 'the fresh FontFace is added');
  assert.ok(Buffer.from(staleCache.get('alagard-lt-v3')).equals(ttf), 'the stale cache entry is replaced');
  assert.ok(!staleCache.has('alagard-lt-v2'), 'the previous cache key is removed');
  assert.ok(!staleCache.has('alagard-v1'), 'the legacy cache key is removed');

  // 6. Corrupt cached bytes are rejected as well.
  const corruptCache = new Map([['alagard-lt-v3', new Uint8Array([1, 2, 3, 4])]]);
  let fetched6 = 0;
  const applied6 = [];
  const font6 = loadFontLoader(fontGlobals({
    indexedDB: fakeIndexedDB(corruptCache),
    document: { fonts: { add: f => applied6.push(f) }, documentElement: { classList: { add: () => {} } } },
  }), async () => { fetched6++; return { ok: true, arrayBuffer: async () => arrayBufferOf(ttf) }; });
  assert.equal(await font6.load(), 'Alagard', 'corrupt cache -> fresh font is applied');
  assert.equal(fetched6, 1, 'corrupt cache forces a fresh extraction');
  assert.equal(applied6.length, 1, 'the FontFace is added after corruption recovery');
  assert.ok(corruptCache.has('alagard-lt-v3'), 'the corrupt entry is replaced');

  // 7. A glyph built from touching scanline rectangles is merged into one clean contour before
  // it is cached and applied: no shared internal edge remains for the rasterizer to seam.
  const repairSource = buildRepairTtf('Alagard LT');
  const repairCache = new Map();
  let fetched7 = 0;
  const applied7 = [];
  const font7 = loadFontLoader(fontGlobals({
    indexedDB: fakeIndexedDB(repairCache),
    document: { fonts: { add: f => applied7.push(f) }, documentElement: { classList: { add: () => {} } } },
  }), async () => { fetched7++; return { ok: true, arrayBuffer: async () => arrayBufferOf(repairSource) }; });
  assert.equal(await font7.load(), 'Alagard', 'the repaired game font is applied');
  assert.equal(fetched7, 1, 'the asset is read once');
  const repaired = Buffer.from(repairCache.get('alagard-lt-v3'));
  assert.ok(!repaired.equals(repairSource), 'the extracted font is rewritten');
  function findTable(buf, tag) {
    const count = buf.readUInt16BE(4);
    for (let i = 0; i < count; i++) {
      const rec = 12 + i * 16;
      if (buf.toString('ascii', rec, rec + 4) === tag) {
        return { off: buf.readUInt32BE(rec + 8), len: buf.readUInt32BE(rec + 12) };
      }
    }
    return null;
  }
  const head7 = findTable(repaired, 'head');
  const loca7 = findTable(repaired, 'loca');
  const glyf7 = findTable(repaired, 'glyf');
  assert.ok(head7 && loca7 && glyf7, 'repaired font keeps its sfnt tables');
  assert.equal(repaired.readInt16BE(head7.off + 50), 0, 'loca stays in short format');
  let wholeSum = 0;
  for (let i = 0; i < repaired.length; i += 4) wholeSum = (wholeSum + repaired.readUInt32BE(i)) >>> 0;
  assert.equal(wholeSum, 0xB1B0AFBA, 'head checksum adjustment matches the rebuilt font');
  const glyphStart = repaired.readUInt16BE(loca7.off) * 2;
  const glyphEnd = repaired.readUInt16BE(loca7.off + 2) * 2;
  assert.equal(repaired.readInt16BE(glyf7.off + glyphStart), 1, 'the two touching rectangles become one contour');
  assert.equal(repaired.readUInt16BE(glyf7.off + glyphStart + 10), 3, 'the merged contour has four points');
  assert.equal(repaired.readInt16BE(glyf7.off + glyphStart + 8), 256, 'the glyph bbox still covers both rows');
  assert.equal(glyphEnd - glyphStart, 36, 'the merged glyph is compact and 4-byte padded');

  // The repaired bytes also pass the cache validator on the next load.
  let fetched8 = 0;
  const font8 = loadFontLoader(fontGlobals({
    indexedDB: fakeIndexedDB(new Map(repairCache)),
    document: { fonts: { add: () => {} }, documentElement: { classList: { add: () => {} } } },
  }), async () => { fetched8++; return { ok: true, arrayBuffer: async () => arrayBufferOf(repairSource) }; });
  assert.equal(await font8.load(), 'Alagard', 'the cached repaired font is applied');
  assert.equal(fetched8, 0, 'the repaired cache avoids another asset read');

  console.log('font-loader tests passed');
})().catch(e => { console.error(e); process.exit(1); });
