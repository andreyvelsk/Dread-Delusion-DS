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
        LandmarkLayout();
        Resampler();
        Bounded();
        Comparer();
        Serializer();
        Provider();
        LandmarkProvider();
        Console.WriteLine("PASS: map layout, landmark layout, resampler, bound, comparer, serializer, provider, landmark provider");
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

    private static void LandmarkLayout()
    {
        // A landmark is a direct child of the landmark container (inside Map_Full); its centre is
        // taken in the map container's local space like the regions. Container is 4500x4500.
        var layout = MapLayout.Compute(-30, -33, 150, 150, 4500, 4500);
        Check(Math.Abs(layout.X - 2145) < 0.001, "landmark x");
        Check(Math.Abs(layout.Y - 2208) < 0.001, "landmark y");
        Check(layout.W == 150 && layout.H == 150, "landmark size");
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
        var landmark = new MapLandmarkAsset("LMRK_BELLTOWER", "Колокольня", "data:image/png;base64,AAAA", 5, 6, 7, 8, 0, 1, 1);
        var a = new MapSnapshot(4500, 4500, new[] { region }, new[] { landmark },
            new[] { "hallowMid" }, new[] { "LMRK_BELLTOWER" }, 0.5, 0.5, 1);
        Check(!MapSnapshotComparer.AssetsEqual(a, a with { Background = "data:image/png;base64,BBBB" }), "background change must be detected");
        Check(MapSnapshotComparer.StateEquals(a, a with { Background = "data:image/png;base64,BBBB" }), "background must not affect state");
        // The player marker sprite + size are static assets too.
        Check(!MapSnapshotComparer.AssetsEqual(a, a with { PlayerIcon = "data:image/png;base64,CCCC" }), "player icon change must be detected");
        Check(!MapSnapshotComparer.AssetsEqual(a, a with { PlayerIconW = 50 }), "player icon size change must be detected");
        Check(MapSnapshotComparer.StateEquals(a, a with { PlayerIcon = "data:image/png;base64,CCCC" }), "player icon must not affect state");
        var b = a with { Open = new[] { "hallowMid", "hallowWest" } };
        Check(MapSnapshotComparer.AssetsEqual(a, b), "assets must be equal");
        Check(!MapSnapshotComparer.StateEquals(a, b), "open change must be detected");
        Check(!MapSnapshotComparer.StateEquals(a, a with { South = 0.6 }), "position change must be detected");
        Check(!MapSnapshotComparer.StateEquals(a, a with { HasCompass = 0 }), "compass change must be detected");
        Check(MapSnapshotComparer.StateEquals(a, a with { Regions = Array.Empty<MapRegionAsset>() }), "assets must not affect state");
        Check(!MapSnapshotComparer.AssetsEqual(a, a with { Width = 100 }), "container change must be detected");
        // Landmarks are part of the static assets; open landmarks are part of the dynamic state.
        Check(!MapSnapshotComparer.AssetsEqual(a, a with { Landmarks = Array.Empty<MapLandmarkAsset>() }), "landmark removal must be detected");
        Check(!MapSnapshotComparer.AssetsEqual(a, a with { Landmarks = new[] { landmark with { Name = "Другое" } } }), "landmark name change must be detected");
        Check(!MapSnapshotComparer.AssetsEqual(a, a with { Landmarks = new[] { landmark with { X = 9 } } }), "landmark layout change must be detected");
        Check(MapSnapshotComparer.AssetsEqual(a, a with { OpenLandmarks = new[] { "LMRK_FARM" } }), "open landmarks must not affect assets");
        Check(MapSnapshotComparer.StateEquals(a, a with { Landmarks = Array.Empty<MapLandmarkAsset>() }), "landmarks must not affect state");
        Check(!MapSnapshotComparer.StateEquals(a, a with { OpenLandmarks = new[] { "LMRK_BELLTOWER", "LMRK_FARM" } }), "open landmark change must be detected");
    }

    private static void Serializer()
    {
        var region = new MapRegionAsset("hallowMid", "data:image/png;base64,AAAA", 1057.5, 745.5, 975, 975, 0, 1, 1);
        var landmark = new MapLandmarkAsset("LMRK_BELLTOWER", "Колокольня", "data:image/png;base64,AAAA", 2145, 2208, 150, 150, 0, 1, 1);
        var snapshot = new MapSnapshot(4500, 4500, new[] { region }, new[] { landmark },
            new[] { "hallowMid" }, new[] { "LMRK_BELLTOWER" }, 0.5618, 0.5012, 1);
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
        // Landmark layout carries id, localized name and rectangle (no sprite).
        using var landmarks = JsonDocument.Parse(StateSerializer.SerializeMapLandmarks(snapshot));
        Check(landmarks.RootElement.GetProperty("v").GetInt32() == 1, "landmarks v");
        Check(landmarks.RootElement.GetProperty("type").GetString() == "map_landmarks", "landmarks type");
        var l = landmarks.RootElement.GetProperty("landmarks")[0];
        Check(l.GetProperty("id").GetString() == "LMRK_BELLTOWER", "landmark id");
        Check(l.GetProperty("name").GetString() == "Колокольня", "landmark name");
        Check(l.GetProperty("x").GetDouble() == 2145, "landmark x");
        Check(l.GetProperty("y").GetDouble() == 2208, "landmark y");
        Check(l.GetProperty("w").GetDouble() == 150 && l.GetProperty("h").GetDouble() == 150, "landmark size");
        Check(!l.TryGetProperty("icon", out _), "landmark layout must not carry the sprite");
        using var landmarkAsset = JsonDocument.Parse(StateSerializer.SerializeMapLandmark("LMRK_BELLTOWER", "data:image/png;base64,AAAA"));
        Check(landmarkAsset.RootElement.GetProperty("type").GetString() == "map_landmark", "landmark asset type");
        Check(landmarkAsset.RootElement.GetProperty("id").GetString() == "LMRK_BELLTOWER", "landmark asset id");
        Check(landmarkAsset.RootElement.GetProperty("icon").GetString() == "data:image/png;base64,AAAA", "landmark asset icon");
        using var background = JsonDocument.Parse(StateSerializer.SerializeMapBackgroundChunk("data:image/png;base64,BBBB", 0, 1));
        Check(background.RootElement.GetProperty("type").GetString() == "map_background", "background type");
        Check(background.RootElement.GetProperty("index").GetInt32() == 0, "background index");
        Check(background.RootElement.GetProperty("total").GetInt32() == 1, "background total");
        Check(background.RootElement.GetProperty("data").GetString() == "data:image/png;base64,BBBB", "background data");
        // The full-resolution background exceeds a single transport line, so it is split into ordered
        // chunks that each fit the 1 MiB line limit and reassemble exactly.
        var longUrl = "data:image/png;base64," + new string('A', StateSerializer.MapBackgroundChunkSize * 2 + 10);
        var chunks = new System.Collections.Generic.List<string>(StateSerializer.SerializeMapBackgroundChunks(longUrl));
        Check(chunks.Count == 3, "background chunk count");
        var rebuilt = new System.Text.StringBuilder();
        for (int i = 0; i < chunks.Count; i++)
        {
            Check(chunks[i].Length < 1_048_576, "background chunk must fit the line limit");
            using var chunk = JsonDocument.Parse(chunks[i]);
            Check(chunk.RootElement.GetProperty("index").GetInt32() == i, "background chunk index");
            Check(chunk.RootElement.GetProperty("total").GetInt32() == 3, "background chunk total");
            rebuilt.Append(chunk.RootElement.GetProperty("data").GetString());
        }
        Check(rebuilt.ToString() == longUrl, "background chunks must reassemble");
        // The player marker sprite + size travel in their own message.
        using var playerIcon = JsonDocument.Parse(StateSerializer.SerializeMapPlayerIcon("data:image/png;base64,AAAA", 50, 50));
        Check(playerIcon.RootElement.GetProperty("v").GetInt32() == 1, "player icon v");
        Check(playerIcon.RootElement.GetProperty("type").GetString() == "map_player_icon", "player icon type");
        Check(playerIcon.RootElement.GetProperty("icon").GetString() == "data:image/png;base64,AAAA", "player icon icon");
        Check(playerIcon.RootElement.GetProperty("w").GetDouble() == 50, "player icon w");
        Check(playerIcon.RootElement.GetProperty("h").GetDouble() == 50, "player icon h");
        using var state = JsonDocument.Parse(StateSerializer.SerializeMapState(snapshot));
        Check(state.RootElement.GetProperty("type").GetString() == "map_state", "state type");
        Check(state.RootElement.GetProperty("open")[0].GetString() == "hallowMid", "state open");
        Check(state.RootElement.GetProperty("openLandmarks")[0].GetString() == "LMRK_BELLTOWER", "state openLandmarks");
        Check(state.RootElement.GetProperty("player").GetProperty("south").GetDouble() == 0.5618, "state south");
        Check(state.RootElement.GetProperty("hasCompass").GetInt32() == 1, "state compass");
    }

    private static void Provider()
    {
        var mapUI = new MapUserInterface();
        mapUI.mapFullTransform.sizeDelta = new Vector2(4500, 4500);
        mapUI.mapFullTransform.position = new Vector3(0, 0, 0);
        // The parchment background lives on the Map_Full image (mapFullTransform's GameObject).
        var backgroundGo = new GameObject { name = "Map_Full", activeSelf = true };
        var backgroundImage = new Image();
        backgroundImage.sprite = new Sprite { Id = 9, texture = new Texture { Id = 109, width = 8, height = 8 }, textureRect = new Rect(0, 0, 8, 8) };
        backgroundGo.Add(backgroundImage);
        mapUI.mapFullTransform.gameObject = backgroundGo;
        var go = new GameObject { name = "Hw_Mid", activeSelf = false };
        var image = new Image();
        var texture = new Texture { Id = 20, width = 4, height = 4 };
        image.sprite = new Sprite { Id = 5, texture = texture, textureRect = new Rect(0, 0, 4, 4) };
        image.rectTransform.position = new Vector3(-30, -33, 0);
        image.rectTransform.sizeDelta = new Vector2(975, 975);
        go.Add(image);
        mapUI.hallowMid = go;
        // The player marker sprite lives on the playerIcon GameObject; its on-screen size comes from
        // playerIconRect.sizeDelta (its parent is Map_Full, so the size is in container units).
        var playerGo = new GameObject { name = "PlayerIcon", activeSelf = true };
        var playerImage = new Image();
        playerImage.sprite = new Sprite { Id = 7, texture = new Texture { Id = 70, width = 4, height = 4 }, textureRect = new Rect(0, 0, 4, 4) };
        playerImage.rectTransform.sizeDelta = new Vector2(50, 50);
        playerGo.Add(playerImage);
        mapUI.playerIcon = playerGo;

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
        Check(snapshot.Background.StartsWith("data:image/png;base64,"), "background icon");
        Check(snapshot.PlayerIcon.StartsWith("data:image/png;base64,"), "player icon sprite");
        Check(snapshot.PlayerIconW == 50 && snapshot.PlayerIconH == 50, "player icon size");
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
        Check(Texture2D.Reads == reads + 3, "clear must invalidate the asset cache (region + background + player icon)");
    }

    private static void LandmarkProvider()
    {
        var mapUI = new MapUserInterface();
        mapUI.mapFullTransform.sizeDelta = new Vector2(4500, 4500);
        mapUI.mapFullTransform.position = new Vector3(0, 0, 0);
        var parent = new GameObject { name = "LandmarksParent" };
        mapUI.landmarkParent = parent;

        var go = new GameObject { name = "Landmark_Belltower", activeSelf = false };
        var image = new Image();
        var texture = new Texture { Id = 30, width = 4, height = 4 };
        image.sprite = new Sprite { Id = 6, texture = texture, textureRect = new Rect(0, 0, 4, 4) };
        image.rectTransform.position = new Vector3(-30, -33, 0);
        image.rectTransform.sizeDelta = new Vector2(150, 150);
        go.Add(image);
        go.Add(new MapLandmark { mouseOverTooltip = new MouseOverTooltip { titleKey = "LMRK_BELLTOWER" } });
        parent.AddChild(go);

        var provider = new MapLandmarkProvider();
        var landmarks = provider.TryRead(mapUI, 1);
        Check(landmarks != null, "landmark provider must return assets");
        Check(landmarks!.Count == 1, "one landmark");
        var asset = landmarks[0];
        Check(asset.Id == "LMRK_BELLTOWER", "landmark id from titleKey");
        Check(asset.Name == "Колокольня", "landmark name from fallback table");
        Check(Math.Abs(asset.X - 2145) < 0.001 && Math.Abs(asset.Y - 2208) < 0.001, "landmark layout");
        Check(asset.W == 150 && asset.H == 150, "landmark sprite size");
        Check(asset.Icon.StartsWith("data:image/png;base64,"), "landmark icon");
        Check(provider.ReadOpen().Count == 0, "closed landmark must not be open");

        int reads = Texture2D.Reads;
        provider.TryRead(mapUI, 1);
        Check(Texture2D.Reads == reads, "landmark assets must be cached");

        go.activeSelf = true;
        var open = provider.ReadOpen();
        Check(open.Count == 1 && open[0] == "LMRK_BELLTOWER", "open landmark must be reported");
        Check(Texture2D.Reads == reads, "open read must not re-extract landmark sprites");

        // Localization: DelusionTextFiles overrides the fallback name.
        DelusionTextFiles.instance = new DelusionTextFiles();
        DelusionTextFiles.instance.texts["LMRK_BELLTOWER"] = "Локализованная Колокольня";
        provider.Clear();
        var localized = provider.TryRead(mapUI, 1);
        Check(localized != null && localized[0].Name == "Локализованная Колокольня", "localized name must win");
        DelusionTextFiles.instance = null;

        provider.Clear();
        provider.TryRead(mapUI, 1);
        Check(Texture2D.Reads == reads + 2, "clear must invalidate the landmark cache");
    }
}
