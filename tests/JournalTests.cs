using System.Text.Json;
using DreadDelusionCompanion.Domain;
using DreadDelusionCompanion.GameAdapter;
using DreadDelusionCompanion.Protocol;
using UnityEngine;
using UnityEngine.UI;

static class JournalTests
{
    private static void Check(bool value, string message) { if (!value) throw new Exception(message); }

    public static void Main()
    {
        JournalSpriteProvider.Log = _ => { };
        Provider();
        Serializer();
        Console.WriteLine("PASS: journal frame + tab sprite extraction and serializer");
    }

    // The frame (Main-Journal-Panel) and the two tab icons (mainTabButtons[0]/[3]) are extracted once
    // and cached; Clear must invalidate the cache.
    private static void Provider()
    {
        var panels = new DelusionCharPanels
        {
            mainPanel = MakeImage("Main-Journal-Panel", 413, 336, 1),
            mainTabButtons = new[]
            {
                MakeButton("Inventory neutral", 66, 32, 2),
                MakeButton("Equip neutral", 66, 32, 3),
                MakeButton("Character neutral", 66, 32, 4),
                MakeButton("Quests neutral", 66, 32, 5)
            }
        };

        var provider = new JournalSpriteProvider();
        var snapshot = provider.TryRead(panels, 1);
        Check(snapshot != null, "provider must return a snapshot");
        Check(snapshot!.FrameWidth == 413 && snapshot.FrameHeight == 336, "frame size must be 413x336");
        Check(snapshot.Frame.StartsWith("data:image/png;base64,"), "frame must be a PNG data URL");
        Check(snapshot.Tabs.Count == 2, "two tabs must be extracted");
        Check(snapshot.Tabs[0].Id == "inventory" && snapshot.Tabs[1].Id == "quest", "tab ids must be inventory/quest");
        Check(snapshot.Tabs[0].Icon.StartsWith("data:image/png;base64,"), "tab must be a PNG data URL");

        int reads = Texture2D.Reads;
        provider.TryRead(panels, 1);
        Check(Texture2D.Reads == reads, "assets must be cached");

        provider.Clear();
        provider.TryRead(panels, 1);
        Check(Texture2D.Reads == reads + 3, "clear must invalidate the cache (frame + 2 tabs)");

        // A panel without a frame image is unavailable (never a partial snapshot).
        var provider2 = new JournalSpriteProvider();
        Check(provider2.TryRead(new DelusionCharPanels(), 1) == null, "missing frame must be unavailable");
    }

    private static GameObject MakeImage(string name, int width, int height, int id)
    {
        var go = new GameObject { name = name, activeSelf = true };
        var image = new Image
        {
            sprite = new Sprite
            {
                name = name,
                Id = id,
                texture = new Texture { Id = id + 100, width = width, height = height },
                textureRect = new Rect(0, 0, width, height)
            }
        };
        go.Add(image);
        return go;
    }

    private static Button MakeButton(string name, int width, int height, int id)
    {
        var go = new GameObject { name = name, activeSelf = true };
        var button = new Button();
        go.Add(button);
        var image = new Image
        {
            sprite = new Sprite
            {
                name = name,
                Id = id,
                texture = new Texture { Id = id + 100, width = width, height = height },
                textureRect = new Rect(0, 0, width, height)
            }
        };
        go.Add(image);
        button.targetGraphic = image;
        return button;
    }

    private static void Serializer()
    {
        var snapshot = new JournalSnapshot("data:image/png;base64,AAAA", 413, 336,
            new[] { new JournalTabAsset("inventory", "data:image/png;base64,BBBB"), new JournalTabAsset("quest", "data:image/png;base64,CCCC") });
        using var assets = JsonDocument.Parse(StateSerializer.SerializeJournalAssets(snapshot));
        Check(assets.RootElement.GetProperty("v").GetInt32() == 1, "assets v");
        Check(assets.RootElement.GetProperty("type").GetString() == "journal_assets", "assets type");
        Check(assets.RootElement.GetProperty("frameWidth").GetInt32() == 413, "assets frameWidth");
        Check(assets.RootElement.GetProperty("frameHeight").GetInt32() == 336, "assets frameHeight");
        Check(assets.RootElement.GetProperty("tabs")[0].GetProperty("id").GetString() == "inventory", "assets tab id");
        Check(!assets.RootElement.GetProperty("tabs")[0].TryGetProperty("icon", out _), "layout must not carry the sprite");
        using var asset = JsonDocument.Parse(StateSerializer.SerializeJournalAsset("frame", "data:image/png;base64,AAAA"));
        Check(asset.RootElement.GetProperty("type").GetString() == "journal_asset", "asset type");
        Check(asset.RootElement.GetProperty("id").GetString() == "frame", "asset id");
        Check(asset.RootElement.GetProperty("icon").GetString() == "data:image/png;base64,AAAA", "asset icon");
    }
}
