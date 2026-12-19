(function () {
  "use strict";
  const store = window.DDStore.create(window.DDView.render);
  window.DDView.render({ status: "waiting", resources: null, reason: "" });
  window.DDBridge.connect(store);
})();
