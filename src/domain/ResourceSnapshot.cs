namespace DreadDelusionCompanion.Domain;

public readonly record struct ResourceValue(double Current, double Max);
public sealed record ResourceSnapshot(bool Play, ResourceValue? Health, ResourceValue? Magic, ResourceValue? Stamina);
