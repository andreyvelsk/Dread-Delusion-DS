namespace DreadDelusionCompanion.Domain;

public readonly record struct ResourceValue(double Current, double Max);
public sealed record ResourceSnapshot(
    bool Play,
    ResourceValue? Health,
    ResourceValue? Magic,
    ResourceValue? Stamina,
    QuickSlotSnapshot QuickSlots)
{
    public static ResourceSnapshot Unavailable => new(false, null, null, null, QuickSlotSnapshot.Unavailable(0, "game state unavailable"));
}
