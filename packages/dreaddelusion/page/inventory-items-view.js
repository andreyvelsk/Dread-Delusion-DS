(function (root) {
  "use strict";
  // Inventory -> Useables view: a grid of item cards on the left and the selected item's detail
  // panel on the right, mirroring the in-game Inventory -> Useables page. The data arrives as
  // inventory_state ({ available, reason, version, items }); the common paper sprite arrives as
  // journal asset "panel" and the card frame as journal "highlight" (DarkPaperHighlight). The card
  // markup/classes match the quick-slot cards in inventory-view.js (item-card, active,
  // item-card-icon, item-card-amount).
  //
  // Selection is by LIST INDEX, not by instanceId: the game reuses the same instanceId/itemId for
  // several stacks of an item (different rarity/amount), so an id can appear more than once.
  //
  // Interaction is two-step: the first tap on a non-active card only selects it locally (no
  // command is sent); a tap on the already-active card sends inventory_use through onUse. The
  // active card is marked by the .active class (CSS draws the red highlight inside the frame).
  const HIGHLIGHT_COLOR = "FF251A";
  const UNAVAILABLE = "Inventory unavailable";
  const EMPTY = "No items";
  let lastInventory = null;
  let lastJournal = null;
  let lastOnUse = null;
  let selectedIndex = 0;
  let listSignature = null;
  let listSelected = null;

  function setBackground(el, sprite) {
    if (!el) return;
    if ((el._inventoryBg || "") === (sprite || "")) return;
    el._inventoryBg = sprite || "";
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
    const detail = document.getElementById("inventory-detail-panel");
    const title = document.getElementById("inventory-detail-title");
    const icon = document.getElementById("inventory-detail-icon");
    const desc = document.getElementById("inventory-detail-desc");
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

  function applySelection(grid, activeIndex) {
    for (let i = 0; i < grid.children.length; i++) {
      const card = grid.children[i];
      const active = i === activeIndex;
      card.className = "item-card" + (active ? " active" : "");
      card.setAttribute("aria-selected", active ? "true" : "false");
    }
  }

  function itemSignature(item) {
    return [item.instanceId, item.itemId, item.name, item.description, item.rarity, item.amount, item.stackable, item.icon];
  }

  function render(nextInventory, nextJournal, onUse) {
    lastInventory = nextInventory || null;
    lastJournal = nextJournal || null;
    lastOnUse = onUse || null;
    const sprites = (lastJournal && lastJournal.sprites) || {};
    setBackground(document.getElementById("inventory-grid-panel"), sprites.panel);
    setBackground(document.getElementById("inventory-detail-panel"), sprites.panel);

    const grid = document.getElementById("inventory-grid");
    const empty = document.getElementById("inventory-empty");
    if (!grid || !empty) return;
    const available = !!(lastInventory && lastInventory.available);
    const items = available && Array.isArray(lastInventory.items) ? lastInventory.items : [];
    if (items.length === 0) {
      empty.hidden = false;
      empty.textContent = available ? EMPTY : ((lastInventory && lastInventory.reason) ? String(lastInventory.reason) : UNAVAILABLE);
      grid.hidden = true;
      grid.replaceChildren();
      listSignature = null;
      listSelected = null;
      selectedIndex = 0;
      renderDetail(null);
      return;
    }

    empty.hidden = true;
    grid.hidden = false;
    if (!Number.isSafeInteger(selectedIndex) || selectedIndex < 0) selectedIndex = 0;
    if (selectedIndex >= items.length) selectedIndex = items.length - 1;
    const borderSprite = sprites.highlight || "";
    const signature = JSON.stringify({
      version: lastInventory.version,
      highlight: borderSprite,
      items: items.map(itemSignature)
    });
    if (signature !== listSignature) {
      listSignature = signature;
      const previousScroll = grid.scrollTop || 0;
      grid.replaceChildren();
      for (let i = 0; i < items.length; i++) {
        const item = items[i];
        const active = i === selectedIndex;
        const card = document.createElement("button");
        card.type = "button";
        card.className = "item-card" + (active ? " active" : "");
        card.title = item.name;
        card.dataset.index = String(i);
        card.dataset.instanceId = item.instanceId;
        card.setAttribute("role", "option");
        card.setAttribute("aria-selected", active ? "true" : "false");
        if (borderSprite) card.style.backgroundImage = "url('" + borderSprite + "')";
        if (item.icon) {
          const icon = document.createElement("img");
          icon.className = "item-card-icon";
          icon.alt = "";
          icon.src = item.icon;
          card.append(icon);
        }
        if (item.stackable || item.amount > 1) {
          const amount = document.createElement("span");
          amount.className = "item-card-amount";
          amount.textContent = String(item.amount);
          card.append(amount);
        }
        card.onmousedown = function (event) { if (event && event.preventDefault) event.preventDefault(); };
        card.onclick = function () {
          if (!lastInventory || lastInventory.version === undefined) return;
          const currentItems = Array.isArray(lastInventory.items) ? lastInventory.items : [];
          const currentItem = currentItems[i] || item;
          if (selectedIndex === i) {
            if (lastOnUse) lastOnUse(i, currentItem, lastInventory.version);
            return;
          }
          selectedIndex = i;
          applySelection(grid, selectedIndex);
          renderDetail(currentItem);
        };
        grid.append(card);
      }
      listSelected = selectedIndex;
      if ((grid.scrollTop || 0) !== previousScroll) grid.scrollTop = previousScroll;
    } else if (listSelected !== selectedIndex) {
      applySelection(grid, selectedIndex);
      listSelected = selectedIndex;
    }
    renderDetail(items[selectedIndex]);
  }

  root.DDInventoryItemsView = { render: render, parseMarkup: parseMarkup, plainText: plainText };
})(window);
