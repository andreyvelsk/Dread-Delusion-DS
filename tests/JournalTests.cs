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
        JournalLabelProvider.Log = _ => { };
        CardSpriteProvider.Log = _ => { };
        Provider();
        Cards();
        Labels();
        Serializer();
        Console.WriteLine("PASS: journal frame + tab sprite, card slot sprite, localized captions and serializer");
    }

    // The frame (Main-Journal-Panel) and the two tab icons (mainTabButtons[1]/[3]) are extracted once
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

    // The card sprites (slot background testButton, slot-active testButton_Selected, the empty
    // placeholder IconUsable and the two spell-grid sprites: the empty spell cell's IconSpells and
    // the locked spell cell's EmblemCross) are read from the equipment panel and cached; Clear must
    // invalidate the cache.
    private static void Cards()
    {
        var cell = MakeImage("itemSlot_1", 70, 70, 1);              // slot background (testButton)
        var button = new Button();
        cell.Add(button);
        button.spriteState = new Button.SpriteState
        {
            selectedSprite = new Sprite
            {
                name = "testButton_Selected",
                Id = 20,
                texture = new Texture { Id = 120, width = 70, height = 70 },
                textureRect = new Rect(0, 0, 70, 70)
            }
        };
        cell.AddChild(MakeImage("icon", 25, 25, 3));                // placeholder (IconUsable)

        var panel = new GameObject { name = "Equipment-Panel", activeSelf = true };
        panel.AddChild(cell);
        // The spell grid: an unlocked cell carries the placeholder IconSpells on its child icon, a
        // locked cell carries the cross EmblemCross.
        var spellCell = MakeImage("SpellSlot_1", 70, 70, 4);
        spellCell.AddChild(MakeImage("icon", 25, 25, 5));
        panel.AddChild(spellCell);
        var lockedCell = MakeImage("DummySpell_5", 70, 70, 6);
        lockedCell.AddChild(MakeImage("icon", 40, 40, 7));
        panel.AddChild(lockedCell);
        var panels = new DelusionCharPanels { equipmentPanel = panel };

        var provider = new CardSpriteProvider();
        var snapshot = provider.TryRead(panels, 1);
        Check(snapshot != null, "card provider must return a snapshot");
        Check(snapshot!.Sprites.Count == 5, "five card sprites must be extracted");
        Check(snapshot.Sprites[0].Id == "slot", "card sprite id must be slot");
        Check(snapshot.Sprites[1].Id == "slot-active", "card sprite id must be slot-active");
        Check(snapshot.Sprites[2].Id == "placeholder", "card sprite id must be placeholder");
        Check(snapshot.Sprites[3].Id == "spell-placeholder", "card sprite id must be spell-placeholder");
        Check(snapshot.Sprites[4].Id == "spell-locked", "card sprite id must be spell-locked");
        Check(snapshot.Sprites[0].Icon.StartsWith("data:image/png;base64,"), "card sprite must be a PNG data URL");

        int reads = Texture2D.Reads;
        provider.TryRead(panels, 1);
        Check(Texture2D.Reads == reads, "card assets must be cached");

        provider.Clear();
        provider.TryRead(panels, 1);
        Check(Texture2D.Reads == reads + 5, "clear must invalidate the card cache (slot + slot-active + placeholder + spell-placeholder + spell-locked)");

        // A panel without an itemSlot_* cell is unavailable (never a partial snapshot).
        var provider2 = new CardSpriteProvider();
        Check(provider2.TryRead(new DelusionCharPanels(), 1) == null, "missing slot must be unavailable");
    }

    // The localized captions are read from the neighbouring sub-tab pages: "Spells" from the
    // Items_Return label under Tab1_Equipment (key SPELLS) and "Usables" from the Items_Return (1)
    // label under Tab2_Spells (key USEABLES), resolved through DelusionTextFiles.GetText.
    private static void Labels()
    {
        var equipment = new GameObject { name = "Equipment", activeSelf = true };
        equipment.AddChild(MakeLabelTab("Tab1_Equipment", "SPELLS"));
        equipment.AddChild(MakeLabelTab("Tab2_Spells", "USEABLES"));
        var panels = new DelusionCharPanels { equipmentPanel = equipment };

        var textFiles = new DelusionTextFiles();
        textFiles.texts["SPELLS"] = "Заклинания";
        textFiles.texts["USEABLES"] = "Расходники";
        DelusionTextFiles.instance = textFiles;

        var provider = new JournalLabelProvider();
        var labels = provider.TryRead(panels, 1);
        Check(labels != null, "label provider must return labels");
        Check(labels!.Spells == "Заклинания", "spells caption must be localized");
        Check(labels.Usables == "Расходники", "usables caption must be localized");

        // Cached per context; Clear invalidates it.
        textFiles.texts["SPELLS"] = "Changed";
        Check(provider.TryRead(panels, 1)!.Spells == "Заклинания", "labels must be cached");
        provider.Clear();
        Check(provider.TryRead(panels, 1)!.Spells == "Changed", "clear must invalidate the label cache");

        // A panel without the sub-tab pages is unavailable (the page keeps its English fallback).
        var provider2 = new JournalLabelProvider();
        Check(provider2.TryRead(new DelusionCharPanels(), 1) == null, "missing equipment panel must be unavailable");
        DelusionTextFiles.instance = null;
    }

    private static GameObject MakeLabelTab(string tabName, string key)
    {
        var tab = new GameObject { name = tabName, activeSelf = true };
        var itemsReturn = new GameObject { name = "Items_Return", activeSelf = true };
        var textGo = new GameObject { name = "Text", activeSelf = true };
        textGo.Add(new LocalisedMenuText { key = key });
        textGo.Add(new Text { text = "[" + key + "]" });
        itemsReturn.AddChild(textGo);
        tab.AddChild(itemsReturn);
        return tab;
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
        // Localized section captions travel with the layout; absent labels serialize as empty strings.
        Check(assets.RootElement.GetProperty("labels").GetProperty("spells").GetString() == "", "labels default spells empty");
        Check(assets.RootElement.GetProperty("labels").GetProperty("usables").GetString() == "", "labels default usables empty");
        using var labeled = JsonDocument.Parse(StateSerializer.SerializeJournalAssets(snapshot, "", new JournalLabels("Заклинания", "Расходники")));
        Check(labeled.RootElement.GetProperty("labels").GetProperty("spells").GetString() == "Заклинания", "labels spells");
        Check(labeled.RootElement.GetProperty("labels").GetProperty("usables").GetString() == "Расходники", "labels usables");
        using var asset = JsonDocument.Parse(StateSerializer.SerializeJournalAsset("frame", "data:image/png;base64,AAAA"));
        Check(asset.RootElement.GetProperty("type").GetString() == "journal_asset", "asset type");
        Check(asset.RootElement.GetProperty("id").GetString() == "frame", "asset id");
        Check(asset.RootElement.GetProperty("icon").GetString() == "data:image/png;base64,AAAA", "asset icon");

        using var cardAssets = JsonDocument.Parse(StateSerializer.SerializeCardAssets(new CardSnapshot(new[] { new CardAsset("slot", "data:image/png;base64,AAAA") })));
        Check(cardAssets.RootElement.GetProperty("v").GetInt32() == 1, "card assets v");
        Check(cardAssets.RootElement.GetProperty("type").GetString() == "card_assets", "card assets type");
        Check(cardAssets.RootElement.GetProperty("sprites")[0].GetProperty("id").GetString() == "slot", "card assets sprite id");
        Check(!cardAssets.RootElement.GetProperty("sprites")[0].TryGetProperty("icon", out _), "card layout must not carry the sprite");
        using var cardAsset = JsonDocument.Parse(StateSerializer.SerializeCardAsset("slot", "data:image/png;base64,AAAA"));
        Check(cardAsset.RootElement.GetProperty("type").GetString() == "card_asset", "card asset type");
        Check(cardAsset.RootElement.GetProperty("id").GetString() == "slot", "card asset id");
        Check(cardAsset.RootElement.GetProperty("icon").GetString() == "data:image/png;base64,AAAA", "card asset icon");
    }
}
