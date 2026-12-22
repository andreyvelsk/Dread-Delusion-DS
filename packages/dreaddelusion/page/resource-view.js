(function (root) {
  "use strict";
  // The first tab no longer shows health/magic/stamina or any text labels; it shows only the item
  // cards (inventory-view.js). This module keeps the legacy #quick-slots list renderer, which the
  // page tests use to exercise the store/protocol slot behaviour. In production the container is
  // absent (index.html has no #quick-slots), so render() is a no-op there.
  function sameSlots(a, b) {
    if (!a || !b || !a.available || !b.available) return !!(a && a.available) === !!(b && b.available);
    return a.version === b.version && a.activeIndex === b.activeIndex && a.slots.every(function (item, i) {
      const other = b.slots[i];
      return item === other || !!item && !!other && item.instanceId === other.instanceId && item.itemId === other.itemId && item.name === other.name && item.rarity === other.rarity && item.amount === other.amount && item.stackable === other.stackable && item.icon === other.icon;
    });
  }

  function render(state, onUse) {
    const container = document.getElementById("quick-slots");
    if (!container) return;
    const previous = container._quickSlotState;
    const quickSlotsChanged = !previous || !sameSlots(previous.quickSlots, state.quickSlots) || previous.onUse !== onUse;
    const available = state.quickSlots && state.quickSlots.available;
    if (quickSlotsChanged) container.replaceChildren();
    if (quickSlotsChanged) for (let i = 0; i < 6; i++) {
      const cell = document.createElement("button");
      cell.type = "button";
      cell.className = "quick-slot" + (available && state.quickSlots.activeIndex === i ? " active" : "");
      const number = document.createElement("span");
      number.className = "slot-number";
      number.textContent = String(i + 1);
      const text = document.createElement("span");
      const item = available && state.quickSlots.slots[i];
      cell.disabled = !item || !item.instanceId || !item.itemId || !onUse;
      if (!cell.disabled) cell.onclick = function () { onUse(i, item, state.quickSlots.version); };
      text.textContent = !available ? "Unavailable" : item ? item.name + " × " + item.amount : "Empty";
      cell.append(number, text);
      if (item && item.icon) {
        const icon = document.createElement("img");
        icon.className = "slot-icon";
        icon.alt = "";
        icon.src = item.icon;
        cell.append(icon);
      }
      container.append(cell);
    }
    container._quickSlotState = { quickSlots: state.quickSlots, onUse: onUse };
  }
  root.DDView = { render: render };
})(window);
