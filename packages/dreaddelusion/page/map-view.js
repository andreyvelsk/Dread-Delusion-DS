(function (root) {
  "use strict";
  // Canvas view of the in-game map. The game sends a 4500x4500 container with one rectangle per
  // region (top-left origin, y down) and a PNG per region. Only the regions listed in `open` are
  // drawn; each sprite is fitted into its slot preserving aspect (Image.preserveAspect = true).
  // The player marker uses playerX = (1 - west) * width, playerY = south * height.
  const MIN_ZOOM = 1;
  const MAX_ZOOM = 8;
  const PADDING = 8;
  // Pointer movement (CSS px) below which a press+release counts as a tap rather than a pan.
  const TAP_SLOP = 8;
  // Zoom factor applied when a landmark is tapped.
  const LANDMARK_ZOOM = 1.5;
  // A tapped landmark grows to this scale (animated) instead of being outlined, and shows its name.
  const LANDMARK_ACTIVE_SCALE = 1.4;
  const LANDMARK_ANIM_MS = 180;
  const images = {};
  let map = null;
  let canvas = null;
  let ctx = null;
  let box = null;
  let cw = 0, ch = 0, dpr = 1;
  let fitScale = 1;
  let zoom = 1;
  let panX = 0, panY = 0;
  let drag = null;
  let pinch = null;
  let tap = null;
  let activeLandmark = null;
  let activeScale = 1;
  let activeAnim = null;
  const pointers = new Map();
  let bound = false;

  // Canvas cannot read CSS custom properties directly, so the design tokens are read once from the
  // document root (style.css :root) and cached; the canvas then matches the design system. The
  // fallbacks mirror the token defaults so the map still renders if the stylesheet is unavailable.
  const tokenCache = {};
  function token(name, fallback) {
    const cached = tokenCache[name];
    if (cached !== undefined) return cached;
    let value = "";
    if (typeof getComputedStyle === "function" && document && document.documentElement) {
      value = getComputedStyle(document.documentElement).getPropertyValue(name).trim();
    }
    if (!value) return fallback;
    tokenCache[name] = value;
    return value;
  }

  function clamp(value, lo, hi) { return value < lo ? lo : value > hi ? hi : value; }

  // The rectangle the view fits and centres on: the union of the open regions' slots, or the
  // whole container when nothing is open yet. Fitting the open regions (instead of the full
  // 4500x4500 container) is what makes the map readable on first open.
  function viewRect() {
    if (!map) return null;
    const open = map.open || [];
    const openLandmarks = map.openLandmarks || [];
    let minX = Infinity, minY = Infinity, maxX = -Infinity, maxY = -Infinity;
    for (const region of map.regions) {
      if (open.indexOf(region.id) < 0) continue;
      minX = Math.min(minX, region.x);
      minY = Math.min(minY, region.y);
      maxX = Math.max(maxX, region.x + region.w);
      maxY = Math.max(maxY, region.y + region.h);
    }
    // Open landmarks extend the fitted rectangle too, so a landmark in an unrevealed area is not
    // pushed off-screen when it is the only thing open.
    for (const landmark of map.landmarks || []) {
      if (openLandmarks.indexOf(landmark.id) < 0) continue;
      minX = Math.min(minX, landmark.x);
      minY = Math.min(minY, landmark.y);
      maxX = Math.max(maxX, landmark.x + landmark.w);
      maxY = Math.max(maxY, landmark.y + landmark.h);
    }
    if (!isFinite(minX)) return { x: 0, y: 0, w: map.width, h: map.height };
    return { x: minX, y: minY, w: maxX - minX, h: maxY - minY };
  }

  function getImage(id, src) {
    let entry = images[id];
    if (entry && entry.src === src) return entry;
    if (typeof root.Image !== "function") return null;
    const img = new root.Image();
    entry = { img: img, src: src, ready: false };
    // Register before assigning src: a cached image can fire onload synchronously.
    images[id] = entry;
    img.onload = function () { entry.ready = true; draw(); };
    img.onerror = function () { entry.ready = false; };
    img.src = src;
    return entry;
  }

  function resize() {
    if (!canvas || !box) return;
    dpr = root.devicePixelRatio || 1;
    cw = box.clientWidth || 0;
    ch = box.clientHeight || 0;
    if (cw <= 0 || ch <= 0) return;
    const w = Math.round(cw * dpr), h = Math.round(ch * dpr);
    if (canvas.width !== w) canvas.width = w;
    if (canvas.height !== h) canvas.height = h;
    const view = viewRect();
    if (view && view.w > 0 && view.h > 0) {
      const fit = Math.min((cw - PADDING * 2) / view.w, (ch - PADDING * 2) / view.h);
      fitScale = fit > 0 ? fit : 1;
    }
  }

  function clampPan() {
    const view = viewRect();
    if (!view) return;
    const s = fitScale * zoom;
    const maxX = Math.max(0, (view.w * s - cw) / 2);
    const maxY = Math.max(0, (view.h * s - ch) / 2);
    panX = clamp(panX, -maxX, maxX);
    panY = clamp(panY, -maxY, maxY);
  }

  // Animates the active landmark's scale towards `target` (a short ease-out "pop" on select and a
  // matching shrink on deselect), redrawing on every frame and calling `onDone` when it settles.
  // Falls back to an instant change when requestAnimationFrame is unavailable.
  function animateActive(target, onDone) {
    const raf = root.requestAnimationFrame;
    const finish = function () { activeAnim = null; activeScale = target; if (onDone) onDone(); draw(); };
    if (typeof raf !== "function") { activeScale = target; if (onDone) onDone(); draw(); return; }
    if (activeAnim != null && root.cancelAnimationFrame) root.cancelAnimationFrame(activeAnim);
    activeAnim = null;
    const from = activeScale;
    if (from === target) { if (onDone) onDone(); draw(); return; }
    const now = function () { return (root.performance && root.performance.now) ? root.performance.now() : Date.now(); };
    const start = now();
    const step = function () {
      const t = (now() - start) / LANDMARK_ANIM_MS;
      if (t >= 1) { finish(); return; }
      const e = 1 - (1 - t) * (1 - t);
      activeScale = from + (target - from) * e;
      draw();
      activeAnim = raf(step);
    };
    activeAnim = raf(step);
  }

  function draw() {
    if (!ctx || !map || cw <= 0 || ch <= 0) return;
    const view = viewRect();
    if (!view) return;
    const s = fitScale * zoom;
    const originX = cw / 2 - (view.x + view.w / 2) * s + panX;
    const originY = ch / 2 - (view.y + view.h / 2) * s + panY;
    ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
    ctx.clearRect(0, 0, cw, ch);
    // Everything below is drawn in container coordinates (4500x4500).
    ctx.setTransform(dpr * s, 0, 0, dpr * s, dpr * originX, dpr * originY);
    const open = map.open || [];
    for (const region of map.regions) {
      if (open.indexOf(region.id) < 0) continue;
      const src = map.sprites[region.id];
      if (!src) continue;
      const entry = getImage(region.id, src);
      if (!entry || !entry.ready) continue;
      const img = entry.img;
      // region.x/y/w/h is the sprite's on-screen rectangle (computed by the plugin): the game maps
      // the whole region texture onto its slot, so the sprite sits at its position within the
      // texture. Draw it to fill that rectangle exactly — fitting it into the slot (by aspect, or
      // centred) scaled regions differently and misplaced off-centre textureRects, so roads and the
      // river did not meet at region borders.
      const dw = region.w, dh = region.h;
      const dx = region.x, dy = region.y;
      ctx.save();
      if (region.rotation || region.scaleX !== 1 || region.scaleY !== 1) {
        const cx = region.x + region.w / 2, cy = region.y + region.h / 2;
        ctx.translate(cx, cy);
        if (region.rotation) ctx.rotate(region.rotation * Math.PI / 180);
        ctx.scale(region.scaleX || 1, region.scaleY || 1);
        ctx.translate(-cx, -cy);
      }
      ctx.drawImage(img, dx, dy, dw, dh);
      ctx.restore();
    }
    // Landmarks are drawn from the layout regardless of whether the region under them is open: a
    // landmark can sit in an area whose tile has not been revealed yet. Only the landmarks the game
    // currently shows (map.openLandmarks) are drawn — the layout carries every landmark, including
    // the undiscovered ones, which must stay hidden. The sprite is optional, so a landmark whose
    // icon has not arrived yet is skipped until the map_landmark message lands.
    const openLandmarks = map.openLandmarks || [];
    for (const landmark of map.landmarks || []) {
      if (openLandmarks.indexOf(landmark.id) < 0) continue;
      const src = (map.landmarkSprites || {})[landmark.id];
      if (!src) continue;
      const entry = getImage("landmark:" + landmark.id, src);
      if (!entry || !entry.ready) continue;
      const img = entry.img;
      // The active landmark is drawn a little larger (animated) instead of being outlined.
      const k = landmark.id === activeLandmark ? activeScale : 1;
      const dw = landmark.w * k, dh = landmark.h * k;
      const dx = landmark.x + (landmark.w - dw) / 2, dy = landmark.y + (landmark.h - dh) / 2;
      ctx.save();
      if (landmark.rotation || landmark.scaleX !== 1 || landmark.scaleY !== 1) {
        const cx = landmark.x + landmark.w / 2, cy = landmark.y + landmark.h / 2;
        ctx.translate(cx, cy);
        if (landmark.rotation) ctx.rotate(landmark.rotation * Math.PI / 180);
        ctx.scale(landmark.scaleX || 1, landmark.scaleY || 1);
        ctx.translate(-cx, -cy);
      }
      ctx.drawImage(img, dx, dy, dw, dh);
      ctx.restore();
    }
    const player = map.player;
    // south/west are 0 until the map is opened once per session, so (0,0) means "unknown".
    if (player && !(player.south === 0 && player.west === 0)) {
      const px = (1 - player.west) * map.width;
      const py = player.south * map.height;
      const r = 9 / s;
      ctx.beginPath();
      ctx.arc(px, py, r, 0, Math.PI * 2);
      ctx.fillStyle = token("--gold-hi", "#e6c063");
      ctx.fill();
      ctx.lineWidth = 2 / s;
      ctx.strokeStyle = token("--panel", "#1a1410");
      ctx.stroke();
    }
    // Active landmark: the sprite itself grows (see the loop above); here only the name label is
    // drawn, in screen pixels (transform reset to dpr) so it stays readable at any zoom.
    if (activeLandmark) {
      let active = null;
      for (const landmark of map.landmarks || []) {
        if (landmark.id === activeLandmark && openLandmarks.indexOf(landmark.id) >= 0) { active = landmark; break; }
      }
      if (active) {
        const name = active.name || "";
        if (name) {
          const cx = active.x + active.w / 2, cy = active.y + active.h / 2;
          const sx = originX + cx * s;
          const sy = originY + cy * s;
          const r = Math.max(active.w, active.h) * s * activeScale / 2 + 6;
          ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
          ctx.font = "14px " + ((root.DDFont && root.DDFont.family()) || "sans-serif");
          ctx.textBaseline = "middle";
          const padX = 6, th = 22;
          const tw = ctx.measureText(name).width + padX * 2;
          let lx = sx + r + 6, ly = sy - th / 2;
          if (lx + tw > cw) lx = sx - r - 6 - tw;
          lx = clamp(lx, 0, Math.max(0, cw - tw));
          ly = clamp(ly, 0, Math.max(0, ch - th));
          ctx.fillStyle = token("--map-popup-bg", "#000000");
          ctx.fillRect(lx, ly, tw, th);
          ctx.fillStyle = token("--map-popup-text", "#ffffff");
          ctx.fillText(name, lx + padX, ly + th / 2);
        }
      }
    }
  }

  function zoomAt(px, py, factor) {
    const view = viewRect();
    if (!view) return;
    const next = clamp(zoom * factor, MIN_ZOOM, MAX_ZOOM);
    if (next === zoom) return;
    const s = fitScale * zoom;
    const originX = cw / 2 - (view.x + view.w / 2) * s + panX;
    const originY = ch / 2 - (view.y + view.h / 2) * s + panY;
    const cx = (px - originX) / s;
    const cy = (py - originY) / s;
    zoom = next;
    const s2 = fitScale * zoom;
    panX = px - cw / 2 + (view.x + view.w / 2) * s2 - cx * s2;
    panY = py - ch / 2 + (view.y + view.h / 2) * s2 - cy * s2;
    clampPan();
    draw();
  }

  function localPoint(e) {
    const rect = canvas.getBoundingClientRect ? canvas.getBoundingClientRect() : { left: 0, top: 0 };
    return { x: e.clientX - rect.left, y: e.clientY - rect.top };
  }

  function onWheel(e) {
    e.preventDefault();
    const p = localPoint(e);
    zoomAt(p.x, p.y, Math.exp(-e.deltaY * 0.0015));
  }

  function pinchInfo() {
    const pts = Array.from(pointers.values());
    if (pts.length < 2) return null;
    const dx = pts[0].x - pts[1].x, dy = pts[0].y - pts[1].y;
    return { dist: Math.hypot(dx, dy), cx: (pts[0].x + pts[1].x) / 2, cy: (pts[0].y + pts[1].y) / 2 };
  }

  function onPointerDown(e) {
    if (canvas.setPointerCapture) canvas.setPointerCapture(e.pointerId);
    pointers.set(e.pointerId, { x: e.clientX, y: e.clientY });
    if (pointers.size === 1) {
      drag = { x: e.clientX, y: e.clientY };
      // Remember the press so a release without movement can be told apart from a pan.
      tap = { x: e.clientX, y: e.clientY, moved: false };
    } else { drag = null; pinch = pinchInfo(); tap = null; }
  }

  function onPointerMove(e) {
    if (!pointers.has(e.pointerId)) return;
    pointers.set(e.pointerId, { x: e.clientX, y: e.clientY });
    if (pointers.size === 1 && drag) {
      if (tap && Math.hypot(e.clientX - tap.x, e.clientY - tap.y) > TAP_SLOP) tap.moved = true;
      panX += e.clientX - drag.x;
      panY += e.clientY - drag.y;
      drag = { x: e.clientX, y: e.clientY };
      clampPan();
      draw();
    } else if (pointers.size >= 2 && pinch) {
      const info = pinchInfo();
      if (info && pinch.dist > 0) {
        const rect = canvas.getBoundingClientRect ? canvas.getBoundingClientRect() : { left: 0, top: 0 };
        zoomAt(info.cx - rect.left, info.cy - rect.top, info.dist / pinch.dist);
        pinch = info;
      }
    }
  }

  function onPointerUp(e) {
    // A tap is a single-pointer release that never moved past the slop threshold.
    const isTap = e.type === "pointerup" && tap && !tap.moved && pointers.size === 1;
    pointers.delete(e.pointerId);
    if (pointers.size === 0) {
      if (isTap) handleTap(e);
      drag = null; pinch = null; tap = null;
    } else if (pointers.size === 1) { pinch = null; const p = Array.from(pointers.values())[0]; drag = { x: p.x, y: p.y }; tap = null; }
  }

  // Tap handling: convert the screen point to container coordinates and pick the nearest landmark
  // whose rectangle (with a small screen-space padding) contains it. A hit zooms in slightly and
  // marks the landmark active; a miss clears the selection.
  function handleTap(e) {
    if (!map || !canvas) return;
    const view = viewRect();
    if (!view) return;
    const p = localPoint(e);
    const s = fitScale * zoom;
    const originX = cw / 2 - (view.x + view.w / 2) * s + panX;
    const originY = ch / 2 - (view.y + view.h / 2) * s + panY;
    const cx = (p.x - originX) / s;
    const cy = (p.y - originY) / s;
    const pad = 12 / s;
    const openLandmarks = map.openLandmarks || [];
    let hit = null, best = Infinity;
    for (const landmark of map.landmarks || []) {
      if (openLandmarks.indexOf(landmark.id) < 0) continue;
      if (cx < landmark.x - pad || cx > landmark.x + landmark.w + pad) continue;
      if (cy < landmark.y - pad || cy > landmark.y + landmark.h + pad) continue;
      const dx = cx - (landmark.x + landmark.w / 2), dy = cy - (landmark.y + landmark.h / 2);
      const d = dx * dx + dy * dy;
      if (d < best) { best = d; hit = landmark; }
    }
    if (hit) {
      // Activate immediately (label + scale pop) and only then zoom. zoomAt is a no-op at max zoom,
      // so draw explicitly to make sure the tap is reflected without having to move the viewport.
      if (activeLandmark !== hit.id) { activeLandmark = hit.id; activeScale = 1; }
      animateActive(LANDMARK_ACTIVE_SCALE);
      zoomAt(p.x, p.y, LANDMARK_ZOOM);
      draw();
    } else {
      // Animate the shrink back to normal (same transition as on select), then clear the selection
      // once it has settled. The label stays visible until the shrink completes.
      animateActive(1, function () { activeLandmark = null; });
    }
  }

  function bind() {
    if (bound || !canvas) return;
    bound = true;
    canvas.addEventListener("wheel", onWheel, { passive: false });
    canvas.addEventListener("pointerdown", onPointerDown);
    canvas.addEventListener("pointermove", onPointerMove);
    canvas.addEventListener("pointerup", onPointerUp);
    canvas.addEventListener("pointercancel", onPointerUp);
    canvas.addEventListener("pointerleave", onPointerUp);
    if (root.addEventListener) root.addEventListener("resize", function () { resize(); clampPan(); draw(); });
  }

  function render(nextMap) {
    if (nextMap) map = nextMap;
    if (!map) return;
    const el = document.getElementById("map-canvas");
    if (!el) return;
    if (el !== canvas) {
      canvas = el;
      ctx = canvas.getContext("2d");
      box = canvas.parentElement;
      bound = false;
      bind();
    }
    const statusEl = document.getElementById("map-status");
    if (statusEl) {
      statusEl.textContent = map.regions.length === 0 ? "Карта недоступна" : (map.open.length === 0 ? "Откройте карту в игре" : "");
    }
    resize();
    clampPan();
    draw();
  }

  root.DDMapView = { render: render };
})(window);
