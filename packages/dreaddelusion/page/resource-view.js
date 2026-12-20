(function (root) {
  "use strict";
  const labels = { waiting: "Ожидание игры", loading: "Подключено, загрузка ресурсов", ready: "Ресурсы доступны", unavailable: "Ресурсы недоступны", protocol_error: "Ошибка протокола или несовместимая версия" };
  const resourceNames = ["health", "magic", "stamina"];

  // Snapshot values arrive in discrete steps from the game's slow tick. The in-game
  // bars look smooth because they ease over several frames; we mirror that by easing
  // the displayed fill toward the latest target instead of snapping to it. This keeps
  // the bar continuous even when snapshots are sparse or rate-limited.
  const eased = {};
  let framePending = false;
  let lastFrame = 0;

  function now() { return root.performance && root.performance.now ? root.performance.now() : Date.now(); }
  function canAnimate() { return typeof root.requestAnimationFrame === "function"; }

  function sameSlots(a, b) {
    if (!a || !b || !a.available || !b.available) return !!(a && a.available) === !!(b && b.available);
    return a.version === b.version && a.activeIndex === b.activeIndex && a.slots.every(function (item, i) {
      const other = b.slots[i];
      return item === other || !!item && !!other && item.instanceId === other.instanceId && item.itemId === other.itemId && item.name === other.name && item.rarity === other.rarity && item.amount === other.amount && item.icon === other.icon;
    });
  }

  function applyFill(name) {
    const row = document.querySelector('[data-resource="' + name + '"]');
    const state = eased[name];
    if (!row || !state) return;
    const percent = state.max > 0 ? Math.min(100, Math.max(0, state.displayed / state.max * 100)) : 0;
    row.querySelector(".fill").style.width = percent + "%";
  }

  function step() {
    framePending = false;
    const time = now();
    const dt = Math.min(0.1, Math.max(0, (time - lastFrame) / 1000));
    lastFrame = time;
    let running = false;
    for (const name of resourceNames) {
      const state = eased[name];
      if (!state || state.displayed === state.target) continue;
      const delta = state.target - state.displayed;
      const threshold = state.max > 0 ? state.max * 0.001 : 0;
      if (Math.abs(delta) <= threshold) state.displayed = state.target;
      else { state.displayed += delta * Math.min(1, dt * 12); running = true; }
      applyFill(name);
    }
    if (running) schedule();
  }

  function schedule() {
    if (framePending || !canAnimate()) return;
    framePending = true;
    root.requestAnimationFrame(step);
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
    for (const name of resourceNames) {
      const row = document.querySelector('[data-resource="' + name + '"]');
      const value = state.resources && state.resources[name];
      row.querySelector(".value").textContent = value ? Math.round(value.current).toLocaleString("en-US") + "/" + Math.round(value.max).toLocaleString("en-US") : "—/—";
      if (!value) {
        // No data (waiting/loading/unavailable): reset instantly, there is nothing to ease.
        eased[name] = { displayed: 0, target: 0, max: 0 };
        applyFill(name);
        continue;
      }
      const previousValue = eased[name];
      if (!previousValue || !canAnimate()) {
        // First paint or no animation support: show the exact value right away.
        eased[name] = { displayed: value.current, target: value.current, max: value.max };
        applyFill(name);
      } else {
        previousValue.target = value.current;
        previousValue.max = value.max;
        if (previousValue.displayed === previousValue.target) applyFill(name);
        else schedule();
      }
    }
  }
  root.DDView = { render: render };
})(window);
