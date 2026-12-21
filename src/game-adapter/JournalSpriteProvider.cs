using System.Collections.Generic;
using DreadDelusionCompanion.Domain;
using UnityEngine;
using UnityEngine.UI;

namespace DreadDelusionCompanion.GameAdapter;

/// <summary>
/// Extracts the journal UI sprites (the gothic frame and the two tab icons) from
/// <see cref="DelusionCharPanels"/>.
/// <para>
/// The frame is <c>Main-Journal-Panel</c> (413x336) on the <c>mainPanel</c> image; the tab icons are
/// the game's top-row tab sprites <c>mainTabButtons[1]</c> (Equipment, sword) and
/// <c>mainTabButtons[3]</c> (Quests, goblet). The art is static for a given game context, so the
/// sprites are extracted once and cached; unlike the map there is no dynamic state.
/// </para>
/// </summary>
internal sealed class JournalSpriteProvider
{
    // The game's top-row tabs, keyed by the page's tab id: 1 = Equipment (sword -> resources),
    // 3 = Quests (goblet -> map). The two companion tabs map onto these two sprites.
    private static readonly (int Index, string Id)[] TabMap = { (1, "inventory"), (3, "quest") };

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
                tabs.Add(new JournalTabAsset(id, icon));
            }
            if (tabs.Count == 0) return null;
            _assets = new JournalSnapshot(frame, frameWidth, frameHeight, tabs);
            _contextId = contextId;
            Log?.Invoke($"[JOURNALASSET] frame={frameWidth}x{frameHeight} tabs=[{string.Join(",", tabs.ConvertAll(tab => tab.Id))}]");
            return _assets;
        }
        catch { return null; }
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

    private static string? ReadSprite(Sprite? sprite, out int width, out int height)
    {
        width = 0;
        height = 0;
        if (sprite == null) return null;
        var rgba = SpritePixelReader.TryRead(sprite, out width, out height);
        return rgba == null ? null : PngEncoder.DataUrl(width, height, rgba, System.IO.Compression.CompressionLevel.Optimal);
    }
}
