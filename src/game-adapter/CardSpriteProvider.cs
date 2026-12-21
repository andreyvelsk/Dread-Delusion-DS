using System.Collections.Generic;
using DreadDelusionCompanion.Domain;
using UnityEngine;
using UnityEngine.UI;

namespace DreadDelusionCompanion.GameAdapter;

/// <summary>
/// Extracts the inventory-card UI sprites from <see cref="DelusionCharPanels"/>.
/// <para>
/// The reference is the game's <b>equipment page</b> (<c>equipmentPanel</c>), the 2x3 quick-use
/// grid (<c>Tab3_UsablesNew</c>), which is what the companion's first tab mirrors (the earlier
/// inventory-page source produced the wrong slot art). Three static sprites are read from the first
/// cell (<c>itemSlot_*</c>):
/// </para>
/// <list type="bullet">
/// <item><description><c>slot</c> — the cell background <c>testButton</c> (70x70, Sliced) on the cell <see cref="Image"/>.</description></item>
/// <item><description><c>slot-active</c> — the active-cell highlight <c>testButton_Selected</c> (70x70, Sliced) from the cell <see cref="Button"/>'s <c>SpriteSwap</c> selected sprite.</description></item>
/// <item><description><c>placeholder</c> — the empty-cell placeholder <c>IconUsable</c> (the sub-category tab icon) on the cell's child <c>icon*</c> image, shown semi-transparent.</description></item>
/// </list>
/// <para>
/// The spell row of the same page (the <c>Tab2_Spells</c> grid) contributes two more sprites, read
/// from the spell cells' child <c>icon*</c> images:
/// </para>
/// <list type="bullet">
/// <item><description><c>spell-placeholder</c> — the empty unlocked spell cell's placeholder <c>IconSpells</c> (<c>ICONS_25pix</c>, 25x25), shown semi-transparent.</description></item>
/// <item><description><c>spell-locked</c> — the locked (not yet unlocked by the Casting skill) spell cell's cross <c>EmblemCross</c> (<c>ICONS_40pix</c>, 40x40), shown faint over the dimmed cell.</description></item>
/// </list>
/// <para>
/// The art is static for a given game context, so the sprites are extracted once and cached;
/// unlike the map there is no dynamic state.
/// </para>
/// </summary>
internal sealed class CardSpriteProvider
{
    /// <summary>Optional one-shot diagnostic sink (set by the plugin) for confirming extraction.</summary>
    internal static System.Action<string>? Log;

    private CardSnapshot? _assets;
    private int _contextId;
    private bool _errorLogged;

    public void Clear() { _assets = null; _contextId = 0; _errorLogged = false; }

    /// <summary>
    /// Returns the cached card assets, extracting them on first access (or when the game context
    /// changes). Returns <c>null</c> when the slot sprite is unavailable (e.g. the equipment page
    /// has not been built yet).
    /// </summary>
    public CardSnapshot? TryRead(DelusionCharPanels panels, int contextId)
    {
        if (_assets != null && _contextId == contextId) return _assets;
        try
        {
            var sprites = ReadSprites(panels.equipmentPanel);
            if (sprites == null || sprites.Count == 0) return null;
            _assets = new CardSnapshot(sprites);
            _contextId = contextId;
            Log?.Invoke($"[CARDASSET] sprites=[{string.Join(",", sprites.ConvertAll(asset => asset.Id))}]");
            return _assets;
        }
        catch (System.Exception e)
        {
            if (!_errorLogged) { _errorLogged = true; Log?.Invoke("[CARDASSET] read failed: " + e.Message); }
            return null;
        }
    }

    /// <summary>
    /// Reads the card sprites from the first <c>itemSlot_*</c> cell under
    /// <paramref name="equipmentPanel"/>. Every cell shares the same art, so one cell is enough.
    /// The <c>slot</c> sprite is required; <c>slot-active</c> and <c>placeholder</c> are added only
    /// when found (a partial snapshot is never returned when the slot itself is missing). The two
    /// spell-row sprites (<c>spell-placeholder</c>, <c>spell-locked</c>) are read from the spell
    /// grid (<c>Tab2_Spells</c>) on the same page and are likewise optional.
    /// </summary>
    private static List<CardAsset>? ReadSprites(GameObject? equipmentPanel)
    {
        try
        {
            if (equipmentPanel == null) return null;
            var images = equipmentPanel.GetComponentsInChildren<Image>(true);
            foreach (var image in images)
            {
                if (image == null) continue;
                var go = image.gameObject;
                if (go == null || !go.name.StartsWith("itemSlot_")) continue;
                var slot = ReadSprite(image.sprite, out _, out _);
                if (slot == null) return null;
                var sprites = new List<CardAsset> { new("slot", slot) };
                var active = ReadSelectedSprite(go);
                if (active != null) sprites.Add(new CardAsset("slot-active", active));
                var placeholder = ReadPlaceholder(go);
                if (placeholder != null) sprites.Add(new CardAsset("placeholder", placeholder));
                // Spell row: the empty-cell placeholder (IconSpells) on an unlocked SpellSlot_* cell
                // and the locked-cell cross (EmblemCross) on a DummySpell_* cell.
                var spellPlaceholder = ReadGridCellIcon(images, "SpellSlot_");
                if (spellPlaceholder != null) sprites.Add(new CardAsset("spell-placeholder", spellPlaceholder));
                var spellLocked = ReadGridCellIcon(images, "DummySpell_");
                if (spellLocked != null) sprites.Add(new CardAsset("spell-locked", spellLocked));
                return sprites;
            }
            return null;
        }
        catch { return null; }
    }

    /// <summary>
    /// Reads the sprite of the child <c>icon*</c> image of the first grid cell whose GameObject name
    /// starts with <paramref name="cellPrefix"/>. Used for the spell grid: <c>SpellSlot_</c> cells
    /// carry the placeholder <c>IconSpells</c>, <c>DummySpell_</c> cells carry the locked cross
    /// <c>EmblemCross</c>. Returns <c>null</c> when no such cell or child icon is found.
    /// </summary>
    private static string? ReadGridCellIcon(Image[] images, string cellPrefix)
    {
        try
        {
            foreach (var image in images)
            {
                if (image == null) continue;
                var go = image.gameObject;
                if (go == null || !go.name.StartsWith(cellPrefix)) continue;
                var icon = ReadPlaceholder(go);
                if (icon != null) return icon;
            }
            return null;
        }
        catch { return null; }
    }

    /// <summary>
    /// Reads the active-cell highlight sprite from the cell <see cref="Button"/>'s
    /// <c>SpriteSwap</c> selected sprite (<c>testButton_Selected</c>). Returns <c>null</c> when the
    /// cell has no button or no selected sprite.
    /// </summary>
    private static string? ReadSelectedSprite(GameObject cell)
    {
        try
        {
            var button = cell.GetComponent<Button>();
            if (button == null) return null;
            return ReadSprite(button.spriteState.selectedSprite, out _, out _);
        }
        catch { return null; }
    }

    /// <summary>
    /// Reads the empty-cell placeholder sprite from the cell's child <c>icon*</c> image
    /// (<c>IconUsable</c>, the same icon as the equipment sub-category tab). Returns <c>null</c>
    /// when no such child image is found.
    /// </summary>
    private static string? ReadPlaceholder(GameObject cell)
    {
        try
        {
            var images = cell.GetComponentsInChildren<Image>(true);
            foreach (var image in images)
            {
                if (image == null || image.gameObject == cell) continue;
                if (!image.gameObject.name.StartsWith("icon")) continue;
                return ReadSprite(image.sprite, out _, out _);
            }
            return null;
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
