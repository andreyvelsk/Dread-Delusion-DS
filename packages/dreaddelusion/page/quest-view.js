(function (root) {
  "use strict";
  // Quest journal view: the journal's active/completed sub-tabs mirror the in-game quest pages. The
  // left panel lists the quests for the current sub-tab (icon + title, in the game's order) and the
  // right panel shows the selected quest's title and description. The data arrives as quest_state
  // (active quests and completed quests); static game paper sprite arrives in the journal asset
  // group ("panel"). The title and description sit directly on the common panel background (no
  // title-bar or description frame asset). The selected quest is marked by a red background behind
  // its icon (as in the game); new elements add no CSS borders/frames. Until the sprite lands the
  // CSS tokens show through.
  const HIGHLIGHT_COLOR = "FF251A";
  const EMPTY_ACTIVE = "No active quests";
  const EMPTY_COMPLETED = "No completed quests";
  const UNAVAILABLE = "Quest journal unavailable";
  let state = null;
  let journal = null;
  let subTab = "active";
  const selected = { active: null, completed: null };
  let listSignature = null;
  let listSubTab = null;
  let listSelected = null;

  // The game's descriptions use a tiny TMP subset: <br>, <#RRGGBB>...</color> (also
  // <color=#RRGGBB>) and the highlighted colour. Parse into text runs and line breaks; unknown tags
  // are dropped and all text is rendered through textContent, so markup can never inject HTML.
  function parseMarkup(input) {
    const text = typeof input === "string" ? input : "";
    const tokens = [];
    let color = null;
    let buffer = "";
    function flush() {
      if (!buffer) return;
      tokens.push(color ? { text: buffer, color: color.toUpperCase() } : { text: buffer });
      buffer = "";
    }
    let i = 0;
    while (i < text.length) {
      const lt = text.indexOf("<", i);
      if (lt < 0) { buffer += text.slice(i); break; }
      if (lt > i) buffer += text.slice(i, lt);
      const gt = text.indexOf(">", lt + 1);
      if (gt < 0) { buffer += text.slice(lt); break; }
      const tag = text.slice(lt, gt + 1);
      const lower = tag.toLowerCase();
      if (lower === "<br>" || lower === "<br/>" || lower === "<br />") {
        flush();
        tokens.push({ br: true });
      } else if (lower === "</color>") {
        flush();
        color = null;
      } else {
        const shortColor = /^<#([0-9a-fA-F]{6})>$/.exec(tag);
        const longColor = /^<color=#([0-9a-fA-F]{6})>$/i.exec(tag);
        if (shortColor || longColor) {
          flush();
          color = (shortColor ? shortColor[1] : longColor[1]).toUpperCase();
        }
        // Any other TMP tag is ignored.
      }
      i = gt + 1;
    }
    flush();
    return tokens;
  }

  function plainText(input) {
    return parseMarkup(input).map(function (token) { return token.br ? " " : token.text; }).join("").replace(/\s+/g, " ").trim();
  }

  function setBackground(el, sprite) {
    if (!el) return;
    if ((el._questBg || "") === (sprite || "")) return;
    el._questBg = sprite || "";
    el.style.backgroundImage = sprite ? "url('" + sprite + "')" : "";
  }

  function renderDetail(quest) {
    const detail = document.getElementById("quest-detail-panel");
    const title = document.getElementById("quest-detail-title");
    const desc = document.getElementById("quest-detail-desc");
    if (!detail || !title || !desc) return;
    if (!quest) {
      detail.hidden = true;
      title.textContent = "";
      desc.replaceChildren();
      return;
    }
    detail.hidden = false;
    title.textContent = plainText(quest.title);
    desc.replaceChildren();
    const tokens = parseMarkup(quest.description);
    if (tokens.length === 0) {
      const span = document.createElement("span");
      span.textContent = "";
      desc.append(span);
      return;
    }
    for (const token of tokens) {
      if (token.br) {
        const br = document.createElement("br");
        desc.append(br);
        continue;
      }
      const span = document.createElement("span");
      span.textContent = token.text;
      if (token.color) {
        if (token.color === HIGHLIGHT_COLOR) span.className = "quest-mark";
        else span.style.color = "#" + token.color;
      }
      desc.append(span);
    }
  }

  // Selection is just the row highlight/aria state; the row nodes stay in place so the list keeps
  // its manual scroll position (rebuilding the rows on a tap made the list jump).
  function applySelection(list, selectedId) {
    for (let i = 0; i < list.children.length; i++) {
      const row = list.children[i];
      const active = row.dataset.questId === selectedId;
      row.className = "quest-row" + (active ? " on" : "");
      row.setAttribute("aria-selected", active ? "true" : "false");
    }
  }

  function renderList(quests, sprites) {
    const list = document.getElementById("quest-list");
    const empty = document.getElementById("quest-empty");
    if (!list || !empty) return;
    const available = !!(state && state.available);
    const items = available && Array.isArray(quests) ? quests : [];
    if (items.length === 0) {
      if (available) empty.textContent = subTab === "completed" ? EMPTY_COMPLETED : EMPTY_ACTIVE;
      else empty.textContent = (state && state.reason) ? String(state.reason) : UNAVAILABLE;
      empty.hidden = false;
      list.hidden = true;
      list.replaceChildren();
      listSignature = null;
      listSubTab = null;
      listSelected = null;
      selected[subTab] = null;
      renderDetail(null);
      return;
    }
    empty.hidden = true;
    list.hidden = false;
    if (!items.some(function (quest) { return quest.id === selected[subTab]; })) selected[subTab] = items[0].id;
    const selectedId = selected[subTab];
    const fallbackIcon = sprites["subtab-active"] || sprites.quests || "";
    const signature = JSON.stringify({
      subTab: subTab,
      available: available,
      fallbackIcon: fallbackIcon,
      quests: items.map(function (quest) { return [quest.id, quest.title, quest.description, quest.icon]; })
    });
    if (signature !== listSignature) {
      listSignature = signature;
      const previousSubTab = listSubTab;
      const previousScroll = list.scrollTop || 0;
      list.replaceChildren();
      for (const quest of items) {
        const active = quest.id === selectedId;
        const row = document.createElement("button");
        row.type = "button";
        row.className = "quest-row" + (active ? " on" : "");
        row.dataset.questId = quest.id;
        row.setAttribute("role", "option");
        row.setAttribute("aria-selected", active ? "true" : "false");
        const iconBox = document.createElement("span");
        iconBox.className = "quest-row-icon-box";
        const iconSrc = quest.icon || fallbackIcon;
        if (iconSrc) {
          const icon = document.createElement("img");
          icon.className = "quest-row-icon" + (quest.icon ? "" : " fallback");
          icon.alt = "";
          icon.src = iconSrc;
          iconBox.append(icon);
        }
        row.append(iconBox);
        const label = document.createElement("span");
        label.className = "quest-row-title";
        label.textContent = plainText(quest.title);
        row.append(label);
        // Keep the tapped button from taking focus (the browser can scroll a focused row into
        // view); click still selects and touch panning still scrolls the list.
        row.onmousedown = function (event) { if (event && event.preventDefault) event.preventDefault(); };
        row.onclick = function () {
          if (selected[subTab] === quest.id) return;
          selected[subTab] = quest.id;
          render(state, journal);
        };
        list.append(row);
      }
      listSubTab = subTab;
      listSelected = selectedId;
      // Preserve the manual scroll across data refreshes of the same list; a sub-tab switch
      // starts its list at the top.
      const nextScroll = previousSubTab === subTab ? previousScroll : 0;
      if ((list.scrollTop || 0) !== nextScroll) list.scrollTop = nextScroll;
    } else if (listSelected !== selectedId) {
      applySelection(list, selectedId);
      listSelected = selectedId;
    }
    const selectedIdNow = selected[subTab];
    const selectedQuest = items.find(function (quest) { return quest.id === selectedIdNow; }) || items[0];
    renderDetail(selectedQuest);
  }

  function render(nextState, nextJournal) {
    state = nextState || null;
    journal = nextJournal || null;
    const sprites = (journal && journal.sprites) || {};
    setBackground(document.getElementById("quest-list-panel"), sprites.panel);
    setBackground(document.getElementById("quest-detail-panel"), sprites.panel);
    const list = state && subTab === "completed" ? (state.completed || []) : (state && state.quests ? state.quests : []);
    renderList(list, sprites);
  }

  // Switch between the active and completed quest lists (called by the journal sub-tabs).
  function setSubTab(name) {
    const next = name === "completed-quests" ? "completed" : "active";
    if (next === subTab) return;
    subTab = next;
    if (state) render(state, journal);
  }

  root.DDQuestView = {
    render: render,
    setSubTab: setSubTab,
    parseMarkup: parseMarkup,
    plainText: plainText,
    currentSubTab: function () { return subTab; }
  };
})(window);
