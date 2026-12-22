using DreadDelusionCompanion.Domain;
using UnityEngine;
using UnityEngine.UI;

namespace DreadDelusionCompanion.GameAdapter;

/// <summary>
/// Extracts the localized captions of the companion's first tab ("Spells" / "Usables") from the
/// game's own localization.
/// <para>
/// The captions are not on the sub-tab they describe: the game draws the neighbouring sub-tab's
/// caption on the current page. The "Spells" caption is the <c>Items_Return</c> label under
/// <c>Tab1_Equipment</c> (key <c>SPELLS</c>), and the "Usables" caption is the <c>Items_Return (1)</c>
/// label under <c>Tab2_Spells</c> (key <c>USEABLES</c>). Each label is a <see cref="LocalisedMenuText"/>
/// component on a child <c>Text</c> object; the localized string is resolved through
/// <c>DelusionTextFiles.GetText(key)</c>, so the page shows the same language as the game.
/// </para>
/// <para>
/// The strings are static for a given game context, so they are extracted once and cached; a real
/// context change (a new <see cref="DelusionStats"/> instance) re-extracts them. Returns <c>null</c>
/// when the labels are unavailable (the page then keeps its English fallback).
/// </para>
/// </summary>
internal sealed class JournalLabelProvider
{
    /// <summary>Optional one-shot diagnostic sink (set by the plugin) for confirming extraction.</summary>
    internal static System.Action<string>? Log;

    private JournalLabels? _labels;
    private int _contextId;

    public void Clear() { _labels = null; _contextId = 0; }

    /// <summary>
    /// Returns the cached labels, extracting them on first access (or when the game context
    /// changes). Returns <c>null</c> when neither caption can be resolved.
    /// </summary>
    public JournalLabels? TryRead(DelusionCharPanels panels, int contextId)
    {
        if (_labels != null && _contextId == contextId) return _labels;
        try
        {
            var equipment = panels.equipmentPanel;
            if (equipment == null) return null;
            // The captions live on the neighbouring sub-tab pages: "Spells" on the equipment page
            // (Tab1_Equipment) and "Usables" on the spells page (Tab2_Spells).
            string? spells = ReadLabel(equipment, "Tab1_Equipment", "SPELLS");
            string? usables = ReadLabel(equipment, "Tab2_Spells", "USEABLES");
            if (string.IsNullOrEmpty(spells) && string.IsNullOrEmpty(usables)) return null;
            _labels = new JournalLabels(spells ?? "", usables ?? "");
            _contextId = contextId;
            Log?.Invoke($"[JOURNALLABEL] spells=\"{_labels.Spells}\" usables=\"{_labels.Usables}\"");
            return _labels;
        }
        catch { return null; }
    }

    /// <summary>
    /// Resolves one caption: finds the <see cref="LocalisedMenuText"/> with the expected key under
    /// the given sub-tab page and resolves it through <c>DelusionTextFiles.GetText</c>. Falls back to
    /// the first localized label on the page, then to the <see cref="Text"/> component's own text.
    /// </summary>
    private static string? ReadLabel(GameObject equipment, string tabName, string expectedKey)
    {
        try
        {
            var tab = FindChild(equipment.transform, tabName);
            if (tab == null) return null;
            var localiseds = tab.gameObject.GetComponentsInChildren<LocalisedMenuText>(true);
            LocalisedMenuText? first = null;
            foreach (var localised in localiseds)
            {
                if (localised == null) continue;
                if (first == null) first = localised;
                var key = localised.key;
                if (string.IsNullOrEmpty(key)) continue;
                if (!string.Equals(key, expectedKey, System.StringComparison.OrdinalIgnoreCase)) continue;
                var text = Resolve(key);
                if (!string.IsNullOrEmpty(text)) return text;
            }
            if (first != null && !string.IsNullOrEmpty(first.key))
            {
                var text = Resolve(first.key);
                if (!string.IsNullOrEmpty(text)) return text;
            }
            // Last resort: the label's own Text component (already localized when the page is active).
            var label = tab.gameObject.GetComponentInChildren<Text>(true);
            return label == null ? null : label.text;
        }
        catch { return null; }
    }

    private static string? Resolve(string key)
    {
        try
        {
            var textFiles = DelusionTextFiles.instance;
            var text = textFiles == null ? null : textFiles.GetText(key);
            // GetText may echo the key when the table has no entry; treat that as "no data".
            return string.IsNullOrEmpty(text) || string.Equals(text, key, System.StringComparison.Ordinal) ? null : text;
        }
        catch { return null; }
    }

    private static Transform? FindChild(Transform parent, string name)
    {
        for (int i = 0; i < parent.childCount; i++)
        {
            var child = parent.GetChild(i);
            if (child != null && child.gameObject != null && child.gameObject.name == name) return child;
        }
        return null;
    }
}
