(function (root) {
  "use strict";
  // Journal view: the bottom screen is the game's journal. The gothic frame (Main-Journal-Panel) is
  // the container background, the two tab icons sit in its top windows and the content (resources /
  // map) fills the centre. The frame and tab sprites arrive at runtime from the plugin, so this view
  // only paints them and switches the visible section; the layout is entirely in CSS.
  const DEFAULT_TAB = "resources";
  let activeTab = DEFAULT_TAB;
  let bound = false;

  function tabs() { return document.querySelectorAll(".journal-tab"); }
  function panels() { return document.querySelectorAll(".journal-content .tab"); }

  // Switch the visible section and highlight its tab. The map canvas has no size while its tab is
  // hidden, so re-render it once it becomes visible (its view keeps the last map snapshot).
  function showTab(tab) {
    activeTab = tab;
    for (const button of tabs()) button.classList.toggle("on", button.dataset.tab === tab);
    for (const panel of panels()) panel.hidden = panel.id !== tab;
    if (tab === "map" && root.DDMapView) root.DDMapView.render();
  }

  function bind() {
    if (bound) return;
    bound = true;
    for (const button of tabs()) {
      button.addEventListener("click", function () { showTab(button.dataset.tab); });
    }
  }

  // English fallbacks for the two section captions. The plugin sends the game's localized strings
  // in journal.labels; empty strings mean "no data", so the page keeps these constants.
  const FALLBACK_SPELLS = "Spells";
  const FALLBACK_USABLES = "Usables";

  function render(journal) {
    if (!journal) return;
    bind();
    const el = document.getElementById("journal");
    if (el) {
      const frame = journal.sprites && journal.sprites.frame;
      if (frame && el._frameSrc !== frame) { el._frameSrc = frame; el.style.backgroundImage = "url('" + frame + "')"; }
    }
    for (const button of tabs()) {
      const icon = journal.sprites && journal.sprites[button.dataset.icon];
      const img = button.querySelector(".journal-tab-icon");
      if (icon && img && img.getAttribute("src") !== icon) img.src = icon;
      button.classList.toggle("on", button.dataset.tab === activeTab);
    }
    // Section captions: the game's localized strings, or the English fallback when absent.
    const labels = journal.labels || {};
    const spellCaption = document.getElementById("spell-caption");
    if (spellCaption) spellCaption.textContent = labels.spells || FALLBACK_SPELLS;
    const itemCaption = document.getElementById("item-caption");
    if (itemCaption) itemCaption.textContent = labels.usables || FALLBACK_USABLES;
  }

  root.DDJournalView = { render: render, showTab: showTab };
})(window);
