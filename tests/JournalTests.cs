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

    // The frame (Main-Journal-Panel), the four top tab icons (mainTabButtons[0]/[1]/[2]/[3]), the
    // three journal sub-tab icons (DelusionItemDatabase IconQuest/IconQuestComplete/IconMap) and
    // the six journal decor sprites are extracted once and cached; Clear invalidates the cache.
    private static void Provider()
    {
        var mainPanel = MakeImage("Main-Journal-Panel", 413, 336, 1);
        mainPanel.AddChild(MakeImage("DarkPaperPanel", 64, 64, 10));
        mainPanel.AddChild(MakeImage("DarkPaperButton", 64, 64, 11));
        var nested = new GameObject { name = "Nested", activeSelf = true };
        nested.AddChild(MakeImage("DarkPaperHighlight", 64, 64, 12));
        nested.AddChild(MakeImage("DarkPaperPanel_Highlight", 64, 64, 15));
        mainPanel.AddChild(nested);
        mainPanel.AddChild(MakeImage("DarkPaperButton_Disabled", 64, 64, 13));
        var sidePanel = new GameObject { name = "SidePanel", activeSelf = true };
        sidePanel.AddChild(MakeImage("Side-Journal-Panel", 64, 64, 14));
        var panels = new DelusionCharPanels
        {
            mainPanel = mainPanel,
            sidePanel = sidePanel,
            mainTabButtons = new[]
            {
                MakeButton("Inventory neutral", 66, 32, 2, 16),
                MakeButton("Equip neutral", 66, 32, 3, 6),
                MakeButton("Character neutral", 66, 32, 4, 7),
                MakeButton("Quests neutral", 66, 32, 5, 8)
            }
        };
        var database = new DelusionItemDatabase();
        database.SetSprite("IconQuest", MakeSprite("IconQuest", 32, 32, 20));
        database.SetSprite("IconQuestComplete", MakeSprite("IconQuestComplete", 32, 32, 21));
        database.SetSprite("IconMap", MakeSprite("IconMap", 32, 32, 22));
        DelusionItemDatabase.instance = database;

        int readsBefore = Texture2D.Reads;
        var provider = new JournalSpriteProvider();
        var snapshot = provider.TryRead(panels, 1);
        Check(snapshot != null, "provider must return a snapshot");
        Check(snapshot!.FrameWidth == 413 && snapshot.FrameHeight == 336, "frame size must be 413x336");
        Check(snapshot.Frame.StartsWith("data:image/png;base64,"), "frame must be a PNG data URL");
        Check(snapshot.Tabs.Count == 4, "four top tabs must be extracted");
        Check(snapshot.Tabs[0].Id == "backpack" && snapshot.Tabs[1].Id == "inventory"
            && snapshot.Tabs[2].Id == "player" && snapshot.Tabs[3].Id == "quest",
            "top tab ids must be backpack/inventory/player/quest");
        Check(snapshot.Tabs[0].Icon.StartsWith("data:image/png;base64,")
            && snapshot.Tabs[1].Icon.StartsWith("data:image/png;base64,")
            && snapshot.Tabs[2].Icon.StartsWith("data:image/png;base64,")
            && snapshot.Tabs[3].Icon.StartsWith("data:image/png;base64,"), "tab icons must be PNG data URLs");
        Check(snapshot.Tabs[0].ActiveIcon != null && snapshot.Tabs[0].ActiveIcon!.StartsWith("data:image/png;base64,")
            && snapshot.Tabs[1].ActiveIcon != null && snapshot.Tabs[1].ActiveIcon!.StartsWith("data:image/png;base64,")
            && snapshot.Tabs[2].ActiveIcon != null && snapshot.Tabs[2].ActiveIcon!.StartsWith("data:image/png;base64,")
            && snapshot.Tabs[3].ActiveIcon != null && snapshot.Tabs[3].ActiveIcon!.StartsWith("data:image/png;base64,"),
            "active tab icons (Button disabledSprite) must be extracted as PNG data URLs");
        Check(snapshot.Tabs[0].ActiveId == "backpack-active" && snapshot.Tabs[1].ActiveId == "inventory-active"
            && snapshot.Tabs[2].ActiveId == "player-active" && snapshot.Tabs[3].ActiveId == "quest-active",
            "active tab asset ids must be <tab-id>-active");
        Check(snapshot.SubTabs != null && snapshot.SubTabs.Count == 3, "three journal sub-tabs must be extracted");
        Check(snapshot.SubTabs![0].Id == "subtab-active" && snapshot.SubTabs[1].Id == "subtab-completed"
            && snapshot.SubTabs[2].Id == "subtab-map", "sub-tab ids must be active/completed/map");
        for (int i = 0; i < snapshot.SubTabs.Count; i++)
            Check(snapshot.SubTabs[i].Icon.StartsWith("data:image/png;base64,"), "sub-tab icons must be PNG data URLs");
        Check(database.returnSpriteCalls == 3, "the three sub-tab icons must be read from the item database once each");
        Check(snapshot.Decor != null && snapshot.Decor.Count == 6, "all six decor assets must be extracted");
        Check(snapshot.Decor![0].Id == "panel" && snapshot.Decor[1].Id == "side-panel"
            && snapshot.Decor[2].Id == "title-bar" && snapshot.Decor[3].Id == "highlight"
            && snapshot.Decor[4].Id == "row" && snapshot.Decor[5].Id == "subtab-highlight",
            "decor ids must be panel/side-panel/title-bar/highlight/row/subtab-highlight");
        for (int i = 0; i < snapshot.Decor.Count; i++)
            Check(snapshot.Decor[i].Icon.StartsWith("data:image/png;base64,"), "decor icons must be PNG data URLs");
        Check(Texture2D.Reads == readsBefore + 18, "frame + 4 tabs + 4 active tabs + 3 sub-tab icons + 6 decor sprites must be read once");

        int reads = Texture2D.Reads;
        provider.TryRead(panels, 1);
        Check(Texture2D.Reads == reads, "assets must be cached");
        Check(database.returnSpriteCalls == 3, "cached read must not query the sprite database");

        provider.Clear();
        provider.TryRead(panels, 1);
        Check(Texture2D.Reads == reads + 18, "clear must invalidate the cache (frame + 4 tabs + 4 active tabs + 3 sub-tabs + 6 decor)");
        Check(database.returnSpriteCalls == 6, "clear must invalidate the sub-tab database lookups");

        // A different context id also invalidates the cache.
        provider.TryRead(panels, 2);
        Check(Texture2D.Reads == reads + 36, "a context change must invalidate the journal asset cache");

        // Missing database and missing decor still return the base frame and top tabs gracefully,
        // with no sub-tab icons and an empty decor list.
        DelusionItemDatabase.instance = null;
        var fallbackPanels = new DelusionCharPanels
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
        var fallbackProvider = new JournalSpriteProvider();
        var fallback = fallbackProvider.TryRead(fallbackPanels, 1);
        Check(fallback != null, "missing database and decor must still return a snapshot");
        Check(fallback!.Frame.StartsWith("data:image/png;base64,"), "fallback frame must still be extracted");
        Check(fallback.Tabs.Count == 4 && fallback.Tabs[0].Id == "backpack" && fallback.Tabs[1].Id == "inventory"
            && fallback.Tabs[2].Id == "player" && fallback.Tabs[3].Id == "quest",
            "fallback top tabs must be backpack/inventory/player/quest");
        Check(fallback.Tabs[0].ActiveIcon == null && fallback.Tabs[1].ActiveIcon == null
            && fallback.Tabs[2].ActiveIcon == null && fallback.Tabs[3].ActiveIcon == null,
            "missing active sprites leave ActiveIcon null (the page falls back to the neutral icon)");
        Check(fallback.SubTabs != null && fallback.SubTabs.Count == 0, "missing database must yield no sub-tab icons");
        Check(fallback.Decor != null && fallback.Decor.Count == 0, "missing decor must yield an empty decor list");

        // A panel without a frame image is unavailable (never a partial snapshot).
        var provider2 = new JournalSpriteProvider();
        Check(provider2.TryRead(new DelusionCharPanels(), 1) == null, "missing frame must be unavailable");
        DelusionItemDatabase.instance = null;
    }

    // The card sprites (slot border DarkPaperHighlight from the inventory page, slot-active
    // testButton_Selected, the empty placeholder IconUsable and the two spell-grid sprites: the
    // empty spell cell's IconSpells and the locked spell cell's EmblemCross) are read and cached;
    // Clear must invalidate the cache.
    private static void Cards()
    {
        var inventorySlot = MakeImage("invSlot_1", 70, 70, 8);       // card border (DarkPaperHighlight)
        var inventory = new GameObject { name = "Inventory", activeSelf = true };
        inventory.AddChild(inventorySlot);

        var cell = MakeImage("itemSlot_1", 70, 70, 1);              // equipment cell (testButton)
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
        var panels = new DelusionCharPanels { inventoryPanel = inventory, equipmentPanel = panel };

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

        // A panel without an invSlot_* cell is unavailable (never a partial snapshot).
        var provider2 = new CardSpriteProvider();
        Check(provider2.TryRead(new DelusionCharPanels(), 1) == null, "missing slot must be unavailable");
        // The inventory panel is optional when mainPanel still contains the invSlot_* cells.
        var provider3 = new CardSpriteProvider();
        var mainWithInventory = new DelusionCharPanels { mainPanel = inventory };
        var fallback = provider3.TryRead(mainWithInventory, 1);
        Check(fallback != null && fallback.Sprites.Count == 1 && fallback.Sprites[0].Id == "slot",
            "mainPanel invSlot_* fallback must yield the card border");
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
        textFiles.texts["SPELLS"] = "Spells";
        textFiles.texts["USEABLES"] = "Usables";
        DelusionTextFiles.instance = textFiles;

        var provider = new JournalLabelProvider();
        var labels = provider.TryRead(panels, 1);
        Check(labels != null, "label provider must return labels");
        Check(labels!.Spells == "Spells", "spells caption must be localized");
        Check(labels.Usables == "Usables", "usables caption must be localized");

        // Labels are dynamic: a language change must be picked up on the very next read, without a
        // context change or Clear (the page must never keep captions from the old language).
        textFiles.texts["SPELLS"] = "Заклинания";
        textFiles.texts["USEABLES"] = "Расходники";
        var switched = provider.TryRead(panels, 1);
        Check(switched != null && switched.Spells == "Заклинания" && switched.Usables == "Расходники",
            "language change must be reflected immediately");
        textFiles.texts["SPELLS"] = "Spells";
        textFiles.texts["USEABLES"] = "Usables";
        Check(provider.TryRead(panels, 1)!.Spells == "Spells", "switching back must also be reflected immediately");
        provider.Clear();
        textFiles.texts["SPELLS"] = "Changed";
        Check(provider.TryRead(panels, 1)!.Spells == "Changed", "clear must reset the cached label keys");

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

    private static Sprite MakeSprite(string name, int width, int height, int id) => new()
    {
        name = name,
        Id = id,
        texture = new Texture { Id = id + 100, width = width, height = height },
        textureRect = new Rect(0, 0, width, height)
    };

    private static Button MakeButton(string name, int width, int height, int id, int? activeId = null)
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
        if (activeId is int active)
        {
            button.spriteState = new Button.SpriteState
            {
                disabledSprite = new Sprite
                {
                    name = name.Replace(" neutral", " selected"),
                    Id = active,
                    texture = new Texture { Id = active + 100, width = width, height = height },
                    textureRect = new Rect(0, 0, width, height)
                }
            };
        }
        return button;
    }

    private static void Serializer()
    {
        var snapshot = new JournalSnapshot("data:image/png;base64,AAAA", 413, 336,
            new[]
            {
                new JournalTabAsset("backpack", "data:image/png;base64,AAAA_BAG", "data:image/png;base64,AAAA_BAG_ACTIVE"),
                new JournalTabAsset("inventory", "data:image/png;base64,BBBB", "data:image/png;base64,BBBB_ACTIVE"),
                new JournalTabAsset("player", "data:image/png;base64,PPPP", "data:image/png;base64,PPPP_ACTIVE"),
                new JournalTabAsset("quest", "data:image/png;base64,CCCC", "data:image/png;base64,CCCC_ACTIVE")
            },
            null,
            new[]
            {
                new JournalTabAsset("subtab-active", "data:image/png;base64,DDDD"),
                new JournalTabAsset("subtab-completed", "data:image/png;base64,EEEE"),
                new JournalTabAsset("subtab-map", "data:image/png;base64,FFFF")
            });
        using var assets = JsonDocument.Parse(StateSerializer.SerializeJournalAssets(snapshot));
        Check(assets.RootElement.GetProperty("v").GetInt32() == 1, "assets v");
        Check(assets.RootElement.GetProperty("type").GetString() == "journal_assets", "assets type");
        Check(assets.RootElement.GetProperty("frameWidth").GetInt32() == 413, "assets frameWidth");
        Check(assets.RootElement.GetProperty("frameHeight").GetInt32() == 336, "assets frameHeight");
        Check(assets.RootElement.GetProperty("tabs").GetArrayLength() == 4, "assets tab count");
        Check(assets.RootElement.GetProperty("tabs")[0].GetProperty("id").GetString() == "backpack", "assets tab id");
        Check(assets.RootElement.GetProperty("tabs")[2].GetProperty("id").GetString() == "player", "assets player tab id");
        Check(assets.RootElement.GetProperty("tabs")[3].GetProperty("id").GetString() == "quest", "assets quest tab id");
        Check(!assets.RootElement.GetProperty("tabs")[0].TryGetProperty("icon", out _), "layout must not carry the sprite");
        Check(assets.RootElement.GetProperty("subtabs")[0].GetProperty("id").GetString() == "subtab-active", "assets subtab id");
        Check(assets.RootElement.GetProperty("subtabs").GetArrayLength() == 3, "assets subtab count");
        Check(!assets.RootElement.GetProperty("subtabs")[0].TryGetProperty("icon", out _), "subtab layout must not carry the sprite");
        // Localized section captions travel with the layout; absent labels serialize as empty strings.
        Check(assets.RootElement.GetProperty("labels").GetProperty("spells").GetString() == "", "labels default spells empty");
        Check(assets.RootElement.GetProperty("labels").GetProperty("usables").GetString() == "", "labels default usables empty");
        using var labeled = JsonDocument.Parse(StateSerializer.SerializeJournalAssets(snapshot, "", new JournalLabels("Spells", "Usables")));
        Check(labeled.RootElement.GetProperty("labels").GetProperty("spells").GetString() == "Spells", "labels spells");
        Check(labeled.RootElement.GetProperty("labels").GetProperty("usables").GetString() == "Usables", "labels usables");
        // Dynamic localized captions have their own message, independent of the static asset cache.
        using var journalLabels = JsonDocument.Parse(StateSerializer.SerializeJournalLabels(new JournalLabels("Заклинания", "Расходники")));
        Check(journalLabels.RootElement.GetProperty("v").GetInt32() == 1, "journal_labels v");
        Check(journalLabels.RootElement.GetProperty("type").GetString() == "journal_labels", "journal_labels type");
        Check(journalLabels.RootElement.GetProperty("labels").GetProperty("spells").GetString() == "Заклинания", "journal_labels spells");
        Check(journalLabels.RootElement.GetProperty("labels").GetProperty("usables").GetString() == "Расходники", "journal_labels usables");
        using var asset = JsonDocument.Parse(StateSerializer.SerializeJournalAsset("frame", "data:image/png;base64,AAAA"));
        Check(asset.RootElement.GetProperty("type").GetString() == "journal_asset", "asset type");
        Check(asset.RootElement.GetProperty("id").GetString() == "frame", "asset id");
        Check(asset.RootElement.GetProperty("icon").GetString() == "data:image/png;base64,AAAA", "asset icon");
        Check(snapshot.Tabs[0].ActiveId == "backpack-active" && snapshot.Tabs[1].ActiveId == "inventory-active"
            && snapshot.Tabs[2].ActiveId == "player-active" && snapshot.Tabs[3].ActiveId == "quest-active",
            "active tab asset ids");
        using var activeAsset = JsonDocument.Parse(StateSerializer.SerializeJournalAsset(snapshot.Tabs[0].ActiveId, snapshot.Tabs[0].ActiveIcon!));
        Check(activeAsset.RootElement.GetProperty("id").GetString() == "backpack-active", "active tab asset id");
        Check(activeAsset.RootElement.GetProperty("icon").GetString() == "data:image/png;base64,AAAA_BAG_ACTIVE", "active tab asset icon");
        // Decor sprites travel through the same journal_asset message with their decor id.
        using var decorAsset = JsonDocument.Parse(StateSerializer.SerializeJournalAsset("panel", "data:image/png;base64,DECOR"));
        Check(decorAsset.RootElement.GetProperty("v").GetInt32() == 1, "decor asset v");
        Check(decorAsset.RootElement.GetProperty("type").GetString() == "journal_asset", "decor asset type");
        Check(decorAsset.RootElement.GetProperty("id").GetString() == "panel", "decor asset id");
        Check(decorAsset.RootElement.GetProperty("icon").GetString() == "data:image/png;base64,DECOR", "decor asset icon");
        var decorated = snapshot with
        {
            Decor = new[] { new JournalTabAsset("panel", "data:image/png;base64,DECOR") }
        };
        using var decoratedLayout = JsonDocument.Parse(StateSerializer.SerializeJournalAssets(decorated));
        Check(decoratedLayout.RootElement.GetProperty("tabs").GetArrayLength() == 4,
            "decor must not change the tab layout");
        Check(decoratedLayout.RootElement.GetProperty("subtabs").GetArrayLength() == 3,
            "decor must not change the subtab layout");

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
