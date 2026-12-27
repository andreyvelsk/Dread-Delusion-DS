using System.Collections.Generic;
using DreadDelusionCompanion.Domain;
using UnityEngine;
using UnityEngine.UI;

namespace DreadDelusionCompanion.GameAdapter;

/// <summary>
/// Extracts the journal UI sprites (the gothic frame and the tab icons) from
/// <see cref="DelusionCharPanels"/>.
/// <para>
/// The frame is <c>Main-Journal-Panel</c> (413x336) on the <c>mainPanel</c> image; the tab icons are
/// the game's top-row tab sprites <c>mainTabButtons[0]</c> (Inventory, backpack),
/// <c>mainTabButtons[1]</c> (Equipment, sword), <c>mainTabButtons[2]</c> (Character, skull) and
/// <c>mainTabButtons[3]</c> (Quests, goblet). Each button's normal <see cref="Image"/> sprite is the
/// neutral art (<c>* neutral</c>); the active tab is non-interactable and the game's Button
/// SpriteSwap shows the selected art (<c>* selected</c>) from <c>disabledSprite</c> (the same
/// sprite is also set as <c>selectedSprite</c>). The art is static for a given game context, so the
/// sprites are extracted once and cached; unlike the map there is no dynamic state.
/// </para>
/// </summary>
internal sealed class JournalSpriteProvider
{
    // The game's top-row tabs in game index order, keyed by the page's tab id:
    // 0 = Inventory (backpack -> backpack), 1 = Equipment (sword -> resources),
    // 2 = Character (skull -> player), 3 = Quests (goblet -> journal). The journal main tab
    // carries the sub-tabs below.
    private static readonly (int Index, string Id)[] TabMap = { (0, "backpack"), (1, "inventory"), (2, "player"), (3, "quest") };

    // The journal sub-tab icons, in the game's order: Active quests (tab 1), Completed quests
    // (tab 2) and Map (tab 3). They are resolved from the item sprite database by sprite name.
    private static readonly (string Id, string SpriteName)[] SubTabMap =
    {
        ("subtab-active", "IconQuest"),
        ("subtab-completed", "IconQuestComplete"),
        ("subtab-map", "IconMap")
    };

    // Quest-tab / journal decor sprites resolved from the game's art, keyed by the page's asset id.
    private static readonly (string Id, string SpriteName)[] DecorMap =
    {
        ("panel", "DarkPaperPanel"),
        ("side-panel", "Side-Journal-Panel"),
        ("title-bar", "DarkPaperButton"),
        ("highlight", "DarkPaperHighlight"),
        ("row", "DarkPaperButton_Disabled"),
        ("subtab-highlight", "DarkPaperPanel_Highlight")
    };

    /// <summary>Optional one-shot diagnostic sink (set by the plugin) for confirming extraction.</summary>
    internal static System.Action<string>? Log;

    private JournalSnapshot? _assets;
    private int _contextId;

    public void Clear() { _assets = null; _contextId = 0; }

    /// <summary>
    /// Returns the cached journal assets, extracting them on first access (or when the game context
    /// changes). Returns <c>null</c> when the frame or both tab sprites are unavailable.
    /// </summary>
    public JournalSnapshot? TryRead(DelusionCharPanels panels, int contextId)
    {
        if (_assets != null && _contextId == contextId) return _assets;
        try
        {
            var frame = ReadImage(panels.mainPanel, out int frameWidth, out int frameHeight);
            if (frame == null || frameWidth <= 0 || frameHeight <= 0) return null;
            var tabs = new List<JournalTabAsset>();
            var buttons = panels.mainTabButtons;
            foreach (var (index, id) in TabMap)
            {
                if (buttons == null || index < 0 || index >= buttons.Length) continue;
                var icon = ReadButton(buttons[index]);
                if (icon == null) continue;
                var activeIcon = ReadActiveButton(buttons[index]);
                tabs.Add(new JournalTabAsset(id, icon, activeIcon));
            }
            if (tabs.Count == 0) return null;
            // Journal sub-tabs: the active quests, completed quests and map icons, in game order.
            var subTabs = new List<JournalTabAsset>();
            foreach (var (id, spriteName) in SubTabMap)
            {
                var icon = ReadDatabaseSprite(spriteName);
                if (icon != null) subTabs.Add(new JournalTabAsset(id, icon));
            }
            var decor = ReadDecor(panels);
            _assets = new JournalSnapshot(frame, frameWidth, frameHeight, tabs, decor, subTabs);
            _contextId = contextId;
            Log?.Invoke($"[JOURNALASSET] frame={frameWidth}x{frameHeight} tabs=[{string.Join(",", tabs.ConvertAll(tab => tab.Id))}] active=[{string.Join(",", tabs.FindAll(tab => !string.IsNullOrEmpty(tab.ActiveIcon)).ConvertAll(tab => tab.ActiveId))}] subtabs=[{string.Join(",", subTabs.ConvertAll(tab => tab.Id))}] decor=[{string.Join(",", decor.ConvertAll(asset => asset.Id))}]");
            return _assets;
        }
        catch { return null; }
    }

    /// <summary>
    /// Reads a sprite from <c>DelusionItemDatabase.instance.ReturnSprite</c> and encodes it as a PNG
    /// data URL. Returns <c>null</c> when the database or sprite is unavailable.
    /// </summary>
    private static string? ReadDatabaseSprite(string key)
    {
        try
        {
            var database = DelusionItemDatabase.instance;
            var sprite = database?.ReturnSprite(key);
            return ReadSprite(sprite, out _, out _);
        }
        catch { return null; }
    }

    /// <summary>
    /// Scans the journal panel roots for the decor images (panel background, side panel, title bar,
    /// highlight, row background) and encodes each found sprite once. Missing sprites are skipped.
    /// </summary>
    private static List<JournalTabAsset> ReadDecor(DelusionCharPanels panels)
    {
        var result = new List<JournalTabAsset>();
        try
        {
            var roots = new[] { panels.mainPanel, panels.sidePanel, panels.journalContainer, panels.subcatBotParent };
            var found = new Dictionary<string, Image>(StringComparer.Ordinal);
            foreach (var root in roots)
            {
                if (root == null) continue;
                Image[] images;
                try { images = root.GetComponentsInChildren<Image>(true); }
                catch { continue; }
                if (images == null) continue;
                foreach (var image in images)
                {
                    if (image == null) continue;
                    var sprite = image.sprite;
                    if (sprite == null) continue;
                    var name = sprite.name;
                    if (string.IsNullOrEmpty(name)) continue;
                    if (!found.ContainsKey(name)) found[name] = image;
                }
            }
            foreach (var (id, spriteName) in DecorMap)
            {
                if (!found.TryGetValue(spriteName, out var image)) continue;
                var icon = ReadSprite(image.sprite, out _, out _);
                if (icon != null) result.Add(new JournalTabAsset(id, icon));
            }
        }
        catch { }
        return result;
    }

    private static string? ReadImage(GameObject? go, out int width, out int height)
    {
        width = 0;
        height = 0;
        try
        {
            if (go == null) return null;
            var image = go.GetComponent<Image>();
            if (image == null) image = go.GetComponentInChildren<Image>(true);
            return image == null ? null : ReadSprite(image.sprite, out width, out height);
        }
        catch { return null; }
    }

    private static string? ReadButton(Button? button)
    {
        try
        {
            if (button == null) return null;
            var image = button.targetGraphic as Image;
            if (image == null) image = button.gameObject.GetComponent<Image>();
            return image == null ? null : ReadSprite(image.sprite, out _, out _);
        }
        catch { return null; }
    }

    /// <summary>
    /// Reads the active-tab sprite from the button's SpriteSwap state: the game makes the current
    /// tab non-interactable, so the shown sprite is <c>disabledSprite</c> (<c>* selected</c>; the same
    /// sprite is also assigned to <c>selectedSprite</c>). Falls back to <c>selectedSprite</c> and
    /// returns <c>null</c> when the game only has the neutral tab art.
    /// </summary>
    private static string? ReadActiveButton(Button? button)
    {
        try
        {
            if (button == null) return null;
            var state = button.spriteState;
            return ReadSprite(state.disabledSprite, out _, out _)
                ?? ReadSprite(state.selectedSprite, out _, out _);
        }
        catch { return null; }
    }

    private static string? ReadSprite(Sprite? sprite, out int width, out int height)
    {
        width = 0;
        height = 0;
        if (sprite == null) return null;
        var rgba = SpritePixelReader.TryRead(sprite, out width, out height);
        return rgba == null ? null : PngEncoder.DataUrl(width, height, rgba, System.IO.Compression.CompressionLevel.Optimal);
    }
}
