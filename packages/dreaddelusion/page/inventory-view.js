(function (root) {
  "use strict";
  // Inventory view: the first tab shows two rows of six square cards — the spell quick slots
  // (#spell-cards) above the equipment quick slots (#item-cards). Each card has three states: empty
  // (the game's placeholder), with an item, and active (the game's current quick slot). The static
  // UI sprites arrive at runtime (card_assets / card_asset): "slot" / journal "highlight" (the
  // game's inventory-card border, DarkPaperHighlight, with a transparent interior) and
  // "placeholder" (the empty-cell icon). Every card uses that border sprite with no fill so the
  // paper panel shows through, as in the game; the active card keeps its border and sits a red
  // highlight with a brighter centre over the interior (CSS --quest-select / --quest-select-hi,
  // like the game's selected item). The game's "slot-active" sprite is still sent for
  // compatibility but no longer rendered. Until the sprites arrive the card stays transparent so
  // no CSS-drawn black card background ever appears.
  //
  // Interaction is two-step: the first tap on a non-active card makes it the active slot
  // (quick_select, a game effect); a tap on the already-active card uses the item (quick_use). The
  // active card is highlighted immediately (optimistically) and re-synced from the game's active
  // slot whenever that changes (an in-game switch or our quick_select landing). If the game rejects
  // the quick_select (command_result ok:false) the highlight is rolled back to the game's actual
  // active slot (rollbackSelection), so the row never stays out of sync.
  //
  // The spell row reuses the same card design: a slot above the character's Casting skill
  // (spellSlots.availableCount) is locked (dimmed via CSS .item-card.locked + the game's EmblemCross
  // cross sprite, "spell-locked"), an unlocked empty slot shows the game's spell placeholder
  // ("spell-placeholder", IconSpells), a slot with a spell shows its icon, and the active slot
  // (spellSlots.activeIndex) is highlighted like the equipment card. Interaction is one-step for
  // now: a tap on an unlocked, non-empty spell card selects it (spell_select, a game effect that
  // makes it the game's current spell quick slot). The active card is highlighted immediately
  // (optimistically) and re-synced from the game's active slot whenever that changes.
  const CARD_COUNT = 6;
  // The locked-cell cross fallback: the game's own EmblemCross sprite arrives as the "spell-locked"
  // card asset; until it does, a plain cross is drawn in JS as an inline SVG (light parchment stroke).
  const CROSS_ICON = "data:image/svg+xml,%3Csvg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 24 24'%3E%3Cpath d='M6 6l12 12M18 6L6 18' stroke='%23d9c9a8' stroke-width='2' stroke-linecap='round'/%3E%3C/svg%3E";
  let selectedIndex = null;
  let lastGameActive = null;
  let selectedSpellIndex = null;
  let lastSpellGameActive = null;
  let lastState = null;
  let lastOnUse = null;
  let lastOnSelect = null;
  let lastOnSpellSelect = null;

  function sameSlots(a, b) {
    if (!a || !b || !a.available || !b.available) return !!(a && a.available) === !!(b && b.available);
    return a.version === b.version && a.activeIndex === b.activeIndex && a.slots.every(function (item, i) {
      const other = b.slots[i];
      return item === other || !!item && !!other && item.instanceId === other.instanceId && item.itemId === other.itemId && item.name === other.name && item.rarity === other.rarity && item.amount === other.amount && item.stackable === other.stackable && item.icon === other.icon;
    });
  }

  // The static card sprites, or nulls until they arrive (the CSS tokens then show through). The
  // card border is the game's inventory-card art DarkPaperHighlight (transparent interior with a
  // thin border) — already sent as the journal "highlight" decor sprite, and by newer plugins also
  // as the card "slot" asset; prefer the journal sprite so older plugins' opaque equipment
  // testButton slot does not paint a black fill. The two spell-row sprites ("spell-placeholder" /
  // "spell-locked") are read from the game's spell grid.
  function cardSprites(state) {
    const sprites = state.cards && state.cards.sprites ? state.cards.sprites : {};
    const journal = state.journal && state.journal.sprites ? state.journal.sprites : {};
    return {
      slot: journal.highlight || sprites.slot || null,
      placeholder: sprites.placeholder || null,
      spellPlaceholder: sprites["spell-placeholder"] || null,
      spellLocked: sprites["spell-locked"] || null
    };
  }

  // Every card uses the game's own transparent border art so the panel shows through its interior
  // and the border stays visible on the active card too; the red highlight is a CSS fill/overlay
  // inside the border.
  function applySlotBackground(card, sprites) {
    if (sprites.slot) card.style.backgroundImage = "url('" + sprites.slot + "')";
  }

  function renderItems(state, onUse, onSelect) {
    const container = document.getElementById("item-cards");
    if (!container) return;
    const quickSlots = state.quickSlots;
    const available = !!(quickSlots && quickSlots.available);
    const gameActive = available && quickSlots.activeIndex !== null ? quickSlots.activeIndex : null;
    // Adopt the game's active slot when it changes (an in-game switch or our quick_select landing).
    if (gameActive !== lastGameActive) { selectedIndex = gameActive; lastGameActive = gameActive; }
    const sprites = cardSprites(state);
    const previous = container._cardState;
    const changed = !previous || !sameSlots(previous.quickSlots, quickSlots) || previous.onUse !== onUse || previous.onSelect !== onSelect
      || previous.selectedIndex !== selectedIndex
      || previous.slotSprite !== sprites.slot || previous.placeholderSprite !== sprites.placeholder;
    if (!changed) return;
    container.replaceChildren();
    for (let i = 0; i < CARD_COUNT; i++) {
      const item = available ? quickSlots.slots[i] : null;
      const active = available && selectedIndex === i && !!item;
      const card = document.createElement("button");
      card.type = "button";
      card.className = "item-card" + (item ? "" : " empty") + (active ? " active" : "");
      applySlotBackground(card, sprites);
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
      } else if (!item && sprites.placeholder) {
        // Empty cell: the game's placeholder icon (shown semi-transparent, as in game).
        const placeholder = document.createElement("img");
        placeholder.className = "item-card-placeholder";
        placeholder.alt = "";
        placeholder.src = sprites.placeholder;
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
    container._cardState = { quickSlots: quickSlots, onUse: onUse, onSelect: onSelect, selectedIndex: selectedIndex, slotSprite: sprites.slot, placeholderSprite: sprites.placeholder };
  }

  // Spell quick slots: the same six-cell row as the equipment cards, but slots above the character's
  // Casting skill (spellSlots.availableCount) are locked. A locked cell keeps the dimmed slot
  // background (CSS .item-card.locked) and shows the game's cross sprite ("spell-locked"); an
  // unlocked empty cell shows the game's spell placeholder ("spell-placeholder"); a cell with a spell
  // shows its icon (its name is exposed as the card's title); the active cell (spellSlots.activeIndex)
  // is highlighted like the equipment card. When spellSlots is null or unavailable (an old game
  // plugin) every cell is treated as locked.
  function renderSpells(state, onSpellSelect) {
    const container = document.getElementById("spell-cards");
    if (!container) return;
    const spellSlots = state.spellSlots;
    const available = !!(spellSlots && spellSlots.available);
    const availableCount = available ? spellSlots.availableCount : 0;
    const gameActive = available && spellSlots.activeIndex !== null ? spellSlots.activeIndex : null;
    // Adopt the game's active slot when it changes (an in-game switch or our spell_select landing).
    if (gameActive !== lastSpellGameActive) { selectedSpellIndex = gameActive; lastSpellGameActive = gameActive; }
    const sprites = cardSprites(state);
    const previous = container._spellCardState;
    const changed = !previous || !sameSlots(previous.spellSlots, spellSlots) || previous.availableCount !== availableCount
      || previous.gameActive !== gameActive || previous.onSpellSelect !== onSpellSelect || previous.selectedSpellIndex !== selectedSpellIndex
      || previous.slotSprite !== sprites.slot || previous.placeholderSprite !== sprites.placeholder
      || previous.spellPlaceholderSprite !== sprites.spellPlaceholder || previous.spellLockedSprite !== sprites.spellLocked;
    if (!changed) return;
    container.replaceChildren();
    for (let i = 0; i < CARD_COUNT; i++) {
      const item = available ? spellSlots.slots[i] : null;
      const locked = i >= availableCount;
      const active = !locked && selectedSpellIndex === i && !!item;
      const card = document.createElement("button");
      card.type = "button";
      card.className = "item-card" + (locked ? " locked" : (item ? "" : " empty")) + (active ? " active" : "");
      applySlotBackground(card, sprites);
      // A tap on an unlocked, non-empty spell card selects it (spell_select); locked and empty cells
      // stay inert. The highlight moves immediately, before the game confirms.
      card.disabled = locked || !item || !item.instanceId || !item.itemId || !onSpellSelect;
      if (!card.disabled) card.onclick = function () {
        selectedSpellIndex = i;
        if (onSpellSelect) onSpellSelect(i, item, spellSlots.version);
        render(lastState, lastOnUse, lastOnSelect, lastOnSpellSelect);
      };
      if (item) card.title = item.name;
      if (item && item.icon) {
        const icon = document.createElement("img");
        icon.className = "item-card-icon";
        icon.alt = "";
        icon.src = item.icon;
        card.append(icon);
      } else if (!item && !locked) {
        // Unlocked empty cell: the game's spell placeholder (IconSpells), falling back to the
        // equipment placeholder until the spell sprite arrives.
        const placeholderSprite = sprites.spellPlaceholder || sprites.placeholder;
        if (placeholderSprite) {
          const placeholder = document.createElement("img");
          placeholder.className = "item-card-placeholder";
          placeholder.alt = "";
          placeholder.src = placeholderSprite;
          card.append(placeholder);
        }
      }
      if (locked) {
        // Locked cell: the game's EmblemCross sprite over the dim overlay (CSS .item-card.locked::
        // before, so the cross stays above it). Falls back to the drawn cross until it arrives.
        const cross = document.createElement("img");
        cross.className = "item-card-cross";
        cross.alt = "";
        cross.src = sprites.spellLocked || CROSS_ICON;
        cross.style.width = "55%";
        cross.style.height = "55%";
        cross.style.opacity = "0.55";
        card.append(cross);
      }
      container.append(card);
    }
    container._spellCardState = { spellSlots: spellSlots, availableCount: availableCount, gameActive: gameActive, onSpellSelect: onSpellSelect, selectedSpellIndex: selectedSpellIndex, slotSprite: sprites.slot, placeholderSprite: sprites.placeholder, spellPlaceholderSprite: sprites.spellPlaceholder, spellLockedSprite: sprites.spellLocked };
  }

  function render(state, onUse, onSelect, onSpellSelect) {
    lastState = state; lastOnUse = onUse; lastOnSelect = onSelect; lastOnSpellSelect = onSpellSelect;
    renderItems(state, onUse, onSelect);
    renderSpells(state, onSpellSelect);
  }

  // Roll an optimistic item selection back to the game's actual active slot. Called when the game
  // rejects a quick_select (command_result ok:false): the highlight must not stay on a slot the game
  // never made active. lastGameActive is the last active slot the game reported, so resetting to it
  // re-syncs the row with the game.
  function rollbackSelection() {
    if (selectedIndex === lastGameActive) return;
    selectedIndex = lastGameActive;
    render(lastState, lastOnUse, lastOnSelect, lastOnSpellSelect);
  }

  // Roll an optimistic spell selection back to the game's actual active slot. Called when the game
  // rejects a spell_select (command_result ok:false): the highlight must not stay on a slot the game
  // never made active. lastSpellGameActive is the last active slot the game reported, so resetting to
  // it re-syncs the row with the game.
  function rollbackSpellSelection() {
    if (selectedSpellIndex === lastSpellGameActive) return;
    selectedSpellIndex = lastSpellGameActive;
    render(lastState, lastOnUse, lastOnSelect, lastOnSpellSelect);
  }

  root.DDInventoryView = { render: render, rollbackSelection: rollbackSelection, rollbackSpellSelection: rollbackSpellSelection };
})(window);
