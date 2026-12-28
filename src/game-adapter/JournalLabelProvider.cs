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
/// Only the label lookup (which components carry the two keys) is cached per game context: the
/// localized strings themselves are re-resolved on every read, so a language change in the game
/// menu is picked up immediately without waiting for a context change or restart. Returns
/// <c>null</c> when the labels are unavailable (the page then keeps its English fallback).
/// </para>
/// </summary>
internal sealed class JournalLabelProvider
{
    /// <summary>Optional one-shot diagnostic sink (set by the plugin) for confirming extraction.</summary>
    internal static System.Action<string>? Log;

    private JournalLabels? _labels;
    private int _contextId;
    private bool _discovered;
    private string? _spellsKey;
    private string? _usablesKey;
    private Text? _spellsFallback;
    private Text? _usablesFallback;

    public void Clear()
    {
        _labels = null;
        _contextId = 0;
        _discovered = false;
        _spellsKey = null;
        _usablesKey = null;
        _spellsFallback = null;
        _usablesFallback = null;
    }

    /// <summary>
    /// Returns the current captions, re-resolving the localized strings through
    /// <c>DelusionTextFiles.GetText</c> on every call so the captions follow language changes.
    /// Returns <c>null</c> when neither caption can be resolved.
    /// </summary>
    public JournalLabels? TryRead(DelusionCharPanels panels, int contextId)
    {
        try
        {
            var equipment = panels.equipmentPanel;
            if (equipment == null) return null;
            if (!_discovered || _contextId != contextId)
            {
                _contextId = contextId;
                _discovered = Discover(equipment);
                if (!_discovered) return null;
            }
            // The captions live on the neighbouring sub-tab pages: "Spells" on the equipment page
            // (Tab1_Equipment) and "Usables" on the spells page (Tab2_Spells). The keys are cached
            // but the strings are resolved fresh on every tick, so switching the game language is
            // reflected immediately.
            string? spells = ResolveLabel(_spellsKey, _spellsFallback);
            string? usables = ResolveLabel(_usablesKey, _usablesFallback);
            if (string.IsNullOrEmpty(spells) && string.IsNullOrEmpty(usables)) return null;
            var labels = new JournalLabels(spells ?? "", usables ?? "");
            if (_labels != null && LabelsEqual(_labels, labels)) return _labels;
            _labels = labels;
            Log?.Invoke($"[JOURNALLABEL] spells=\"{_labels.Spells}\" usables=\"{_labels.Usables}\"");
            return _labels;
        }
        catch { return null; }
    }

    private static bool LabelsEqual(JournalLabels a, JournalLabels b) =>
        string.Equals(a.Spells, b.Spells, System.StringComparison.Ordinal) &&
        string.Equals(a.Usables, b.Usables, System.StringComparison.Ordinal);

    private bool Discover(GameObject equipment)
    {
        _spellsKey = FindLabelKey(equipment, "Tab1_Equipment", "SPELLS", out _spellsFallback);
        _usablesKey = FindLabelKey(equipment, "Tab2_Spells", "USEABLES", out _usablesFallback);
        return !string.IsNullOrEmpty(_spellsKey) || !string.IsNullOrEmpty(_usablesKey)
            || _spellsFallback != null || _usablesFallback != null;
    }

    /// <summary>
    /// Finds the <see cref="LocalisedMenuText"/> with the expected key under the given sub-tab page.
    /// Falls back to the first localized label on the page, then to the <see cref="Text"/>
    /// component (whose text is read fresh on each resolution).
    /// </summary>
    private static string? FindLabelKey(GameObject equipment, string tabName, string expectedKey, out Text? fallback)
    {
        fallback = null;
        try
        {
            var tab = FindChild(equipment.transform, tabName);
            if (tab == null) return null;
            string? key = null;
            var localiseds = tab.gameObject.GetComponentsInChildren<LocalisedMenuText>(true);
            LocalisedMenuText? first = null;
            foreach (var localised in localiseds)
            {
                if (localised == null) continue;
                if (first == null) first = localised;
                var candidate = localised.key;
                if (string.IsNullOrEmpty(candidate)) continue;
                if (!string.Equals(candidate, expectedKey, System.StringComparison.OrdinalIgnoreCase)) continue;
                key = candidate;
                break;
            }
            if (string.IsNullOrEmpty(key) && first != null && !string.IsNullOrEmpty(first.key)) key = first.key;
            fallback = tab.gameObject.GetComponentInChildren<Text>(true);
            return key;
        }
        catch { return null; }
    }

    private static string? ResolveLabel(string? key, Text? fallback)
    {
        if (!string.IsNullOrEmpty(key))
        {
            var text = Resolve(key);
            if (!string.IsNullOrEmpty(text)) return text;
        }
        if (fallback != null)
        {
            try
            {
                var text = fallback.text;
                if (!string.IsNullOrEmpty(text)) return text;
            }
            catch { }
        }
        return null;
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
