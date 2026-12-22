// Run with: node packages/dreaddelusion/preview/test-asset-cache.cjs
// Covers asset-cache.js: the static-asset IndexedDB cache (map / journal / cards). The cache keeps
// exactly ONE record under the fixed key "current": a matching key merges the groups, a different key
// replaces them wholesale, and empty/unknown groups never create or clobber a record. The store must
// therefore never grow across reloads or companion/game updates. Everything is best-effort: a missing
// IndexedDB or a QuotaExceededError must not throw out of load()/save().
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const page = path.join(__dirname, '../page');
const source = fs.readFileSync(path.join(page, 'asset-cache.js'), 'utf8');

// A fake IndexedDB backed by a Map, enough for the cache's open/get/put/clear/openCursor. `control`
// lets a test inject a failing put (QuotaExceededError) and count writes. Each operation settles in a
// microtask (like the real API), so the cache's synchronous onsuccess/oncomplete wiring works.
function fakeIndexedDB(store, control) {
  control = control || {};
  control.failPut = control.failPut || 0;
  control.failName = control.failName || 'QuotaExceededError';
  control.puts = control.puts || 0;

  function makeTx() {
    const tx = { error: null, oncomplete: null, onabort: null, onerror: null };
    let pending = 0;
    let done = false;
    function finish() { if (done) return; done = true; if (tx.oncomplete) tx.oncomplete(); }
    function abort(name) { if (done) return; done = true; tx.error = { name }; if (tx.onabort) tx.onabort(); else if (tx.onerror) tx.onerror(); }
    tx.objectStore = () => ({
      get(key) {
        const req = {};
        queueMicrotask(() => { req.result = store.get(key); if (req.onsuccess) req.onsuccess(); });
        return req;
      },
      put(value, key) {
        pending++;
        queueMicrotask(() => {
          if (control.failPut > 0) { control.failPut--; abort(control.failName); return; }
          store.set(key, value);
          control.puts++;
          pending--;
          if (pending === 0) finish();
        });
        return {};
      },
      clear() {
        pending++;
        queueMicrotask(() => { store.clear(); pending--; if (pending === 0) finish(); });
        return {};
      },
      openCursor() {
        const req = {};
        pending++;
        queueMicrotask(() => {
          const keys = Array.from(store.keys());
          let i = 0;
          const step = () => {
            if (i >= keys.length) { req.result = null; if (req.onsuccess) req.onsuccess(); pending--; if (pending === 0) finish(); return; }
            const key = keys[i++];
            req.result = { key, delete() { store.delete(key); }, continue() { queueMicrotask(step); } };
            if (req.onsuccess) req.onsuccess();
          };
          step();
        });
        return req;
      },
    });
    return tx;
  }

  return {
    open() {
      const req = {};
      queueMicrotask(() => {
        req.result = { transaction: () => makeTx(), createObjectStore: () => {} };
        if (req.onupgradeneeded) req.onupgradeneeded();
        if (req.onsuccess) req.onsuccess();
      });
      return req;
    },
  };
}

// The page's globals are the vm context itself (window === global), so bare indexedDB/console and
// root.* resolve to the same stubs, exactly as in a browser.
function loadAssetCache(globals) {
  const context = Object.assign({ console }, globals);
  context.window = context;
  vm.createContext(context);
  vm.runInContext(source, context, { filename: 'asset-cache.js' });
  return context.DDAssetCache;
}

(async () => {
  // 1. An empty database: there is nothing to load.
  {
    const store = new Map();
    const cache = loadAssetCache({ indexedDB: fakeIndexedDB(store, {}) });
    assert.equal(await cache.load(), null, 'empty db -> null');
  }

  // 2. A first save stores exactly one record under "current".
  {
    const store = new Map();
    const cache = loadAssetCache({ indexedDB: fakeIndexedDB(store, {}) });
    await cache.save('k1', { map: { width: 1, height: 2 } });
    const loaded = await cache.load();
    assert.equal(loaded.cacheKey, 'k1');
    assert.deepEqual(Object.keys(loaded.groups), ['map']);
    assert.equal(store.size, 1, 'exactly one record');
    assert.ok(store.has('current'), 'the record key is "current"');
  }

  // 3. A second save with the SAME key merges the groups into the one record.
  {
    const store = new Map();
    const cache = loadAssetCache({ indexedDB: fakeIndexedDB(store, {}) });
    await cache.save('k1', { map: { width: 1 } });
    await cache.save('k1', { journal: { frameWidth: 2 } });
    const loaded = await cache.load();
    assert.equal(loaded.cacheKey, 'k1');
    assert.deepEqual(Object.keys(loaded.groups).sort(), ['journal', 'map']);
    assert.equal(store.size, 1, 'a merge does not add a record');
  }

  // 4. Growth criterion: a save with a DIFFERENT key drops the old groups entirely and still keeps a
  // single record, so the store cannot grow across companion/game updates.
  {
    const store = new Map();
    const cache = loadAssetCache({ indexedDB: fakeIndexedDB(store, {}) });
    await cache.save('k1', { map: { width: 1 } });
    await cache.save('k1', { journal: { frameWidth: 2 } });
    await cache.save('k2', { cards: { sprites: { slot: 'x' } } });
    const loaded = await cache.load();
    assert.equal(loaded.cacheKey, 'k2');
    assert.deepEqual(Object.keys(loaded.groups), ['cards']);
    assert.ok(!('map' in loaded.groups), 'the old map group must be discarded on a key change');
    assert.ok(!('journal' in loaded.groups), 'the old journal group must be discarded on a key change');
    assert.equal(store.size, 1, 'a key change replaces the record, it does not add one');
  }

  // 5. Defensive cleanup: stray records (old/broken schemas, manual experiments) are deleted on load.
  {
    const store = new Map();
    store.set('map-old', { key: 'old', groups: { map: {} } });
    store.set('v1', { key: 'v1', groups: {} });
    store.set('some-cache-key', { key: 'x', groups: {} });
    store.set('current', { key: 'k1', groups: { map: { width: 9 } } });
    const cache = loadAssetCache({ indexedDB: fakeIndexedDB(store, {}) });
    const loaded = await cache.load();
    assert.equal(loaded.cacheKey, 'k1');
    assert.deepEqual(Object.keys(loaded.groups), ['map']);
    assert.deepEqual(Array.from(store.keys()), ['current'], 'every key but "current" must be pruned');
  }

  // 6. Empty groups / null / unknown names neither create a record nor clobber a valid one.
  {
    const store = new Map();
    const cache = loadAssetCache({ indexedDB: fakeIndexedDB(store, {}) });
    await cache.save('k', {});
    await cache.save('k', null);
    await cache.save('k', { bogus: {} });
    assert.equal(store.size, 0, 'empty/unknown saves must not create a record');
    assert.equal(await cache.load(), null, 'nothing was stored');

    // ...and with a valid record present they leave it untouched.
    await cache.save('k', { map: { width: 5 } });
    await cache.save('k', {});
    await cache.save('k', null);
    await cache.save('k', { bogus: {} });
    const loaded = await cache.load();
    assert.equal(store.size, 1, 'still exactly one record');
    assert.deepEqual(Object.keys(loaded.groups), ['map']);
    assert.equal(loaded.groups.map.width, 5, 'the valid group must survive an empty save');
  }

  // 7. clear() empties the store.
  {
    const store = new Map();
    const cache = loadAssetCache({ indexedDB: fakeIndexedDB(store, {}) });
    await cache.save('k', { map: { width: 1 } });
    assert.equal(store.size, 1);
    await cache.clear();
    assert.equal(store.size, 0, 'clear must empty the store');
    assert.equal(await cache.load(), null, 'nothing to load after clear');
  }

  // 8. A QuotaExceededError is swallowed: the cache clears and retries once, and a later save works.
  {
    const store = new Map();
    const control = { failPut: 1 };
    const cache = loadAssetCache({ indexedDB: fakeIndexedDB(store, control) });
    let threw = false;
    try { await cache.save('k', { map: { width: 1 } }); } catch (e) { threw = true; }
    assert.equal(threw, false, 'save must not throw on a quota error');
    assert.ok(store.size <= 1, 'at most one record after the quota recovery');
    const recovered = await cache.load();
    assert.equal(recovered.cacheKey, 'k', 'the retry must succeed once the quota error is gone');
    // A later save with a recovered put merges normally.
    await cache.save('k', { journal: { frameWidth: 2 } });
    const loaded = await cache.load();
    assert.deepEqual(Object.keys(loaded.groups).sort(), ['journal', 'map']);
  }

  // 9. Sanity limit: a group set over 20 MiB drops the (largest) map group but keeps the rest.
  {
    const store = new Map();
    const cache = loadAssetCache({ indexedDB: fakeIndexedDB(store, {}) });
    const big = 'A'.repeat(21 * 1024 * 1024);
    await cache.save('k', { map: { background: big }, journal: { frameWidth: 1 }, cards: { sprites: {} } });
    const loaded = await cache.load();
    assert.equal(loaded.cacheKey, 'k');
    assert.ok(!('map' in loaded.groups), 'the oversized map group must be dropped');
    assert.deepEqual(Object.keys(loaded.groups).sort(), ['cards', 'journal']);
    assert.equal(store.size, 1, 'still exactly one record');
  }

  // 10. Without IndexedDB the cache is a no-op and never throws.
  {
    const cache = loadAssetCache({});
    assert.equal(await cache.load(), null, 'no IndexedDB -> null');
    let threw = false;
    try { await cache.save('k', { map: { width: 1 } }); } catch (e) { threw = true; }
    assert.equal(threw, false, 'save must not throw without IndexedDB');
  }

  console.log('asset-cache tests passed');
})().catch(e => { console.error(e); process.exit(1); });
