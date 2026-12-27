using System.Collections.Generic;
using System.Reflection;
using DreadDelusionCompanion.Domain;
using UnityEngine;
using UnityEngine.UI;

namespace DreadDelusionCompanion.GameAdapter;

/// <summary>
/// Reads the Character stats page (the 3 top cards + 8 skill stat rows).
/// <para>
/// The 11 <c>CharStatSlot</c> components live under <c>DelusionCharPanels.instance.characterPanel</c>
/// and are identified by <c>charSlotType == Skill</c> + <c>typeIfSkill</c>. Before the page is ever
/// opened the slots only carry placeholder English labels, null <c>contextTitle</c>/<c>contextString</c>
/// and stale weapon icons; <c>CharStatSlot.RefreshValues()</c> populates all 11 slots at once. The
/// provider therefore refreshes the 11 mapped slots once per game context, caches the refreshed
/// localized names/descriptions/static icons/colour constants, and only re-reads cheap live values
/// each tick. Armour and the 8 stat rows use <c>Stat.GetValue()</c> and compare it with
/// <c>GetValueNoBuffs()</c> for good/bad/normal colours; weapon cards use the equipped item's
/// <c>ItemInstance.ReturnStatValue()</c> (always normal white) and its <c>ReturnItemSprite()</c> icon,
/// falling back to the slot's <c>nullSprite</c> when the weapon slot is empty.
/// </para>
/// </summary>
internal sealed class PlayerSnapshotProvider
{
    private const string UnavailableReason = "player stats unavailable";
    private const string FallbackGood = "#FFEB04";
    private const string FallbackBad = "#FF0000";
    private const string FallbackNormal = "#FFFFFF";
    private const string NormalWhite = "#FFFFFF";

    // The 11 skill slots in the game's page order: 3 top cards, then 8 rows in visual row-major
    // order (left/right pairs), mapped to the page ids.
    private static readonly (string Id, CharStatSlot.CharSlotSkillType Skill)[] SlotOrder =
    {
        ("armour", CharStatSlot.CharSlotSkillType.Armour),
        ("weapon1", CharStatSlot.CharSlotSkillType.Weapon1),
        ("weapon2", CharStatSlot.CharSlotSkillType.Weapon2),
        ("attack", CharStatSlot.CharSlotSkillType.Attack),
        ("defence", CharStatSlot.CharSlotSkillType.Defence),
        ("lockpick", CharStatSlot.CharSlotSkillType.Lockpick),
        ("agility", CharStatSlot.CharSlotSkillType.Agility),
        ("lore", CharStatSlot.CharSlotSkillType.Lore),
        ("casting", CharStatSlot.CharSlotSkillType.Cast),
        ("charm", CharStatSlot.CharSlotSkillType.Charm),
        ("barter", CharStatSlot.CharSlotSkillType.Barter)
    };

    private sealed record SlotData(
        string Id,
        string Name,
        string Description,
        string? Icon,
        string? NullIcon,
        string GoodColor,
        string BadColor,
        string NormalColor);

    /// <summary>Optional one-shot diagnostic sink (set by the plugin) for confirming extraction.</summary>
    internal static Action<string>? Log;

    private readonly Dictionary<string, SlotData> _slots = new(StringComparer.Ordinal);
    private int _contextId;
    private bool _hasContext;
    private bool _refreshed;

    public void Clear()
    {
        _slots.Clear();
        _contextId = 0;
        _hasContext = false;
        _refreshed = false;
    }

    public PlayerSnapshot Read(DelusionStats component, QuickSlotSpriteProvider sprites)
    {
        try
        {
            var stats = component?.characterStats;
            var regions = DelusionRegions.instance;
            var equipment = DelusionEquipment.instance;
            if (component == null || stats == null || regions == null || (int)regions.currentMasterRegion == 0 || equipment == null)
                return PlayerSnapshot.Unavailable(UnavailableReason);

            int contextId = component.GetInstanceID();
            if (!_hasContext || _contextId != contextId)
            {
                _hasContext = true;
                _contextId = contextId;
                _slots.Clear();
                _refreshed = false;
            }
            if (!_refreshed)
            {
                if (!TryRefresh(sprites)) return PlayerSnapshot.Unavailable(UnavailableReason);
                _refreshed = true;
            }
            if (_slots.Count != SlotOrder.Length) return PlayerSnapshot.Unavailable(UnavailableReason);

            var cards = new List<PlayerStatItem>(3);
            var rows = new List<PlayerStatItem>(8);
            cards.Add(BuildArmour(stats));
            cards.Add(BuildWeapon("weapon1", 0, equipment, sprites));
            cards.Add(BuildWeapon("weapon2", 1, equipment, sprites));
            rows.Add(BuildStat("attack", stats.damage));
            rows.Add(BuildStat("defence", stats.defence));
            rows.Add(BuildStat("lockpick", stats.lockpick));
            rows.Add(BuildStat("agility", stats.agility));
            rows.Add(BuildStat("lore", stats.lore));
            rows.Add(BuildStat("casting", stats.casting));
            rows.Add(BuildStat("charm", stats.charm));
            rows.Add(BuildStat("barter", stats.barter));
            return new PlayerSnapshot(true, cards, rows);
        }
        catch
        {
            return PlayerSnapshot.Unavailable(UnavailableReason);
        }
    }

    /// <summary>
    /// Locates all 11 skill slots on the character panel, calls the game's
    /// <see cref="CharStatSlot.RefreshValues"/> once for them and caches the localized contexts,
    /// static icons and colour constants. Returns <c>false</c> without caching while the panel,
    /// slots or refreshed contexts are still missing, so the caller retries on the next tick.
    /// </summary>
    private bool TryRefresh(QuickSlotSpriteProvider sprites)
    {
        try
        {
            var panels = DelusionCharPanels.instance;
            var characterPanel = panels?.characterPanel;
            if (characterPanel == null) return false;
            CharStatSlot[]? components;
            try { components = characterPanel.GetComponentsInChildren<CharStatSlot>(true); }
            catch { return false; }
            if (components == null || components.Length < SlotOrder.Length) return false;

            var byId = new Dictionary<string, CharStatSlot>(StringComparer.Ordinal);
            foreach (var slot in components)
            {
                if (slot == null) continue;
                try
                {
                    if (!Equals(GetMember(slot, "charSlotType"), CharStatSlot.CharSlotCategory.Skill)) continue;
                    var id = SkillId(GetMember(slot, "typeIfSkill"));
                    if (id != null && !byId.ContainsKey(id)) byId[id] = slot;
                }
                catch { }
            }
            foreach (var (id, _) in SlotOrder)
            {
                if (!byId.ContainsKey(id)) return false;
            }

            // Populate all 11 slots at once (localized contexts, weapon icons, values/colours).
            foreach (var (id, _) in SlotOrder)
            {
                byId[id].RefreshValues();
            }

            var refreshed = new Dictionary<string, SlotData>(StringComparer.Ordinal);
            foreach (var (id, _) in SlotOrder)
            {
                var slot = byId[id];
                string? title;
                string? description;
                try
                {
                    title = GetMember(slot, "contextTitle") as string;
                    description = GetMember(slot, "contextString") as string;
                }
                catch { return false; }
                // Contexts are populated together by RefreshValues; retry next tick if still missing.
                if (string.IsNullOrEmpty(title) || string.IsNullOrEmpty(description)) return false;

                string? icon = null;
                string? nullIcon = null;
                if (IsWeapon(id))
                {
                    try
                    {
                        var nullSprite = GetMember(slot, "nullSprite") as Sprite;
                        nullIcon = sprites.TryGetDataUrl(nullSprite);
                    }
                    catch { nullIcon = null; }
                }
                else
                {
                    try
                    {
                        var image = GetMember(slot, "image") as Image;
                        icon = sprites.TryGetDataUrl(image?.sprite);
                    }
                    catch { icon = null; }
                }

                var data = new SlotData(
                    id,
                    title!,
                    description!,
                    icon,
                    nullIcon,
                    ReadColorHex(slot, "goodColour", FallbackGood),
                    ReadColorHex(slot, "badColour", FallbackBad),
                    ReadColorHex(slot, "normalColour", FallbackNormal));
                refreshed[id] = data;
            }

            _slots.Clear();
            foreach (var pair in refreshed) _slots[pair.Key] = pair.Value;
            Log?.Invoke($"[PLAYERASSET] cards=[armour,weapon1,weapon2] stats=[attack,defence,lockpick,agility,lore,casting,charm,barter] context={_contextId}");
            return true;
        }
        catch
        {
            return false;
        }
    }

    private PlayerStatItem BuildArmour(CharacterStats stats)
    {
        var slot = _slots["armour"];
        var stat = stats.armour;
        int value = stat?.GetValue() ?? 0;
        int noBuffs = stat?.GetValueNoBuffs() ?? 0;
        return new PlayerStatItem("armour", slot.Name, slot.Description, value, PickColor(value, noBuffs, slot), slot.Icon);
    }

    private PlayerStatItem BuildWeapon(string id, int index, DelusionEquipment equipment, QuickSlotSpriteProvider sprites)
    {
        var slot = _slots[id];
        ItemInstance? item = null;
        try
        {
            var weapons = equipment.eqpWeapons;
            if (weapons != null && index >= 0 && index < weapons.Length) item = weapons[index];
        }
        catch { item = null; }
        int value = 0;
        string? icon = null;
        if (item != null)
        {
            try { value = item.ReturnStatValue(); } catch { value = 0; }
            icon = sprites.TryGetDataUrl(item);
        }
        icon ??= slot.NullIcon;
        return new PlayerStatItem(id, slot.Name, slot.Description, value, NormalWhite, icon);
    }

    private PlayerStatItem BuildStat(string id, Stat? stat)
    {
        var slot = _slots[id];
        int value = stat?.GetValue() ?? 0;
        int noBuffs = stat?.GetValueNoBuffs() ?? 0;
        return new PlayerStatItem(id, slot.Name, slot.Description, value, PickColor(value, noBuffs, slot), slot.Icon);
    }

    private static string PickColor(int value, int noBuffs, SlotData slot) =>
        value > noBuffs ? slot.GoodColor : value < noBuffs ? slot.BadColor : slot.NormalColor;

    private static bool IsWeapon(string id) => id == "weapon1" || id == "weapon2";

    private static string? SkillId(object? skillType)
    {
        if (skillType == null) return null;
        if (skillType.Equals(CharStatSlot.CharSlotSkillType.Armour)) return "armour";
        if (skillType.Equals(CharStatSlot.CharSlotSkillType.Weapon1)) return "weapon1";
        if (skillType.Equals(CharStatSlot.CharSlotSkillType.Weapon2)) return "weapon2";
        if (skillType.Equals(CharStatSlot.CharSlotSkillType.Attack)) return "attack";
        if (skillType.Equals(CharStatSlot.CharSlotSkillType.Defence)) return "defence";
        if (skillType.Equals(CharStatSlot.CharSlotSkillType.Lockpick)) return "lockpick";
        if (skillType.Equals(CharStatSlot.CharSlotSkillType.Agility)) return "agility";
        if (skillType.Equals(CharStatSlot.CharSlotSkillType.Lore)) return "lore";
        if (skillType.Equals(CharStatSlot.CharSlotSkillType.Cast)) return "casting";
        if (skillType.Equals(CharStatSlot.CharSlotSkillType.Charm)) return "charm";
        if (skillType.Equals(CharStatSlot.CharSlotSkillType.Barter)) return "barter";
        return null;
    }

    private static string ReadColorHex(object slot, string member, string fallback)
    {
        try { return FormatColor(GetMember(slot, member), fallback); }
        catch { return fallback; }
    }

    private static string FormatColor(object? value, string fallback)
    {
        if (value is not Color color) return fallback;
        int r = Channel(color.r), g = Channel(color.g), b = Channel(color.b);
        return $"#{r:X2}{g:X2}{b:X2}";
    }

    private static int Channel(float value)
    {
        if (float.IsNaN(value)) return 0;
        float clamped = Math.Clamp(value, 0f, 1f);
        return (int)Math.Round(clamped * 255f, MidpointRounding.AwayFromZero);
    }

    private static object? GetMember(object? obj, string name)
    {
        if (obj == null) return null;
        var type = obj.GetType();
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        var property = type.GetProperty(name, flags);
        if (property != null && property.GetIndexParameters().Length == 0) return property.GetValue(obj);
        var field = type.GetField(name, flags);
        return field?.GetValue(obj);
    }
}
