(function (root) {
  "use strict";
  const labels = { waiting: "Ожидание игры", loading: "Подключено, загрузка ресурсов", ready: "Ресурсы доступны", unavailable: "Ресурсы недоступны", protocol_error: "Ошибка протокола или несовместимая версия" };
  function render(state) {
    const status = document.getElementById("status");
    status.textContent = labels[state.status] + (state.reason ? ": " + state.reason : "");
    status.dataset.state = state.status;
    for (const name of ["health", "magic", "stamina"]) {
      const row = document.querySelector('[data-resource="' + name + '"]');
      const value = state.resources && state.resources[name];
      row.querySelector(".value").textContent = value ? Math.round(value.current).toLocaleString("en-US") + "/" + Math.round(value.max).toLocaleString("en-US") : "—/—";
      row.querySelector(".fill").style.width = value ? Math.min(100, Math.max(0, value.current / value.max * 100)) + "%" : "0%";
    }
  }
  root.DDView = { render: render };
})(window);
