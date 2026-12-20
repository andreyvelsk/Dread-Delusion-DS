(function (root) {
  "use strict";
  function connect(store) {
    if (!root.droiddeck) return;
    root.droiddeck.onMessage(function (line) { store.message(line); });
    root.droiddeck.onStatus(function (status) { store.bridgeStatus(status); });
  }
  root.DDBridge = { connect: connect, send: function (line) { return !!root.droiddeck && root.droiddeck.send(line); } };
})(window);
