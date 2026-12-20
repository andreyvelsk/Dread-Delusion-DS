using DreadDelusionCompanion.Domain;

namespace DreadDelusionCompanion.GameAdapter;

internal sealed class DreadDelusionV1Reader
{
    private readonly QuickSlotSpriteProvider _sprites = new();
    private long _version;
    private int _contextId;

    public void ClearContext() { _sprites.Clear(); _contextId = 0; }
    public bool Use(DelusionStats component, Protocol.UseCommand command, ResourceSnapshot? current)
    {
        var slots = DelusionEquipment.instance?.eqpUseables;
        var stats = component.characterStats;
        var actions = DelusionPlayerActions.instance;
        var regions = DelusionRegions.instance;
        if (stats == null || actions == null || regions == null || (int)regions.currentMasterRegion == 0 || !actions.CheckIfPlayerActive() || UnityEngine.Time.timeScale == 0f || command.ExpiresAtMs < DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()) return false;
        if (slots == null || slots.Length != 6 || current?.QuickSlots is not { Available: true } state || state.Version != command.StateVersion) return false;
        var item = slots[command.Index];
        if (item == null || item.itemInstanceID != command.InstanceId || item.item?.itemID != command.ItemId) return false;
        if ((int)stats.itemQuickSlot != command.Index)
        {
            var switchMethod = HarmonyLib.AccessTools.Method(typeof(DelusionEquipment), "SwitchItem", Type.EmptyTypes);
            if (switchMethod == null || DelusionEquipment.instance == null) return false;
            for (int i = 0; i < 6 && (int)stats.itemQuickSlot != command.Index; i++) switchMethod.Invoke(DelusionEquipment.instance, null);
        }
        if ((int)stats.itemQuickSlot != command.Index || slots[command.Index]?.itemInstanceID != command.InstanceId || slots[command.Index]?.item?.itemID != command.ItemId) return false;
        var use = HarmonyLib.AccessTools.Method(typeof(DelusionPlayerActions), "QuickUseItem", Type.EmptyTypes);
        if (use == null || actions == null) return false;
        use.Invoke(actions, null);
        return true;
    }
    public ResourceSnapshot Read(DelusionStats component)
    {
        var stats = component?.characterStats;
        var regions = DelusionRegions.instance;
        if (stats == null || regions == null || (int)regions.currentMasterRegion == 0)
        {
            ClearContext();
            return ResourceSnapshot.Unavailable;
        }
        int contextId = component!.GetInstanceID();
        if (_contextId != contextId) { _sprites.Clear(); _contextId = contextId; }

        return new ResourceSnapshot(true,
            Value(stats.currentHealth, stats.maxHealth),
            Value(stats.currentMana, stats.maxMana),
            Value(stats.currentStamina, stats.maxStamina),
            ReadSlots(stats));
    }

    private QuickSlotSnapshot ReadSlots(CharacterStats stats)
    {
        try
        {
            var slots = DelusionEquipment.instance?.eqpUseables;
            if (slots == null || slots.Length != 6)
                return QuickSlotSnapshot.Unavailable(++_version, "quick-slot array unavailable");
            var items = new QuickSlotItem?[6];
            for (int i = 0; i < items.Length; i++)
            {
                var item = slots[i];
                if (item == null) continue;
                items[i] = new QuickSlotItem(item.itemInstanceID ?? "", item.item?.itemID ?? "",
                    item.ReturnItemName() ?? "", item.rarity.ToString(), item.amount, _sprites.TryGetDataUrl(item));
            }
            int active = (int)stats.itemQuickSlot;
            return QuickSlotSnapshot.Create(items, active is >= 0 and < 6 ? active : null, ++_version);
        }
        catch (Exception)
        {
            return QuickSlotSnapshot.Unavailable(++_version, "quick-slot read failed");
        }
    }

    private static ResourceValue? Value(float current, Stat maximum)
    {
        if (maximum == null) return null;
        var max = maximum.GetValue();
        return max > 0 && float.IsFinite(current)
            ? new ResourceValue(current, max)
            : null;
    }
}
