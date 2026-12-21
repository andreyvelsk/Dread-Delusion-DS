namespace DreadDelusionCompanion.Domain;

/// <summary>
/// Structural comparison for map snapshots. The static assets (regions + landmarks + layout +
/// container size) are compared separately from the dynamic state (open regions/landmarks +
/// player position + compass), so the runtime can send <c>map_assets</c>/<c>map_landmarks</c>
/// once and <c>map_state</c> only on change.
/// </summary>
public static class MapSnapshotComparer
{
    public static bool AssetsEqual(MapSnapshot? left, MapSnapshot? right)
    {
        if (ReferenceEquals(left, right)) return true;
        if (left is null || right is null) return false;
        if (left.Width != right.Width || left.Height != right.Height) return false;
        if (left.Background != right.Background) return false;
        if (left.PlayerIcon != right.PlayerIcon) return false;
        if (left.PlayerIconW != right.PlayerIconW || left.PlayerIconH != right.PlayerIconH) return false;
        if (left.Regions.Count != right.Regions.Count) return false;
        for (int i = 0; i < left.Regions.Count; i++)
            if (left.Regions[i] != right.Regions[i]) return false;
        if (left.Landmarks.Count != right.Landmarks.Count) return false;
        for (int i = 0; i < left.Landmarks.Count; i++)
            if (left.Landmarks[i] != right.Landmarks[i]) return false;
        return true;
    }

    public static bool StateEquals(MapSnapshot? left, MapSnapshot? right)
    {
        if (ReferenceEquals(left, right)) return true;
        if (left is null || right is null) return false;
        if (left.HasCompass != right.HasCompass) return false;
        if (left.South != right.South || left.West != right.West) return false;
        if (left.Open.Count != right.Open.Count) return false;
        for (int i = 0; i < left.Open.Count; i++)
            if (left.Open[i] != right.Open[i]) return false;
        if (left.OpenLandmarks.Count != right.OpenLandmarks.Count) return false;
        for (int i = 0; i < left.OpenLandmarks.Count; i++)
            if (left.OpenLandmarks[i] != right.OpenLandmarks[i]) return false;
        return true;
    }
}
