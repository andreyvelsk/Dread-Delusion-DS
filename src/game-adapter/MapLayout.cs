namespace DreadDelusionCompanion.GameAdapter;

/// <summary>
/// Region rectangle in a top-left-origin container coordinate system (x grows right, y grows
/// down), in the same units as the map container size.
/// </summary>
internal readonly record struct MapLayout(double X, double Y, double W, double H)
{
    /// <summary>
    /// Converts a region centre into container coordinates.
    /// <para>
    /// <paramref name="centerX"/>/<paramref name="centerY"/> are the region centre in the
    /// container's local space (origin at the container centre, Unity y-up). The container is
    /// centred on the origin, so converting to a top-left-origin canvas (y down) gives
    /// <c>x = centerX + width/2 - w/2</c> and <c>y = height/2 - centerY - h/2</c>.
    /// </para>
    /// </summary>
    public static MapLayout Compute(double centerX, double centerY, double sizeX, double sizeY, double containerWidth, double containerHeight)
        => new(centerX + containerWidth / 2.0 - sizeX / 2.0, containerHeight / 2.0 - centerY - sizeY / 2.0, sizeX, sizeY);
}
