using System.Collections.Generic;
using DreadDelusionCompanion.Domain;

namespace DreadDelusionCompanion.GameAdapter;

/// <summary>
/// Reads the game's useable inventory items from
/// <c>DelusionInventory.instance.inventoryData.inventoryDataList</c>. Only items whose definition
/// category is <c>ItemCategory.USEABLE</c> are included and they are ordered exactly like the
/// game's Useables list: filtered in source order and sorted by rarity descending using
/// <see cref="List{T}.Sort(Comparison{T})"/> (the unstable sort the game UI applies). Each icon
/// is resolved through the shared <see cref="QuickSlotSpriteProvider"/> cache.
/// </summary>
internal sealed class InventorySnapshotProvider
{
    public void Clear() { }

    /// <summary>
    /// Returns the useable items in game order, or <c>null</c> when the inventory data is not
    /// available. Exceptions from game reads propagate to the caller.
    /// </summary>
    internal static List<ItemInstance>? OrderedUseables(DelusionInventory? inventory)
    {
        var data = inventory?.inventoryData;
        var source = data?.inventoryDataList;
        if (source == null) return null;
        var items = new List<ItemInstance>();
        int count = source.Count;
        for (int i = 0; i < count; i++)
        {
            var item = source[i];
            if (item == null) continue;
            if (item.item == null || item.item.itemCategory != ItemCategory.USEABLE) continue;
            items.Add(item);
        }
        items.Sort((a, b) => ((int)b.rarity).CompareTo((int)a.rarity));
        return items;
    }

    public InventorySnapshot Read(DelusionStats component, QuickSlotSpriteProvider sprites)
    {
        try
        {
            var stats = component?.characterStats;
            var regions = DelusionRegions.instance;
            if (stats == null || regions == null || (int)regions.currentMasterRegion == 0)
                return InventorySnapshot.Unavailable("game state unavailable");
            var ordered = OrderedUseables(DelusionInventory.instance);
            if (ordered == null)
                return InventorySnapshot.Unavailable("inventory data unavailable");
            var items = new List<InventoryItem>(ordered.Count);
            foreach (var item in ordered)
            {
                items.Add(new InventoryItem(
                    item.itemInstanceID ?? "",
                    item.item?.itemID ?? "",
                    item.ReturnItemName() ?? "",
                    item.ReturnItemDescription() ?? "",
                    item.rarity.ToString(),
                    item.amount,
                    item.item?.isStackable ?? false,
                    sprites.TryGetDataUrl(item)));
            }
            return new InventorySnapshot(true, items);
        }
        catch (Exception)
        {
            return InventorySnapshot.Unavailable("inventory read failed");
        }
    }
}
