(function (root) {
  "use strict";
  // Journal view: the bottom screen is the game's journal. The gothic frame (Main-Journal-Panel) is
  // the container background, the top-row tab icons (inventory, resources, player, journal) sit in
  // its windows and the content fills the centre. The journal main tab (goblet) carries the game's
  // sub-tab row under the top tabs: active quests, completed quests and map. The frame and tab
  // icons arrive at runtime from the plugin, so this view only paints them and switches the visible
  // section; the layout is entirely in CSS.
  const DEFAULT_TAB = "inventory";
  const JOURNAL_TAB = "journal";
  // The game opens the journal on the Map sub-tab (Select), so that is the initial sub-tab.
  const DEFAULT_SUBTAB = "map";
  let activeTab = DEFAULT_TAB;
  let activeSubTab = DEFAULT_SUBTAB;
  let lastJournal = null;
  let bound = false;

  function tabs() { return document.querySelectorAll(".journal-tab"); }
  function subtabButtons() { return document.querySelectorAll(".journal-subtab"); }

  // Each top tab has a neutral sprite ("backpack", "inventory", "quest") and, when the game provides
  // one, a separate active sprite ("<id>-active" — the game's "* selected" art shown on the current
  // tab). Paint the matching sprite for the tab state; if the active sprite is missing (older
  // plugin) keep the neutral sprite and let CSS apply a brightness fallback.
  function applyTabButton(button, sprites, on) {
    button.classList.toggle("on", on);
    const base = sprites[button.dataset.icon];
    const active = sprites[button.dataset.icon + "-active"];
    const icon = on && active ? active : base;
    const img = button.querySelector(".journal-tab-icon");
    if (iconChanged(img, icon)) setIcon(img, icon);
    button.classList.toggle("active-fallback", !!on && !active);
  }

  // Switch the journal sub-tab: highlight its button, show the matching panel (quests or map) and
  // tell the quest view which list to draw. The map canvas has no size while hidden, so re-render
  // it once it becomes visible.
  function showSubTab(subtab) {
    activeSubTab = subtab;
    for (const button of subtabButtons()) button.classList.toggle("on", button.dataset.subtab === subtab);
    const mapPanel = document.getElementById("map");
    const questsPanel = document.getElementById("quests");
    if (mapPanel) mapPanel.hidden = subtab !== "map";
    if (questsPanel) questsPanel.hidden = subtab === "map";
    if (root.DDQuestView && root.DDQuestView.setSubTab) root.DDQuestView.setSubTab(subtab);
    if (lastJournal) render(lastJournal);
    if (subtab === "map" && root.DDMapView) root.DDMapView.render();
  }

  // Switch the main tab and its visible section. Only the journal main tab shows the sub-tab row;
  // the inventory, resources and player tabs keep the full content opening.
  function showTab(tab) {
    activeTab = tab;
    const journalEl = document.getElementById("journal");
    const isJournal = tab === JOURNAL_TAB;
    if (journalEl && journalEl.classList) journalEl.classList.toggle("subtabs-open", isJournal);
    const sprites = lastJournal && lastJournal.sprites ? lastJournal.sprites : {};
    for (const button of tabs()) applyTabButton(button, sprites, button.dataset.tab === tab);
    const inventory = document.getElementById("inventory");
    const resources = document.getElementById("resources");
    const playerPanel = document.getElementById("player");
    const mapPanel = document.getElementById("map");
    const questsPanel = document.getElementById("quests");
    if (inventory) inventory.hidden = tab !== "inventory";
    if (resources) resources.hidden = tab !== "resources";
    if (playerPanel) playerPanel.hidden = tab !== "player";
    const bar = document.getElementById("journal-subtabs");
    if (bar) bar.hidden = !isJournal;
    if (!isJournal) {
      if (mapPanel) mapPanel.hidden = true;
      if (questsPanel) questsPanel.hidden = true;
      return;
    }
    showSubTab(activeSubTab);
  }

  function bind() {
    if (bound) return;
    bound = true;
    for (const button of tabs()) {
      button.addEventListener("click", function () { showTab(button.dataset.tab); });
    }
    for (const button of subtabButtons()) {
      button.addEventListener("click", function () { showSubTab(button.dataset.subtab); });
    }
  }

  // English fallbacks for the two section captions. The plugin sends the game's localized strings
  // in journal.labels; empty strings mean "no data", so the page keeps these constants.
  const FALLBACK_SPELLS = "Spells";
  const FALLBACK_USABLES = "Usables";

  function setIcon(img, src) {
    if (iconChanged(img, src)) img.src = src;
  }
  function iconChanged(img, src) {
    return !!(img && src && img.getAttribute("src") !== src);
  }
  function setBackground(el, src) {
    if (!el) return;
    if ((el._journalBg || "") === (src || "")) return;
    el._journalBg = src || "";
    el.style.backgroundImage = src ? "url('" + src + "')" : "";
  }

  function render(journal) {
    if (!journal) return;
    lastJournal = journal;
    bind();
    const el = document.getElementById("journal");
    if (el) {
      const frame = journal.sprites && journal.sprites.frame;
      if (frame && el._frameSrc !== frame) { el._frameSrc = frame; el.style.backgroundImage = "url('" + frame + "')"; }
    }
    const sprites = journal.sprites || {};
    // The Resources tab uses the same game paper sprite as the quest panels (journal asset
    // "panel"), set inline as background-image; CSS stretches it across the frame opening and
    // clips it to the opening's rounded corners.
    setBackground(document.getElementById("resources"), sprites.panel);
    // The map viewport uses the same DarkPaperPanel sprite as its mask: in game Map_MASK (mapPanel)
    // clips Map_Full with this sprite's alpha and shows the dark paper behind the map. The map view
    // keeps it as the primary mask, falling back to map_incomplete or the rounded rectangle.
    if (root.DDMapView && root.DDMapView.setPanelSprite) root.DDMapView.setPanelSprite(sprites.panel);
    for (const button of tabs()) {
      applyTabButton(button, sprites, button.dataset.tab === activeTab);
    }
    // Journal sub-tab icons and backgrounds: the active tab uses DarkPaperPanel_Highlight, the
    // others DarkPaperButton_Disabled; the icon sprites are IconQuest / IconQuestComplete / IconMap.
    // The sub-tab row sits under the content backing (paper panel / map), so the panel covers its
    // lower edge as in the game.
    for (const button of subtabButtons()) {
      const on = button.dataset.subtab === activeSubTab;
      button.classList.toggle("on", on);
      const icon = sprites[button.dataset.icon];
      const img = button.querySelector(".journal-subtab-icon");
      if (iconChanged(img, icon)) setIcon(img, icon);
      const bg = button.querySelector(".journal-subtab-bg");
      setBackground(bg, on ? sprites["subtab-highlight"] : sprites.row);
    }
    // Section captions: the game's localized strings, or the English fallback when absent.
    const labels = journal.labels || {};
    const spellCaption = document.getElementById("spell-caption");
    if (spellCaption) spellCaption.textContent = labels.spells || FALLBACK_SPELLS;
    const itemCaption = document.getElementById("item-caption");
    if (itemCaption) itemCaption.textContent = labels.usables || FALLBACK_USABLES;
  }

  root.DDJournalView = { render: render, showTab: showTab, showSubTab: showSubTab };
})(window);
