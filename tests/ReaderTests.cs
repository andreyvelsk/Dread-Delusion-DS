using DreadDelusionCompanion.GameAdapter;
using UnityEngine;
using UnityEngine.UI;
using GameTask = global::Task;

static class ReaderTests
{
    private static void Check(bool value, string message) { if (!value) throw new Exception(message); }

    public static void Main()
    {
        MapSpriteProvider.Log = _ => { };
        JournalSpriteProvider.Log = _ => { };
        MapCacheSurvivesUnloadedRegion();
        Console.WriteLine("PASS: map sprite cache survives an unloaded region");
        MapRefreshesRegionsBeforeOpen();
        Console.WriteLine("PASS: map refreshes discovered regions before the in-game map is opened");
        MapLandmarkCacheSurvivesUnloadedRegion();
        Console.WriteLine("PASS: map landmark cache survives an unloaded region and resets on a context change");
        JournalCacheSurvivesUnloadedRegion();
        Console.WriteLine("PASS: journal asset cache survives an unloaded region and resets on a context change");
        SpellSlotsRead();
        Console.WriteLine("PASS: spell slots, active index and casting-based available count are read");
        IncludeAssetsFalseSkipsExtraction();
        Console.WriteLine("PASS: includeAssets:false reads only the dynamic state and never extracts sprites");
        QuestReadAndContextClear();
        Console.WriteLine("PASS: quests are read through the reader and ClearContext clears the quest icon cache");
    }

    // When the page already holds the static assets for the current cache key, ReadMap/ReadJournal/
    // ReadCards are called with includeAssets:false: no sprite is extracted (the provider caches are
    // untouched), but the map still yields its dynamic state (open regions after RefreshData, player
    // position, compass). A later includeAssets:true extracts exactly as before.
    private static void IncludeAssetsFalseSkipsExtraction()
    {
        // --- map: dynamic state without a single sprite extraction ---
        var mapUI = new MapUserInterface();
        mapUI.mapFullTransform.sizeDelta = new Vector2(4500, 4500);
        mapUI.mapFullTransform.position = new Vector3(0, 0, 0);
        var regionGo = new GameObject { name = "Hw_Mid", activeSelf = false };
        var regionImage = new Image();
        var regionTexture = new Texture { Id = 20, width = 4, height = 4 };
        regionImage.sprite = new Sprite { Id = 5, texture = regionTexture, textureRect = new Rect(0, 0, 4, 4) };
        regionImage.rectTransform.position = new Vector3(-30, -33, 0);
        regionImage.rectTransform.sizeDelta = new Vector2(975, 975);
        regionGo.Add(regionImage);
        mapUI.hallowMid = regionGo;
        mapUI.discovered.Add("hallowMid");
        mapUI.hasCompass = 1;
        // A landmark whose open state must be read live even when no sprite is extracted.
        var landmarkParent = new GameObject { name = "LandmarksParent" };
        mapUI.landmarkParent = landmarkParent;
        var landmarkGo = new GameObject { name = "Landmark_Belltower", activeSelf = true };
        var landmarkImage = new Image();
        var landmarkTexture = new Texture { Id = 30, width = 4, height = 4 };
        landmarkImage.sprite = new Sprite { Id = 6, texture = landmarkTexture, textureRect = new Rect(0, 0, 4, 4) };
        landmarkImage.rectTransform.position = new Vector3(-30, -33, 0);
        landmarkImage.rectTransform.sizeDelta = new Vector2(150, 150);
        landmarkGo.Add(landmarkImage);
        landmarkGo.Add(new MapLandmark { mouseOverTooltip = new MouseOverTooltip { titleKey = "LMRK_BELLTOWER" } });
        landmarkParent.AddChild(landmarkGo);
        DelusionBooks.instance = new DelusionBooks { mapUI = mapUI };
        DelusionRegions.instance = new DelusionRegions { currentMasterRegion = 1 };
        var stats = new DelusionStats { Id = 7, characterStats = new CharacterStats() };
        UnityEngine.Object.FindObjectOfTypeResult = new GetPlayerMapPos { southPercentage = 0.5f, westPercentage = 0.25f };

        var reader = new DreadDelusionV1Reader();
        int before = Texture2D.Reads;
        var dynamicOnly = reader.ReadMap(stats, includeAssets: false);
        Check(dynamicOnly != null, "an asset-less map read must still return the dynamic state");
        Check(Texture2D.Reads == before, "includeAssets:false must not extract a single map sprite");
        Check(dynamicOnly!.Regions.Count == 0 && dynamicOnly.Landmarks.Count == 0, "an asset-less read carries no assets");
        Check(dynamicOnly.Open.Count == 1 && dynamicOnly.Open[0] == "hallowMid", "the open region must be read after RefreshData");
        Check(dynamicOnly.OpenLandmarks.Count == 1 && dynamicOnly.OpenLandmarks[0] == "LMRK_BELLTOWER", "the open landmark must be read with includeAssets:false");
        Check(dynamicOnly.South == 0.5 && dynamicOnly.West == 0.25, "the player position must be read");
        Check(dynamicOnly.HasCompass == 1, "the compass flag must be read");
        Check(mapUI.refreshDataCalls == 1, "RefreshData must still run for the dynamic state");

        var withAssets = reader.ReadMap(stats);
        Check(withAssets != null && withAssets.Regions.Count == 1, "includeAssets:true must extract the map sprite");
        Check(withAssets!.Landmarks.Count == 1, "includeAssets:true must extract the landmark");
        Check(Texture2D.Reads == before + 2, "includeAssets:true must extract the map and landmark sprites once");
        UnityEngine.Object.FindObjectOfTypeResult = null;

        // --- journal: no extraction, and the cache is untouched for a later read ---
        var panels = new DelusionCharPanels
        {
            mainPanel = JournalImage("Main-Journal-Panel", 413, 336, 1),
            mainTabButtons = new[]
            {
                JournalButton("Inventory neutral", 66, 32, 2),
                JournalButton("Equip neutral", 66, 32, 3, 6),
                JournalButton("Character neutral", 66, 32, 4),
                JournalButton("Quests neutral", 66, 32, 5, 7)
            }
        };
        DelusionCharPanels.instance = panels;
        var journalReader = new DreadDelusionV1Reader();
        int beforeJournal = Texture2D.Reads;
        Check(journalReader.ReadJournal(stats, includeAssets: false) == null, "includeAssets:false must return no journal snapshot");
        Check(Texture2D.Reads == beforeJournal, "includeAssets:false must not extract journal assets");
        var journal = journalReader.ReadJournal(stats);
        Check(journal != null && journal.FrameWidth == 413, "includeAssets:true must extract the journal assets");
        Check(Texture2D.Reads == beforeJournal + 6, "the journal frame, three top tabs and two active tabs must be extracted normally afterwards");

        // --- cards: no extraction, and the cache is untouched for a later read ---
        var cell = new GameObject { name = "itemSlot_1", activeSelf = true };
        var cellImage = new Image();
        cellImage.sprite = new Sprite { Id = 10, texture = new Texture { Id = 110, width = 70, height = 70 }, textureRect = new Rect(0, 0, 70, 70) };
        cell.Add(cellImage);
        var button = new Button();
        cell.Add(button);
        button.spriteState = new Button.SpriteState { selectedSprite = new Sprite { Id = 20, texture = new Texture { Id = 120, width = 70, height = 70 }, textureRect = new Rect(0, 0, 70, 70) } };
        var icon = new GameObject { name = "icon", activeSelf = true };
        var iconImage = new Image();
        iconImage.sprite = new Sprite { Id = 30, texture = new Texture { Id = 130, width = 25, height = 25 }, textureRect = new Rect(0, 0, 25, 25) };
        icon.Add(iconImage);
        cell.AddChild(icon);
        var equipmentPanel = new GameObject { name = "Equipment-Panel", activeSelf = true };
        equipmentPanel.AddChild(cell);
        panels.equipmentPanel = equipmentPanel;
        var inventorySlot = new GameObject { name = "invSlot_1", activeSelf = true };
        var inventorySlotImage = new Image();
        inventorySlotImage.sprite = new Sprite { Id = 40, texture = new Texture { Id = 140, width = 70, height = 70 }, textureRect = new Rect(0, 0, 70, 70) };
        inventorySlot.Add(inventorySlotImage);
        var inventoryPanel = new GameObject { name = "Inventory-Panel", activeSelf = true };
        inventoryPanel.AddChild(inventorySlot);
        panels.inventoryPanel = inventoryPanel;
        var cardReader = new DreadDelusionV1Reader();
        int beforeCards = Texture2D.Reads;
        Check(cardReader.ReadCards(stats, includeAssets: false) == null, "includeAssets:false must return no card snapshot");
        Check(Texture2D.Reads == beforeCards, "includeAssets:false must not extract card assets");
        var cards = cardReader.ReadCards(stats);
        Check(cards != null && cards.Sprites.Count >= 1 && cards.Sprites[0].Id == "slot", "includeAssets:true must extract the card assets");
        Check(Texture2D.Reads == beforeCards + 3, "the slot, active and placeholder sprites must be extracted normally afterwards");

        DelusionCharPanels.instance = null;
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

    // The landmark sprites/layout are static for a game context, so the landmark cache must survive
    // an unloaded region (currentMasterRegion == 0) exactly like the region cache, and must be
    // re-extracted only on a real context change (a new DelusionStats instance).
    private static void MapLandmarkCacheSurvivesUnloadedRegion()
    {
        var mapUI = new MapUserInterface();
        mapUI.mapFullTransform.sizeDelta = new Vector2(4500, 4500);
        mapUI.mapFullTransform.position = new Vector3(0, 0, 0);
        var region = new GameObject { name = "Hw_Mid", activeSelf = true };
        var regionImage = new Image();
        var regionTexture = new Texture { Id = 20, width = 4, height = 4 };
        regionImage.sprite = new Sprite { Id = 5, texture = regionTexture, textureRect = new Rect(0, 0, 4, 4) };
        regionImage.rectTransform.position = new Vector3(-30, -33, 0);
        regionImage.rectTransform.sizeDelta = new Vector2(975, 975);
        region.Add(regionImage);
        mapUI.hallowMid = region;

        var parent = new GameObject { name = "LandmarksParent" };
        mapUI.landmarkParent = parent;
        var landmarkGo = new GameObject { name = "Landmark_Belltower", activeSelf = true };
        var landmarkImage = new Image();
        var landmarkTexture = new Texture { Id = 30, width = 4, height = 4 };
        landmarkImage.sprite = new Sprite { Id = 6, texture = landmarkTexture, textureRect = new Rect(0, 0, 4, 4) };
        landmarkImage.rectTransform.position = new Vector3(-30, -33, 0);
        landmarkImage.rectTransform.sizeDelta = new Vector2(150, 150);
        landmarkGo.Add(landmarkImage);
        landmarkGo.Add(new MapLandmark { mouseOverTooltip = new MouseOverTooltip { titleKey = "LMRK_BELLTOWER" } });
        parent.AddChild(landmarkGo);

        DelusionBooks.instance = new DelusionBooks { mapUI = mapUI };
        DelusionRegions.instance = new DelusionRegions { currentMasterRegion = 1 };
        var stats = new DelusionStats { Id = 7, characterStats = new CharacterStats() };

        var reader = new DreadDelusionV1Reader();
        int before = Texture2D.Reads;
        var first = reader.ReadMap(stats);
        Check(first != null && first.Landmarks.Count == 1, "landmark must be read");
        Check(first!.OpenLandmarks.Count == 1 && first.OpenLandmarks[0] == "LMRK_BELLTOWER", "open landmark must be reported");
        int reads = Texture2D.Reads;
        Check(reads == before + 2, "first read must extract the region and landmark sprites once");

        // Region not loaded: Read must not drop the landmark cache.
        DelusionRegions.instance.currentMasterRegion = 0;
        var unavailable = reader.Read(stats);
        Check(!unavailable.Play, "unloaded region must be unavailable");

        // Region loaded again with the same context: the cached landmark sprite must be reused.
        DelusionRegions.instance.currentMasterRegion = 1;
        var second = reader.ReadMap(stats);
        Check(second != null && second.Landmarks.Count == 1, "landmark must be read again");
        Check(Texture2D.Reads == reads, "unloaded region must not re-extract landmark sprites");

        // A real context change (new DelusionStats instance) must re-extract region + landmark.
        var other = new DelusionStats { Id = 8, characterStats = new CharacterStats() };
        reader.ReadMap(other);
        Check(Texture2D.Reads == reads + 2, "context change must re-extract region and landmark sprites");
    }

    // The journal UI assets are static for a game context, so their cache must survive an unloaded
    // region (currentMasterRegion == 0) and only reset on a real context change.
    private static void JournalCacheSurvivesUnloadedRegion()
    {
        var panels = new DelusionCharPanels
        {
            mainPanel = JournalImage("Main-Journal-Panel", 413, 336, 1),
            mainTabButtons = new[]
            {
                JournalButton("Inventory neutral", 66, 32, 2),
                JournalButton("Equip neutral", 66, 32, 3, 6),
                JournalButton("Character neutral", 66, 32, 4),
                JournalButton("Quests neutral", 66, 32, 5, 7)
            }
        };
        DelusionCharPanels.instance = panels;
        DelusionRegions.instance = new DelusionRegions { currentMasterRegion = 1 };
        var stats = new DelusionStats { Id = 7, characterStats = new CharacterStats() };

        var reader = new DreadDelusionV1Reader();
        int before = Texture2D.Reads;
        var first = reader.ReadJournal(stats);
        Check(first != null && first.FrameWidth == 413, "journal must be read");
        int reads = Texture2D.Reads;
        Check(reads == before + 6, "journal must extract the frame, three top tabs and two active tabs once");

        // Region not loaded: Read must not drop the journal asset cache.
        DelusionRegions.instance.currentMasterRegion = 0;
        reader.Read(stats);
        DelusionRegions.instance.currentMasterRegion = 1;
        reader.ReadJournal(stats);
        Check(Texture2D.Reads == reads, "unloaded region must not re-extract journal assets");

        // A real context change (new DelusionStats instance) must re-extract.
        var other = new DelusionStats { Id = 8, characterStats = new CharacterStats() };
        reader.ReadJournal(other);
        Check(Texture2D.Reads == reads + 6, "context change must re-extract journal assets");

        DelusionCharPanels.instance = null;
    }

    private static GameObject JournalImage(string name, int width, int height, int id)
    {
        var go = new GameObject { name = name, activeSelf = true };
        var image = new Image();
        image.sprite = new Sprite { name = name, Id = id, texture = new Texture { Id = id + 100, width = width, height = height }, textureRect = new Rect(0, 0, width, height) };
        go.Add(image);
        return go;
    }

    private static Button JournalButton(string name, int width, int height, int id, int? activeId = null)
    {
        var go = new GameObject { name = name, activeSelf = true };
        var button = new Button();
        go.Add(button);
        var image = new Image();
        image.sprite = new Sprite { name = name, Id = id, texture = new Texture { Id = id + 100, width = width, height = height }, textureRect = new Rect(0, 0, width, height) };
        go.Add(image);
        button.targetGraphic = image;
        if (activeId is int active)
        {
            button.spriteState = new Button.SpriteState
            {
                disabledSprite = new Sprite { name = name.Replace(" neutral", " selected"), Id = active, texture = new Texture { Id = active + 100, width = width, height = height }, textureRect = new Rect(0, 0, width, height) }
            };
        }
        return button;
    }

    // ST-16: the spell row reads the six eqpSpells cards, the active spell quick-slot
    // (CharacterStats.spellQuickSlot) and the number of slots unlocked by the "Casting" (casting)
    // skill: 1 + clamp(floor(casting / 10) - 1, 0, 5). A missing or wrong-length array degrades to
    // an unavailable snapshot instead of throwing.
    private static void SpellSlotsRead()
    {
        DelusionRegions.instance = new DelusionRegions { currentMasterRegion = 1 };
        var stats = new DelusionStats
        {
            Id = 7,
            characterStats = new CharacterStats { spellQuickSlot = 2, casting = new Stat { Value = 40 } }
        };
        DelusionEquipment.instance = new DelusionEquipment
        {
            eqpSpells = new ItemInstance?[]
            {
                Spell("spell-home", "SPELL_HOME", "Return Home", "Rare", 1),
                null,
                Spell("spell-charm", "SPELL_CHARM", "Charm", "Common", 1),
                null, null, null
            }
        };

        var reader = new DreadDelusionV1Reader();
        var spells = reader.Read(stats).SpellSlots;
        Check(spells is { Available: true }, "spell slots must be read");
        var read = spells!;
        Check(read.Slots.Count == 6, "six spell slots must be read");
        Check(read.Slots[0]!.InstanceId == "spell-home" && read.Slots[0]!.ItemId == "SPELL_HOME"
            && read.Slots[0]!.Name == "Return Home" && read.Slots[0]!.Rarity == "Rare", "first spell must be read");
        Check(read.Slots[1] == null, "an empty spell slot must stay null");
        Check(read.Slots[2]!.Name == "Charm", "third spell must be read");
        Check(read.ActiveIndex == 2, "the active spell quick-slot must be read");
        Check(read.AvailableCount == 4, "casting 40 must unlock 4 slots");

        // Boundary values of the casting -> available-count formula.
        Check(AvailableCount(0) == 1, "casting 0 must unlock 1 slot");
        Check(AvailableCount(10) == 1, "casting 10 must unlock 1 slot");
        Check(AvailableCount(20) == 2, "casting 20 must unlock 2 slots");
        Check(AvailableCount(40) == 4, "casting 40 must unlock 4 slots");
        Check(AvailableCount(60) == 6, "casting 60 must unlock 6 slots");
        Check(AvailableCount(100) == 6, "casting above 60 must stay capped at 6 slots");

        // A missing spell array degrades to an unavailable snapshot.
        DelusionEquipment.instance = new DelusionEquipment { eqpSpells = null };
        var missing = reader.Read(stats).SpellSlots;
        Check(missing is { Available: false }, "a missing spell array must be unavailable");
        Check(missing!.Reason == "spell-slot array unavailable", "a missing spell array must report a reason");

        // A wrong-length array degrades to an unavailable snapshot too.
        DelusionEquipment.instance = new DelusionEquipment { eqpSpells = new ItemInstance?[5] };
        var wrongLength = reader.Read(stats).SpellSlots;
        Check(wrongLength is { Available: false }, "a wrong-length spell array must be unavailable");

        DelusionEquipment.instance = null;
    }

    // DreadDelusionV1Reader.ReadQuests delegates to QuestSnapshotProvider and ClearContext resets
    // its per-context quest icon cache.
    private static void QuestReadAndContextClear()
    {
        var database = new DelusionItemDatabase();
        database.SetSprite("QUEST_ICON", new Sprite
        {
            name = "QuestIcon",
            Id = 40,
            texture = new Texture { Id = 140, width = 8, height = 8 },
            textureRect = new Rect(0, 0, 8, 8)
        });
        DelusionItemDatabase.instance = database;
        DelusionTasks.instance = new DelusionTasks
        {
            playerTasks = new TaskData
            {
                taskDataList = new List<GameTask>
                {
                    new GameTask
                    {
                        taskID = "q1", taskTitle = "First", taskSpriteID = "QUEST_ICON",
                        activeStage = new TaskStage { stageID = "s1", stageDescription = "Do it" }
                    }
                }
            }
        };
        var stats = new DelusionStats { Id = 7 };
        var reader = new DreadDelusionV1Reader();
        int before = Texture2D.Reads;
        var first = reader.ReadQuests(stats);
        Check(first.Available && first.Quests.Count == 1 && first.Quests[0].Id == "q1",
            "reader must read the active quest list");
        Check(first.Quests[0].Title == "First" && first.Quests[0].Description == "Do it",
            "reader must read quest title and active stage description");
        Check(first.Quests[0].Icon.StartsWith("data:image/png;base64,"), "reader must resolve the quest icon");
        Check(Texture2D.Reads == before + 1, "reader must read the quest icon texture once");

        var cached = reader.ReadQuests(stats);
        Check(cached.Quests[0].Icon == first.Quests[0].Icon, "reader must reuse the cached quest icon");
        Check(Texture2D.Reads == before + 1, "reader must not re-read the quest icon in the same context");

        reader.ClearContext();
        var cleared = reader.ReadQuests(stats);
        Check(cleared.Quests[0].Icon == first.Quests[0].Icon, "cleared cache must re-extract the same icon");
        Check(Texture2D.Reads == before + 2, "ClearContext must clear the quest icon cache");

        DelusionTasks.instance = null;
        DelusionItemDatabase.instance = null;
    }

    private static int AvailableCount(float casting)
    {
        DelusionRegions.instance = new DelusionRegions { currentMasterRegion = 1 };
        var stats = new DelusionStats { Id = 7, characterStats = new CharacterStats { casting = new Stat { Value = casting } } };
        DelusionEquipment.instance = new DelusionEquipment { eqpSpells = new ItemInstance?[6] };
        return new DreadDelusionV1Reader().Read(stats).SpellSlots!.AvailableCount;
    }

    private static ItemInstance Spell(string instanceId, string itemId, string name, string rarity, int amount) =>
        new() { itemInstanceID = instanceId, item = new ItemDefinition { itemID = itemId }, Name = name, rarity = (ItemRarity)Enum.Parse(typeof(ItemRarity), rarity), amount = amount };
}
