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
function buildTtf(family) {
  const name = Buffer.alloc(family.length * 2);
  for (let i = 0; i < family.length; i++) name.writeUInt16BE(family.charCodeAt(i), i * 2);
  const nameTable = Buffer.alloc(6 + 12 + name.length);
  nameTable.writeUInt16BE(0, 0);            // format
  nameTable.writeUInt16BE(1, 2);            // count
  nameTable.writeUInt16BE(6 + 12, 4);       // stringOffset
  nameTable.writeUInt16BE(3, 6);            // platformID (Windows)
  nameTable.writeUInt16BE(1, 8);            // encodingID
  nameTable.writeUInt16BE(0x409, 10);       // languageID
  nameTable.writeUInt16BE(1, 12);           // nameID (family)
  nameTable.writeUInt16BE(name.length, 14); // length
  nameTable.writeUInt16BE(0, 16);           // offset
  name.copy(nameTable, 18);
  const header = Buffer.alloc(12);
  header.writeUInt32BE(0x00010000, 0);      // sfnt version
  header.writeUInt16BE(1, 4);               // numTables
  const record = Buffer.alloc(16);
  record.write('name', 0, 'ascii');
  record.writeUInt32BE(12 + 16, 8);         // table offset (header + one record)
  record.writeUInt32BE(nameTable.length, 12);
  return Buffer.concat([header, record, nameTable]);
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
  assert.ok(cache.has('alagard-lt-v2'), 'the font bytes are cached in IndexedDB');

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
  // key are rejected: the loader extracts the real Alagard LT and replaces the cache entry.
  const staleCache = new Map([['alagard-lt-v2', buildTtf('Alagard')], ['alagard-v1', buildTtf('Alagard')]]);
  let fetched5 = 0;
  const applied5 = [];
  const font5 = loadFontLoader(fontGlobals({
    indexedDB: fakeIndexedDB(staleCache),
    document: { fonts: { add: f => applied5.push(f) }, documentElement: { classList: { add: () => {} } } },
  }), async () => { fetched5++; return { ok: true, arrayBuffer: async () => arrayBufferOf(ttf) }; });
  assert.equal(await font5.load(), 'Alagard', 'stale cache -> fresh font is applied');
  assert.equal(fetched5, 1, 'stale cache forces a fresh extraction');
  assert.equal(applied5.length, 1, 'the fresh FontFace is added');
  assert.ok(Buffer.from(staleCache.get('alagard-lt-v2')).equals(ttf), 'the stale cache entry is replaced');
  assert.ok(!staleCache.has('alagard-v1'), 'the legacy cache key is removed');

  // 6. Corrupt cached bytes are rejected as well.
  const corruptCache = new Map([['alagard-lt-v2', new Uint8Array([1, 2, 3, 4])]]);
  let fetched6 = 0;
  const applied6 = [];
  const font6 = loadFontLoader(fontGlobals({
    indexedDB: fakeIndexedDB(corruptCache),
    document: { fonts: { add: f => applied6.push(f) }, documentElement: { classList: { add: () => {} } } },
  }), async () => { fetched6++; return { ok: true, arrayBuffer: async () => arrayBufferOf(ttf) }; });
  assert.equal(await font6.load(), 'Alagard', 'corrupt cache -> fresh font is applied');
  assert.equal(fetched6, 1, 'corrupt cache forces a fresh extraction');
  assert.equal(applied6.length, 1, 'the FontFace is added after corruption recovery');
  assert.ok(corruptCache.has('alagard-lt-v2'), 'the corrupt entry is replaced');

  console.log('font-loader tests passed');
})().catch(e => { console.error(e); process.exit(1); });
