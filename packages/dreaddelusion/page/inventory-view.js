(function (root) {
  "use strict";
  // Inventory view: the first tab shows the six quick slots (eqpUseables) as a row of square item
  // cards, above the resource bars. Each card has three states: empty (the game's placeholder), the
  // active card is highlighted and the others are not. The three static UI sprites arrive at
  // runtime (card_assets / card_asset): "slot" (the cell background), "slot-active" (the highlight
  // for the game's current quick slot) and "placeholder" (the empty-cell icon). Until they arrive
  // the card falls back to the design tokens (--panel-2 fill + --line outline) so the grid looks
  // the same either way.
  const CARD_COUNT = 6;

  function sameSlots(a, b) {
    if (!a || !b || !a.available || !b.available) return !!(a && a.available) === !!(b && b.available);
    return a.version === b.version && a.activeIndex === b.activeIndex && a.slots.every(function (item, i) {
      const other = b.slots[i];
      return item === other || !!item && !!other && item.instanceId === other.instanceId && item.itemId === other.itemId && item.name === other.name && item.rarity === other.rarity && item.amount === other.amount && item.stackable === other.stackable && item.icon === other.icon;
    });
  }

  function render(state, onUse) {
    const container = document.getElementById("item-cards");
    if (!container) return;
    const quickSlots = state.quickSlots;
    const available = !!(quickSlots && quickSlots.available);
    const sprites = state.cards && state.cards.sprites ? state.cards.sprites : {};
    const slotSprite = sprites.slot || null;
    const activeSprite = sprites["slot-active"] || null;
    const placeholderSprite = sprites.placeholder || null;
    const previous = container._cardState;
    const changed = !previous || !sameSlots(previous.quickSlots, quickSlots) || previous.onUse !== onUse
      || previous.slotSprite !== slotSprite || previous.activeSprite !== activeSprite || previous.placeholderSprite !== placeholderSprite;
    if (!changed) return;
    container.replaceChildren();
    for (let i = 0; i < CARD_COUNT; i++) {
      const item = available ? quickSlots.slots[i] : null;
      const active = available && quickSlots.activeIndex === i && !!item;
      const card = document.createElement("button");
      card.type = "button";
      card.className = "item-card" + (item ? "" : " empty") + (active ? " active" : "");
      // The slot background is the game's own art; the active card uses the highlighted variant.
      // Without a sprite the CSS tokens show through.
      const background = active ? (activeSprite || slotSprite) : slotSprite;
      if (background) card.style.backgroundImage = "url('" + background + "')";
      card.disabled = !item || !item.instanceId || !item.itemId || !onUse;
      if (!card.disabled) card.onclick = function () { onUse(i, item, quickSlots.version); };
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
    container._cardState = { quickSlots: quickSlots, onUse: onUse, slotSprite: slotSprite, activeSprite: activeSprite, placeholderSprite: placeholderSprite };
  }

  root.DDInventoryView = { render: render };
})(window);
