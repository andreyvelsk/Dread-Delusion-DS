(function (root) {
  "use strict";
  // Canvas view of the in-game map. The game sends a 4500x4500 container with one rectangle per
  // region (top-left origin, y down) and a PNG per region. The whole container (the parchment
  // backing) is panned/zoomed freely inside the frame; only the regions listed in `open` are drawn
  // on top. The player marker uses playerX = (1 - west) * width, playerY = south * height.
  const MIN_ZOOM = 1;
  // Zoom 1 (the minimum) makes the backing COVER the viewport, so the map can never be shrunk below
  // the parchment — there is never empty space around it. The map opens near the top of the range
  // (INITIAL_ZOOM), close to the maximum, so a region is readable right away.
  const MAX_ZOOM = 6;
  const INITIAL_ZOOM = 5;
  // Pointer movement (CSS px) below which a press+release counts as a tap rather than a pan.
  const TAP_SLOP = 8;
  // A tapped landmark grows to this scale (animated) instead of being outlined, and shows its name.
  const LANDMARK_ACTIVE_SCALE = 1.1;
  const LANDMARK_ANIM_MS = 180;
  const images = {};
  let map = null;
  let canvas = null;
  let ctx = null;
  let box = null;
  let cw = 0, ch = 0, dpr = 1;
  let fitScale = 1;
  let zoom = INITIAL_ZOOM;
  let panX = 0, panY = 0;
  let drag = null;
  let pinch = null;
  let tap = null;
  let activeLandmark = null;
  let activeScale = 1;
  let activeAnim = null;
  // Whether the active landmark's name label is shown. Cleared immediately on deselect so the label
  // disappears at once (the sprite still animates back to its normal size).
  let labelOn = false;
  // The game's DarkPaperPanel sprite (journal asset "panel", the Map_MASK graphic). Its alpha is the
  // ragged map-edge mask and the dark paper behind the map, mirroring Map_MASK over Map_Full.
  let panelSprite = "";
  // The source currently applied as the #map-box CSS mask ("" = no mask, rounded fallback clip).
  let maskSrc = "";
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

  // The rectangle the view fits and pans over: the whole map container (4500x4500). Fitting the
  // full container shows the entire map inside the frame on first open, and clamping panning to it
  // lets the user move the viewport freely across the whole parchment backing — not just the open
  // regions (which previously restricted viewing to revealed areas).
  function viewRect() {
    if (!map) return null;
    return { x: 0, y: 0, w: map.width, h: map.height };
  }

  function getImage(id, src) {
    let entry = images[id];
    if (entry && entry.src === src) return entry;
    if (typeof root.Image !== "function") return null;
    const img = new root.Image();
    entry = { img: img, src: src, ready: false };
    // Register before assigning src: a cached image can fire onload synchronously.
    images[id] = entry;
    img.onload = function () {
      entry.ready = true;
      if (id === "mapbg") syncMask();
      draw();
    };
    img.onerror = function () {
      entry.ready = false;
      if (id === "mapbg") syncMask();
    };
    img.src = src;
    return entry;
  }

  // The game clips Map_Full with Map_MASK (DelusionCharPanels.mapPanel), an Image with the
  // DarkPaperPanel sprite: the sprite's PNG alpha is the ragged/worn edge of the map, and the dark
  // paper is the backing behind it. The journal panel sprite arrives via DDMapView.setPanelSprite
  // from journal-view.js; the map background (map_incomplete) is the fallback mask if the panel is
  // unavailable. Without either, the mask is cleared and #map-box keeps its rounded rectangle clip.
  function syncMask() {
    if (!box) return;
    let src = panelSprite;
    if (!src && map && map.background) {
      const bg = images.mapbg;
      if (bg && bg.src === map.background && bg.ready) src = map.background;
    }
    if (src === maskSrc) return;
    maskSrc = src;
    const value = src ? "url('" + src + "')" : "";
    // Both the prefixed and standard properties are set: Chromium 109 (the WebView) still needs
    // -webkit-mask-image, newer browsers use the standard one.
    if (box.style) {
      box.style.maskImage = value;
      box.style.webkitMaskImage = value;
      // The panel sprite doubles as the dark paper backing behind the map canvas when it is the mask.
      box.style.backgroundImage = src && src === panelSprite ? value : "";
    }
    if (box.classList) box.classList.toggle("map-masked", !!src);
  }

  // Called by journal-view.js with the journal asset "panel" (DarkPaperPanel, the Map_MASK graphic).
  function setPanelSprite(src) {
    const next = typeof src === "string" ? src : "";
    if (next === panelSprite) return;
    panelSprite = next;
    syncMask();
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
      // Cover, not contain: the base scale (zoom 1) makes the backing fill the viewport edge to
      // edge, so the map cannot be shrunk below the parchment (see MIN_ZOOM).
      const cover = Math.max(cw / view.w, ch / view.h);
      fitScale = cover > 0 ? cover : 1;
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
    // Parchment background (map_incomplete) under the regions: the game stretches it over the whole
    // Map_Full container, so it is drawn at (0, 0, width, height) and pans/zooms with the regions.
    // When the sprite is unavailable the CSS token colour on #map-box shows through instead.
    if (map.background) {
      const bg = getImage("mapbg", map.background);
      if (bg && bg.ready) ctx.drawImage(bg.img, 0, 0, map.width, map.height);
    }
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
      // The game's player marker sprite (the red square with a cross) is drawn centred on the
      // player position at its container-coordinate size (playerIcon.w/h), so it keeps the same
      // scale as the map and the location landmarks. Until the sprite arrives (or in older game
      // versions) the fallback gold circle is drawn instead.
      const marker = map.playerIcon;
      const markerEntry = marker && marker.icon ? getImage("player", marker.icon) : null;
      if (markerEntry && markerEntry.ready) {
        const dw = marker.w, dh = marker.h;
        ctx.drawImage(markerEntry.img, px - dw / 2, py - dh / 2, dw, dh);
      } else {
        const r = 9 / s;
        ctx.beginPath();
        ctx.arc(px, py, r, 0, Math.PI * 2);
        ctx.fillStyle = token("--gold-hi", "#e6c063");
        ctx.fill();
        ctx.lineWidth = 2 / s;
        ctx.strokeStyle = token("--panel", "#1a1410");
        ctx.stroke();
      }
    }
    // Active landmark: the sprite itself grows (see the loop above); here only the name label is
    // drawn, in screen pixels (transform reset to dpr) so it stays readable at any zoom. The label
    // is always placed just to the right of the icon (no flip/position search); it disappears the
    // moment the selection is cleared (labelOn), without waiting for the sprite animation.
    if (activeLandmark && labelOn) {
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
          const r = Math.max(active.w, active.h) * s * activeScale / 2 + 2;
          ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
          // The canvas cannot use CSS text properties directly: read the typography tokens from
          // style.css (same source as the DOM text) so the label matches the journal typography.
          const labelSize = token("--font-size-sm", "12px");
          const labelWeight = token("--font-weight-normal", "400");
          const labelFamily = (root.DDFont && root.DDFont.family()) || token("--ui-font", "Georgia, serif");
          ctx.font = labelWeight + " " + labelSize + " " + labelFamily;
          ctx.textBaseline = "middle";
          const padX = 6, th = 22;
          const tw = ctx.measureText(name).width + padX * 2;
          // Always to the right of the icon, close to it; only clamped vertically to stay on screen.
          const lx = sx + r + 2;
          const ly = clamp(sy - th / 2, 0, Math.max(0, ch - th));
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
  // whose rectangle (with a small screen-space padding) contains it. A hit marks the landmark active
  // and shows its name (no zoom); a miss clears the selection.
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
      // Activate immediately (label + scale pop). The viewport is left untouched — a tap no longer
      // zooms; draw explicitly so the tap is reflected without moving the view.
      if (activeLandmark !== hit.id) { activeLandmark = hit.id; activeScale = 1; }
      labelOn = true;
      animateActive(LANDMARK_ACTIVE_SCALE);
      draw();
    } else {
      // Clear the selection at once so the label disappears immediately; the sprite still animates
      // back to its normal size (activeLandmark is finally unset when the shrink settles).
      labelOn = false;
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
    if (nextMap) {
      // A new map snapshot (first load or context change) resets the view to the initial zoom; a
      // repeated render of the same snapshot (state updates, tab switches) keeps the user's view.
      if (nextMap !== map) { zoom = INITIAL_ZOOM; panX = 0; panY = 0; }
      map = nextMap;
    }
    if (!map) return;
    const el = document.getElementById("map-canvas");
    if (!el) return;
    if (el !== canvas) {
      canvas = el;
      ctx = canvas.getContext("2d");
      box = canvas.parentElement;
      // A new map box starts unmasked; syncMask re-applies the current panel/background mask to it.
      maskSrc = "";
      bound = false;
      bind();
    }
    const statusEl = document.getElementById("map-status");
    if (statusEl) {
      // Only the "map unavailable" error is shown; otherwise the status line is hidden entirely so
      // its dark bar does not leave an empty strip at the bottom of the frame.
      const status = map.regions.length === 0 ? "Map unavailable" : "";
      statusEl.textContent = status;
      if (statusEl.style) statusEl.style.display = status ? "" : "none";
    }
    resize();
    clampPan();
    syncMask();
    draw();
  }

  root.DDMapView = { render: render, setPanelSprite: setPanelSprite };
})(window);
