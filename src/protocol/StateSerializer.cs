using System.Text.Json;
using DreadDelusionCompanion.Domain;

namespace DreadDelusionCompanion.Protocol;

internal static class StateSerializer
{
    private static object? Resource(ResourceValue? value) => value is { } v ? new { current = v.Current, max = v.Max } : null;
    public static string Serialize(ResourceSnapshot snapshot, long seq) => JsonSerializer.Serialize(new
    {
        v = 1, type = "dd_state", seq, play = snapshot.Play,
        resources = new { health = Resource(snapshot.Health), magic = Resource(snapshot.Magic), stamina = Resource(snapshot.Stamina) },
        quickSlots = new
        {
            available = snapshot.QuickSlots.Available,
            activeIndex = snapshot.QuickSlots.ActiveIndex,
            version = snapshot.QuickSlots.Version,
            reason = snapshot.QuickSlots.Reason,
            slots = snapshot.QuickSlots.Available ? snapshot.QuickSlots.Slots.Select(item => item == null ? null : new
            {
                instanceId = item.InstanceId, itemId = item.ItemId, name = item.Name, rarity = item.Rarity, amount = item.Amount, icon = item.Icon
            }).ToArray() : null
        }
    });
}
