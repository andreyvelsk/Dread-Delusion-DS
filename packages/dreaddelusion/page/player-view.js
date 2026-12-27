(function (root) {
  "use strict";
  // Player (Character stats) view: the game's Character -> stats page. The left panel shows the
  // three top cards (armour, weapon1, weapon2) above the eight stats in a two-column grid; each
  // cell shows ONLY its icon and value number (the value colour comes from the snapshot item,
  // rendered inline after validation, a white token fallback otherwise). The right panel mirrors
  // the inventory detail panel: the selected item's localized name, icon and description. The
  // panels use the common paper sprite (journal "panel"), the cell borders the journal highlight
  // sprite (DarkPaperHighlight, transparent interior like the inventory cards). The value number
  // is shown directly on the cell in the game's colour (no box sprite behind it). The active
  // cell keeps its border and layers the inventory-style red highlight inside it (CSS tokens).
  //
  // Interaction is local and read-only: tapping any of the 11 items selects it and updates the
  // detail panel only; no command is ever sent to the game. Selection is by item id and survives
  // data refreshes when the id is still present, otherwise the current index is kept if valid,
  // finally falling back to the first item (armour). The cells are rebuilt only when the snapshot
  // signature changes, so selection never rebuilds the list or jumps the scroll position.
  const HIGHLIGHT_COLOR = "FF251A";
  const UNAVAILABLE = "Player stats unavailable";
  const EMPTY = "No stats";
  const COLOR_RE = /^#[0-9a-fA-F]{6}$/;
  let lastState = null;
  let lastJournal = null;
  let lastItems = [];
  let selectedId = null;
  let selectedIndex = 0;
  let listSignature = null;
  let listSelected = null;

  function setBackground(el, sprite) {
    if (!el) return;
    if ((el._playerBg || "") === (sprite || "")) return;
    el._playerBg = sprite || "";
    el.style.backgroundImage = sprite ? "url('" + sprite + "')" : "";
  }

  // The game's item descriptions use the TMP subset (<br>, <#RRGGBB>...</color>,
  // <color=#RRGGBB>...</color>) plus the ReturnItemDescription highlight markers [[...]], which the
  // game draws in the highlight colour without the brackets. Parse into text runs and line breaks;
  // unknown tags are dropped, an unclosed [[ stays literal text, and all text is rendered through
  // textContent so markup can never inject HTML.
  function parseMarkup(input) {
    const text = typeof input === "string" ? input : "";
    const tokens = [];
    let color = null;
    let highlight = false;
    let buffer = "";
    function flush() {
      if (!buffer) return;
      const activeColor = highlight ? HIGHLIGHT_COLOR : color;
      tokens.push(activeColor ? { text: buffer, color: activeColor } : { text: buffer });
      buffer = "";
    }
    let i = 0;
    while (i < text.length) {
      if (text.slice(i, i + 2) === "[[") {
        const close = text.indexOf("]]", i + 2);
        if (close < 0) {
          buffer += "[[";
          i += 2;
          continue;
        }
        flush();
        highlight = true;
        i += 2;
        continue;
      }
      if (highlight && text.slice(i, i + 2) === "]]") {
        flush();
        highlight = false;
        i += 2;
        continue;
      }
      if (text[i] === "<") {
        const gt = text.indexOf(">", i + 1);
        if (gt < 0) {
          buffer += text[i];
          i += 1;
          continue;
        }
        const tag = text.slice(i, gt + 1);
        const lower = tag.toLowerCase();
        if (lower === "<br>" || lower === "<br/>" || lower === "<br />") {
          flush();
          tokens.push({ br: true });
        } else if (lower === "</color>") {
          flush();
          color = null;
        } else {
          const shortColor = /^<#([0-9a-fA-F]{6})>$/.exec(tag);
          const longColor = /^<color=#([0-9a-fA-F]{6})>$/i.exec(tag);
          if (shortColor || longColor) {
            flush();
            color = (shortColor ? shortColor[1] : longColor[1]).toUpperCase();
          }
          // Any other TMP tag is ignored.
        }
        i = gt + 1;
        continue;
      }
      buffer += text[i];
      i += 1;
    }
    flush();
    return tokens;
  }

  function plainText(input) {
    return parseMarkup(input).map(function (token) { return token.br ? " " : token.text; }).join("").replace(/\s+/g, " ").trim();
  }

  function renderDetail(item) {
    const detail = document.getElementById("player-detail-panel");
    const title = document.getElementById("player-detail-title");
    const icon = document.getElementById("player-detail-icon");
    const desc = document.getElementById("player-detail-desc");
    if (!detail || !title || !desc) return;
    if (!item) {
      detail.hidden = true;
      title.textContent = "";
      if (icon) {
        icon.hidden = true;
        if (icon.style) icon.style.display = "none";
        icon.src = "";
      }
      desc.replaceChildren();
      return;
    }
    detail.hidden = false;
    title.textContent = plainText(item.name);
    if (icon) {
      if (item.icon) {
        icon.src = item.icon;
        icon.alt = "";
        icon.hidden = false;
        if (icon.style) icon.style.display = "";
      } else {
        icon.src = "";
        icon.alt = "";
        icon.hidden = true;
        if (icon.style) icon.style.display = "none";
      }
    }
    desc.replaceChildren();
    const tokens = parseMarkup(item.description);
    if (tokens.length === 0) {
      const span = document.createElement("span");
      span.textContent = "";
      desc.append(span);
      return;
    }
    for (const token of tokens) {
      if (token.br) {
        desc.append(document.createElement("br"));
        continue;
      }
      const span = document.createElement("span");
      span.textContent = token.text;
      if (token.color) {
        if (token.color === HIGHLIGHT_COLOR) span.className = "quest-mark";
        else span.style.color = "#" + token.color;
      }
      desc.append(span);
    }
  }

  // Selection is just the cell highlight/aria state; the cell nodes stay in place so the list
  // keeps its manual scroll position and a tap never rebuilds the grid.
  function applySelection() {
    const containers = [document.getElementById("player-cards"), document.getElementById("player-stats")];
    for (const container of containers) {
      if (!container) continue;
      for (let i = 0; i < container.children.length; i++) {
        const cell = container.children[i];
        const active = cell.dataset.id === selectedId;
        const kind = cell.dataset.kind === "stat" ? "player-stat" : "player-card";
        cell.className = "player-cell " + kind + (active ? " active" : "");
        cell.setAttribute("aria-selected", active ? "true" : "false");
      }
    }
  }

  function itemSignature(item) {
    return [item.id, item.name, item.description, item.value, item.color, item.icon];
  }

  // Keep the selected id when it still exists; otherwise keep the current index if still in
  // range; finally fall back to the first item.
  function resolveSelection(items) {
    if (selectedId) {
      const found = items.findIndex(function (item) { return item.id === selectedId; });
      if (found >= 0) {
        selectedIndex = found;
        return;
      }
    }
    if (!Number.isSafeInteger(selectedIndex) || selectedIndex < 0 || selectedIndex >= items.length) selectedIndex = 0;
    selectedId = items[selectedIndex] ? items[selectedIndex].id : null;
  }

  function render(nextState, nextJournal) {
    lastState = nextState || null;
    lastJournal = nextJournal || null;
    const sprites = (lastJournal && lastJournal.sprites) || {};
    setBackground(document.getElementById("player-list-panel"), sprites.panel);
    setBackground(document.getElementById("player-detail-panel"), sprites.panel);

    const cardsContainer = document.getElementById("player-cards");
    const statsContainer = document.getElementById("player-stats");
    const list = document.getElementById("player-list");
    const empty = document.getElementById("player-empty");
    if (!cardsContainer || !statsContainer) return;
    const available = !!(lastState && lastState.available);
    const cards = available && Array.isArray(lastState.cards) ? lastState.cards : [];
    const stats = available && Array.isArray(lastState.stats) ? lastState.stats : [];
    const items = cards.concat(stats);
    lastItems = items;
    if (items.length === 0) {
      if (empty) {
        empty.hidden = false;
        empty.textContent = available ? EMPTY : ((lastState && lastState.reason) ? String(lastState.reason) : UNAVAILABLE);
      }
      if (list) list.hidden = true;
      cardsContainer.hidden = true;
      statsContainer.hidden = true;
      cardsContainer.replaceChildren();
      statsContainer.replaceChildren();
      listSignature = null;
      listSelected = null;
      selectedId = null;
      selectedIndex = 0;
      renderDetail(null);
      return;
    }

    if (empty) empty.hidden = true;
    if (list) list.hidden = false;
    cardsContainer.hidden = false;
    statsContainer.hidden = false;
    resolveSelection(items);
    const borderSprite = sprites.highlight || "";
    const signature = JSON.stringify({
      version: lastState.version,
      highlight: borderSprite,
      cards: cards.map(itemSignature),
      stats: stats.map(itemSignature)
    });
    if (signature !== listSignature) {
      listSignature = signature;
      const previousScroll = (list && list.scrollTop) || 0;
      cardsContainer.replaceChildren();
      statsContainer.replaceChildren();
      for (let i = 0; i < items.length; i++) {
        const isStat = i >= cards.length;
        const item = items[i];
        const active = item.id === selectedId;
        const cell = document.createElement("button");
        cell.type = "button";
        cell.className = "player-cell " + (isStat ? "player-stat" : "player-card") + (active ? " active" : "");
        cell.dataset.id = item.id;
        cell.dataset.kind = isStat ? "stat" : "card";
        cell.dataset.index = String(i);
        cell.setAttribute("role", "option");
        cell.setAttribute("aria-selected", active ? "true" : "false");
        if (borderSprite) cell.style.backgroundImage = "url('" + borderSprite + "')";
        const plainName = plainText(item.name);
        if (plainName) cell.title = plainName;
        if (item.icon) {
          const icon = document.createElement("img");
          icon.className = "player-icon";
          icon.alt = "";
          icon.src = item.icon;
          cell.append(icon);
        }
        const value = document.createElement("span");
        value.className = "player-value";
        value.textContent = String(item.value);
        if (typeof item.color === "string" && COLOR_RE.test(item.color)) value.style.color = item.color;
        cell.append(value);
        // Keep the tapped button from taking focus (the browser can scroll a focused cell into
        // view); click still selects locally and touch panning still scrolls the list.
        cell.onmousedown = function (event) { if (event && event.preventDefault) event.preventDefault(); };
        cell.onclick = function () {
          const liveItems = lastItems;
          const live = liveItems[i] && liveItems[i].id === item.id ? liveItems[i] : item;
          if (selectedId === live.id) return;
          selectedId = live.id;
          const found = liveItems.findIndex(function (entry) { return entry.id === live.id; });
          selectedIndex = found >= 0 ? found : i;
          listSelected = selectedId;
          applySelection();
          renderDetail(live);
        };
        if (isStat) statsContainer.append(cell);
        else cardsContainer.append(cell);
      }
      listSelected = selectedId;
      if (list && (list.scrollTop || 0) !== previousScroll) list.scrollTop = previousScroll;
    } else if (listSelected !== selectedId) {
      applySelection();
      listSelected = selectedId;
    }
    renderDetail(items[selectedIndex]);
  }

  root.DDPlayerView = { render: render, parseMarkup: parseMarkup, plainText: plainText };
})(window);
