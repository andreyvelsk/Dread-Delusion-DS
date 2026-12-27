using System.Collections.Generic;
using DreadDelusionCompanion.Domain;
using UnityEngine;
using UnityEngine.UI;

namespace DreadDelusionCompanion.GameAdapter;

/// <summary>
/// Extracts the inventory-card UI sprites from <see cref="DelusionCharPanels"/>.
/// <para>
/// The card border is the inventory page's slot art (<c>inventoryPanel</c>, cells
/// <c>invSlot_*</c>): <c>DarkPaperHighlight</c> (70x70, Sliced), a transparent square with a thin
/// border, so the paper panel shows through the card interior as in the game. The earlier
/// equipment-page <c>testButton</c> source is opaque black and made the card look different from
/// the in-game journal cards.
/// </para>
/// <para>
/// The equipment page (<c>equipmentPanel</c>, the 2x3 quick-use grid <c>Tab3_UsablesNew</c>)
/// still contributes the remaining static sprites from the first cell (<c>itemSlot_*</c>):
/// </para>
/// <list type="bullet">
/// <item><description><c>slot-active</c> — the active-cell highlight <c>testButton_Selected</c> (70x70, Sliced) from the cell <see cref="Button"/>'s <c>SpriteSwap</c> selected sprite (sent for compatibility; the page draws the active highlight itself).</description></item>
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
            var sprites = ReadSprites(panels);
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
    /// Reads the card border from the first <c>invSlot_*</c> cell of the inventory page
    /// (<c>inventoryPanel</c>, or <c>mainPanel</c> if the panel reference is missing) and the
    /// optional <c>slot-active</c>, <c>placeholder</c>, <c>spell-placeholder</c> and
    /// <c>spell-locked</c> sprites from the first <c>itemSlot_*</c> cell and spell grid of the
    /// equipment page. Every cell shares the same art, so one cell is enough. The <c>slot</c>
    /// border is required; the other sprites are added only when found.
    /// </summary>
    private static List<CardAsset>? ReadSprites(DelusionCharPanels panels)
    {
        try
        {
            var slot = ReadNamedImageSprite(panels.inventoryPanel, "invSlot_")
                ?? ReadNamedImageSprite(panels.mainPanel, "invSlot_");
            if (slot == null) return null;
            var sprites = new List<CardAsset> { new("slot", slot) };
            var equipmentPanel = panels.equipmentPanel;
            if (equipmentPanel == null) return sprites;
            var images = equipmentPanel.GetComponentsInChildren<Image>(true);
            if (images == null) return sprites;
            foreach (var image in images)
            {
                if (image == null) continue;
                var go = image.gameObject;
                if (go == null || !go.name.StartsWith("itemSlot_")) continue;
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
                break;
            }
            return sprites;
        }
        catch { return null; }
    }

    /// <summary>
    /// Reads the sprite of the first image whose GameObject name starts with
    /// <paramref name="prefix"/> under <paramref name="root"/> (the inventory slot cells
    /// <c>invSlot_*</c> carry <c>DarkPaperHighlight</c>). Returns <c>null</c> when none is found.
    /// </summary>
    private static string? ReadNamedImageSprite(GameObject? root, string prefix)
    {
        try
        {
            if (root == null) return null;
            foreach (var image in root.GetComponentsInChildren<Image>(true))
            {
                if (image == null) continue;
                var go = image.gameObject;
                if (go == null || !go.name.StartsWith(prefix)) continue;
                var icon = ReadSprite(image.sprite, out _, out _);
                if (icon != null) return icon;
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
