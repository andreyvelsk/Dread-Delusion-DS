(function (root) {
  "use strict";
  const labels = { waiting: "Ожидание игры", loading: "Подключено, загрузка ресурсов", ready: "Ресурсы доступны", unavailable: "Ресурсы недоступны", protocol_error: "Ошибка протокола или несовместимая версия" };
  function sameSlots(a, b) {
    if (!a || !b || !a.available || !b.available) return !!(a && a.available) === !!(b && b.available);
    return a.version === b.version && a.activeIndex === b.activeIndex && a.slots.every(function (item, i) {
      const other = b.slots[i];
      return item === other || !!item && !!other && item.instanceId === other.instanceId && item.itemId === other.itemId && item.name === other.name && item.rarity === other.rarity && item.amount === other.amount && item.icon === other.icon;
    });
  }
  function render(state, onUse) {
    const status = document.getElementById("status");
    status.textContent = labels[state.status] + (state.reason ? ": " + state.reason : "");
    status.dataset.state = state.status;
    const container = document.getElementById("quick-slots");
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
      text.textContent = !available ? "Недоступно" : item ? item.name + " × " + item.amount : "Пусто";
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
    for (const name of ["health", "magic", "stamina"]) {
      const row = document.querySelector('[data-resource="' + name + '"]');
      const value = state.resources && state.resources[name];
      row.querySelector(".value").textContent = value ? Math.round(value.current).toLocaleString("en-US") + "/" + Math.round(value.max).toLocaleString("en-US") : "—/—";
      row.querySelector(".fill").style.width = value ? Math.min(100, Math.max(0, value.current / value.max * 100)) + "%" : "0%";
    }
  }
  root.DDView = { render: render };
})(window);
