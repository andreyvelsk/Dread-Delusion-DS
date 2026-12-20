using DreadDelusionCompanion.GameAdapter;
using UnityEngine;
using UnityEngine.UI;

static class ReaderTests
{
    private static void Check(bool value, string message) { if (!value) throw new Exception(message); }

    public static void Main()
    {
        MapSpriteProvider.Log = _ => { };
        MapCacheSurvivesUnloadedRegion();
        Console.WriteLine("PASS: map sprite cache survives an unloaded region");
        MapRefreshesRegionsBeforeOpen();
        Console.WriteLine("PASS: map refreshes discovered regions before the in-game map is opened");
    }

    // Defect 1: before the save is loaded (currentMasterRegion == 0) Read must not drop the map
    // sprite cache, otherwise every region sprite is re-extracted on every tick. The cache is only
    // invalidated by a real context change (a new DelusionStats instance) or an explicit reset.
    private static void MapCacheSurvivesUnloadedRegion()
    {
        var mapUI = new MapUserInterface();
        mapUI.mapFullTransform.sizeDelta = new Vector2(4500, 4500);
        mapUI.mapFullTransform.position = new Vector3(0, 0, 0);
        var go = new GameObject { name = "Hw_Mid", activeSelf = true };
        var image = new Image();
        var texture = new Texture { Id = 20, width = 4, height = 4 };
        image.sprite = new Sprite { Id = 5, texture = texture, textureRect = new Rect(0, 0, 4, 4) };
        image.rectTransform.position = new Vector3(-30, -33, 0);
        image.rectTransform.sizeDelta = new Vector2(975, 975);
        go.Add(image);
        mapUI.hallowMid = go;

        DelusionBooks.instance = new DelusionBooks { mapUI = mapUI };
        DelusionRegions.instance = new DelusionRegions { currentMasterRegion = 1 };
        var stats = new DelusionStats { Id = 7, characterStats = new CharacterStats() };

        var reader = new DreadDelusionV1Reader();
        var first = reader.ReadMap(stats);
        Check(first != null && first.Regions.Count == 1, "map must be read");
        int reads = Texture2D.Reads;
        Check(reads == 1, "first read must extract the sprite once");

        // Region not loaded: Read must not drop the map sprite cache.
        DelusionRegions.instance.currentMasterRegion = 0;
        var unavailable = reader.Read(stats);
        Check(!unavailable.Play, "unloaded region must be unavailable");

        // Region loaded again with the same context: the cached sprite must be reused.
        DelusionRegions.instance.currentMasterRegion = 1;
        var second = reader.ReadMap(stats);
        Check(second != null && second.Regions.Count == 1, "map must be read again");
        Check(Texture2D.Reads == reads, "unloaded region must not re-extract map sprites");

        // A real context change (new DelusionStats instance) must re-extract.
        var other = new DelusionStats { Id = 8, characterStats = new CharacterStats() };
        reader.ReadMap(other);
        Check(Texture2D.Reads == reads + 1, "context change must re-extract map sprites");
    }

    // Defect 4: before the in-game map is opened every region GameObject is inactive, so the
    // companion shows "open the map in game". ReadMap must call MapUserInterface.RefreshData once
    // per context (as soon as the save is loaded) so the discovered regions are activated without
    // opening the in-game map.
    private static void MapRefreshesRegionsBeforeOpen()
    {
        var mapUI = new MapUserInterface();
        mapUI.mapFullTransform.sizeDelta = new Vector2(4500, 4500);
        mapUI.mapFullTransform.position = new Vector3(0, 0, 0);
        var go = new GameObject { name = "Hw_Mid", activeSelf = false };
        var image = new Image();
        var texture = new Texture { Id = 20, width = 4, height = 4 };
        image.sprite = new Sprite { Id = 5, texture = texture, textureRect = new Rect(0, 0, 4, 4) };
        image.rectTransform.position = new Vector3(-30, -33, 0);
        image.rectTransform.sizeDelta = new Vector2(975, 975);
        go.Add(image);
        mapUI.hallowMid = go;
        mapUI.discovered.Add("hallowMid");

        DelusionBooks.instance = new DelusionBooks { mapUI = mapUI };
        DelusionRegions.instance = new DelusionRegions { currentMasterRegion = 1 };
        var stats = new DelusionStats { Id = 7, characterStats = new CharacterStats() };

        var reader = new DreadDelusionV1Reader();
        var snapshot = reader.ReadMap(stats);
        Check(snapshot != null, "map must be read");
        Check(mapUI.refreshDataCalls == 1, "RefreshData must be called once");
        Check(snapshot!.Open.Count == 1 && snapshot.Open[0] == "hallowMid",
            "discovered region must be open before the in-game map is opened");

        // The same context must not refresh again.
        reader.ReadMap(stats);
        Check(mapUI.refreshDataCalls == 1, "RefreshData must be called once per context");

        // A new context (new DelusionStats instance) must refresh again.
        var other = new DelusionStats { Id = 8, characterStats = new CharacterStats() };
        reader.ReadMap(other);
        Check(mapUI.refreshDataCalls == 2, "context change must refresh again");
    }
}
