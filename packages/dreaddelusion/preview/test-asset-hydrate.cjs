// Run with: node packages/dreaddelusion/preview/test-asset-hydrate.cjs
// Covers the page side of the asset cache: state-store hydrate/onAssets/assetsSnapshot and the
// cacheKey bookkeeping, the bridge-client assets_hello handshake (once per connection), and the
// app.js init order (load the cache, hydrate, then connect) with a debounced save.
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const page = path.join(__dirname, '../page');
const protocolSource = fs.readFileSync(path.join(page, 'protocol.js'), 'utf8');
const storeSource = fs.readFileSync(path.join(page, 'state-store.js'), 'utf8');
const bridgeSource = fs.readFileSync(path.join(page, 'bridge-client.js'), 'utf8');
const appSource = fs.readFileSync(path.join(page, 'app.js'), 'utf8');

const ICON = 'data:image/png;base64,iVBORw0KGgo=';

// The page's globals are the vm context itself (window === global), so bare DDProtocol/DDStore and
// root.* resolve to the same stubs, exactly as in a browser.
function loadStoreModule() {
  const context = { console };
  context.window = context;
  vm.createContext(context);
  vm.runInContext(protocolSource, context, { filename: 'protocol.js' });
  vm.runInContext(storeSource, context, { filename: 'state-store.js' });
  return context.DDStore;
}

function loadBridge(globals) {
  const context = Object.assign({ console }, globals);
  context.window = context;
  vm.createContext(context);
  vm.runInContext(bridgeSource, context, { filename: 'bridge-client.js' });
  return context.DDBridge;
}

function loadApp(globals) {
  const context = Object.assign({ console }, globals);
  context.window = context;
  vm.createContext(context);
  vm.runInContext(appSource, context, { filename: 'app.js' });
  return context;
}

(async () => {
  // 11. hydrate() fills the map group from a cached snapshot, republishes and reports the group.
  {
    const DDStore = loadStoreModule();
    let latest = null;
    let renders = 0;
    const store = DDStore.create(s => { latest = s; renders++; });
    const mapGroup = {
      width: 4500, height: 4500, regions: [],
      sprites: { a: 'data:image/png;base64,AA' },
      landmarks: [], landmarkSprites: {},
      background: 'data:image/png;base64,BB', playerIcon: null,
    };
    store.hydrate({ cacheKey: 'k1', groups: { map: mapGroup } });
    assert.equal(latest.map.sprites.a, 'data:image/png;base64,AA', 'the cached map sprite is hydrated');
    assert.equal(latest.map.background, 'data:image/png;base64,BB', 'the cached background is hydrated');
    assert.ok(renders > 0, 'hydrate republishes (render is called)');
    assert.deepEqual(Array.from(store.cacheHave()), ['map'], 'the present group is reported');
    const snapshot = store.assetsSnapshot();
    assert.equal(snapshot.cacheKey, 'k1');
    assert.deepEqual(Object.keys(snapshot.groups), ['map']);
    assert.deepEqual(Object.keys(snapshot.groups.map).sort(),
      ['background', 'height', 'landmarkSprites', 'landmarks', 'playerIcon', 'regions', 'sprites', 'width']);
    assert.equal(snapshot.groups.map.sprites.a, 'data:image/png;base64,AA');
    assert.equal(snapshot.groups.map.background, 'data:image/png;base64,BB');
  }

  // 12. A journal-only hydrate must not wipe the already-filled map, and a group with missing fields
  // must not break the store. Cached journal labels are never restored (they can be in the previous
  // game language) and are not written back into the static asset snapshot.
  {
    const DDStore = loadStoreModule();
    let latest = null;
    const store = DDStore.create(s => { latest = s; });
    store.hydrate({ cacheKey: 'k1', groups: { map: { width: 10, height: 20, sprites: { a: 'data:image/png;base64,AA' } } } });
    store.hydrate({ cacheKey: 'k1', groups: { journal: { sprites: { frame: 'data:image/png;base64,CC' }, labels: { spells: 'Заклинания', usables: 'Расходники' } } } });
    assert.equal(latest.map.sprites.a, 'data:image/png;base64,AA', 'a journal-only hydrate must not wipe the map data');
    assert.equal(latest.journal.sprites.frame, 'data:image/png;base64,CC', 'the journal group is hydrated');
    assert.equal(latest.journal.labels.spells, '', 'cached journal labels must not be restored');
    assert.equal(latest.journal.labels.usables, '', 'cached journal labels must not be restored');
    assert.ok(!('labels' in store.assetsSnapshot().groups.journal), 'labels must not be persisted with journal assets');
    store.hydrate({ cacheKey: 'k1', groups: { journal: {} } });
    assert.ok(latest.journal, 'a group with missing fields must not throw');
    store.hydrate({ cacheKey: 'k1', groups: {} });
    assert.equal(latest.map.sprites.a, 'data:image/png;base64,AA', 'an empty snapshot must not wipe the map data');
  }

  // 13. onAssets fires after every static-asset message (and only after those).
  {
    const DDStore = loadStoreModule();
    const store = DDStore.create(() => {});
    store.bridgeStatus('connected');
    let assetsCalls = 0;
    store.onAssets(() => { assetsCalls++; });
    const messages = [
      { v: 1, type: 'map_assets', width: 10, height: 10, regions: [] },
      { v: 1, type: 'map_asset', id: 'a', icon: ICON },
      { v: 1, type: 'map_background', icon: ICON },
      { v: 1, type: 'map_landmarks', landmarks: [] },
      { v: 1, type: 'map_landmark', id: 'l', icon: ICON },
      { v: 1, type: 'map_player_icon', icon: ICON, w: 5, h: 5 },
      { v: 1, type: 'journal_assets', frameWidth: 1, frameHeight: 1, tabs: [] },
      { v: 1, type: 'journal_asset', id: 'frame', icon: ICON },
      { v: 1, type: 'card_assets', sprites: [] },
      { v: 1, type: 'card_asset', id: 'slot', icon: ICON },
    ];
    messages.forEach((message, i) => {
      store.message(JSON.stringify(message));
      assert.equal(assetsCalls, i + 1, 'onAssets must fire after ' + message.type);
    });
    store.message(JSON.stringify({ v: 1, type: 'map_state', open: [], player: { south: 0, west: 0 }, hasCompass: 0 }));
    store.message(JSON.stringify({ v: 1, type: 'inventory_state', available: true, version: 1, items: [] }));
    store.message(JSON.stringify({ v: 1, type: 'journal_labels', labels: { spells: 'Spells', usables: 'Usables' } }));
    assert.equal(assetsCalls, messages.length, 'map_state, inventory_state and journal_labels must not notify onAssets');
  }

  // 14. A non-empty, changed cacheKey resets the present groups; messages without a cacheKey do not.
  {
    const DDStore = loadStoreModule();
    const store = DDStore.create(() => {});
    store.bridgeStatus('connected');
    store.message(JSON.stringify({ v: 1, type: 'map_assets', width: 10, height: 10, regions: [], cacheKey: 'k1' }));
    assert.deepEqual(Array.from(store.cacheHave()), ['map']);
    assert.equal(store.assetsSnapshot().cacheKey, 'k1');
    store.message(JSON.stringify({ v: 1, type: 'journal_assets', frameWidth: 1, frameHeight: 1, tabs: [], cacheKey: 'k2' }));
    assert.deepEqual(Array.from(store.cacheHave()), ['journal'], 'a new cacheKey resets the present groups');
    assert.equal(store.assetsSnapshot().cacheKey, 'k2');
    store.message(JSON.stringify({ v: 1, type: 'map_state', open: [], player: { south: 0, west: 0 }, hasCompass: 0 }));
    assert.deepEqual(Array.from(store.cacheHave()), ['journal'], 'a message without a cacheKey must not reset');
    assert.equal(store.assetsSnapshot().cacheKey, 'k2');
    store.message(JSON.stringify({ v: 1, type: 'map_assets', width: 10, height: 10, regions: [], cacheKey: 'k2' }));
    assert.deepEqual(Array.from(store.cacheHave()).sort(), ['journal', 'map'], 'the same cacheKey must not reset, and adds the group');
  }

  // 15. The bridge sends assets_hello exactly once per connection and only when getHello is given.
  {
    const sent = [];
    let onStatus = null;
    const droiddeck = { onMessage: () => {}, onStatus: fn => { onStatus = fn; }, send: line => sent.push(line) };
    const bridge = loadBridge({ droiddeck });
    const store = { message() {}, bridgeStatus() {} };
    bridge.connect(store, () => ({ cacheKey: 'k1', have: ['map'] }));
    onStatus('connected');
    assert.equal(sent.length, 1, 'one handshake on connect');
    const hello = JSON.parse(sent[0]);
    assert.equal(hello.v, 1);
    assert.equal(hello.type, 'assets_hello');
    assert.equal(hello.cacheKey, 'k1');
    assert.deepEqual(Array.from(hello.have), ['map']);
    onStatus('connected');
    assert.equal(sent.length, 1, 'no second handshake while connected');
    onStatus('disconnected');
    onStatus('connected');
    assert.equal(sent.length, 2, 'a reconnect sends a fresh handshake');

    // Backward compatibility: connect(store) without getHello keeps the old behaviour (no handshake).
    const sent2 = [];
    let onStatus2 = null;
    const droiddeck2 = { onMessage: () => {}, onStatus: fn => { onStatus2 = fn; }, send: line => sent2.push(line) };
    const bridge2 = loadBridge({ droiddeck: droiddeck2 });
    bridge2.connect(store);
    onStatus2('connected');
    assert.equal(sent2.length, 0, 'no handshake without getHello');

    // A throwing getHello must not break the handshake: an empty hello is sent instead of crashing.
    const sent3 = [];
    let onStatus3 = null;
    const droiddeck3 = { onMessage: () => {}, onStatus: fn => { onStatus3 = fn; }, send: line => sent3.push(line) };
    const bridge3 = loadBridge({ droiddeck: droiddeck3 });
    bridge3.connect(store, () => { throw new Error('boom'); });
    onStatus3('connected');
    assert.equal(sent3.length, 1, 'a throwing getHello still sends exactly one handshake');
    const hello3 = JSON.parse(sent3[0]);
    assert.equal(hello3.type, 'assets_hello');
    assert.equal(hello3.cacheKey, '', 'a throwing getHello degrades to an empty cache key');
    assert.deepEqual(Array.from(hello3.have), [], 'a throwing getHello degrades to an empty have');
  }

  // 16. app.js init order: the cache load resolves before connect, and asset saves are debounced.
  {
    let onAssets = null;
    let hydrateArg = null;
    const snapshot = { cacheKey: 'k1', groups: { map: { sprites: { a: 'x' } } } };
    const store = {
      onCommandResult() {},
      onAssets(fn) { onAssets = fn; },
      hydrate(c) { hydrateArg = c; },
      assetsSnapshot: () => snapshot,
      cacheHave: () => ['map'],
      message() {},
      bridgeStatus() {},
    };
    const cacheCalls = { load: 0, save: [] };
    let resolveLoad;
    const loadPromise = new Promise(r => { resolveLoad = r; });
    const DDAssetCache = {
      load: () => { cacheCalls.load++; return loadPromise; },
      save: (cacheKey, groups) => cacheCalls.save.push([cacheKey, groups]),
      clear() {},
    };
    const connectCalls = [];
    const DDBridge = { connect: (s, getHello) => connectCalls.push({ s, getHello }), send() {} };
    const timers = new Map();
    let timerId = 0;
    const listeners = {};
    loadApp({
      DDStore: { create: () => store },
      DDView: { render() {} },
      DDInventoryView: { render() {} },
      DDInventoryItemsView: { render() {} },
      DDMapView: { render() {} },
      DDJournalView: { render() {} },
      DDQuestView: { render() {} },
      DDAssetCache,
      DDBridge,
      setTimeout: fn => { const id = ++timerId; timers.set(id, fn); return id; },
      clearTimeout: id => { timers.delete(id); },
      addEventListener: (type, fn) => { listeners[type] = fn; },
    });

    assert.equal(cacheCalls.load, 1, 'app.js loads the cache at init');
    assert.equal(connectCalls.length, 0, 'app.js must wait for the cache load before connecting');
    resolveLoad({ cacheKey: 'k1', groups: { map: { sprites: { a: 'x' } } } });
    for (let i = 0; i < 8; i++) await Promise.resolve();
    assert.equal(connectCalls.length, 1, 'app.js connects after the cache load resolves');
    assert.ok(hydrateArg, 'app.js hydrates the cached snapshot');
    assert.equal(hydrateArg.cacheKey, 'k1');
    const hello = connectCalls[0].getHello();
    assert.equal(hello.cacheKey, 'k1', 'the hello echoes the hydrated cache key');
    assert.deepEqual(Array.from(hello.have), ['map']);

    // The asset save is debounced: a burst of asset messages collapses into a single save.
    assert.ok(onAssets, 'app.js registers an onAssets handler');
    onAssets();
    onAssets();
    onAssets();
    assert.equal(cacheCalls.save.length, 0, 'the save is debounced');
    assert.equal(timers.size, 1, 'one pending debounce timer');
    const pending = Array.from(timers.values());
    timers.clear();
    pending.forEach(fn => fn());
    assert.equal(cacheCalls.save.length, 1, 'one save after the debounce window');
    assert.equal(cacheCalls.save[0][0], 'k1');
    assert.equal(cacheCalls.save[0][1], snapshot.groups);

    // pagehide flushes immediately and clears the pending timer.
    onAssets();
    assert.equal(cacheCalls.save.length, 1, 'still debounced before the flush');
    listeners.pagehide();
    assert.equal(cacheCalls.save.length, 2, 'pagehide flushes the pending save');
    assert.equal(timers.size, 0, 'the pending timer is cleared on flush');
  }

  // 17. A hung cache load (a blocked IndexedDB open never fires onsuccess/onerror, so load() never
  // resolves) must not block the connection: the safety timeout fires and app.js connects anyway.
  {
    const store = {
      onCommandResult() {},
      onAssets() {},
      hydrate() {},
      assetsSnapshot: () => ({ cacheKey: '', groups: {} }),
      cacheHave: () => [],
      message() {},
      bridgeStatus() {},
    };
    const DDAssetCache = { load: () => new Promise(() => {}), save() {}, clear() {} };
    const connectCalls = [];
    const DDBridge = { connect: (s, getHello) => connectCalls.push({ s, getHello }), send() {} };
    const timers = new Map();
    let timerId = 0;
    loadApp({
      DDStore: { create: () => store },
      DDView: { render() {} },
      DDInventoryView: { render() {} },
      DDInventoryItemsView: { render() {} },
      DDMapView: { render() {} },
      DDJournalView: { render() {} },
      DDQuestView: { render() {} },
      DDAssetCache,
      DDBridge,
      setTimeout: fn => { const id = ++timerId; timers.set(id, fn); return id; },
      clearTimeout: id => { timers.delete(id); },
      addEventListener: () => {},
    });
    assert.equal(connectCalls.length, 0, 'connect waits for the cache load');
    assert.equal(timers.size, 1, 'a safety timeout is armed while the load is pending');
    Array.from(timers.values()).forEach(fn => fn());
    for (let i = 0; i < 8; i++) await Promise.resolve();
    assert.equal(connectCalls.length, 1, 'a hung cache load must not block the connection');
  }

  console.log('asset hydrate, onAssets, cacheKey, bridge and app init tests passed');
})().catch(e => { console.error(e); process.exit(1); });
