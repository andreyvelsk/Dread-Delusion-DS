using DreadDelusionCompanion.Domain;

namespace DreadDelusionCompanion.GameAdapter;

// The region transition is the runtime marker observed when Save1 finishes loading.
// Resource fields are read only after that marker and maxima come from Stat.GetValue().
internal sealed class DreadDelusionV1Reader
{
    public ResourceSnapshot Read(DelusionStats component)
    {
        var stats = component?.characterStats;
        var regions = DelusionRegions.instance;
        if (stats == null || regions == null || (int)regions.currentMasterRegion == 0)
            return new ResourceSnapshot(false, null, null, null);

        return new ResourceSnapshot(
            true,
            Value(stats.currentHealth, stats.maxHealth),
            Value(stats.currentMana, stats.maxMana),
            Value(stats.currentStamina, stats.maxStamina));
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
