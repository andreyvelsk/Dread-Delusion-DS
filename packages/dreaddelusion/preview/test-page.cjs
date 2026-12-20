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
for (const name of ['protocol.js', 'state-store.js', 'resource-view.js', 'map-view.js', 'bridge-client.js']) vm.runInContext(fs.readFileSync(path.join(page, name), 'utf8'), context, { filename: name });
const { DDProtocol, DDStore, DDView, DDMapView, DDBridge } = context.window;
let latest;
const store = DDStore.create(s => { latest = s; });
let onMessage, onStatus;
context.window.droiddeck = { onMessage: fn => { onMessage = fn; }, onStatus: fn => { onStatus = fn; } };
DDBridge.connect(store);
onStatus('waiting'); assert.equal(latest.status, 'waiting');
onStatus('connected'); assert.equal(latest.status, 'loading');
const lines = fs.readFileSync(path.join(__dirname, 'sample.txt'), 'utf8').trimEnd().split('\n');
const expectations = ['loading', 'ready', 'ready', 'ready', 'unavailable', 'unavailable', 'ready', 'ready', 'ready', 'ready', 'ready', 'protocol_error', 'protocol_error'];
lines.forEach((line, i) => { onMessage(line); assert.equal(latest.status, expectations[i], 'sample line ' + (i + 1)); if (i === 3) assert.equal(latest.resources.health.current, 0); if (i === 4) assert.equal(latest.resources.magic, null); });
assert.equal(DDProtocol.parse('{').kind, 'error');
assert.equal(DDProtocol.parse('{"v":3,"type":"dd_state"}').kind, 'error');
assert.equal(DDProtocol.parse('{"v":1,"type":"unknown"}').kind, 'ignore');
const snapshot = (seq, resource) => JSON.stringify({v:1,type:'dd_state',seq,play:true,resources:{health:resource,magic:resource,stamina:resource}});
assert.equal(DDProtocol.parse(snapshot(9, {current: 1, max: 0})).kind, 'error');
onMessage(snapshot(10, {current: 1.4, max: 5})); assert.equal(latest.status, 'ready');
onMessage(snapshot(9, {current: 3, max: 5})); assert.equal(latest.resources.health.current, 1.4);
onMessage('{"v":1,"type":"dd_state","seq":11,"play":false}'); assert.equal(latest.status, 'loading'); assert.equal(latest.resources, null);
onMessage('{"v":1,"type":"dd_status","status":"ready"}'); assert.equal(latest.status, 'loading');
onStatus('waiting'); onStatus('connected'); onMessage(snapshot(0, {current: 3, max: 5})); assert.equal(latest.status, 'ready');
onStatus('port_busy'); assert.equal(latest.status, 'waiting'); assert.equal(latest.resources, null);
const status = {dataset:{}};
const rows = {};
for (const n of ['health','magic','stamina']) { const value = {}, fill = {style:{}}; rows[n] = {value, fill, querySelector: s => s === '.value' ? value : fill}; }
const slots = {children: [], replaceChildren() { this.children = []; }, append(item) { this.children.push(item); }};
context.document = {getElementById: id => id === 'status' ? status : slots, createElement: () => ({children: [], append(...items) { this.children.push(...items); }}), querySelector: s => rows[s.match(/"(.*?)"/)[1]]};
assert.equal(latest.map.regions.length, 2); assert.equal(latest.map.sprites.hallowMid, 'data:image/png;base64,iVBORw0KGgo='); assert.deepEqual(Array.from(latest.map.open), ['hallowMid', 'hallowEast']); assert.equal(latest.map.player.south, 0.5618456);
DDView.render({status:'unavailable',reason:'<img>',resources:{health:{current:1234567.8,max:100},magic:null,stamina:{current:0,max:10}}});
assert.equal(status.textContent, 'Ресурсы недоступны: <img>');
assert.equal(rows.health.value.textContent, '1,234,568/100'); assert.equal(rows.health.fill.style.width, '100%');
assert.equal(rows.magic.value.textContent, '—/—'); assert.equal(rows.stamina.value.textContent, '0/10');
assert.equal(slots.children.length, 6); assert.equal(slots.children[5].children[1].textContent, 'Недоступно');
const items = [null, {instanceId:'one', itemId:'potion', name:'Зелье', rarity:'Poor', amount:4}, null, null, null, {instanceId:'six', itemId:'knife', name:'Нож', rarity:'Poor', amount:7}];
const stateLine = JSON.stringify({v:1,type:'dd_state',seq:1,play:true,resources:{health:{current:1,max:2},magic:{current:1,max:2},stamina:{current:1,max:2}},quickSlots:{available:true,version:1,activeIndex:5,slots:items}});
onStatus('connected'); onMessage(stateLine); assert.equal(latest.quickSlots.slots[5].name, 'Нож');
DDView.render(latest); assert.equal(slots.children[0].children[1].textContent, 'Пусто'); assert.equal(slots.children[5].children[1].textContent, 'Нож × 7'); assert.match(slots.children[5].className, /active/);
let used;
const use = (index, item, version) => { used = {index, item, version}; };
const renderStore = DDStore.create(s => DDView.render(s, use));
renderStore.bridgeStatus('connected'); renderStore.message(stateLine);
const slotNodes = slots.children.slice();
const updatedResources = JSON.parse(stateLine); updatedResources.seq = 2; updatedResources.resources.health.current = 2;
renderStore.message(JSON.stringify(updatedResources));
assert.equal(slots.children[0], slotNodes[0]); assert.equal(slots.children[5], slotNodes[5]);
assert.equal(rows.health.value.textContent, '2/2');
slots.children[5].onclick(); assert.equal(used.version, 1); assert.equal(used.item.instanceId, 'six');
updatedResources.seq++; updatedResources.quickSlots.version = 2;
renderStore.message(JSON.stringify(updatedResources));
assert.notEqual(slots.children[5], slotNodes[5]); slots.children[5].onclick(); assert.equal(used.version, 2);
updatedResources.seq++; updatedResources.quickSlots.slots[5].name = 'Новый нож'; updatedResources.quickSlots.slots[5].amount = 3;
renderStore.message(JSON.stringify(updatedResources));
assert.equal(slots.children[5].children[1].textContent, 'Новый нож × 3');
slots.children[5].onclick(); assert.equal(used.item.name, 'Новый нож');
updatedResources.seq++; updatedResources.quickSlots = {available:false, version:3};
renderStore.message(JSON.stringify(updatedResources)); assert.equal(slots.children[5].disabled, true);
renderStore.bridgeStatus('waiting'); assert.equal(slots.children[5].children[1].textContent, 'Недоступно');
const malformed = JSON.parse(stateLine); malformed.quickSlots.slots.pop(); assert.equal(DDProtocol.parse(JSON.stringify(malformed)).kind, 'error');
onStatus('waiting'); assert.equal(latest.quickSlots, null); onMessage(stateLine); assert.equal(latest.quickSlots, null);
const icon = 'data:image/png;base64,iVBORw0KGgo=';
const withIcon = JSON.parse(stateLine); withIcon.quickSlots.slots[1].icon = icon;
const parsedIcon = DDProtocol.parse(JSON.stringify(withIcon));
assert.equal(parsedIcon.quickSlots.slots[1].icon, icon);
DDView.render({status:'ready', resources:parsedIcon.resources, quickSlots:parsedIcon.quickSlots});
assert.equal(slots.children[1].children.find(child => child.className === 'slot-icon').src, icon);
withIcon.quickSlots.slots[1].icon = 'https://example.com/tracker';
assert.equal(DDProtocol.parse(JSON.stringify(withIcon)).quickSlots.slots[1].icon, null);
// --- map: protocol validation, order-independent store, canvas rendering ---
const mapAssets = {v:1,type:'map_assets',width:4500,height:4500,regions:[{id:'hallowMid',x:1000,y:2000,w:975,h:975,rotation:0,scaleX:1,scaleY:1}]};
assert.equal(DDProtocol.parse(JSON.stringify(mapAssets)).kind, 'map_assets');
const mapAsset = {v:1,type:'map_asset',id:'hallowMid',icon:'data:image/png;base64,iVBORw0KGgo='};
assert.equal(DDProtocol.parse(JSON.stringify(mapAsset)).kind, 'map_asset');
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
  for (const m of ['setTransform','clearRect','save','restore','translate','rotate','scale','beginPath','arc','fill','stroke','drawImage']) ctx[m] = (...args) => drawCalls.push([m, ...args]);
  return ctx;
}
let mapCtx = null;
const mapStatus = {textContent: ''};
const mapCanvas = {width: 0, height: 0, parentElement: {clientWidth: 400, clientHeight: 300}, addEventListener() {}, getBoundingClientRect: () => ({left: 0, top: 0}), getContext: () => (mapCtx = mapCtx || makeCtx())};
context.document.getElementById = id => id === 'map-canvas' ? mapCanvas : id === 'map-status' ? mapStatus : id === 'status' ? status : slots;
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
// The view fits the open regions, not the whole 4500x4500 container: the content centre maps to
// the canvas centre (canvas is 400x300, dpr = 1).
const transforms = drawCalls.filter(c => c[0] === 'setTransform');
const container = transforms[transforms.length - 1];
const scale = container[1];
assert.ok(Math.abs(container[5] + (1000 + 975 / 2) * scale - 200) < 1e-6, 'content centre maps to canvas centre x');
assert.ok(Math.abs(container[6] + (2000 + 975 / 2) * scale - 150) < 1e-6, 'content centre maps to canvas centre y');
console.log('Page protocol, store, bridge, sample, map and DOM rendering tests passed');
