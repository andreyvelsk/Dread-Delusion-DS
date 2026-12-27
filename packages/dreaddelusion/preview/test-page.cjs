// Run with: node packages/dreaddelusion/preview/test-page.cjs
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const page = path.join(__dirname, '../page');
const context = { window: {}, console };
context.window.devicePixelRatio = 1;
context.window.Image = class { set src(value) { this._src = value; this.naturalWidth = 100; this.naturalHeight = 200; if (this.onload) this.onload(); } get src() { return this._src; } };
vm.createContext(context);
for (const name of ['protocol.js', 'state-store.js', 'resource-view.js', 'map-view.js', 'journal-view.js', 'inventory-view.js', 'quest-view.js', 'bridge-client.js']) vm.runInContext(fs.readFileSync(path.join(page, name), 'utf8'), context, { filename: name });
const { DDProtocol, DDStore, DDView, DDMapView, DDJournalView, DDInventoryView, DDQuestView, DDBridge } = context.window;
let latest;
const store = DDStore.create(s => { latest = s; });
let onMessage, onStatus;
context.window.droiddeck = { onMessage: fn => { onMessage = fn; }, onStatus: fn => { onStatus = fn; } };
DDBridge.connect(store);
onStatus('waiting'); assert.equal(latest.status, 'waiting');
onStatus('connected'); assert.equal(latest.status, 'loading');
const lines = fs.readFileSync(path.join(__dirname, 'sample.txt'), 'utf8').trimEnd().split('\n');
const expectations = ['loading', 'ready', 'ready', 'ready', 'unavailable', 'unavailable', 'ready', 'ready', 'ready', 'ready', 'ready', 'ready', 'ready', 'ready', 'ready', 'ready', 'ready', 'ready', 'ready', 'protocol_error', 'protocol_error', 'protocol_error', 'protocol_error', 'ready', 'ready', 'ready', 'ready', 'ready', 'ready', 'ready', 'ready', 'ready'];
lines.forEach((line, i) => { onMessage(line); assert.equal(latest.status, expectations[i], 'sample line ' + (i + 1)); });
assert.equal(latest.quests.available, true, 'sample ends on an active quest snapshot');
assert.equal(latest.quests.quests.length, 2);
assert.equal(latest.quests.quests[0].id, 'quest_belltower');
assert.equal(DDProtocol.parse('{').kind, 'error');
assert.equal(DDProtocol.parse('{"v":3,"type":"dd_state"}').kind, 'error');
assert.equal(DDProtocol.parse('{"v":1,"type":"unknown"}').kind, 'ignore');
const readySlots = {available:true,version:1,activeIndex:0,slots:[null,null,null,null,null,null]};
const snapshot = (seq, quickSlots) => JSON.stringify({v:1,type:'dd_state',seq,play:true,quickSlots});
assert.equal(DDProtocol.parse(snapshot(9, {available:false,version:1})).kind, 'state');
onMessage(snapshot(10, readySlots)); assert.equal(latest.status, 'ready');
onMessage(snapshot(9, readySlots)); assert.equal(latest.quickSlots.version, 1);
onMessage('{"v":1,"type":"dd_state","seq":11,"play":false}'); assert.equal(latest.status, 'loading'); assert.equal(latest.quickSlots, null);
onMessage('{"v":1,"type":"dd_status","status":"ready"}'); assert.equal(latest.status, 'loading');
onStatus('waiting'); onStatus('connected'); onMessage(snapshot(0, readySlots)); assert.equal(latest.status, 'ready');
onStatus('port_busy'); assert.equal(latest.status, 'waiting'); assert.equal(latest.quickSlots, null);
const slots = {children: [], replaceChildren() { this.children = []; }, append(item) { this.children.push(item); }};
const itemCards = {children: [], replaceChildren() { this.children = []; }, append(item) { this.children.push(item); }};
const spellCards = {children: [], replaceChildren() { this.children = []; }, append(item) { this.children.push(item); }};
context.document = {getElementById: id => id === 'item-cards' ? itemCards : id === 'spell-cards' ? spellCards : slots, createElement: () => ({children: [], style: {}, append(...items) { this.children.push(...items); }}), querySelector: () => null};
assert.equal(latest.map.regions.length, 2); assert.equal(latest.map.sprites.hallowMid, 'data:image/png;base64,iVBORw0KGgo='); assert.deepEqual(Array.from(latest.map.open), ['hallowMid', 'hallowEast']); assert.equal(latest.map.player.south, 0.5618456);
assert.equal(latest.map.landmarks.length, 1); assert.equal(latest.map.landmarks[0].name, 'Belltower'); assert.equal(latest.map.landmarkSprites.LMRK_BELLTOWER, 'data:image/png;base64,iVBORw0KGgo='); assert.deepEqual(Array.from(latest.map.openLandmarks), ['LMRK_BELLTOWER']);
DDView.render({status:'unavailable',reason:'<img>',quickSlots:null});
assert.equal(slots.children.length, 6); assert.equal(slots.children[5].children[1].textContent, 'Unavailable');
const items = [null, {instanceId:'one', itemId:'potion', name:'Potion', rarity:'Poor', amount:4}, null, null, null, {instanceId:'six', itemId:'knife', name:'Knife', rarity:'Poor', amount:7}];
const stateLine = JSON.stringify({v:1,type:'dd_state',seq:1,play:true,resources:{health:{current:1,max:2},magic:{current:1,max:2},stamina:{current:1,max:2}},quickSlots:{available:true,version:1,activeIndex:5,slots:items}});
onStatus('connected'); onMessage(stateLine); assert.equal(latest.quickSlots.slots[5].name, 'Knife');
DDView.render(latest); assert.equal(slots.children[0].children[1].textContent, 'Empty'); assert.equal(slots.children[5].children[1].textContent, 'Knife × 7'); assert.match(slots.children[5].className, /active/);
let used;
const use = (index, item, version) => { used = {index, item, version}; };
const renderStore = DDStore.create(s => DDView.render(s, use));
renderStore.bridgeStatus('connected'); renderStore.message(stateLine);
const slotNodes = slots.children.slice();
const updatedResources = JSON.parse(stateLine); updatedResources.seq = 2; updatedResources.resources.health.current = 2;
renderStore.message(JSON.stringify(updatedResources));
assert.equal(slots.children[0], slotNodes[0]); assert.equal(slots.children[5], slotNodes[5]);
slots.children[5].onclick(); assert.equal(used.version, 1); assert.equal(used.item.instanceId, 'six');
updatedResources.seq++; updatedResources.quickSlots.version = 2;
renderStore.message(JSON.stringify(updatedResources));
assert.notEqual(slots.children[5], slotNodes[5]); slots.children[5].onclick(); assert.equal(used.version, 2);
updatedResources.seq++; updatedResources.quickSlots.slots[5].name = 'New Knife'; updatedResources.quickSlots.slots[5].amount = 3;
renderStore.message(JSON.stringify(updatedResources));
assert.equal(slots.children[5].children[1].textContent, 'New Knife × 3');
slots.children[5].onclick(); assert.equal(used.item.name, 'New Knife');
updatedResources.seq++; updatedResources.quickSlots = {available:false, version:3};
renderStore.message(JSON.stringify(updatedResources)); assert.equal(slots.children[5].disabled, true);
renderStore.bridgeStatus('waiting'); assert.equal(slots.children[5].children[1].textContent, 'Unavailable');
const malformed = JSON.parse(stateLine); malformed.quickSlots.slots.pop(); assert.equal(DDProtocol.parse(JSON.stringify(malformed)).kind, 'error');
onStatus('waiting'); assert.equal(latest.quickSlots, null); onMessage(stateLine); assert.equal(latest.quickSlots, null);
const icon = 'data:image/png;base64,iVBORw0KGgo=';
const withIcon = JSON.parse(stateLine); withIcon.quickSlots.slots[1].icon = icon;
const parsedIcon = DDProtocol.parse(JSON.stringify(withIcon));
assert.equal(parsedIcon.quickSlots.slots[1].icon, icon);
DDView.render({status:'ready', quickSlots:parsedIcon.quickSlots});
assert.equal(slots.children[1].children.find(child => child.className === 'slot-icon').src, icon);
withIcon.quickSlots.slots[1].icon = 'https://example.com/tracker';
assert.equal(DDProtocol.parse(JSON.stringify(withIcon)).quickSlots.slots[1].icon, null);
// --- map: protocol validation, order-independent store, canvas rendering ---
const mapAssets = {v:1,type:'map_assets',width:4500,height:4500,regions:[{id:'hallowMid',x:1000,y:2000,w:975,h:975,rotation:0,scaleX:1,scaleY:1}]};
assert.equal(DDProtocol.parse(JSON.stringify(mapAssets)).kind, 'map_assets');
const mapAsset = {v:1,type:'map_asset',id:'hallowMid',icon:'data:image/png;base64,iVBORw0KGgo='};
assert.equal(DDProtocol.parse(JSON.stringify(mapAsset)).kind, 'map_asset');
const mapBackground = {v:1,type:'map_background',icon:'data:image/png;base64,iVBORw0KGgo='};
assert.equal(DDProtocol.parse(JSON.stringify(mapBackground)).kind, 'map_background');
assert.equal(DDProtocol.parse(JSON.stringify({v:1,type:'map_background',icon:'https://example.com/x.png'})).kind, 'error');
assert.equal(DDProtocol.parse(JSON.stringify({v:1,type:'map_background',icon:''})).kind, 'error');
// The full-resolution background may arrive split into ordered chunks (index/total) that the page
// reassembles; a legacy single `icon` message is still accepted.
const bgChunk0 = {v:1,type:'map_background',index:0,total:2,data:'data:image/png;base64,iVBO'};
const bgChunk1 = {v:1,type:'map_background',index:1,total:2,data:'Rw0KGgo='};
assert.equal(DDProtocol.parse(JSON.stringify(bgChunk0)).kind, 'map_background');
assert.equal(DDProtocol.parse(JSON.stringify(bgChunk1)).kind, 'map_background');
assert.equal(DDProtocol.parse(JSON.stringify({v:1,type:'map_background',index:2,total:2,data:'x'})).kind, 'error');
assert.equal(DDProtocol.parse(JSON.stringify({v:1,type:'map_background',index:0,total:0,data:'x'})).kind, 'error');
assert.equal(DDProtocol.parse(JSON.stringify({v:1,type:'map_background',index:0,total:1,data:''})).kind, 'error');
const mapState = {v:1,type:'map_state',open:['hallowMid'],player:{south:0.5,west:0.25},hasCompass:1};
assert.equal(DDProtocol.parse(JSON.stringify(mapState)).kind, 'map_state');
assert.equal(DDProtocol.parse(JSON.stringify({v:1,type:'map_asset',id:'x',icon:'https://example.com/x.png'})).kind, 'error');
assert.equal(DDProtocol.parse(JSON.stringify({v:1,type:'map_asset',id:'x',icon:'data:image/png;base64,' + 'A'.repeat(900001)})).kind, 'error');
assert.equal(DDProtocol.parse(JSON.stringify({v:1,type:'map_state',open:['a'],player:{south:2,west:0},hasCompass:1})).kind, 'error');
assert.equal(DDProtocol.parse(JSON.stringify({v:1,type:'map_state',open:[1],player:{south:0,west:0},hasCompass:0})).kind, 'error');
assert.equal(DDProtocol.parse(JSON.stringify({v:1,type:'map_assets',width:0,height:4500,regions:[]})).kind, 'error');
// A sprite may arrive before the layout: the store must keep it.
const mapStore = DDStore.create(s => { latest = s; });
mapStore.bridgeStatus('connected');
mapStore.message(JSON.stringify(mapAsset));
mapStore.message(JSON.stringify(mapAssets));
mapStore.message(JSON.stringify(mapState));
assert.equal(latest.map.regions.length, 1);
assert.equal(latest.map.sprites.hallowMid, mapAsset.icon);
assert.deepEqual(Array.from(latest.map.open), ['hallowMid']);
assert.equal(latest.map.player.south, 0.5);
assert.equal(latest.map.hasCompass, 1);
// Canvas rendering: the sprite fills its on-screen rectangle + player marker by formula.
const drawCalls = [];
function makeCtx() {
  const ctx = {};
  for (const m of ['setTransform','clearRect','save','restore','translate','rotate','scale','beginPath','arc','fill','stroke','drawImage','fillRect','fillText']) ctx[m] = (...args) => drawCalls.push([m, ...args]);
  ctx.measureText = text => ({ width: text.length * 7 });
  return ctx;
}
let mapCtx = null;
// The container transform is the one with a non-zero translation (setTransform args are
// a,b,c,d,e,f, so the translation is at indices 5/6); the dpr-only transform and the label
// transform have translation 0. Its scale (index 1) is fitScale * zoom and its translation
// (indices 5/6) is the container origin in canvas pixels, which is enough to map a container point
// to a tap coordinate at any zoom.
const containerTransform = () => { const c = drawCalls.filter(x => x[0] === 'setTransform' && (x[5] !== 0 || x[6] !== 0)); return c.length ? c[c.length - 1] : [0, 1, 0, 0, 1, 0, 0]; };
const mapScale = () => containerTransform()[1];
const screenPoint = (x, y) => { const t = containerTransform(); return { x: t[5] + x * t[1], y: t[6] + y * t[1] }; };
const mapStatus = {textContent: '', style: {}};
const mapListeners = {};
const mapBoxClasses = new Set();
const mapBox = {
  clientWidth: 400, clientHeight: 300, style: {},
  classList: {
    add(n) { mapBoxClasses.add(n); },
    remove(n) { mapBoxClasses.delete(n); },
    toggle(n, on) { if (on) mapBoxClasses.add(n); else mapBoxClasses.delete(n); },
    contains(n) { return mapBoxClasses.has(n); }
  }
};
const mapCanvas = {width: 0, height: 0, parentElement: mapBox, addEventListener(type, fn) { mapListeners[type] = fn; }, getBoundingClientRect: () => ({left: 0, top: 0}), getContext: () => (mapCtx = mapCtx || makeCtx())};
context.document.getElementById = id => id === 'map-canvas' ? mapCanvas : id === 'map-status' ? mapStatus : id === 'item-cards' ? itemCards : id === 'spell-cards' ? spellCards : slots;
DDMapView.render(latest.map);
const drawImage = drawCalls.find(c => c[0] === 'drawImage');
assert.ok(drawImage, 'region sprite drawn');
// region.x/y/w/h is the sprite's on-screen rectangle; the sprite is drawn to fill it exactly
// (fitting it into the slot by aspect scaled regions differently and broke the map at borders).
assert.equal(drawImage[2], 1000); // dx
assert.equal(drawImage[3], 2000); // dy
assert.equal(drawImage[4], 975); // dw
assert.equal(drawImage[5], 975); // dh
const arc = drawCalls.find(c => c[0] === 'arc');
assert.ok(arc, 'player marker drawn');
assert.equal(arc[1], (1 - 0.25) * 4500); // playerX = (1 - west) * width
assert.equal(arc[2], 0.5 * 4500); // playerY = south * height
assert.equal(mapStatus.textContent, '');
// With regions present but nothing open yet, no "open the map in game" hint is shown: the whole
// backing is viewable, so the hint was removed.
DDMapView.render({width:4500,height:4500,regions:[{id:'hallowMid',x:1000,y:2000,w:975,h:975,rotation:0,scaleX:1,scaleY:1}],sprites:{},open:[],landmarks:[],landmarkSprites:{},openLandmarks:[],player:null,hasCompass:0});
assert.equal(mapStatus.textContent, '', 'no hint when regions exist but none are open');
assert.equal(mapStatus.style.display, 'none', 'status line hidden when there is no message');
// The view fits the whole 4500x4500 container (not just the open regions): the container centre
// maps to the canvas centre (canvas is 400x300, dpr = 1), so the entire map is inside the frame
// and panning is free across the whole backing.
const transforms = drawCalls.filter(c => c[0] === 'setTransform');
const container = transforms[transforms.length - 1];
const scale = container[1];
assert.ok(Math.abs(container[5] + 2250 * scale - 200) < 1e-6, 'container centre maps to canvas centre x');
assert.ok(Math.abs(container[6] + 2250 * scale - 150) < 1e-6, 'container centre maps to canvas centre y');
// --- landmarks: protocol validation, order-independent store, rendering, tap ---
const mapLandmarks = {v:1,type:'map_landmarks',landmarks:[{id:'LMRK_BELLTOWER',name:'Belltower',x:2145,y:2208,w:150,h:150,rotation:0,scaleX:1,scaleY:1}]};
const parsedLandmarks = DDProtocol.parse(JSON.stringify(mapLandmarks));
assert.equal(parsedLandmarks.kind, 'map_landmarks');
assert.equal(parsedLandmarks.landmarks[0].id, 'LMRK_BELLTOWER');
assert.equal(parsedLandmarks.landmarks[0].name, 'Belltower');
const mapLandmark = {v:1,type:'map_landmark',id:'LMRK_BELLTOWER',icon:'data:image/png;base64,iVBORw0KGgo='};
assert.equal(DDProtocol.parse(JSON.stringify(mapLandmark)).kind, 'map_landmark');
assert.equal(DDProtocol.parse(JSON.stringify({v:1,type:'map_landmark',id:'x',icon:'https://example.com/x.png'})).kind, 'error');
// A malformed landmark entry is skipped, not fatal; a missing list is "no landmarks".
const lenient = DDProtocol.parse(JSON.stringify({v:1,type:'map_landmarks',landmarks:[{id:'ok',x:1,y:2,w:3,h:4,rotation:0,scaleX:1,scaleY:1},{id:'bad',x:'nope'}]}));
assert.equal(lenient.kind, 'map_landmarks');
assert.equal(lenient.landmarks.length, 1);
assert.equal(DDProtocol.parse(JSON.stringify({v:1,type:'map_landmarks'})).landmarks.length, 0);
// openLandmarks is optional (older plugins) and lenient (non-string entries dropped).
assert.deepEqual(Array.from(DDProtocol.parse(JSON.stringify({v:1,type:'map_state',open:[],player:{south:0,west:0},hasCompass:0})).openLandmarks), []);
assert.deepEqual(Array.from(DDProtocol.parse(JSON.stringify({v:1,type:'map_state',open:[],openLandmarks:['a',1],player:{south:0,west:0},hasCompass:0})).openLandmarks), ['a']);
// Store: a landmark sprite may arrive before its layout (order independence).
const landmarkStore = DDStore.create(s => { latest = s; });
landmarkStore.bridgeStatus('connected');
landmarkStore.message(JSON.stringify(mapLandmark));
landmarkStore.message(JSON.stringify(mapLandmarks));
landmarkStore.message(JSON.stringify({v:1,type:'map_state',open:[],openLandmarks:['LMRK_BELLTOWER'],player:{south:0,west:0},hasCompass:0}));
assert.equal(latest.map.landmarks.length, 1);
assert.equal(latest.map.landmarkSprites.LMRK_BELLTOWER, mapLandmark.icon);
assert.deepEqual(Array.from(latest.map.openLandmarks), ['LMRK_BELLTOWER']);
// Rendering: the landmark sprite is drawn to fill its rectangle, independent of open regions.
drawCalls.length = 0;
const landmarkMap = {width:4500,height:4500,regions:[],sprites:{},open:[],landmarks:[{id:'LMRK_BELLTOWER',name:'Belltower',x:2145,y:2208,w:150,h:150,rotation:0,scaleX:1,scaleY:1}],landmarkSprites:{LMRK_BELLTOWER:'data:image/png;base64,iVBORw0KGgo='},openLandmarks:['LMRK_BELLTOWER'],player:null,hasCompass:0};
DDMapView.render(landmarkMap);
const landmarkDraw = drawCalls.find(c => c[0] === 'drawImage');
assert.ok(landmarkDraw, 'landmark sprite drawn');
assert.equal(landmarkDraw[2], 2145);
assert.equal(landmarkDraw[3], 2208);
assert.equal(landmarkDraw[4], 150);
assert.equal(landmarkDraw[5], 150);
const renderScale = mapScale();
// Only the landmarks the game currently shows (openLandmarks) are drawn: an undiscovered landmark
// stays hidden even though its layout and sprite are present.
drawCalls.length = 0;
const hiddenMap = {width:4500,height:4500,regions:[],sprites:{},open:[],landmarks:[{id:'LMRK_BELLTOWER',name:'Belltower',x:2145,y:2208,w:150,h:150,rotation:0,scaleX:1,scaleY:1},{id:'LMRK_HIDDEN',name:'Hidden',x:3000,y:3000,w:150,h:150,rotation:0,scaleX:1,scaleY:1}],landmarkSprites:{LMRK_BELLTOWER:'data:image/png;base64,iVBORw0KGgo=',LMRK_HIDDEN:'data:image/png;base64,iVBORw0KGgo='},openLandmarks:['LMRK_BELLTOWER'],player:null,hasCompass:0};
DDMapView.render(hiddenMap);
const hiddenDraws = drawCalls.filter(c => c[0] === 'drawImage');
assert.equal(hiddenDraws.length, 1, 'only the open landmark is drawn');
assert.equal(hiddenDraws[0][2], 2145);
// Tap on the landmark: it grows slightly and shows its label, without changing the zoom. The tap
// point is derived from the container transform, so it holds at any initial zoom.
DDMapView.render(landmarkMap);
const bell = screenPoint(2145 + 75, 2208 + 75);
drawCalls.length = 0;
mapListeners.pointerdown({pointerId:1, clientX:bell.x, clientY:bell.y, type:'pointerdown'});
mapListeners.pointerup({pointerId:1, clientX:bell.x, clientY:bell.y, type:'pointerup'});
// The active landmark grows slightly (no outline ring) and its name is shown immediately on tap.
const activeDraw = drawCalls.find(c => c[0] === 'drawImage');
assert.ok(activeDraw, 'active landmark drawn');
assert.ok(Math.abs(activeDraw[4] - 150 * 1.1) < 1e-6, 'active landmark scaled up by 1.1x');
assert.ok(!drawCalls.find(c => c[0] === 'arc'), 'no highlight ring drawn');
const label = drawCalls.find(c => c[0] === 'fillText');
assert.ok(label, 'landmark label drawn');
assert.equal(label[1], 'Belltower');
const tapScale = mapScale();
assert.ok(Math.abs(tapScale / renderScale - 1) < 1e-6, 'tap must not change zoom');
// Tapping empty space deselects at once: the label disappears immediately and the landmark returns
// to its normal size. Two far-apart landmarks keep each one small on screen, so a tap away from both
// is a real miss. Tap points are derived from the container transform, so they hold at any zoom.
const twoMap = {width:4500,height:4500,regions:[],sprites:{},open:[],landmarks:[{id:'A',name:'A',x:0,y:0,w:150,h:150,rotation:0,scaleX:1,scaleY:1},{id:'B',name:'B',x:4000,y:4000,w:150,h:150,rotation:0,scaleX:1,scaleY:1}],landmarkSprites:{A:'data:image/png;base64,iVBORw0KGgo=',B:'data:image/png;base64,iVBORw0KGgo='},openLandmarks:['A','B'],player:null,hasCompass:0};
DDMapView.render(twoMap);
const a = screenPoint(75, 75); // landmark A centre
drawCalls.length = 0;
mapListeners.pointerdown({pointerId:3, clientX:a.x, clientY:a.y, type:'pointerdown'});
mapListeners.pointerup({pointerId:3, clientX:a.x, clientY:a.y, type:'pointerup'});
assert.ok(drawCalls.find(c => c[0] === 'fillText'), 'landmark A activated by tap');
drawCalls.length = 0;
// The canvas centre maps to the container centre (2250, 2250), on neither landmark: a real miss.
mapListeners.pointerdown({pointerId:4, clientX:200, clientY:150, type:'pointerdown'});
mapListeners.pointerup({pointerId:4, clientX:200, clientY:150, type:'pointerup'});
const deselectDraws = drawCalls.filter(c => c[0] === 'drawImage');
assert.ok(deselectDraws.length >= 1, 'landmarks still drawn after deselect');
assert.equal(deselectDraws[0][4], 150, 'deselected landmark back to normal size');
assert.ok(!drawCalls.find(c => c[0] === 'fillText'), 'label hidden after deselect');
// --- journal: protocol validation, store merging, frame + tab/subtab rendering, tab switching ---
const journalAssets = {v:1,type:'journal_assets',frameWidth:413,frameHeight:336,tabs:[{id:'inventory'},{id:'quest'}],subtabs:[{id:'subtab-active'},{id:'subtab-completed'},{id:'subtab-map'}]};
const parsedJournalAssets = DDProtocol.parse(JSON.stringify(journalAssets));
assert.equal(parsedJournalAssets.kind, 'journal_assets');
assert.equal(parsedJournalAssets.subtabs.length, 3);
assert.equal(parsedJournalAssets.subtabs[0].id, 'subtab-active');
// Older plugins omit subtabs: the layout still parses with an empty subtab list.
assert.deepEqual(Array.from(DDProtocol.parse(JSON.stringify({v:1,type:'journal_assets',frameWidth:413,frameHeight:336,tabs:[{id:'inventory'}]})).subtabs), []);
assert.equal(DDProtocol.parse(JSON.stringify({v:1,type:'journal_assets',frameWidth:413,frameHeight:336,tabs:[{id:'inventory'}],subtabs:[{id:''}]})).kind, 'error');
assert.equal(DDProtocol.parse(JSON.stringify({v:1,type:'journal_assets',frameWidth:413,frameHeight:336,tabs:[{id:'inventory'}],subtabs:{}})).kind, 'error');
const journalFrame = {v:1,type:'journal_asset',id:'frame',icon:'data:image/png;base64,iVBORw0KGgo='};
assert.equal(DDProtocol.parse(JSON.stringify(journalFrame)).kind, 'journal_asset');
assert.equal(DDProtocol.parse(JSON.stringify({v:1,type:'journal_asset',id:'x',icon:'https://example.com/x.png'})).kind, 'error');
assert.equal(DDProtocol.parse(JSON.stringify({v:1,type:'journal_asset',id:'',icon:'data:image/png;base64,iVBORw0KGgo='})).kind, 'error');
assert.equal(DDProtocol.parse(JSON.stringify({v:1,type:'journal_assets',frameWidth:0,frameHeight:336,tabs:[]})).kind, 'error');
assert.equal(DDProtocol.parse(JSON.stringify({v:1,type:'journal_assets',frameWidth:413,frameHeight:336,tabs:[{id:''}]})).kind, 'error');
// A sprite may arrive before the layout: the store must keep it (order independence).
const journalStore = DDStore.create(s => { latest = s; });
journalStore.bridgeStatus('connected');
journalStore.message(JSON.stringify({v:1,type:'journal_asset',id:'inventory',icon:'data:image/png;base64,iVBORw0KGgo='}));
journalStore.message(JSON.stringify(journalAssets));
assert.equal(latest.journal.frameWidth, 413);
assert.equal(latest.journal.frameHeight, 336);
assert.equal(latest.journal.tabs.length, 2);
assert.equal(latest.journal.subtabs.length, 3);
assert.equal(latest.journal.subtabs[2].id, 'subtab-map');
assert.equal(latest.journal.sprites.inventory, 'data:image/png;base64,iVBORw0KGgo=');
// Rendering: the frame becomes the container background, the tab icons land in the buttons and the
// default (resources) tab is highlighted. Only the journal main tab shows the sub-tab row; its
// default sub-tab is the map, and switching sub-tabs moves the highlight and visible panel.
function fakeImg() { const o = { _src: null, getAttribute(n) { return n === 'src' ? o._src : null; } }; Object.defineProperty(o, 'src', { get() { return o._src; }, set(v) { o._src = v; } }); return o; }
function fakeNode() { const cls = new Set(); return { style: {}, _cls: cls, classList: { toggle(n, on) { if (on) cls.add(n); else cls.delete(n); }, contains(n) { return cls.has(n); } } }; }
function fakeTabButton(tab, icon) { const img = fakeImg(); const cls = new Set(); return { dataset: { tab, icon }, querySelector: sel => sel === '.journal-tab-icon' ? img : null, classList: { toggle: (n, on) => { if (on) cls.add(n); else cls.delete(n); }, contains(n) { return cls.has(n); } }, addEventListener() {}, _img: img, _cls: cls }; }
function fakeSubTabButton(subtab, icon) { const img = fakeImg(); const bg = fakeNode(); const fill = fakeNode(); const cls = new Set(); return { dataset: { subtab, icon }, querySelector: sel => sel === '.journal-subtab-icon' ? img : sel === '.journal-subtab-bg' ? bg : sel === '.journal-subtab-fill' ? fill : null, classList: { toggle: (n, on) => { if (on) cls.add(n); else cls.delete(n); }, contains(n) { return cls.has(n); } }, addEventListener() {}, _img: img, _bg: bg, _fill: fill, _cls: cls }; }
const journalEl = fakeNode();
const tabResources = fakeTabButton('resources', 'inventory');
const tabJournal = fakeTabButton('journal', 'quest');
const subtabActive = fakeSubTabButton('active-quests', 'subtab-active');
const subtabCompleted = fakeSubTabButton('completed-quests', 'subtab-completed');
const subtabMap = fakeSubTabButton('map', 'subtab-map');
const panelResources = { id: 'resources', hidden: false, style: {} };
const panelMap = { id: 'map', hidden: true };
const panelQuests = { id: 'quests', hidden: true };
const subtabBar = { id: 'journal-subtabs', hidden: true };
const journalElements = { journal: journalEl, resources: panelResources, map: panelMap, quests: panelQuests, 'journal-subtabs': subtabBar };
const prevGetById = context.document.getElementById;
const prevQuerySelectorAll = context.document.querySelectorAll;
context.document.getElementById = id => journalElements[id] || prevGetById(id);
context.document.querySelectorAll = sel => sel === '.journal-tab' ? [tabResources, tabJournal] : sel === '.journal-subtab' ? [subtabActive, subtabCompleted, subtabMap] : prevQuerySelectorAll(sel);
const journalIcon = 'data:image/png;base64,iVBORw0KGgo=';
const activeInventoryIcon = 'data:image/png;base64,QUNUSVZF';
const activeQuestIcon = 'data:image/png;base64,QUNRVUVTVA==';
const resourcesPanelBg = 'data:image/png;base64,UEFORUw=';
const subtabActiveIcon = 'data:image/png;base64,U1VB';
const subtabCompletedIcon = 'data:image/png;base64,U1VD';
const subtabMapIcon = 'data:image/png;base64,U1VN';
const subtabSelectedBg = 'data:image/png;base64,U0VMRUQ=';
const subtabRowBg = 'data:image/png;base64,Uk9X';
const subtabHighlightBg = 'data:image/png;base64,SExJR0g=';
DDJournalView.render({
  frameWidth: 413, frameHeight: 336,
  sprites: {
    frame: journalIcon, inventory: journalIcon, quest: journalIcon,
    'inventory-active': activeInventoryIcon, 'quest-active': activeQuestIcon, panel: resourcesPanelBg,
    'subtab-active': subtabActiveIcon, 'subtab-completed': subtabCompletedIcon, 'subtab-map': subtabMapIcon,
    'subtab-selected': subtabSelectedBg, 'subtab-highlight': subtabHighlightBg, row: subtabRowBg
  }
});
assert.equal(journalEl.style.backgroundImage, "url('" + journalIcon + "')");
assert.equal(panelResources.style.backgroundImage, "url('" + resourcesPanelBg + "')", 'resources tab uses the same paper panel sprite as the quest panels');
assert.equal(mapBox.style.maskImage, "url('" + resourcesPanelBg + "')", 'journal panel sprite masks the map (game Map_MASK alpha)');
assert.equal(mapBox.style.webkitMaskImage, "url('" + resourcesPanelBg + "')", 'prefixed mask for Chromium 109');
assert.equal(mapBox.style.backgroundImage, "url('" + resourcesPanelBg + "')", 'DarkPaperPanel backs the masked map');
assert.ok(mapBoxClasses.has('map-masked'), 'journal panel sprite enables the torn-edge mask');
assert.equal(tabResources._img.src, activeInventoryIcon, 'active tab uses the game active sprite');
assert.equal(tabJournal._img.src, journalIcon, 'inactive tab uses the neutral sprite');
assert.ok(!tabResources._cls.has('active-fallback'), 'active sprite needs no CSS brightness fallback');
assert.equal(subtabActive._img.src, subtabActiveIcon);
assert.equal(subtabCompleted._img.src, subtabCompletedIcon);
assert.equal(subtabMap._img.src, subtabMapIcon);
assert.ok(tabResources._cls.has('on'), 'resources tab active by default');
assert.ok(!tabJournal._cls.has('on'), 'journal tab inactive by default');
assert.equal(subtabBar.hidden, true, 'sub-tab row hidden on the resources tab');
assert.equal(panelMap.hidden, true, 'map panel hidden by default');
assert.equal(panelQuests.hidden, true, 'quests panel hidden by default');
DDJournalView.showTab('journal');
assert.ok(tabJournal._cls.has('on'), 'journal tab active after switch');
assert.equal(tabJournal._img.src, activeQuestIcon, 'switching tabs swaps to the active sprite');
assert.equal(tabResources._img.src, journalIcon, 'the previously active tab returns to the neutral sprite');
assert.ok(!tabResources._cls.has('on'), 'resources tab inactive after switch');
assert.ok(journalEl.classList.contains('subtabs-open'), 'journal tab shifts the content below the sub-tab row');
assert.equal(subtabBar.hidden, false, 'sub-tab row visible on the journal tab');
assert.equal(panelMap.hidden, false, 'default sub-tab is the map (as when the journal opens in game)');
assert.equal(panelQuests.hidden, true);
assert.equal(panelResources.hidden, true);
assert.ok(subtabMap._cls.has('on'), 'map sub-tab active by default');
assert.ok(!subtabActive._cls.has('on'), 'active quests sub-tab inactive by default');
assert.equal(subtabMap._bg.style.backgroundImage, "url('" + subtabHighlightBg + "')", 'selected sub-tab uses DarkPaperPanel_Highlight without an outer frame');
assert.equal(subtabActive._bg.style.backgroundImage, "url('" + subtabRowBg + "')", 'unselected sub-tab uses DarkPaperButton_Disabled');
DDJournalView.showSubTab('active-quests');
assert.ok(subtabActive._cls.has('on'), 'active quests sub-tab highlighted');
assert.ok(!subtabMap._cls.has('on'), 'map sub-tab unhighlighted');
assert.equal(panelMap.hidden, true, 'map panel hidden on the active quests sub-tab');
assert.equal(panelQuests.hidden, false, 'quests panel visible on the active quests sub-tab');
assert.equal(subtabActive._bg.style.backgroundImage, "url('" + subtabHighlightBg + "')");
assert.equal(subtabMap._bg.style.backgroundImage, "url('" + subtabRowBg + "')");
DDJournalView.showSubTab('completed-quests');
assert.ok(subtabCompleted._cls.has('on'));
assert.equal(panelQuests.hidden, false);
DDJournalView.showTab('resources');
assert.ok(tabResources._cls.has('on'));
assert.equal(subtabBar.hidden, true, 'sub-tab row hidden when leaving the journal tab');
assert.equal(panelMap.hidden, true);
assert.equal(panelQuests.hidden, true);
assert.equal(panelResources.hidden, false);
assert.ok(!journalEl.classList.contains('subtabs-open'), 'resources tab uses the full content opening');
assert.equal(tabResources._img.src, activeInventoryIcon);
assert.equal(tabJournal._img.src, journalIcon);
// Older plugins without active sprites fall back to the neutral sprite with a CSS brightness mark.
DDJournalView.render({
  frameWidth: 413, frameHeight: 336,
  sprites: { frame: journalIcon, inventory: journalIcon, quest: journalIcon, panel: resourcesPanelBg }
});
assert.equal(tabResources._img.src, journalIcon);
assert.ok(tabResources._cls.has('active-fallback'), 'missing active sprite uses the CSS fallback');
// CSS layering: the content backing (paper panel / map) is above the sub-tab row so it covers the
// tabs' lower edge, and the selected sub-tab has no outer testPanel frame.
const journalCss = fs.readFileSync(path.join(page, 'style.css'), 'utf8');
const contentZ = /\.journal-content\s*\{[^}]*z-index:\s*(\d+)/.exec(journalCss);
const subtabsZ = /\.journal-subtabs\s*\{[^}]*z-index:\s*(\d+)/.exec(journalCss);
assert.ok(contentZ && subtabsZ && Number(contentZ[1]) > Number(subtabsZ[1]), 'content backing must be above the sub-tab row');
assert.ok(!/\.journal-subtab-fill/.test(journalCss), 'no extra active sub-tab frame layer');
assert.ok(!/\.journal-subtab-bg\s*\{[^}]*border/.test(journalCss), 'sub-tab background must not add a border');
assert.match(journalCss, /#resources\s*\{[^}]*background-size:\s*100%\s+100%/, 'resources paper sprite is stretched across the opening');
assert.match(journalCss, /#resources\s*\{[^}]*border-radius:\s*calc\(var\(--frame-radius\)/, 'resources backing is clipped to the rounded frame opening');
assert.match(journalCss, /#resources\s*\{[^}]*overflow:\s*hidden/, 'resources backing must not spill past the frame');
// Return to the active quests list for the quest-view tests below.
DDJournalView.showSubTab('active-quests');
// Localized section captions: the plugin's labels are merged into the journal and rendered into
// #spell-caption / #item-caption; empty strings fall back to the English constants.
const labelsAssets = {v:1,type:'journal_assets',frameWidth:413,frameHeight:336,tabs:[{id:'inventory'},{id:'quest'}],subtabs:[],labels:{spells:'Spells',usables:'Usables'}};
const labelsStore = DDStore.create(s => { latest = s; });
labelsStore.bridgeStatus('connected');
labelsStore.message(JSON.stringify(labelsAssets));
assert.equal(latest.journal.labels.spells, 'Spells');
assert.equal(latest.journal.labels.usables, 'Usables');
const spellCaption = {textContent: ''};
const itemCaption = {textContent: ''};
const prevGetById2 = context.document.getElementById;
context.document.getElementById = id => id === 'spell-caption' ? spellCaption : id === 'item-caption' ? itemCaption : prevGetById2(id);
DDJournalView.render(latest.journal);
assert.equal(spellCaption.textContent, 'Spells');
assert.equal(itemCaption.textContent, 'Usables');
DDJournalView.render({frameWidth:413,frameHeight:336,sprites:{},labels:{spells:'',usables:''}});
assert.equal(spellCaption.textContent, 'Spells');
assert.equal(itemCaption.textContent, 'Usables');
assert.equal(mapBox.style.maskImage, '', 'missing journal panel clears the map mask');
assert.ok(!mapBoxClasses.has('map-masked'), 'missing journal panel restores the rounded fallback clip');
context.document.getElementById = prevGetById2;
context.document.getElementById = prevGetById;
context.document.querySelectorAll = prevQuerySelectorAll;
// --- design tokens: the canvas reads CSS custom properties (style.css :root) and caches them ---
// Earlier renders ran without getComputedStyle, so the token helper used its fallbacks (which are
// not cached). Once the stylesheet is readable, the canvas picks up the live token values.
context.document.documentElement = {};
context.getComputedStyle = () => ({ getPropertyValue: name => name === '--gold-hi' ? ' #abcdef ' : '' });
const tokenMap = {width:4500,height:4500,regions:[],sprites:{},open:[],landmarks:[],landmarkSprites:{},openLandmarks:[],player:{south:0.5,west:0.25},hasCompass:1};
DDMapView.render(tokenMap);
assert.equal(mapCtx.fillStyle, '#abcdef', 'player marker uses the --gold-hi token');
// --- map background: store keeps the parchment sprite and the canvas draws it under the regions ---
const bgStore = DDStore.create(s => { latest = s; });
bgStore.bridgeStatus('connected');
bgStore.message(JSON.stringify(mapBackground));
assert.equal(latest.map.background, mapBackground.icon, 'store must keep the map background');
// Chunked background: the store buffers the parts and only assigns the assembled data URL once the
// last chunk lands.
const chunkStore = DDStore.create(s => { latest = s; });
chunkStore.bridgeStatus('connected');
chunkStore.message(JSON.stringify(bgChunk0));
assert.equal(latest.map.background, '', 'background must not be set until all chunks arrive');
chunkStore.message(JSON.stringify(bgChunk1));
assert.equal(latest.map.background, 'data:image/png;base64,iVBORw0KGgo=', 'background must be reassembled from chunks');
drawCalls.length = 0;
DDMapView.render({width:4500,height:4500,regions:[],sprites:{},open:[],landmarks:[],landmarkSprites:{},openLandmarks:[],player:null,hasCompass:0,background:mapBackground.icon});
const bgDraw = drawCalls.find(c => c[0] === 'drawImage');
assert.ok(bgDraw, 'map background drawn');
assert.equal(bgDraw[2], 0); assert.equal(bgDraw[3], 0);
assert.equal(bgDraw[4], 4500); assert.equal(bgDraw[5], 4500);
// --- map ragged-edge mask: game Map_MASK (DarkPaperPanel, journal "panel") alpha as CSS mask ---
// The map box is masked with the panel sprite's PNG alpha (preferred), falling back to the map
// background alpha, then to the previous rounded rectangle. Browser mask support is the CSS
// mask-image family; Chromium 109 uses the -webkit- prefixed properties set at runtime.
const mapCss = fs.readFileSync(path.join(page, 'style.css'), 'utf8');
assert.match(mapCss, /#map-box\s*\{[^}]*-webkit-mask-image:\s*none/, 'mask image starts disabled (fallback)');
assert.match(mapCss, /#map-box\s*\{[^}]*[^-]mask-image:\s*none/, 'standard mask image starts disabled');
assert.match(mapCss, /#map-box\s*\{[^}]*-webkit-mask-size:\s*100%\s+100%/, 'mask stretched across the viewport (-webkit)');
assert.match(mapCss, /#map-box\s*\{[^}]*[^-]mask-size:\s*100%\s+100%/, 'mask stretched across the viewport');
assert.match(mapCss, /#map-box\s*\{[^}]*-webkit-mask-repeat:\s*no-repeat/, 'mask does not repeat (-webkit)');
assert.match(mapCss, /#map-box\s*\{[^}]*[^-]mask-repeat:\s*no-repeat/, 'mask does not repeat');
assert.match(mapCss, /#map-box\s*\{[^}]*mask-mode:\s*alpha/, 'mask uses the sprite alpha channel');
assert.match(mapCss, /#map-box\.map-masked\s*\{[^}]*border-radius:\s*0/, 'ragged mask replaces the rounded clip');
assert.match(mapCss, /#map-box\.map-masked\s*\{[^}]*background-color:\s*var\(--panel\)/, 'dark paper backing behind the mask');
// Without the journal panel, the map background alpha is the fallback mask.
DDMapView.setPanelSprite('');
const mapWithBg = {width:4500,height:4500,regions:[],sprites:{},open:[],landmarks:[],landmarkSprites:{},openLandmarks:[],player:null,hasCompass:0,background:mapBackground.icon};
DDMapView.render(mapWithBg);
assert.equal(mapBox.style.maskImage, "url('" + mapBackground.icon + "')", 'fallback mask uses the map background alpha');
assert.equal(mapBox.style.webkitMaskImage, "url('" + mapBackground.icon + "')");
assert.equal(mapBox.style.backgroundImage, '', 'no dark paper panel image without the journal sprite');
assert.ok(mapBoxClasses.has('map-masked'));
// The journal panel sprite (Map_MASK) takes precedence over the map background and also backs the map.
const panelMask = 'data:image/png;base64,UEFORUw=';
DDMapView.setPanelSprite(panelMask);
assert.equal(mapBox.style.maskImage, "url('" + panelMask + "')", 'panel alpha is the primary ragged mask');
assert.equal(mapBox.style.webkitMaskImage, "url('" + panelMask + "')");
assert.equal(mapBox.style.backgroundImage, "url('" + panelMask + "')", 'DarkPaperPanel backing set from the panel sprite');
assert.ok(mapBoxClasses.has('map-masked'));
// The mask survives a repeated render of the same snapshot and a hidden-tab re-render (no args).
DDMapView.render(mapWithBg);
DDMapView.render();
assert.equal(mapBox.style.maskImage, "url('" + panelMask + "')", 'mask survives re-render and tab switch');
// Dropping the panel falls back to the map background alpha.
DDMapView.setPanelSprite('');
assert.equal(mapBox.style.maskImage, "url('" + mapBackground.icon + "')");
assert.equal(mapBox.style.backgroundImage, '');
// Without either sprite the mask is cleared and the rounded rectangular fallback returns.
DDMapView.render({width:4500,height:4500,regions:[],sprites:{},open:[],landmarks:[],landmarkSprites:{},openLandmarks:[],player:null,hasCompass:0});
assert.equal(mapBox.style.maskImage, '', 'mask cleared without a panel or background sprite');
assert.equal(mapBox.style.webkitMaskImage, '', 'prefixed mask cleared without a panel or background sprite');
assert.equal(mapBox.style.backgroundImage, '');
assert.ok(!mapBoxClasses.has('map-masked'), 'rounded rectangular fallback when no mask is available');
// --- player marker: the game's sprite replaces the fallback circle ---
const playerIcon = {v:1,type:'map_player_icon',icon:'data:image/png;base64,iVBORw0KGgo=',w:50,h:50};
assert.equal(DDProtocol.parse(JSON.stringify(playerIcon)).kind, 'map_player_icon');
assert.equal(DDProtocol.parse(JSON.stringify({v:1,type:'map_player_icon',icon:'https://example.com/x.png',w:50,h:50})).kind, 'error');
assert.equal(DDProtocol.parse(JSON.stringify({v:1,type:'map_player_icon',icon:'data:image/png;base64,iVBORw0KGgo=',w:0,h:50})).kind, 'error');
assert.equal(DDProtocol.parse(JSON.stringify({v:1,type:'map_player_icon',icon:'data:image/png;base64,iVBORw0KGgo=',w:50,h:0})).kind, 'error');
// Store: the sprite + size are kept independently of the layout/state.
const playerStore = DDStore.create(s => { latest = s; });
playerStore.bridgeStatus('connected');
playerStore.message(JSON.stringify(playerIcon));
assert.equal(latest.map.playerIcon.icon, playerIcon.icon);
assert.equal(latest.map.playerIcon.w, 50);
assert.equal(latest.map.playerIcon.h, 50);
// Rendering: the sprite is drawn centred on the player position at its container-coordinate size
// (same scale as the map and the landmarks), and the fallback circle is not drawn.
drawCalls.length = 0;
DDMapView.render({width:4500,height:4500,regions:[],sprites:{},open:[],landmarks:[],landmarkSprites:{},openLandmarks:[],player:{south:0.5,west:0.25},hasCompass:1,playerIcon:{icon:playerIcon.icon,w:50,h:50}});
const markerDraw = drawCalls.find(c => c[0] === 'drawImage');
assert.ok(markerDraw, 'player marker sprite drawn');
assert.equal(markerDraw[2], (1 - 0.25) * 4500 - 25); // px - w/2
assert.equal(markerDraw[3], 0.5 * 4500 - 25); // py - h/2
assert.equal(markerDraw[4], 50);
assert.equal(markerDraw[5], 50);
assert.ok(!drawCalls.find(c => c[0] === 'arc'), 'no fallback circle when the sprite is available');
// --- inventory cards: protocol validation, order-independent store, six-card grid, three states ---
const cardAssets = {v:1,type:'card_assets',sprites:[{id:'slot'},{id:'slot-active'},{id:'placeholder'}]};
assert.equal(DDProtocol.parse(JSON.stringify(cardAssets)).kind, 'card_assets');
const cardAsset = {v:1,type:'card_asset',id:'slot',icon:'data:image/png;base64,iVBORw0KGgo='};
const activeAsset = {v:1,type:'card_asset',id:'slot-active',icon:'data:image/png;base64,QUJD'};
const placeholderAsset = {v:1,type:'card_asset',id:'placeholder',icon:'data:image/png;base64,REVG'};
assert.equal(DDProtocol.parse(JSON.stringify(cardAsset)).kind, 'card_asset');
assert.equal(DDProtocol.parse(JSON.stringify({v:1,type:'card_asset',id:'x',icon:'https://example.com/x.png'})).kind, 'error');
assert.equal(DDProtocol.parse(JSON.stringify({v:1,type:'card_asset',id:'',icon:'data:image/png;base64,iVBORw0KGgo='})).kind, 'error');
assert.equal(DDProtocol.parse(JSON.stringify({v:1,type:'card_assets',sprites:'nope'})).kind, 'error');
assert.equal(DDProtocol.parse(JSON.stringify({v:1,type:'card_assets',sprites:[{id:''}]})).kind, 'error');
// A sprite may arrive before the layout: the store must keep it (order independence).
const cardStore = DDStore.create(s => { latest = s; });
cardStore.bridgeStatus('connected');
cardStore.message(JSON.stringify(cardAsset));
cardStore.message(JSON.stringify(activeAsset));
cardStore.message(JSON.stringify(placeholderAsset));
cardStore.message(JSON.stringify(cardAssets));
assert.equal(latest.cards.sprites.slot, cardAsset.icon);
assert.equal(latest.cards.sprites['slot-active'], activeAsset.icon);
assert.equal(latest.cards.sprites.placeholder, placeholderAsset.icon);
// ...and after the layout too.
const cardStore2 = DDStore.create(s => { latest = s; });
cardStore2.bridgeStatus('connected');
cardStore2.message(JSON.stringify(cardAssets));
cardStore2.message(JSON.stringify(cardAsset));
cardStore2.message(JSON.stringify(activeAsset));
cardStore2.message(JSON.stringify(placeholderAsset));
assert.equal(latest.cards.sprites.slot, cardAsset.icon);
assert.equal(latest.cards.sprites['slot-active'], activeAsset.icon);
assert.equal(latest.cards.sprites.placeholder, placeholderAsset.icon);
// Rendering: six cards in a row; empty / item (+ amount badge) / active states. The amount badge
// is shown for stackable items (potions, knives) and for non-stackable items only when > 1.
const cardIcon = 'data:image/png;base64,iVBORw0KGgo=';
const cardState = {status:'ready', quickSlots:{available:true, version:1, activeIndex:2, slots:[
  null,
  {instanceId:'one', itemId:'potion', name:'Potion', rarity:'Poor', amount:4, stackable:true, icon:cardIcon},
  {instanceId:'two', itemId:'knife', name:'Knife', rarity:'Poor', amount:7, stackable:true, icon:cardIcon},
  {instanceId:'three', itemId:'compass', name:'Compass', rarity:'Poor', amount:1, stackable:false, icon:cardIcon},
  {instanceId:'four', itemId:'map', name:'Map', rarity:'Poor', amount:3, stackable:false, icon:cardIcon},
  null
]}, cards:{sprites:{slot:cardAsset.icon, 'slot-active':activeAsset.icon, placeholder:placeholderAsset.icon}}};
const cardUse = () => {};
const cardSelect = () => {};
DDInventoryView.render(cardState, cardUse, cardSelect);
assert.equal(itemCards.children.length, 6, 'exactly six cards');
// Empty slot: no item, no badge, no item icon — the game's placeholder is shown instead.
assert.match(itemCards.children[0].className, /empty/);
assert.ok(!itemCards.children[0].children.some(c => c.className === 'item-card-amount'), 'empty slot has no badge');
assert.ok(!itemCards.children[0].children.some(c => c.className === 'item-card-icon'), 'empty slot has no item icon');
assert.ok(itemCards.children[0].children.some(c => c.className === 'item-card-placeholder' && c.src === placeholderAsset.icon), 'empty slot shows the placeholder');
// Stackable item: the item sprite + the amount badge.
assert.ok(itemCards.children[1].children.some(c => c.className === 'item-card-icon' && c.src === cardIcon), 'item slot shows the sprite');
assert.equal(itemCards.children[1].children.find(c => c.className === 'item-card-amount').textContent, '4');
// Active card: the slot at activeIndex is marked; the others are not.
assert.match(itemCards.children[2].className, /active/);
assert.ok(!/active/.test(itemCards.children[1].className), 'non-active card is not marked');
// Non-stackable item with amount 1: no badge.
assert.ok(!itemCards.children[3].children.some(c => c.className === 'item-card-amount'), 'single non-stackable item has no badge');
// Non-stackable item with amount > 1: badge shown.
assert.equal(itemCards.children[4].children.find(c => c.className === 'item-card-amount').textContent, '3');
// Background: every card keeps the plain slot sprite (the active one too, so its border stays
// visible); the red highlight is a CSS overlay, not the game's "slot-active" sprite.
assert.equal(itemCards.children[0].style.backgroundImage, "url('" + cardAsset.icon + "')");
assert.equal(itemCards.children[2].style.backgroundImage, "url('" + cardAsset.icon + "')", 'active card keeps the slot card sprite');
assert.notEqual(itemCards.children[2].style.backgroundImage, "url('" + activeAsset.icon + "')", 'active card must not use slot-active');
assert.equal(itemCards.children[1].style.backgroundImage, "url('" + cardAsset.icon + "')");
// The game's inventory-card border (journal decor "highlight" = DarkPaperHighlight, transparent
// interior) takes precedence over the older opaque card "slot" asset.
const journalHighlight = 'data:image/png;base64,SElHSExJR0hU';
const journalBorderState = Object.assign({}, cardState, {journal:{sprites:{highlight:journalHighlight}}});
DDInventoryView.render(journalBorderState, cardUse, cardSelect);
assert.equal(itemCards.children[0].style.backgroundImage, "url('" + journalHighlight + "')", 'card uses the game highlight border sprite');
assert.equal(itemCards.children[2].style.backgroundImage, "url('" + journalHighlight + "')", 'active card keeps the game highlight border sprite');
assert.notEqual(itemCards.children[2].style.backgroundImage, "url('" + activeAsset.icon + "')", 'active card does not use slot-active');
// Incremental update: an unchanged state keeps the same nodes; a changed activeIndex re-renders.
DDInventoryView.render(cardState, cardUse, cardSelect);
const cardNodes = itemCards.children.slice();
DDInventoryView.render(cardState, cardUse, cardSelect);
assert.equal(itemCards.children[0], cardNodes[0], 'unchanged state keeps the nodes');
const movedState = JSON.parse(JSON.stringify(cardState)); movedState.quickSlots.activeIndex = 1;
DDInventoryView.render(movedState, cardUse, cardSelect);
assert.match(itemCards.children[1].className, /active/);
assert.ok(!/active/.test(itemCards.children[2].className), 'old active card is no longer marked');
// Two-step interaction: a tap on the already-active card uses the item (quick_use); the first tap
// on a non-active card selects it (quick_select) and moves the highlight immediately, and a second
// tap on the now-active card uses it.
let cardUsed = null, cardSelected = null;
const useSpy = (index, item, version) => { cardUsed = {index, item, version}; };
const selectSpy = (index, item, version) => { cardSelected = {index, item, version}; };
DDInventoryView.render(cardState, useSpy, selectSpy); // activeIndex is 2
itemCards.children[2].onclick();
assert.equal(cardUsed.index, 2, 'tap on the active card uses the item');
assert.equal(cardUsed.item.instanceId, 'two');
assert.equal(cardSelected, null, 'tap on the active card must not select');
cardUsed = null; cardSelected = null;
itemCards.children[1].onclick();
assert.equal(cardSelected.index, 1, 'first tap on a non-active card selects it');
assert.equal(cardSelected.item.instanceId, 'one');
assert.equal(cardUsed, null, 'first tap must not use the item');
assert.match(itemCards.children[1].className, /active/, 'selected card is highlighted immediately');
assert.ok(!/active/.test(itemCards.children[2].className), 'old active card is no longer highlighted');
itemCards.children[1].onclick();
assert.equal(cardUsed.index, 1, 'second tap on the now-active card uses the item');
assert.equal(cardUsed.item.instanceId, 'one');
assert.equal(itemCards.children[1].style.backgroundImage, "url('" + cardAsset.icon + "')", 'new active card keeps the slot card sprite');
assert.equal(itemCards.children[2].style.backgroundImage, "url('" + cardAsset.icon + "')", 'old active card also keeps the slot sprite');
// Rollback: a rejected quick_select resets the optimistic highlight to the game's actual active slot.
DDInventoryView.render(cardState, useSpy, selectSpy); // activeIndex is 2
itemCards.children[1].onclick();
assert.match(itemCards.children[1].className, /active/, 'optimistic highlight before rollback');
assert.equal(itemCards.children[1].style.backgroundImage, "url('" + cardAsset.icon + "')", 'optimistic active card keeps the slot card sprite');
DDInventoryView.rollbackSelection();
assert.match(itemCards.children[2].className, /active/, 'rollback restores the game active slot');
assert.ok(!/active/.test(itemCards.children[1].className), 'optimistic highlight cleared after rollback');
assert.equal(itemCards.children[2].style.backgroundImage, "url('" + cardAsset.icon + "')", 'rolled-back active card keeps the slot card sprite');
assert.equal(itemCards.children[1].style.backgroundImage, "url('" + cardAsset.icon + "')", 'rolled-back non-active card keeps the slot sprite');
// --- spell cards: protocol validation, six-card row, locked/empty/spell/active states ---
const spellSlots = {available:true, version:1, activeIndex:1, availableCount:4, slots:[
  null,
  {instanceId:'spell-one', itemId:'spell_home', name:'Return Home', rarity:'Poor', amount:1, stackable:false, icon:cardIcon},
  null,
  {instanceId:'spell-two', itemId:'spell_charm', name:'Charm', rarity:'Poor', amount:1, stackable:false, icon:cardIcon},
  null,
  null
]};
const spellLine = seq => JSON.stringify({v:1,type:'dd_state',seq,play:true,quickSlots:readySlots,spellSlots});
const parsedSpell = DDProtocol.parse(spellLine(100));
assert.equal(parsedSpell.kind, 'state');
assert.equal(parsedSpell.spellSlots.available, true);
assert.equal(parsedSpell.spellSlots.version, 1);
assert.equal(parsedSpell.spellSlots.activeIndex, 1);
assert.equal(parsedSpell.spellSlots.availableCount, 4);
assert.equal(parsedSpell.spellSlots.slots.length, 6);
assert.equal(parsedSpell.spellSlots.slots[1].name, 'Return Home');
assert.equal(parsedSpell.spellSlots.slots[3].name, 'Charm');
assert.equal(parsedSpell.spellSlots.slots[0], null);
// Malformed spellSlots fail the whole frame: a wrong slot count, an out-of-range activeIndex, an
// availableCount above six and a malformed item are all rejected.
const badSpell = overrides => DDProtocol.parse(JSON.stringify({v:1,type:'dd_state',seq:100,play:true,quickSlots:readySlots,spellSlots:Object.assign({}, spellSlots, overrides)}));
assert.equal(badSpell({slots:[null,null,null,null,null]}).kind, 'error', 'five slots rejected');
assert.equal(badSpell({activeIndex:7}).kind, 'error', 'activeIndex >= 6 rejected');
assert.equal(badSpell({availableCount:7}).kind, 'error', 'availableCount > 6 rejected');
assert.equal(badSpell({slots:[{instanceId:'x'},null,null,null,null,null]}).kind, 'error', 'malformed item rejected');
// A missing spellSlots field is "old game plugin": an unavailable snapshot, not an error; an explicit
// unavailable snapshot is kept as well.
const oldSpell = DDProtocol.parse(JSON.stringify({v:1,type:'dd_state',seq:100,play:true,quickSlots:readySlots}));
assert.equal(oldSpell.kind, 'state');
assert.equal(oldSpell.spellSlots.available, false);
assert.equal(oldSpell.spellSlots.reason, 'old game plugin');
assert.equal(DDProtocol.parse(JSON.stringify({v:1,type:'dd_state',seq:100,play:true,quickSlots:readySlots,spellSlots:{available:false,version:2,reason:'no spells'}})).spellSlots.available, false);
// Rendering: six spell cards in a row. Slots at or above availableCount (4) are locked; the active
// slot (activeIndex 1) is highlighted like the equipment card; empty unlocked slots show the
// placeholder; spell slots show their icon (name exposed as the card's title).
const spellIcon = 'data:image/png;base64,iVBORw0KGgo=';
const spellState = {status:'ready', quickSlots:null, spellSlots:{available:true, version:1, activeIndex:1, availableCount:4, slots:[
  null,
  {instanceId:'spell-one', itemId:'spell_home', name:'Return Home', rarity:'Poor', amount:1, stackable:false, icon:spellIcon},
  null,
  {instanceId:'spell-two', itemId:'spell_charm', name:'Charm', rarity:'Poor', amount:1, stackable:false, icon:spellIcon},
  null,
  null
]}, cards:{sprites:{slot:cardAsset.icon, 'slot-active':activeAsset.icon, placeholder:placeholderAsset.icon}}};
const spellUse = () => {};
const spellSelect = () => {};
DDInventoryView.render(spellState, spellUse, spellSelect, spellSelect);
assert.equal(spellCards.children.length, 6, 'exactly six spell cards');
// Unlocked empty slot (index 0): placeholder, not locked.
assert.match(spellCards.children[0].className, /empty/);
assert.ok(!/locked/.test(spellCards.children[0].className), 'unlocked empty card is not locked');
assert.ok(spellCards.children[0].children.some(c => c.className === 'item-card-placeholder' && c.src === placeholderAsset.icon), 'unlocked empty spell card shows the placeholder');
// Active spell slot (index 1): icon, title, active class; card sprite kept, no slot-active sprite.
assert.ok(spellCards.children[1].children.some(c => c.className === 'item-card-icon' && c.src === spellIcon), 'spell card shows the sprite');
assert.equal(spellCards.children[1].title, 'Return Home');
assert.match(spellCards.children[1].className, /active/);
assert.equal(spellCards.children[1].style.backgroundImage, "url('" + cardAsset.icon + "')", 'active spell card keeps the slot card sprite');
assert.notEqual(spellCards.children[1].style.backgroundImage, "url('" + activeAsset.icon + "')");
// Non-active spell slot (index 3): not marked, plain slot background.
assert.equal(spellCards.children[3].title, 'Charm');
assert.ok(!/active/.test(spellCards.children[3].className), 'non-active spell card is not marked');
assert.equal(spellCards.children[3].style.backgroundImage, "url('" + cardAsset.icon + "')");
// Locked slots (index 4, 5: i >= availableCount): dimmed class + cross, no placeholder.
assert.match(spellCards.children[4].className, /locked/);
assert.match(spellCards.children[5].className, /locked/);
assert.ok(spellCards.children[4].children.some(c => c.className === 'item-card-cross'), 'locked card shows the cross');
assert.ok(!spellCards.children[4].children.some(c => c.className === 'item-card-placeholder'), 'locked card has no placeholder');
// When the game's spell-grid sprites are delivered, the empty unlocked cell uses
// "spell-placeholder" (IconSpells) and the locked cell uses "spell-locked" (EmblemCross) instead of
// the equipment placeholder / drawn cross fallbacks.
const spellPlaceholderAsset = {v:1,type:'card_asset',id:'spell-placeholder',icon:'data:image/png;base64,U1BFTExQSA=='};
const spellLockedAsset = {v:1,type:'card_asset',id:'spell-locked',icon:'data:image/png;base64,U1BFTExMT0NL'};
const spellSpriteState = Object.assign({}, spellState, {cards:{sprites:{slot:cardAsset.icon, 'slot-active':activeAsset.icon, placeholder:placeholderAsset.icon, 'spell-placeholder':spellPlaceholderAsset.icon, 'spell-locked':spellLockedAsset.icon}}});
DDInventoryView.render(spellSpriteState, spellUse, spellSelect, spellSelect);
assert.ok(spellCards.children[0].children.some(c => c.className === 'item-card-placeholder' && c.src === spellPlaceholderAsset.icon), 'empty spell card uses the spell placeholder sprite');
assert.ok(spellCards.children[4].children.some(c => c.className === 'item-card-cross' && c.src === spellLockedAsset.icon), 'locked spell card uses the spell cross sprite');
// Interaction: locked slots are inert; a tap on an unlocked spell card selects it (spell_select)
// and moves the highlight immediately, before the game confirms.
assert.equal(spellCards.children[4].disabled, true, 'locked card is inert');
assert.equal(spellCards.children[1].disabled, false, 'unlocked spell card is tappable');
let spellSelected = null;
const spellSelectSpy = (index, item, version) => { spellSelected = {index, item, version}; };
DDInventoryView.render(spellState, spellUse, spellSelect, spellSelectSpy);
spellCards.children[3].onclick();
assert.equal(spellSelected.index, 3, 'tap on an unlocked spell card selects it');
assert.equal(spellSelected.item.instanceId, 'spell-two');
assert.equal(spellSelected.version, 1);
assert.match(spellCards.children[3].className, /active/, 'selected spell card is highlighted immediately');
assert.ok(!/active/.test(spellCards.children[1].className), 'old active spell card is no longer highlighted');
assert.equal(spellCards.children[3].style.backgroundImage, "url('" + cardAsset.icon + "')", 'selected spell card keeps the slot card sprite');
assert.equal(spellCards.children[1].style.backgroundImage, "url('" + cardAsset.icon + "')", 'old active spell card keeps the slot sprite');
// Active card highlight CSS: the card sprite/border stays, the red highlight with a brighter centre
// is an overlay using tokens from the design system, and the rule hardcodes no colour.
const inventoryCss = fs.readFileSync(path.join(page, 'style.css'), 'utf8');
assert.match(inventoryCss, /--quest-select:\s*#48151a/);
const cardBaseRule = /\.item-card\s*\{[^}]*\}/.exec(inventoryCss);
assert.ok(cardBaseRule, 'an .item-card CSS rule exists');
assert.match(cardBaseRule[0], /background-color:\s*transparent/, 'card has no CSS fill; the panel shows through');
assert.ok(!/box-shadow\s*:/.test(cardBaseRule[0]), 'card border is the game sprite, not a CSS box-shadow outline');
assert.ok(!/border\s*:/.test(cardBaseRule[0].replace(/border\s*:\s*0\s*;/, '')), 'card has no CSS border');
const amountRule = /\.item-card-amount\s*\{[^}]*\}/.exec(inventoryCss);
assert.ok(amountRule, 'a .item-card-amount CSS rule exists');
assert.ok(!/background\s*:/.test(amountRule[0]), 'amount badge has no boxed background');
assert.match(amountRule[0], /text-shadow:[^;]*var\(--text-stroke\)/, 'amount uses the game-style dark text outline');
assert.match(inventoryCss, /\.item-card-icon\s*\{[^}]*padding:\s*4%/, 'item icon fills the card like the game inventory cell');
assert.match(inventoryCss, /--quest-select-hi:\s*#[0-9a-f]{6}/, 'centre brightening token exists');
assert.match(inventoryCss, /\.item-card\.active\s*\{[^}]*background-color:\s*transparent/, 'active card has no full-card fill outside the border');
const activeCardRule = /\.item-card\.active\s*\{[^}]*\}/.exec(inventoryCss);
assert.ok(activeCardRule, 'an .item-card.active CSS rule exists');
assert.ok(!/#[0-9a-f]{3,8}\b/i.test(activeCardRule[0]), 'active card rule must not hardcode a colour');
assert.ok(!/border\s*:/.test(activeCardRule[0]), 'active card is not highlighted by a border');
assert.ok(!/box-shadow:\s*none/.test(activeCardRule[0]), 'active card keeps its card edge/outline');
const activeOverlayRule = /\.item-card\.active::before\s*\{[^}]*\}/.exec(inventoryCss);
assert.ok(activeOverlayRule, 'active card has a highlight overlay rule');
assert.match(activeOverlayRule[0], /radial-gradient\([^)]*var\(--quest-select-hi\)[^)]*var\(--quest-select\)/, 'active overlay brightens towards the centre and uses the --quest-select tokens');
assert.match(activeOverlayRule[0], /inset:\s*[1-9][0-9.]*%/, 'active overlay is inset inside the border frame');
assert.ok(!/#[0-9a-f]{3,8}\b/i.test(activeOverlayRule[0]), 'active overlay rule must not hardcode a colour');
assert.match(inventoryCss, /\.item-card-icon\s*\{[^}]*z-index:\s*1/, 'item icon sits above the highlight overlay');
// --- command_result: the store surfaces the game's reply so the page can roll back an optimistic
// highlight when a command is rejected ---
const resultStore = DDStore.create(s => { latest = s; });
let commandResult = null;
resultStore.onCommandResult(r => { commandResult = r; });
resultStore.bridgeStatus('connected');
resultStore.message(JSON.stringify({v:1,type:'command_result',requestId:'req-1',ok:false,reason:'rejected'}));
assert.equal(commandResult.requestId, 'req-1');
assert.equal(commandResult.ok, false);
assert.equal(commandResult.reason, 'rejected');
resultStore.message(JSON.stringify({v:1,type:'command_result',requestId:'req-2',ok:true}));
assert.equal(commandResult.requestId, 'req-2');
assert.equal(commandResult.ok, true);
assert.equal(commandResult.reason, '');
// A malformed command_result is ignored (the handler is not called).
commandResult = null;
resultStore.message(JSON.stringify({v:1,type:'command_result',requestId:1,ok:false}));
assert.equal(commandResult, null, 'malformed command_result is ignored');
// Rollback: a rejected spell_select resets the optimistic highlight to the game's actual active slot.
DDInventoryView.render(spellState, spellUse, spellSelect, spellSelectSpy); // activeIndex 1
spellCards.children[3].onclick();
assert.match(spellCards.children[3].className, /active/, 'optimistic highlight before rollback');
DDInventoryView.rollbackSpellSelection();
assert.match(spellCards.children[1].className, /active/, 'rollback restores the game active slot');
assert.ok(!/active/.test(spellCards.children[3].className), 'optimistic highlight cleared after rollback');
// --- quests: protocol validation, store merging, markup parsing, list/detail rendering ---
{
  const questIconA = 'data:image/png;base64,UVVFU1RB';
  const activeQuestMessage = {
    v: 1, type: 'quest_state', available: true,
    quests: [
      { id: 'q1', title: '<#FF251A>First</color>', description: 'Line<br>Next', icon: questIconA },
      { id: 'q2', title: 'Second', description: 'Plain' },
      { id: 'q3', title: 'Third', description: '', icon: '' }
    ],
    completed: [
      { id: 'c1', title: 'Done', description: 'Finished', icon: questIconA }
    ]
  };
  const parsedQuests = DDProtocol.parse(JSON.stringify(activeQuestMessage));
  assert.equal(parsedQuests.kind, 'quest_state');
  assert.equal(parsedQuests.available, true);
  assert.equal(parsedQuests.reason, '');
  assert.equal(parsedQuests.quests.length, 3);
  assert.equal(parsedQuests.quests[0].id, 'q1');
  assert.equal(parsedQuests.quests[0].title, '<#FF251A>First</color>');
  assert.equal(parsedQuests.quests[0].description, 'Line<br>Next');
  assert.equal(parsedQuests.quests[0].icon, questIconA);
  assert.equal(parsedQuests.quests[1].icon, '', 'missing icon is normalized to empty string');
  assert.equal(parsedQuests.quests[2].icon, '', 'empty icon is accepted');
  assert.equal(parsedQuests.quests[2].description, '');
  assert.equal(parsedQuests.completed.length, 1);
  assert.equal(parsedQuests.completed[0].id, 'c1');
  assert.equal(parsedQuests.completed[0].title, 'Done');
  // Older plugins omit `completed`: normalize it to an empty list.
  assert.deepEqual(Array.from(DDProtocol.parse(JSON.stringify({ v: 1, type: 'quest_state', available: true, quests: [] })).completed), []);
  // An unavailable snapshot carries a reason and no quests, even if a quests array was sent.
  const parsedUnavailable = DDProtocol.parse(JSON.stringify({ v: 1, type: 'quest_state', available: false, reason: 'Quest journal unavailable', quests: [{ id: 'ignored' }] }));
  assert.equal(parsedUnavailable.kind, 'quest_state');
  assert.equal(parsedUnavailable.available, false);
  assert.equal(parsedUnavailable.reason, 'Quest journal unavailable');
  assert.equal(parsedUnavailable.quests.length, 0);
  assert.equal(parsedUnavailable.completed.length, 0);
  const parsedUnavailableNoReason = DDProtocol.parse(JSON.stringify({ v: 1, type: 'quest_state', available: false }));
  assert.equal(parsedUnavailableNoReason.kind, 'quest_state');
  assert.equal(parsedUnavailableNoReason.reason, '');
  assert.equal(parsedUnavailableNoReason.quests.length, 0);
  assert.equal(parsedUnavailableNoReason.completed.length, 0);
  // Invalid quest_state messages are protocol errors (strict parser).
  const questParse = overrides => DDProtocol.parse(JSON.stringify(Object.assign({ v: 1, type: 'quest_state', available: true, quests: [] }, overrides)));
  assert.equal(questParse({}).kind, 'quest_state', 'an available empty quest list is valid');
  assert.equal(questParse({}).quests.length, 0);
  assert.equal(questParse({ available: 'yes' }).kind, 'error');
  assert.equal(questParse({ available: 1 }).kind, 'error');
  assert.equal(DDProtocol.parse(JSON.stringify({ v: 1, type: 'quest_state' })).kind, 'error', 'missing available is rejected');
  assert.equal(questParse({ quests: undefined }).kind, 'error', 'missing quests for an available snapshot is rejected');
  assert.equal(questParse({ quests: {} }).kind, 'error');
  assert.equal(questParse({ quests: [null] }).kind, 'error');
  assert.equal(questParse({ quests: [{ id: '', title: 't', description: 'd' }] }).kind, 'error');
  assert.equal(questParse({ quests: [{ id: 1, title: 't', description: 'd' }] }).kind, 'error');
  assert.equal(questParse({ quests: [{ id: 'q', title: 't' }] }).kind, 'error');
  assert.equal(questParse({ quests: [{ id: 'q', title: 1, description: 'd' }] }).kind, 'error');
  assert.equal(questParse({ quests: [{ id: 'q', title: 't', description: null }] }).kind, 'error');
  assert.equal(questParse({ quests: [{ id: 'q', title: 't', description: 'd', icon: 'https://example.com/q.png' }] }).kind, 'error');
  assert.equal(questParse({ quests: [{ id: 'q', title: 't', description: 'd', icon: 'data:image/jpeg;base64,AAAA' }] }).kind, 'error');
  assert.equal(questParse({ quests: [{ id: 'q', title: 't', description: 'd', icon: 'data:image/png;base64,' }] }).kind, 'error');
  assert.equal(questParse({ quests: [{ id: 'q', title: 't', description: 'd', icon: 'data:image/png;base64,' + 'A'.repeat(900001) }] }).kind, 'error');
  assert.equal(questParse({ completed: {} }).kind, 'error');
  assert.equal(questParse({ completed: [null] }).kind, 'error');
  assert.equal(questParse({ completed: [{ id: '', title: 't', description: 'd' }] }).kind, 'error');
  assert.equal(questParse({ completed: [{ id: 'c', title: 1, description: 'd' }] }).kind, 'error');
  assert.equal(questParse({ completed: [{ id: 'c', title: 't', description: 'd', icon: 'https://example.com/c.png' }] }).kind, 'error');
  // Store: quests start unavailable, quest_state replaces the snapshot as a whole, it is carried
  // through status/bridgeStatus/hydrate, does not disturb other state and is not an asset group.
  const questStore = DDStore.create(s => { latest = s; });
  let questAssetsCalls = 0;
  questStore.onAssets(() => { questAssetsCalls++; });
  questStore.bridgeStatus('connected');
  assert.equal(latest.quests.available, false);
  assert.equal(latest.quests.reason, '');
  assert.equal(latest.quests.quests.length, 0);
  assert.equal(latest.quests.completed.length, 0);
  const basicQuick = { available: true, version: 1, activeIndex: 0, slots: [null, null, null, null, null, null] };
  questStore.message(JSON.stringify({ v: 1, type: 'dd_state', seq: 1, play: true, quickSlots: basicQuick }));
  questStore.message(JSON.stringify({ v: 1, type: 'map_assets', width: 4500, height: 4500, regions: [] }));
  questStore.message(JSON.stringify({ v: 1, type: 'map_asset', id: 'hallowMid', icon: questIconA }));
  questStore.message(JSON.stringify({ v: 1, type: 'journal_assets', frameWidth: 413, frameHeight: 336, tabs: [{ id: 'quests' }] }));
  questStore.message(JSON.stringify({ v: 1, type: 'journal_asset', id: 'quests', icon: questIconA }));
  questStore.message(JSON.stringify({ v: 1, type: 'card_asset', id: 'slot', icon: questIconA }));
  assert.equal(latest.status, 'ready');
  questAssetsCalls = 0;
  questStore.message(JSON.stringify(activeQuestMessage));
  assert.equal(latest.quests.available, true);
  assert.equal(latest.quests.reason, '');
  assert.equal(latest.quests.quests.length, 3);
  assert.equal(latest.quests.completed.length, 1, 'completed quests are stored alongside active quests');
  assert.equal(latest.quests.completed[0].id, 'c1');
  assert.equal(latest.quests.quests[0].title, '<#FF251A>First</color>');
  assert.equal(latest.quests.quests[1].icon, '');
  assert.equal(questAssetsCalls, 0, 'quest_state is not a cached static asset');
  assert.equal(latest.status, 'ready');
  assert.equal(latest.quickSlots.version, 1);
  assert.equal(latest.quickSlots.slots.length, 6);
  assert.equal(latest.map.width, 4500);
  assert.equal(latest.map.sprites.hallowMid, questIconA);
  assert.equal(latest.journal.sprites.quests, questIconA);
  assert.equal(latest.cards.sprites.slot, questIconA);
  const questSnapshot = questStore.assetsSnapshot();
  assert.ok(!('quests' in questSnapshot.groups), 'quests are not persisted as static assets');
  assert.ok(!Array.from(questStore.cacheHave()).includes('quests'));
  questStore.message(JSON.stringify({ v: 1, type: 'quest_state', available: true, quests: [{ id: 'only', title: 'Only', description: 'One' }], completed: [{ id: 'done', title: 'Done', description: 'All done' }] }));
  assert.equal(latest.quests.quests.length, 1, 'a new quest_state replaces the previous list');
  assert.equal(latest.quests.quests[0].id, 'only');
  assert.equal(latest.quests.completed.length, 1, 'a new quest_state replaces the completed list too');
  assert.equal(latest.quests.completed[0].id, 'done');
  questStore.message(JSON.stringify({ v: 1, type: 'dd_status', status: 'ready' }));
  assert.equal(latest.status, 'ready');
  assert.equal(latest.quests.quests[0].id, 'only');
  questStore.message(JSON.stringify({ v: 1, type: 'dd_status', status: 'unavailable', reason: 'Game data unavailable' }));
  assert.equal(latest.status, 'unavailable');
  assert.equal(latest.quests.available, true, 'status changes keep the quest snapshot');
  assert.equal(latest.quests.quests[0].id, 'only');
  questStore.bridgeStatus('waiting');
  assert.equal(latest.status, 'waiting');
  assert.equal(latest.quests.available, true, 'disconnecting keeps the quest snapshot');
  assert.equal(latest.quests.quests[0].id, 'only');
  questStore.bridgeStatus('connected');
  assert.equal(latest.status, 'loading');
  assert.equal(latest.quests.quests[0].id, 'only');
  questStore.message(JSON.stringify({ v: 1, type: 'dd_state', seq: 2, play: true, quickSlots: basicQuick }));
  assert.equal(latest.status, 'ready');
  assert.equal(latest.quests.quests.length, 1);
  questStore.hydrate({ cacheKey: 'k', groups: { map: { width: 4500, height: 4500, regions: [], sprites: { hallowMid: questIconA } } } });
  assert.equal(latest.quests.available, true, 'hydrating cached assets keeps the quest snapshot');
  assert.equal(latest.quests.quests[0].id, 'only');
  assert.ok(!('quests' in questStore.assetsSnapshot().groups), 'hydrated snapshot still has no quests group');
  questStore.message(JSON.stringify({ v: 1, type: 'quest_state', available: false, reason: 'Quest journal unavailable' }));
  assert.equal(latest.quests.available, false);
  assert.equal(latest.quests.reason, 'Quest journal unavailable');
  assert.equal(latest.quests.quests.length, 0);
  questStore.bridgeStatus('port_busy');
  assert.equal(latest.quests.available, false, 'bridge status keeps an unavailable quest snapshot');
  assert.equal(latest.quests.reason, 'Quest journal unavailable');
  questStore.message(JSON.stringify({ v: 1, type: 'quest_state', available: false }));
  assert.equal(latest.quests.reason, '', 'missing unavailable reason normalizes to empty');
  // parseMarkup / plainText: TMP subset only, unknown tags stripped, whitespace collapsed.
  const tokensOf = input => Array.from(DDQuestView.parseMarkup(input), token => token.br ? { br: true } : (token.color ? { text: token.text, color: token.color } : { text: token.text }));
  assert.deepEqual(tokensOf('hello'), [{ text: 'hello' }]);
  assert.deepEqual(tokensOf('a<#FF251A>b</color>c<#00ff00>d</color>e<color=#112233>f</color>g'), [
    { text: 'a' }, { text: 'b', color: 'FF251A' }, { text: 'c' }, { text: 'd', color: '00FF00' },
    { text: 'e' }, { text: 'f', color: '112233' }, { text: 'g' }
  ]);
  assert.deepEqual(tokensOf('a<br>b<br/>c<br />d<BR>e'), [
    { text: 'a' }, { br: true }, { text: 'b' }, { br: true }, { text: 'c' }, { br: true }, { text: 'd' }, { br: true }, { text: 'e' }
  ]);
  assert.deepEqual(tokensOf('x<br><br>y'), [{ text: 'x' }, { br: true }, { br: true }, { text: 'y' }]);
  assert.deepEqual(tokensOf('<b>bold</b><img src=x onerror=alert(1)>safe<foo>'), [{ text: 'boldsafe' }]);
  assert.deepEqual(tokensOf('a < b'), [{ text: 'a < b' }], 'a lone < without > stays text');
  assert.deepEqual(tokensOf('n<#ff251a>red</color><color=#00ff00>green</color><#FF251A>hot</color>'), [
    { text: 'n' }, { text: 'red', color: 'FF251A' }, { text: 'green', color: '00FF00' }, { text: 'hot', color: 'FF251A' }
  ]);
  assert.deepEqual(tokensOf('unchanged<#notacolor>text'), [{ text: 'unchangedtext' }]);
  assert.deepEqual(tokensOf(''), []);
  assert.deepEqual(tokensOf(null), []);
  assert.equal(DDQuestView.plainText('  Hello<br><br>  world\n\t<#FF251A>  red  </color>  '), 'Hello world red');
  assert.equal(DDQuestView.plainText('<b>Bold</b> <img src=x>text'), 'Bold text');
  assert.equal(DDQuestView.plainText('line<br>break'), 'line break');
  assert.equal(DDQuestView.plainText(''), '');
  assert.equal(DDQuestView.plainText(undefined), '');
  // Dedicated fake DOM for the quest tab.
  function makeQuestEl(tagName) {
    const el = {
      tagName: String(tagName).toUpperCase(),
      children: [],
      style: {},
      dataset: {},
      attributes: {},
      className: '',
      textContent: '',
      hidden: false,
      type: '',
      src: '',
      alt: '',
      setAttribute(name, value) { this.attributes[name] = String(value); },
      getAttribute(name) { return Object.prototype.hasOwnProperty.call(this.attributes, name) ? this.attributes[name] : null; },
      append(...nodes) { for (const node of nodes) this.children.push(node); },
      replaceChildren(...nodes) { this.children = nodes.slice(); },
      querySelectorAll() { return []; },
      querySelector() { return null; }
    };
    Object.defineProperty(el, 'innerHTML', {
      get() { return ''; },
      set() { throw new Error('quest view must not use innerHTML'); }
    });
    return el;
  }
  const questEls = {
    'quest-list-panel': makeQuestEl('div'),
    'quest-detail-panel': makeQuestEl('div'),
    'quest-detail-title': makeQuestEl('h2'),
    'quest-detail-desc': makeQuestEl('div'),
    'quest-list': makeQuestEl('div'),
    'quest-empty': makeQuestEl('p')
  };
  questEls['quest-empty'].hidden = true;
  questEls['quest-detail-panel'].hidden = true;
  const previousDocument = context.document;
  context.document = {
    getElementById: id => questEls[id] || null,
    createElement: tag => makeQuestEl(tag),
    querySelectorAll: () => [],
    querySelector: () => null
  };
  const questListPanel = questEls['quest-list-panel'];
  const questDetailPanel = questEls['quest-detail-panel'];
  const questDetailTitle = questEls['quest-detail-title'];
  const questDetailDesc = questEls['quest-detail-desc'];
  const questList = questEls['quest-list'];
  const questEmpty = questEls['quest-empty'];
  const questSprites = {
    panel: 'data:image/png;base64,UEFORUw=',
    'side-panel': 'data:image/png;base64,U0lERQ==',
    'title-bar': 'data:image/png;base64,VElUTEU=',
    highlight: 'data:image/png;base64,SElHSA==',
    row: 'data:image/png;base64,Uk9XWA==',
    quests: 'data:image/png;base64,UVVFU1RT'
  };
  const questJournal = { sprites: questSprites };
  // Unavailable: reason shown, list hidden/empty, detail hidden, decor sprites applied.
  DDQuestView.render({ available: false, reason: 'No journal data', quests: [] }, questJournal);
  assert.equal(questEmpty.hidden, false);
  assert.equal(questEmpty.textContent, 'No journal data');
  assert.equal(questList.hidden, true);
  assert.equal(questList.children.length, 0);
  assert.equal(questDetailPanel.hidden, true);
  assert.equal(questListPanel.style.backgroundImage, "url('" + questSprites.panel + "')");
  assert.equal(questDetailPanel.style.backgroundImage, "url('" + questSprites.panel + "')", 'right panel uses the paper texture, not the side-panel frame asset');
  assert.equal(questDetailTitle.style.backgroundImage, undefined, 'quest title sits on the common panel background');
  assert.equal(questDetailDesc.style.backgroundImage, undefined, 'quest description has no background frame asset');
  DDQuestView.render({ available: false, reason: '', quests: [] }, questJournal);
  assert.equal(questEmpty.hidden, false);
  assert.equal(questEmpty.textContent, 'Quest journal unavailable');
  assert.equal(questDetailPanel.hidden, true);
  assert.equal(questList.hidden, true);
  // Missing journal clears the decor backgrounds.
  DDQuestView.render(null, null);
  assert.equal(questListPanel.style.backgroundImage, '');
  assert.equal(questDetailPanel.style.backgroundImage, '');
  assert.equal(questDetailTitle.style.backgroundImage, undefined);
  assert.equal(questDetailDesc.style.backgroundImage, undefined);
  assert.equal(questEmpty.textContent, 'Quest journal unavailable');
  // Available but empty.
  DDQuestView.render({ available: true, reason: '', quests: [] }, questJournal);
  assert.equal(questEmpty.hidden, false);
  assert.equal(questEmpty.textContent, 'No active quests');
  assert.equal(questList.hidden, true);
  assert.equal(questList.children.length, 0);
  assert.equal(questDetailPanel.hidden, true);
  // Active list: order, first selected, icons/title, background rows, description tokens.
  const q1Icon = 'data:image/png;base64,UTE=';
  const q3Icon = 'data:image/png;base64,UTM=';
  const questsFixture = [
    { id: 'q1', title: 'The Belltower', description: 'Intro <#FF251A>danger</color><br><color=#12AB34>go</color><br/><unused>end', icon: q1Icon },
    { id: 'q2', title: 'Second <b>Quest</b>', description: 'Plain description', icon: '' },
    { id: 'q3', title: 'Third', description: '', icon: q3Icon }
  ];
  const activeQuestState = { available: true, reason: '', quests: questsFixture };
  DDQuestView.render(activeQuestState, questJournal);
  assert.equal(questList.hidden, false);
  assert.equal(questEmpty.hidden, true);
  assert.equal(questDetailPanel.hidden, false);
  assert.equal(questListPanel.style.backgroundImage, "url('" + questSprites.panel + "')");
  assert.equal(questList.children.length, 3);
  const rows = questList.children;
  assert.deepEqual(rows.map(row => row.dataset.questId), ['q1', 'q2', 'q3'], 'quest order follows the snapshot');
  assert.equal(rows[0].type, 'button');
  assert.equal(rows[0].className, 'quest-row on');
  assert.equal(rows[1].className, 'quest-row');
  assert.equal(rows[2].className, 'quest-row');
  assert.equal(rows[0].getAttribute('role'), 'option');
  assert.equal(rows[0].getAttribute('aria-selected'), 'true');
  assert.equal(rows[1].getAttribute('aria-selected'), 'false');
  assert.equal(rows[0].style.backgroundImage, undefined, 'selected row has no background frame');
  assert.equal(rows[1].style.backgroundImage, undefined, 'unselected row has no background frame');
  const rowIconBox = row => row.children.find(child => child.className === 'quest-row-icon-box');
  const rowIcon = row => rowIconBox(row).children.find(child => /quest-row-icon/.test(child.className));
  const rowLabel = row => row.children.find(child => child.className === 'quest-row-title');
  assert.ok(rowIconBox(rows[0]), 'icon sits in its own box (the active highlight is on this box)');
  assert.equal(rowIconBox(rows[0]).children.length, 1);
  assert.equal(rowIconBox(rows[1]).children.length, 1);
  assert.equal(rowIcon(rows[0]).src, q1Icon);
  assert.equal(rowIcon(rows[0]).className, 'quest-row-icon');
  assert.equal(rowIcon(rows[0]).alt, '');
  assert.equal(rowIcon(rows[1]).src, questSprites.quests, 'missing icon falls back to the sprites.quests tab icon');
  assert.equal(rowIcon(rows[1]).className, 'quest-row-icon fallback');
  assert.equal(rowIcon(rows[2]).src, q3Icon);
  assert.equal(rowLabel(rows[0]).textContent, 'The Belltower');
  assert.equal(rowLabel(rows[1]).textContent, 'Second Quest', 'row title markup is stripped to plain text');
  assert.equal(rowLabel(rows[2]).textContent, 'Third');
  assert.equal(questDetailTitle.textContent, 'The Belltower');
  assert.equal(questDetailDesc.children.length, 6);
  const desc = questDetailDesc.children;
  assert.equal(desc[0].tagName, 'SPAN');
  assert.equal(desc[0].textContent, 'Intro ');
  assert.equal(desc[1].tagName, 'SPAN');
  assert.equal(desc[1].className, 'quest-mark');
  assert.equal(desc[1].textContent, 'danger');
  assert.equal(desc[1].style.color, undefined);
  assert.equal(desc[2].tagName, 'BR');
  assert.equal(desc[3].tagName, 'SPAN');
  assert.equal(desc[3].textContent, 'go');
  assert.equal(desc[3].style.color, '#12AB34');
  assert.equal(desc[4].tagName, 'BR');
  assert.equal(desc[5].tagName, 'SPAN');
  assert.equal(desc[5].textContent, 'end');
  // Clicking the second row moves selection, highlight and detail content.
  rows[1].onclick();
  const clickedRows = questList.children;
  assert.equal(clickedRows.length, 3);
  assert.equal(clickedRows[0].className, 'quest-row');
  assert.equal(clickedRows[1].className, 'quest-row on');
  assert.equal(clickedRows[0].getAttribute('aria-selected'), 'false');
  assert.equal(clickedRows[1].getAttribute('aria-selected'), 'true');
  assert.equal(clickedRows[0].style.backgroundImage, undefined);
  assert.equal(clickedRows[1].style.backgroundImage, undefined);
  assert.equal(questDetailTitle.textContent, 'Second Quest');
  assert.equal(questDetailDesc.children.length, 1);
  assert.equal(questDetailDesc.children[0].tagName, 'SPAN');
  assert.equal(questDetailDesc.children[0].textContent, 'Plain description');
  assert.equal(questDetailDesc.children[0].style.color, undefined);
  // Unchanged state/sprites keeps the row nodes; detail is rerendered and selection is retained.
  const keptRows = questList.children.slice();
  const oldDescNode = questDetailDesc.children[0];
  DDQuestView.render(activeQuestState, questJournal);
  assert.equal(questList.children[0], keptRows[0], 'unchanged list keeps row nodes');
  assert.equal(questList.children[1], keptRows[1]);
  assert.equal(questList.children[2], keptRows[2]);
  assert.equal(questDetailTitle.textContent, 'Second Quest', 'selection is retained while the quest remains');
  assert.notEqual(questDetailDesc.children[0], oldDescNode, 'detail is rerendered even when the list is unchanged');
  // Selection follows the id across reordering, then falls back to the first quest when removed.
  DDQuestView.render({ available: true, reason: '', quests: [questsFixture[0], questsFixture[2], questsFixture[1]] }, questJournal);
  assert.deepEqual(questList.children.map(row => row.dataset.questId), ['q1', 'q3', 'q2']);
  assert.equal(questDetailTitle.textContent, 'Second Quest');
  assert.equal(questList.children.find(row => row.dataset.questId === 'q2').className, 'quest-row on');
  assert.equal(questList.children.find(row => row.dataset.questId === 'q1').className, 'quest-row');
  DDQuestView.render({ available: true, reason: '', quests: [questsFixture[2], questsFixture[0]] }, questJournal);
  assert.deepEqual(questList.children.map(row => row.dataset.questId), ['q3', 'q1']);
  assert.equal(questList.children[0].className, 'quest-row on');
  assert.equal(questDetailTitle.textContent, 'Third', 'removed selection falls back to the first quest');
  assert.equal(questDetailDesc.children.length, 1);
  assert.equal(questDetailDesc.children[0].textContent, '');
  // Completed sub-tab: shows the completed list and its own selection; switching back restores
  // the active list. Empty completed list has its own message.
  const completedQuestState = {
    available: true, reason: '', quests: questsFixture,
    completed: [
      { id: 'c1', title: 'Done One', description: 'Finished <#FF251A>work</color>', icon: q1Icon },
      { id: 'c2', title: 'Done Two', description: 'All done', icon: '' }
    ]
  };
  DDQuestView.setSubTab('completed-quests');
  DDQuestView.render(completedQuestState, questJournal);
  assert.deepEqual(questList.children.map(row => row.dataset.questId), ['c1', 'c2'], 'completed list is shown on the completed sub-tab');
  assert.equal(questList.children[0].className, 'quest-row on');
  assert.equal(questDetailTitle.textContent, 'Done One');
  assert.equal(questDetailDesc.children[1].className, 'quest-mark');
  DDQuestView.render({ available: true, reason: '', quests: questsFixture, completed: [] }, questJournal);
  assert.equal(questEmpty.hidden, false);
  assert.equal(questEmpty.textContent, 'No completed quests');
  assert.equal(questList.hidden, true);
  assert.equal(questDetailPanel.hidden, true);
  DDQuestView.setSubTab('active-quests');
  DDQuestView.render(activeQuestState, questJournal);
  assert.equal(questList.children.length, 3, 'active list returns after switching back');
  // Journal sprite changes update decor backgrounds, row backgrounds and the fallback icon.
  const updatedSprites = {
    panel: 'data:image/png;base64,UDI=',
    'side-panel': 'data:image/png;base64,U0ky',
    'title-bar': 'data:image/png;base64,VFQy',
    highlight: 'data:image/png;base64,SElHMg==',
    row: 'data:image/png;base64,Uk9XMg==',
    quests: 'data:image/png;base64,UVVFU1Qy'
  };
  DDQuestView.render({ available: true, reason: '', quests: [questsFixture[0], questsFixture[1]] }, { sprites: updatedSprites });
  assert.equal(questListPanel.style.backgroundImage, "url('" + updatedSprites.panel + "')");
  assert.equal(questDetailPanel.style.backgroundImage, "url('" + updatedSprites.panel + "')");
  assert.equal(questDetailTitle.style.backgroundImage, undefined, 'quest title has no title-bar asset');
  assert.equal(questDetailDesc.style.backgroundImage, undefined, 'quest description keeps no frame asset across sprite updates');
  assert.equal(questList.children[0].style.backgroundImage, undefined);
  assert.equal(questList.children[1].style.backgroundImage, undefined);
  assert.equal(rowIcon(questList.children[1]).src, updatedSprites.quests);
  // Untrusted game markup is never parsed as HTML: unknown tags are stripped, elements are built
  // with textContent/createElement only, and innerHTML (which throws above) is never touched.
  const evilQuest = { id: 'evil', title: '<img src=x onerror=evil()>Safe Title', description: '<script>evil()</script>Text<img src=x onerror=evil()><b>Bold</b>', icon: '' };
  DDQuestView.render({ available: true, reason: '', quests: [evilQuest] }, { sprites: {} });
  assert.equal(questListPanel.style.backgroundImage, '', 'missing decor sprite clears the background');
  assert.equal(questList.children.length, 1);
  const evilRow = questList.children[0];
  assert.equal(evilRow.children.length, 2, 'icon box + title when both quest icon and sprites.quests are absent');
  assert.equal(evilRow.children[0].className, 'quest-row-icon-box');
  assert.equal(evilRow.children[0].children.length, 0, 'no icon element when both quest icon and fallback are absent');
  assert.equal(evilRow.children[1].tagName, 'SPAN');
  assert.equal(evilRow.children[1].className, 'quest-row-title');
  assert.equal(evilRow.children[1].textContent, 'Safe Title');
  assert.equal(evilRow.children[1].children.length, 0);
  assert.equal(questDetailTitle.textContent, 'Safe Title');
  assert.equal(questDetailTitle.children.length, 0);
  assert.equal(questDetailDesc.children.length, 1);
  assert.equal(questDetailDesc.children[0].tagName, 'SPAN');
  assert.equal(questDetailDesc.children[0].textContent, 'evil()TextBold');
  assert.ok(questDetailDesc.children.every(child => child.tagName === 'SPAN' || child.tagName === 'BR'), 'description contains only spans and line breaks');
  // Styling: the active quest is marked by the icon box's red background (no row border/asset frame).
  const questCss = fs.readFileSync(path.join(page, 'style.css'), 'utf8');
  assert.match(questCss, /--quest-select:\s*#48151a/);
  assert.match(questCss, /\.quest-row\.on \.quest-row-icon-box\s*\{\s*background-color:\s*var\(--quest-select\)/);
  assert.ok(!/\.quest-row\.on\s*\{[^}]*border/.test(questCss), 'active quest must not be highlighted by a border');
  assert.ok(!/\.quest-detail-panel\s*\{[^}]*border/.test(questCss), 'right panel must not add a css border');
  assert.ok(!/\.quest-detail-desc\s*\{[^}]*background/.test(questCss), 'quest description must have no background of its own')
  // Regression: selecting a quest updates only the row highlight/aria and the detail panel; the
  // rows are not rebuilt and the list's manual scroll position is preserved (active and completed).
  // A data refresh on the same sub-tab keeps the scroll too, while switching sub-tabs starts at top.
  let questScrollTop = 0;
  const questScrollWrites = [];
  Object.defineProperty(questList, 'scrollTop', {
    configurable: true,
    get() { return questScrollTop; },
    set(value) { questScrollWrites.push(value); questScrollTop = value; }
  });
  const manyActive = [];
  const manyCompleted = [];
  for (let i = 0; i < 30; i++) {
    manyActive.push({ id: 'a' + i, title: 'Active ' + i, description: 'Active desc ' + i, icon: '' });
    manyCompleted.push({ id: 'c' + i, title: 'Completed ' + i, description: 'Completed desc ' + i, icon: '' });
  }
  const manyQuestsState = { available: true, reason: '', quests: manyActive, completed: manyCompleted };
  DDQuestView.setSubTab('active-quests');
  DDQuestView.render(manyQuestsState, questJournal);
  const manyActiveRows = questList.children.slice();
  assert.equal(manyActiveRows.length, 30);
  questScrollTop = 240;
  questScrollWrites.length = 0;
  manyActiveRows[10].onclick();
  assert.equal(questList.children.length, 30);
  assert.ok(questList.children.every((row, index) => row === manyActiveRows[index]), 'active list selection must not rebuild rows');
  assert.equal(questScrollTop, 240, 'active list selection preserves scroll position');
  assert.deepEqual(questScrollWrites, [], 'active list selection does not touch scrollTop');
  assert.equal(questList.children[10].className, 'quest-row on');
  assert.equal(questList.children[10].getAttribute('aria-selected'), 'true');
  assert.equal(questList.children[0].className, 'quest-row');
  assert.equal(questList.children[0].getAttribute('aria-selected'), 'false');
  assert.equal(questDetailTitle.textContent, 'Active 10');
  assert.equal(questDetailDesc.children[0].textContent, 'Active desc 10');
  // Row pointer-down default (focus) is suppressed so tapping a row cannot scroll it into view.
  let questMouseDefaultPrevented = false;
  questList.children[10].onmousedown({ preventDefault() { questMouseDefaultPrevented = true; } });
  assert.equal(questMouseDefaultPrevented, true, 'row mousedown prevents browser focus scrolling');
  // Same sub-tab data refresh rebuilds rows but restores the manual scroll position.
  const refreshedActive = manyActive.map(quest => Object.assign({}, quest));
  refreshedActive[0].description = 'Updated desc';
  DDQuestView.render({ available: true, reason: '', quests: refreshedActive, completed: manyCompleted }, questJournal);
  assert.equal(questList.children.length, 30);
  assert.notEqual(questList.children[0], manyActiveRows[0], 'changed quest data rebuilds the rows');
  assert.equal(questScrollTop, 240, 'same-list data refresh preserves scroll position');
  // Completed list: selection likewise updates in place and preserves its own scroll position.
  DDQuestView.setSubTab('completed-quests');
  assert.equal(questScrollTop, 0, 'switching sub-tabs starts the new list at the top');
  const manyCompletedRows = questList.children.slice();
  assert.equal(manyCompletedRows.length, 30);
  questScrollTop = 180;
  questScrollWrites.length = 0;
  manyCompletedRows[5].onclick();
  assert.equal(questList.children.length, 30);
  assert.ok(questList.children.every((row, index) => row === manyCompletedRows[index]), 'completed list selection must not rebuild rows');
  assert.equal(questScrollTop, 180, 'completed list selection preserves scroll position');
  assert.deepEqual(questScrollWrites, [], 'completed list selection does not touch scrollTop');
  assert.equal(questList.children[5].className, 'quest-row on');
  assert.equal(questList.children[5].getAttribute('aria-selected'), 'true');
  assert.equal(questList.children[0].className, 'quest-row');
  assert.equal(questList.children[0].getAttribute('aria-selected'), 'false');
  assert.equal(questDetailTitle.textContent, 'Completed 5');
  assert.equal(questDetailDesc.children[0].textContent, 'Completed desc 5');
  context.document = previousDocument;
}
// --- typography tokens: every text style comes from the :root typography variables and the text
// colour matches the in-game journal (pure white on the dark paper).
const pageCss = fs.readFileSync(path.join(page, 'style.css'), 'utf8');
const typographyTokens = [
  '--ui-font', '--font-weight-normal',
  '--font-size-sm', '--font-size-md', '--font-size-lg',
  '--line-height-sm', '--line-height-md', '--line-height-lg',
  '--letter-spacing-sm', '--letter-spacing-md', '--letter-spacing-lg',
  '--text-transform-sm', '--text-transform-md', '--text-transform-lg',
  '--text', '--text-dim', '--quest-mark'
];
const rootBlock = /:root\s*\{([\s\S]*?)\}/.exec(pageCss);
assert.ok(rootBlock, ':root token block exists');
for (const name of typographyTokens) {
  assert.ok(new RegExp(name.replace(/-/g, '\\-') + ':\\s*[^;]+;').test(rootBlock[1]), name + ' is defined in :root');
}
assert.match(rootBlock[1], /--text:\s*#ffffff/, 'journal text token is pure white like the in-game journal');
assert.match(rootBlock[1], /--text-dim:\s*rgba\(255,\s*255,\s*255,/, 'secondary text token is neutral, not warm tinted');
assert.ok(!/--(?:font-size|line-height|letter-spacing|text-transform)-(?:caption|amount|status|map-label|row|title|body|empty)\b/.test(pageCss), 'typography tokens are named by scale step, not by component role');
const componentCss = pageCss.replace(/:root\s*\{[\s\S]*?\}/, '').replace(/html\.game-font\s*\{[\s\S]*?\}/, '');
for (const prop of ['font-size', 'line-height', 'font-family', 'font-weight', 'letter-spacing']) {
  const re = new RegExp('(?:^|[;{\\s])' + prop + ':\\s*([^;}]+)', 'g');
  let match;
  while ((match = re.exec(componentCss))) {
    assert.match(match[1].trim(), /^var\(--/, prop + ' must use a typography token: ' + match[0]);
  }
}
const colorRe = /(?:^|[;{\s])color:\s*([^;}]+)/g;
let colorMatch;
while ((colorMatch = colorRe.exec(componentCss))) {
  assert.match(colorMatch[1].trim(), /^var\(--/, 'text color must use a token: ' + colorMatch[0]);
}
const mapJs = fs.readFileSync(path.join(page, 'map-view.js'), 'utf8');
assert.match(mapJs, /token\("--font-size-sm"/, 'map label font size comes from the size-scale token');
assert.match(mapJs, /token\("--font-weight-normal"/, 'map label weight comes from the typography token');
assert.match(mapJs, /token\("--map-popup-text"/, 'map label colour comes from the map text token');
console.log('Page protocol, store, bridge, sample, map, landmark, journal, inventory cards, spell cards, quests, command_result rollback, DOM rendering, map background, player marker, design and typography token tests passed');
