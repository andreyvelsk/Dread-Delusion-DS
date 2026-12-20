using System.Text.Json;
using DreadDelusionCompanion.Domain;
using DreadDelusionCompanion.GameAdapter;
using DreadDelusionCompanion.Protocol;
using UnityEngine;
using UnityEngine.UI;

static class MapTests
{
    private static void Check(bool value, string message) { if (!value) throw new Exception(message); }

    public static void Main()
    {
        MapSpriteProvider.Log = _ => { };
        LayoutFormula();
        Resampler();
        Bounded();
        Comparer();
        Serializer();
        Provider();
        Console.WriteLine("PASS: map layout, resampler, bound, comparer, serializer, provider");
    }

    private static void LayoutFormula()
    {
        // Values below are the region centres in Map_Full's local space, measured on device
        // (see the [MAPASSET] ... center=... layout=... log lines). Container is 4500x4500.
        var hallowMid = MapLayout.Compute(-30, -33, 975, 975, 4500, 4500);
        Check(Math.Abs(hallowMid.X - 1732.5) < 0.001, "hallowMid x");
        Check(Math.Abs(hallowMid.Y - 1795.5) < 0.001, "hallowMid y");
        Check(hallowMid.W == 975 && hallowMid.H == 975, "hallowMid size");
        var hallowSouth = MapLayout.Compute(-152, -803, 1350, 1350, 4500, 4500);
        Check(Math.Abs(hallowSouth.X - 1423) < 0.001, "hallowSouth x");
        Check(Math.Abs(hallowSouth.Y - 2378) < 0.001, "hallowSouth y");
        var endgameSE = MapLayout.Compute(905, -1066, 2250, 2250, 4500, 4500);
        Check(Math.Abs(endgameSE.X - 2030) < 0.001, "endgameSE x");
        Check(Math.Abs(endgameSE.Y - 2191) < 0.001, "endgameSE y");
    }

    private static void Resampler()
    {
        var rgba = new byte[4 * 4 * 4];
        for (int i = 0; i < 16; i++) { rgba[i * 4] = 100; rgba[i * 4 + 3] = 255; }
        var scaled = PixelResampler.Downscale(4, 4, rgba, 2, out int w, out int h);
        Check(w == 2 && h == 2, "resampler size");
        Check(scaled.Length == 2 * 2 * 4, "resampler length");
        Check(scaled[0] == 100 && scaled[3] == 255, "resampler average");
    }

    private static void Bounded()
    {
        // A large noisy image must be downscaled until its PNG data URL fits the page's
        // 900 000-character Base64 limit (the same limit the page enforces for icons).
        int width = 1500, height = 1500;
        var rgba = new byte[width * height * 4];
        new Random(1).NextBytes(rgba);
        var dataUrl = MapSpriteProvider.EncodeBounded("test", width, height, rgba);
        Check(dataUrl.StartsWith("data:image/png;base64,"), "bounded icon must be a PNG data URL");
        Check(dataUrl.Length <= 900_000, "bounded icon must fit the page limit");
    }

    private static void Comparer()
    {
        var region = new MapRegionAsset("hallowMid", "data:image/png;base64,AAAA", 1, 2, 3, 4, 0, 1, 1);
        var a = new MapSnapshot(4500, 4500, new[] { region }, new[] { "hallowMid" }, 0.5, 0.5, 1);
        var b = a with { Open = new[] { "hallowMid", "hallowWest" } };
        Check(MapSnapshotComparer.AssetsEqual(a, b), "assets must be equal");
        Check(!MapSnapshotComparer.StateEquals(a, b), "open change must be detected");
        Check(!MapSnapshotComparer.StateEquals(a, a with { South = 0.6 }), "position change must be detected");
        Check(!MapSnapshotComparer.StateEquals(a, a with { HasCompass = 0 }), "compass change must be detected");
        Check(MapSnapshotComparer.StateEquals(a, a with { Regions = Array.Empty<MapRegionAsset>() }), "assets must not affect state");
        Check(!MapSnapshotComparer.AssetsEqual(a, a with { Width = 100 }), "container change must be detected");
    }

    private static void Serializer()
    {
        var region = new MapRegionAsset("hallowMid", "data:image/png;base64,AAAA", 1057.5, 745.5, 975, 975, 0, 1, 1);
        var snapshot = new MapSnapshot(4500, 4500, new[] { region }, new[] { "hallowMid" }, 0.5618, 0.5012, 1);
        using var assets = JsonDocument.Parse(StateSerializer.SerializeMapAssets(snapshot));
        Check(assets.RootElement.GetProperty("v").GetInt32() == 1, "assets v");
        Check(assets.RootElement.GetProperty("type").GetString() == "map_assets", "assets type");
        Check(assets.RootElement.GetProperty("width").GetInt32() == 4500, "assets width");
        var r = assets.RootElement.GetProperty("regions")[0];
        Check(r.GetProperty("id").GetString() == "hallowMid", "region id");
        Check(r.GetProperty("x").GetDouble() == 1057.5, "region x");
        Check(!r.TryGetProperty("icon", out _), "layout must not carry the sprite");
        using var asset = JsonDocument.Parse(StateSerializer.SerializeMapAsset("hallowMid", "data:image/png;base64,AAAA"));
        Check(asset.RootElement.GetProperty("type").GetString() == "map_asset", "asset type");
        Check(asset.RootElement.GetProperty("id").GetString() == "hallowMid", "asset id");
        Check(asset.RootElement.GetProperty("icon").GetString() == "data:image/png;base64,AAAA", "asset icon");
        using var state = JsonDocument.Parse(StateSerializer.SerializeMapState(snapshot));
        Check(state.RootElement.GetProperty("type").GetString() == "map_state", "state type");
        Check(state.RootElement.GetProperty("open")[0].GetString() == "hallowMid", "state open");
        Check(state.RootElement.GetProperty("player").GetProperty("south").GetDouble() == 0.5618, "state south");
        Check(state.RootElement.GetProperty("hasCompass").GetInt32() == 1, "state compass");
    }

    private static void Provider()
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

        var provider = new MapSpriteProvider();
        var snapshot = provider.TryRead(mapUI, 1);
        Check(snapshot != null, "provider must return a snapshot");
        Check(snapshot!.Width == 4500 && snapshot.Height == 4500, "container size");
        Check(snapshot.Regions.Count == 1, "one region");
        var region = snapshot.Regions[0];
        Check(region.Id == "hallowMid", "region id");
        Check(Math.Abs(region.X - 1732.5) < 0.001 && Math.Abs(region.Y - 1795.5) < 0.001, "region layout");
        Check(region.W == 975 && region.H == 975, "region sprite size");
        Check(region.Icon.StartsWith("data:image/png;base64,"), "region icon");
        Check(snapshot.Open.Count == 0, "closed region must not be open");

        int reads = Texture2D.Reads;
        provider.TryRead(mapUI, 1);
        Check(Texture2D.Reads == reads, "assets must be cached");

        go.activeSelf = true;
        var opened = provider.TryRead(mapUI, 1);
        Check(opened!.Open.Count == 1 && opened.Open[0] == "hallowMid", "open region must be reported");
        Check(Texture2D.Reads == reads, "open read must not re-extract sprites");

        provider.Clear();
        provider.TryRead(mapUI, 1);
        Check(Texture2D.Reads == reads + 1, "clear must invalidate the asset cache");
    }
}
