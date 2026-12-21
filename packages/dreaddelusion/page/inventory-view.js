(function (root) {
  "use strict";
  // Inventory view: the first tab shows the six quick slots (eqpUseables) as a row of square item
  // cards. Each card has three states: empty (the game's placeholder), with an item, and active
  // (the game's current quick slot). The three static UI sprites arrive at runtime (card_assets /
  // card_asset): "slot" (the cell background), "slot-active" (the highlight for the game's current
  // quick slot) and "placeholder" (the empty-cell icon). Until they arrive the card falls back to
  // the design tokens (--panel-2 fill + --line outline) so the grid looks the same either way.
  //
  // Interaction is two-step: the first tap on a non-active card makes it the active slot
  // (quick_select, a game effect); a tap on the already-active card uses the item (quick_use). The
  // active card is highlighted immediately (optimistically) and re-synced from the game's active
  // slot whenever that changes (an in-game switch or our quick_select landing).
  const CARD_COUNT = 6;
  let selectedIndex = null;
  let lastGameActive = null;
  let lastState = null;
  let lastOnUse = null;
  let lastOnSelect = null;

  function sameSlots(a, b) {
    if (!a || !b || !a.available || !b.available) return !!(a && a.available) === !!(b && b.available);
    return a.version === b.version && a.activeIndex === b.activeIndex && a.slots.every(function (item, i) {
      const other = b.slots[i];
      return item === other || !!item && !!other && item.instanceId === other.instanceId && item.itemId === other.itemId && item.name === other.name && item.rarity === other.rarity && item.amount === other.amount && item.stackable === other.stackable && item.icon === other.icon;
    });
  }

  function render(state, onUse, onSelect) {
    lastState = state; lastOnUse = onUse; lastOnSelect = onSelect;
    const container = document.getElementById("item-cards");
    if (!container) return;
    const quickSlots = state.quickSlots;
    const available = !!(quickSlots && quickSlots.available);
    const gameActive = available && quickSlots.activeIndex !== null ? quickSlots.activeIndex : null;
    // Adopt the game's active slot when it changes (an in-game switch or our quick_select landing).
    if (gameActive !== lastGameActive) { selectedIndex = gameActive; lastGameActive = gameActive; }
    const sprites = state.cards && state.cards.sprites ? state.cards.sprites : {};
    const slotSprite = sprites.slot || null;
    const activeSprite = sprites["slot-active"] || null;
    const placeholderSprite = sprites.placeholder || null;
    const previous = container._cardState;
    const changed = !previous || !sameSlots(previous.quickSlots, quickSlots) || previous.onUse !== onUse || previous.onSelect !== onSelect
      || previous.selectedIndex !== selectedIndex
      || previous.slotSprite !== slotSprite || previous.activeSprite !== activeSprite || previous.placeholderSprite !== placeholderSprite;
    if (!changed) return;
    container.replaceChildren();
    for (let i = 0; i < CARD_COUNT; i++) {
      const item = available ? quickSlots.slots[i] : null;
      const active = available && selectedIndex === i && !!item;
      const card = document.createElement("button");
      card.type = "button";
      card.className = "item-card" + (item ? "" : " empty") + (active ? " active" : "");
      // The slot background is the game's own art; the active card uses the highlighted variant.
      // Without a sprite the CSS tokens show through.
      const background = active ? (activeSprite || slotSprite) : slotSprite;
      if (background) card.style.backgroundImage = "url('" + background + "')";
      card.disabled = !item || !item.instanceId || !item.itemId || (!onUse && !onSelect);
      if (!card.disabled) card.onclick = function () {
        // First tap on a non-active card selects it (quick_select); a tap on the active card uses
        // the item (quick_use). The highlight moves immediately, before the game confirms.
        if (i === selectedIndex) { if (onUse) onUse(i, item, quickSlots.version); return; }
        selectedIndex = i;
        if (onSelect) onSelect(i, item, quickSlots.version);
        render(lastState, lastOnUse, lastOnSelect);
      };
      if (item && item.icon) {
        const icon = document.createElement("img");
        icon.className = "item-card-icon";
        icon.alt = "";
        icon.src = item.icon;
        card.append(icon);
      } else if (!item && placeholderSprite) {
        // Empty cell: the game's placeholder icon (shown semi-transparent, as in game).
        const placeholder = document.createElement("img");
        placeholder.className = "item-card-placeholder";
        placeholder.alt = "";
        placeholder.src = placeholderSprite;
        card.append(placeholder);
      }
      // Show the amount only for items that carry a quantity: stackable items (potions, throwing
      // knives) always show it; items without that flag (compass, map) show it only when > 1.
      if (item && (item.stackable || item.amount > 1)) {
        const amount = document.createElement("span");
        amount.className = "item-card-amount";
        amount.textContent = String(item.amount);
        card.append(amount);
      }
      container.append(card);
    }
    container._cardState = { quickSlots: quickSlots, onUse: onUse, onSelect: onSelect, selectedIndex: selectedIndex, slotSprite: slotSprite, activeSprite: activeSprite, placeholderSprite: placeholderSprite };
  }

  root.DDInventoryView = { render: render };
})(window);
