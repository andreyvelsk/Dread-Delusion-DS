using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using DreadDelusionCompanion.Application;
using DreadDelusionCompanion.Domain;
using DreadDelusionCompanion.GameAdapter;
using DreadDelusionCompanion.Protocol;
using DreadDelusionCompanion.Transport;
using UnityEngine;

static class InventoryTests
{
    private static void Check(bool value, string message) { if (!value) throw new Exception(message); }

    public static async System.Threading.Tasks.Task Main()
    {
        FilterAndOrder();
        Console.WriteLine("PASS: inventory filters USEABLE items and sorts by rarity like List.Sort");
        FieldsIconsAndDuplicates();
        Console.WriteLine("PASS: inventory item fields, raw description, icons and duplicate ids");
        UnavailableAndExceptions();
        Console.WriteLine("PASS: inventory unavailable cases and exception safety");
        Comparer();
        Console.WriteLine("PASS: inventory snapshot comparer ignores version and detects content changes");
        Serializer();
        Console.WriteLine("PASS: inventory_state serializer and unchanged dd_state");
        CommandParse();
        Console.WriteLine("PASS: UseCommand parses inventory_use indices 0..1023 and rejects out-of-range");
        ReaderUseValidation();
        Console.WriteLine("PASS: inventory_use validates snapshot/live item and calls UseItemFromInv");
        await RuntimePublish();
        Console.WriteLine("PASS: runtime publishes inventory_state versions, dedups and resends on reconnect");
    }

    private static ItemInstance MakeItem(string instanceId, string itemId, string name, string description,
        ItemRarity rarity, int amount, bool stackable = true, ItemCategory category = ItemCategory.USEABLE,
        Sprite? sprite = null)
    {
        return new ItemInstance
        {
            itemInstanceID = instanceId,
            item = new ItemDefinition { itemID = itemId, itemCategory = category, isStackable = stackable },
            Name = name,
            Description = description,
            rarity = rarity,
            amount = amount,
            Sprite = sprite
        };
    }

    private static DelusionStats SetupWorld(int region = 1, int id = 7)
    {
        UnityEngine.Time.timeScale = 1f;
        DelusionRegions.instance = new DelusionRegions { currentMasterRegion = region };
        var stats = new DelusionStats { Id = id, characterStats = new CharacterStats() };
        DelusionPlayerActions.instance = new DelusionPlayerActions();
        return stats;
    }

    private static void SetInventory(params ItemInstance?[] items)
    {
        DelusionInventory.instance = new DelusionInventory
        {
            inventoryData = new InventoryData { inventoryDataList = new List<ItemInstance?>(items).Select(i => i!).ToList() }
        };
    }

    // A crafted source order where .NET's List<T>.Sort with the rarity comparator is unstable and
    // reorders equal-rarity items (unlike a stable OrderByDescending): the expected sequence below
    // is the exact List.Sort result. Non-useables and nulls are interspersed and filtered out
    // without changing the relative order of the useable items.
    private static void FilterAndOrder()
    {
        var rarities = new[]
        {
            ItemRarity.Shroomweave, ItemRarity.Common, ItemRarity.Fine, ItemRarity.Common,
            ItemRarity.Clockwork, ItemRarity.Common, ItemRarity.Poor, ItemRarity.Common,
            ItemRarity.Fine, ItemRarity.Void, ItemRarity.Common, ItemRarity.Poor,
            ItemRarity.Shroomweave, ItemRarity.Common, ItemRarity.Fine, ItemRarity.Common,
            ItemRarity.Emberian, ItemRarity.Common, ItemRarity.Poor, ItemRarity.Common
        };
        var source = new List<ItemInstance?>();
        var expectedIds = new List<string>();
        var useables = new List<ItemInstance>();
        for (int i = 0; i < rarities.Length; i++)
        {
            string id = ((char)('a' + i)).ToString();
            var item = MakeItem("inst-" + id, "ITEM_" + id.ToUpperInvariant(), "Item " + id, "desc " + id, rarities[i], 1);
            useables.Add(item);
        }
        // Interleave non-useables and nulls.
        source.Add(MakeItem("equip", "SWORD", "Sword", "", ItemRarity.Emberian, 1, false, ItemCategory.EQUIPMENT));
        source.Add(useables[0]);
        source.Add(null);
        for (int i = 1; i < useables.Count; i++)
        {
            if (i == 5) source.Add(MakeItem("key", "KEY", "Key", "", ItemRarity.Emberian, 1, false, ItemCategory.KEY));
            if (i == 11) source.Add(MakeItem("spell", "SPELL", "Spell", "", ItemRarity.Emberian, 1, false, ItemCategory.SPELL));
            source.Add(useables[i]);
        }
        DelusionInventory.instance = new DelusionInventory
        {
            inventoryData = new InventoryData { inventoryDataList = source.Select(i => i!).ToList() }
        };
        var stats = SetupWorld();
        var provider = new InventorySnapshotProvider();
        var snapshot = provider.Read(stats, new QuickSlotSpriteProvider());
        Check(snapshot.Available, "snapshot must be available");
        Check(snapshot.Reason == null, "available snapshot reason must be null");
        Check(snapshot.Items.Count == 20, "only the 20 USEABLE items must be included");
        Check(snapshot.Items.All(i => i.ItemId != "SWORD" && i.ItemId != "KEY" && i.ItemId != "SPELL"),
            "non-useable categories must be filtered out");

        // Exact unstable List.Sort order for this input (matches .NET's introsort).
        expectedIds.AddRange(new[]
        {
            "q", "j", "e", "m", "a", "i", "c", "o", "f", "h",
            "k", "n", "p", "b", "r", "d", "t", "g", "s", "l"
        });
        Check(string.Join(",", snapshot.Items.Select(i => i.InstanceId.Substring("inst-".Length))) == string.Join(",", expectedIds),
            "items must follow the game's unstable List.Sort rarity order: " + string.Join(",", snapshot.Items.Select(i => i.InstanceId)));
        for (int i = 1; i < snapshot.Items.Count; i++)
        {
            int prev = (int)Enum.Parse<ItemRarity>(snapshot.Items[i - 1].Rarity);
            int cur = (int)Enum.Parse<ItemRarity>(snapshot.Items[i].Rarity);
            Check(prev >= cur, "rarities must be non-increasing");
        }
        Check(snapshot.Items[0].Rarity == "Emberian" && snapshot.Items[^1].Rarity == "Poor",
            "first item must be the highest rarity and last the lowest");

        // An empty filtered list is still Available with zero items.
        DelusionInventory.instance = new DelusionInventory
        {
            inventoryData = new InventoryData
            {
                inventoryDataList = new List<ItemInstance>
                {
                    MakeItem("equip", "SWORD", "Sword", "", ItemRarity.Common, 1, false, ItemCategory.EQUIPMENT)
                }
            }
        };
        var empty = provider.Read(stats, new QuickSlotSpriteProvider());
        Check(empty.Available && empty.Items.Count == 0 && empty.Reason == null,
            "an inventory with no useables must be Available with an empty item list");
        DelusionInventory.instance = null;
    }

    private static void FieldsIconsAndDuplicates()
    {
        var sprite = new Sprite
        {
            Id = 41,
            name = "PotionIcon",
            texture = new Texture { Id = 141, width = 8, height = 8 },
            textureRect = new Rect(0, 0, 8, 8)
        };
        string rawDescription = "First line\r\n\r\n[[Highlighted]] second line";
        var stackA = MakeItem("shared-instance", "POTION", "Health Potion", rawDescription, ItemRarity.Common, 2, true, sprite: sprite);
        var stackB = MakeItem("shared-instance", "POTION", "Health Potion", rawDescription, ItemRarity.Common, 7, true, sprite: null);
        var noIcon = MakeItem("other", "ROPE", "Rope", "", ItemRarity.Poor, 1, false, sprite: null);
        SetInventory(stackA, stackB, noIcon);
        var stats = SetupWorld();
        var reader = new DreadDelusionV1Reader();
        int readsBefore = Texture2D.Reads;
        var snapshot = reader.ReadInventory(stats);
        Check(snapshot.Available && snapshot.Items.Count == 3, "three items must be read");
        // Same rarity duplicates keep the source order for this small list.
        var first = snapshot.Items.First(i => i.Amount == 2);
        var second = snapshot.Items.First(i => i.Amount == 7);
        Check(first.InstanceId == "shared-instance" && first.ItemId == "POTION" && first.Name == "Health Potion",
            "item fields must be mapped");
        Check(first.Description == rawDescription, "raw description must be preserved verbatim");
        Check(first.Rarity == "Common" && first.Amount == 2 && first.Stackable,
            "rarity, amount and stackable must be mapped");
        Check(second.InstanceId == "shared-instance" && second.ItemId == "POTION" && second.Amount == 7,
            "duplicate stacks must share instance/item ids and keep their own amount");
        Check(first.Icon != null && first.Icon.StartsWith("data:image/png;base64,"),
            "icon must be a PNG data URL");
        var rope = snapshot.Items.First(i => i.ItemId == "ROPE");
        Check(!rope.Stackable && rope.Icon == null && rope.Rarity == "Poor", "non-stackable item without sprite must have null icon");
        Check(Texture2D.Reads == readsBefore + 1, "one sprite must be read for the two stacks (cached by sprite reference)");
        var cached = reader.ReadInventory(stats);
        Check(cached.Items.Count == 3 && Texture2D.Reads == readsBefore + 1, "the icon must be reused from the provider cache");
        DelusionInventory.instance = null;
    }

    private static void UnavailableAndExceptions()
    {
        var provider = new InventorySnapshotProvider();
        var sprites = new QuickSlotSpriteProvider();
        var stats = SetupWorld();

        DelusionInventory.instance = null;
        var noInventory = provider.Read(stats, sprites);
        Check(!noInventory.Available && noInventory.Reason == "inventory data unavailable" && noInventory.Items.Count == 0,
            "missing DelusionInventory must be unavailable");

        DelusionInventory.instance = new DelusionInventory { inventoryData = null };
        var noData = provider.Read(stats, sprites);
        Check(!noData.Available && noData.Reason == "inventory data unavailable", "missing inventoryData must be unavailable");

        DelusionInventory.instance = new DelusionInventory { inventoryData = new InventoryData { inventoryDataList = null } };
        var noList = provider.Read(stats, sprites);
        Check(!noList.Available && noList.Reason == "inventory data unavailable", "missing inventoryDataList must be unavailable");

        SetInventory(MakeItem("a", "A", "A", "", ItemRarity.Common, 1));
        stats.characterStats = null;
        var noStats = provider.Read(stats, sprites);
        Check(!noStats.Available && noStats.Reason == "game state unavailable", "missing characterStats must be unavailable");
        stats = SetupWorld();
        DelusionRegions.instance = null;
        var noRegions = provider.Read(stats, sprites);
        Check(!noRegions.Available && noRegions.Reason == "game state unavailable", "missing regions must be unavailable");
        stats = SetupWorld(region: 0);
        var regionZero = provider.Read(stats, sprites);
        Check(!regionZero.Available && regionZero.Reason == "game state unavailable", "unloaded region must be unavailable");

        stats = SetupWorld();
        DelusionInventory.instance.throwOnInventoryDataRead = true;
        var dataThrow = provider.Read(stats, sprites);
        Check(!dataThrow.Available && dataThrow.Reason == "inventory read failed", "a throwing inventory read must degrade to failed");

        DelusionInventory.instance = new DelusionInventory { inventoryData = new InventoryData() };
        var nameThrow = MakeItem("a", "A", "A", "", ItemRarity.Common, 1);
        nameThrow.throwOnReturnItemName = true;
        SetInventory(nameThrow);
        var failedName = provider.Read(stats, sprites);
        Check(!failedName.Available && failedName.Reason == "inventory read failed", "a throwing name read must degrade to failed");

        var descThrow = MakeItem("a", "A", "A", "", ItemRarity.Common, 1);
        descThrow.throwOnReturnItemDescription = true;
        SetInventory(descThrow);
        var failedDesc = provider.Read(stats, sprites);
        Check(!failedDesc.Available && failedDesc.Reason == "inventory read failed", "a throwing description read must degrade to failed");

        DelusionInventory.instance = null;
    }

    private static InventorySnapshot SampleSnapshot(long version = 0) => new(true, new[]
    {
        new InventoryItem("inst-1", "ITEM_A", "Item A", "Line1\r\n[[Marked]]", "Fine", 2, true, "data:image/png;base64,ICON"),
        new InventoryItem("inst-2", "ITEM_B", "Item B", "", "Poor", 1, false, null)
    }, version);

    private static void Comparer()
    {
        var a = SampleSnapshot(0);
        var b = SampleSnapshot(99);
        Check(InventorySnapshotComparer.StructuralEquals(a, b), "snapshots differing only by Version must be equal");
        Check(InventorySnapshotComparer.StructuralEquals(null, null), "null must equal null");
        Check(!InventorySnapshotComparer.StructuralEquals(a, null), "snapshot must not equal null");
        Check(!InventorySnapshotComparer.StructuralEquals(a, SampleSnapshot() with { Available = false }),
            "availability change must not compare equal");
        Check(!InventorySnapshotComparer.StructuralEquals(a, SampleSnapshot() with { Reason = "x" }), "reason change must not compare equal");
        Check(!InventorySnapshotComparer.StructuralEquals(a, SampleSnapshot() with
        {
            Items = new[] { a.Items[0] with { Amount = 3 }, a.Items[1] }
        }), "amount change must not compare equal");
        Check(!InventorySnapshotComparer.StructuralEquals(a, SampleSnapshot() with
        {
            Items = new[] { a.Items[0] with { Description = "changed" }, a.Items[1] }
        }), "description change must not compare equal");
        Check(!InventorySnapshotComparer.StructuralEquals(a, SampleSnapshot() with
        {
            Items = new[] { a.Items[0] with { Icon = null }, a.Items[1] }
        }), "icon change must not compare equal");
        Check(!InventorySnapshotComparer.StructuralEquals(a, SampleSnapshot() with
        {
            Items = new[] { a.Items[0] with { Stackable = false }, a.Items[1] }
        }), "stackable change must not compare equal");
        Check(!InventorySnapshotComparer.StructuralEquals(a, SampleSnapshot() with
        {
            Items = new[] { a.Items[1], a.Items[0] }
        }), "item order change must not compare equal");
        Check(!InventorySnapshotComparer.StructuralEquals(a, SampleSnapshot() with
        {
            Items = new[] { a.Items[0] }
        }), "item list length change must not compare equal");
    }

    private static void Serializer()
    {
        var snapshot = SampleSnapshot(3) with { Items = new[] { SampleSnapshot().Items[0], SampleSnapshot().Items[1] } };
        using (var doc = JsonDocument.Parse(StateSerializer.SerializeInventoryState(snapshot)))
        {
            var root = doc.RootElement;
            Check(root.GetProperty("v").GetInt32() == 1, "inventory_state v must be 1");
            Check(root.GetProperty("type").GetString() == "inventory_state", "type must be inventory_state");
            Check(root.GetProperty("available").GetBoolean(), "available must serialize");
            Check(root.TryGetProperty("reason", out var reason) && reason.ValueKind == JsonValueKind.Null,
                "available inventory must serialize a null reason");
            Check(root.GetProperty("version").GetInt64() == 3, "version must serialize");
            var items = root.GetProperty("items");
            Check(items.GetArrayLength() == 2, "both items must serialize");
            var first = items[0];
            Check(first.GetProperty("instanceId").GetString() == "inst-1"
                && first.GetProperty("itemId").GetString() == "ITEM_A"
                && first.GetProperty("name").GetString() == "Item A"
                && first.GetProperty("description").GetString() == "Line1\r\n[[Marked]]"
                && first.GetProperty("rarity").GetString() == "Fine"
                && first.GetProperty("amount").GetInt32() == 2
                && first.GetProperty("stackable").GetBoolean()
                && first.GetProperty("icon").GetString() == "data:image/png;base64,ICON",
                "first item fields must serialize");
            var second = items[1];
            Check(second.GetProperty("icon").ValueKind == JsonValueKind.Null, "null icon must serialize as null");
        }
        using (var doc = JsonDocument.Parse(StateSerializer.SerializeInventoryState(InventorySnapshot.Unavailable("inventory data unavailable"))))
        {
            var root = doc.RootElement;
            Check(!root.GetProperty("available").GetBoolean(), "unavailable must serialize");
            Check(root.GetProperty("reason").GetString() == "inventory data unavailable", "reason must serialize");
            Check(root.GetProperty("items").GetArrayLength() == 0, "unavailable inventory must serialize items []");
            Check(root.GetProperty("version").GetInt64() == 0, "unavailable version must serialize");
        }
        // dd_state must remain unchanged and must not carry inventory.
        var slots = QuickSlotSnapshot.Create(new QuickSlotItem?[6], null, 1);
        var dd = StateSerializer.Serialize(new ResourceSnapshot(true, null, null, null, slots), 1);
        Check(!dd.Contains("inventory_state") && !dd.Contains("\"items\""), "dd_state must not include the inventory");
    }

    private static void CommandParse()
    {
        long expires = DateTimeOffset.UtcNow.AddSeconds(5).ToUnixTimeMilliseconds();
        string Json(string name, int index, long version = 1) =>
            "{\"v\":1,\"type\":\"command\",\"command\":\"" + name + "\",\"requestId\":\"req-1\",\"index\":" + index
            + ",\"itemId\":\"ITEM_A\",\"instanceId\":\"inst-1\",\"stateVersion\":" + version + ",\"expiresAtMs\":" + expires + "}";

        foreach (int index in new[] { 0, 35, 1023 })
        {
            Check(UseCommand.TryParse(Json("inventory_use", index), out var parsed) && parsed != null
                && parsed.Command == "inventory_use" && parsed.Index == index,
                "inventory_use index " + index + " must parse");
        }
        Check(!UseCommand.TryParse(Json("inventory_use", 1024), out _), "inventory_use index 1024 must be rejected");
        Check(!UseCommand.TryParse(Json("inventory_use", -1), out _), "negative inventory_use index must be rejected");
        Check(!UseCommand.TryParse(Json("quick_use", 6), out _), "quick_use index 6 must still be rejected");
        Check(!UseCommand.TryParse(Json("quick_select", 6), out _), "quick_select index 6 must still be rejected");
        Check(!UseCommand.TryParse(Json("spell_select", 6), out _), "spell_select index 6 must still be rejected");
        Check(!UseCommand.TryParse(Json("inventory_use", 0, -1), out _), "negative stateVersion must be rejected");
        Check(!UseCommand.TryParse(Json("inventory_use", 0).Replace("\"req-1\"", "\"\""), out _), "empty requestId must be rejected");
        Check(!UseCommand.TryParse(Json("inventory_use", 0).Replace("\"inst-1\"", "\"\""), out _), "empty instanceId must be rejected");
    }

    private static UseCommand Cmd(int index, string itemId, string instanceId, long version = 0, long? expires = null) =>
        new(UseCommand.InventoryUse, "req-1", index, itemId, instanceId, version,
            expires ?? DateTimeOffset.UtcNow.AddSeconds(5).ToUnixTimeMilliseconds());

    private static void ReaderUseValidation()
    {
        var reader = new DreadDelusionV1Reader();

        // Duplicate stacks share instanceId/itemId; command index selects the exact stack.
        var first = MakeItem("dup", "WINE", "Wine", "", ItemRarity.Common, 1);
        var second = MakeItem("dup", "WINE", "Wine", "", ItemRarity.Common, 7);
        SetInventory(first, second);
        var stats = SetupWorld();
        var inventory = reader.ReadInventory(stats);
        Check(inventory.Available && inventory.Items.Count == 2, "duplicate inventory must read");
        int secondIndex = inventory.Items.ToList().FindIndex(i => i.Amount == 7);
        Check(secondIndex >= 0, "the second duplicate stack must be present");
        var actions = DelusionPlayerActions.instance!;
        var inv = DelusionInventory.instance!;
        var command = Cmd(secondIndex, "WINE", "dup", inventory.Version);
        Check(reader.Use(stats, command, null, inventory), "inventory_use must succeed for a valid item");
        Check(actions.useItemFromInvCalls == 1 && actions.usedItems.Count == 1, "UseItemFromInv must be called once");
        Check(ReferenceEquals(actions.usedItems[0], second), "UseItemFromInv must receive the live stack at the command index");
        Check(inv.useItemFromJournalCalls == 0 && inv.confirmJournalItemCalls == 0,
            "no journal confirmation methods may be called");

        // UseItemFromInv returning false propagates false.
        actions.useItemFromInvResult = false;
        Check(!reader.Use(stats, command, null, inventory), "a false UseItemFromInv result must reject the command");
        Check(actions.useItemFromInvCalls == 2, "the game method must still be called when it will return false");
        actions.useItemFromInvResult = true;

        // Bad version / index / item / instance / unavailable snapshot / null snapshot.
        actions.useItemFromInvCalls = 0;
        Check(!reader.Use(stats, command with { StateVersion = inventory.Version + 1 }, null, inventory),
            "a stale stateVersion must be rejected");
        Check(!reader.Use(stats, Cmd(inventory.Items.Count, "WINE", "dup", inventory.Version), null, inventory),
            "an out-of-range snapshot index must be rejected");
        Check(!reader.Use(stats, Cmd(-1, "WINE", "dup", inventory.Version), null, inventory),
            "a negative index must be rejected");
        Check(!reader.Use(stats, Cmd(secondIndex, "OTHER", "dup", inventory.Version), null, inventory),
            "a mismatched itemId must be rejected");
        Check(!reader.Use(stats, Cmd(secondIndex, "WINE", "other", inventory.Version), null, inventory),
            "a mismatched instanceId must be rejected");
        Check(!reader.Use(stats, command, null, InventorySnapshot.Unavailable("inventory data unavailable")),
            "an unavailable inventory snapshot must be rejected");
        Check(!reader.Use(stats, command, null), "a missing inventory snapshot must be rejected");
        Check(actions.useItemFromInvCalls == 0, "rejected commands must not call UseItemFromInv");

        // Live list changed after the snapshot: index now points to a different item.
        DelusionInventory.instance = new DelusionInventory
        {
            inventoryData = new InventoryData
            {
                inventoryDataList = new List<ItemInstance>
                {
                    MakeItem("a", "ITEM_A", "A", "", ItemRarity.Fine, 1),
                    MakeItem("b", "ITEM_B", "B", "", ItemRarity.Poor, 1)
                }
            }
        };
        var liveInventory = reader.ReadInventory(stats);
        Check(liveInventory.Items[0].ItemId == "ITEM_A" && liveInventory.Items[1].ItemId == "ITEM_B", "live order must be A then B");
        // Remove A: index 0 now holds B.
        DelusionInventory.instance.inventoryData!.inventoryDataList!.RemoveAt(0);
        actions.useItemFromInvCalls = 0;
        Check(!reader.Use(stats, Cmd(0, "ITEM_A", "a", liveInventory.Version), null, liveInventory),
            "a changed live item at the index must be rejected");
        Check(actions.useItemFromInvCalls == 0, "live mismatch must not call UseItemFromInv");
        // Index 1 is now out of range in the live list.
        var twoItemSnapshot = new InventorySnapshot(true, new[]
        {
            new InventoryItem("a", "ITEM_A", "A", "", "Fine", 1, false, null),
            new InventoryItem("a", "ITEM_A", "A", "", "Fine", 1, false, null)
        });
        Check(!reader.Use(stats, Cmd(1, "ITEM_A", "a", 0), null, twoItemSnapshot),
            "an index beyond the live list must be rejected");

        // Expired, inactive player, unloaded region, paused time.
        SetInventory(MakeItem("a", "ITEM_A", "A", "", ItemRarity.Common, 1));
        inventory = reader.ReadInventory(stats);
        DelusionPlayerActions.instance = new DelusionPlayerActions();
        actions = DelusionPlayerActions.instance;
        long past = DateTimeOffset.UtcNow.AddSeconds(-5).ToUnixTimeMilliseconds();
        Check(!reader.Use(stats, Cmd(0, "ITEM_A", "a", inventory.Version, past), null, inventory), "an expired command must be rejected");
        actions.active = false;
        Check(!reader.Use(stats, Cmd(0, "ITEM_A", "a", inventory.Version), null, inventory), "an inactive player must be rejected");
        actions.active = true;
        DelusionRegions.instance!.currentMasterRegion = 0;
        Check(!reader.Use(stats, Cmd(0, "ITEM_A", "a", inventory.Version), null, inventory), "an unloaded region must be rejected");
        DelusionRegions.instance.currentMasterRegion = 1;
        UnityEngine.Time.timeScale = 0f;
        Check(!reader.Use(stats, Cmd(0, "ITEM_A", "a", inventory.Version), null, inventory), "paused time must be rejected");
        UnityEngine.Time.timeScale = 1f;
        Check(actions.useItemFromInvCalls == 0, "world-guard rejections must not call UseItemFromInv");

        // Exceptions inside UseItemFromInv are swallowed and return false.
        actions.throwOnUseItemFromInv = true;
        Check(!reader.Use(stats, Cmd(0, "ITEM_A", "a", inventory.Version), null, inventory),
            "an exception in UseItemFromInv must return false");
        actions.throwOnUseItemFromInv = false;

        DelusionInventory.instance = null;
        DelusionPlayerActions.instance = null;
        DelusionRegions.instance = null;
    }

    private static string Hello(string key, params string[] have) =>
        "{\"v\":1,\"type\":\"assets_hello\",\"cacheKey\":\"" + key + "\",\"have\":["
        + string.Join(",", have.Select(kind => "\"" + kind + "\"")) + "]}";

    private static async Task<string> Line(StreamReader reader) =>
        await reader.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(8)) ?? throw new Exception("connection closed");

    private static async Task<string?> Quiet(StreamReader reader)
    {
        try { return await reader.ReadLineAsync().WaitAsync(TimeSpan.FromMilliseconds(300)); }
        catch (TimeoutException) { return null; }
    }

    private static async System.Threading.Tasks.Task RuntimePublish()
    {
        const string token = "inventory-runtime-token";
        const string key = "dd-assets-1:0.9.0";
        var item = new InventoryItem("inst-1", "ITEM_A", "Item A", "Line1\r\n[[Marked]]", "Fine", 1, true, null);
        var snapshotA = new InventorySnapshot(true, new[] { item });

        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        CompanionRuntime? runtime = null;
        using var client = new TcpLineClient(port, token, line => runtime!.Receive(line));
        runtime = new CompanionRuntime(client, key, 0);
        client.Start();

        using (var socket = await listener.AcceptTcpClientAsync().WaitAsync(TimeSpan.FromSeconds(8)))
        using (var reader = new StreamReader(socket.GetStream(), new UTF8Encoding(false, true)))
        {
            Check(await Line(reader) == token, "token must be first");
            using (var state = JsonDocument.Parse(await Line(reader)))
                Check(state.RootElement.GetProperty("type").GetString() == "dd_state", "dd_state must follow token");

            runtime.PublishInventory(snapshotA);
            using (var first = JsonDocument.Parse(await Line(reader)))
            {
                var root = first.RootElement;
                Check(root.GetProperty("type").GetString() == "inventory_state", "first publish must send inventory_state");
                Check(root.GetProperty("version").GetInt64() == 1, "first publish must use version 1");
                Check(root.GetProperty("available").GetBoolean() && root.GetProperty("items").GetArrayLength() == 1,
                    "first publish must carry the item");
                Check(runtime.LastInventory is { Version: 1 } && runtime.LastInventory.Items.Count == 1,
                    "LastInventory must remember the published snapshot and version");
                Check(root.GetProperty("items")[0].GetProperty("description").GetString() == "Line1\r\n[[Marked]]",
                    "raw description must be published");
            }

            // Structurally identical snapshot with a fresh list must not be sent again.
            runtime.PublishInventory(new InventorySnapshot(true, new[]
            {
                new InventoryItem("inst-1", "ITEM_A", "Item A", "Line1\r\n[[Marked]]", "Fine", 1, true, null)
            }));
            Check(await Quiet(reader) == null, "an unchanged inventory snapshot must not be re-published");
            socket.Client.LingerState = new LingerOption(true, 0);
        }

        // Reconnect: the same snapshot is re-sent with the same version.
        using (var socket = await listener.AcceptTcpClientAsync().WaitAsync(TimeSpan.FromSeconds(8)))
        using (var reader = new StreamReader(socket.GetStream(), new UTF8Encoding(false, true)))
        {
            Check(await Line(reader) == token, "token must be first after reconnect");
            using (var replay = JsonDocument.Parse(await Line(reader)))
                Check(replay.RootElement.GetProperty("type").GetString() == "dd_state", "dd_state must be replayed");
            runtime.PublishInventory(snapshotA);
            using (var resent = JsonDocument.Parse(await Line(reader)))
            {
                var root = resent.RootElement;
                Check(root.GetProperty("type").GetString() == "inventory_state", "reconnect must resend inventory_state");
                Check(root.GetProperty("version").GetInt64() == 1, "reconnect must resend the same version");
            }

            // Amount change: version increments and the change is sent.
            runtime.PublishInventory(new InventorySnapshot(true, new[] { item with { Amount = 2 } }));
            using (var changed = JsonDocument.Parse(await Line(reader)))
            {
                var root = changed.RootElement;
                Check(root.GetProperty("type").GetString() == "inventory_state", "amount change must publish");
                Check(root.GetProperty("version").GetInt64() == 2, "amount change must increment the version");
                Check(root.GetProperty("items")[0].GetProperty("amount").GetInt32() == 2, "changed amount must be published");
            }

            // List change: version increments and the new item list is sent.
            runtime.PublishInventory(new InventorySnapshot(true, new[]
            {
                item with { Amount = 2 },
                new InventoryItem("inst-2", "ITEM_B", "Item B", "", "Poor", 1, false, "data:image/png;base64,BB")
            }));
            using (var changedList = JsonDocument.Parse(await Line(reader)))
            {
                var root = changedList.RootElement;
                Check(root.GetProperty("version").GetInt64() == 3, "list change must increment the version");
                Check(root.GetProperty("items").GetArrayLength() == 2, "changed list must be published");
            }

            // null is normalized to unavailable and increments the version.
            runtime.PublishInventory(null);
            using (var unavailable = JsonDocument.Parse(await Line(reader)))
            {
                var root = unavailable.RootElement;
                Check(!root.GetProperty("available").GetBoolean(), "null snapshot must publish unavailable");
                Check(root.GetProperty("reason").GetString() == "inventory unavailable", "null snapshot reason must be normalized");
                Check(root.GetProperty("items").GetArrayLength() == 0, "unavailable items must be []");
                Check(root.GetProperty("version").GetInt64() == 4, "availability change must increment the version");
            }
            runtime.PublishInventory(null);
            Check(await Quiet(reader) == null, "an unchanged normalized unavailable snapshot must not be re-published");
            socket.Client.LingerState = new LingerOption(true, 0);
        }

#if DEBUG
        // Repeated assets_hello on the same connection (page reload) resets the cached inventory
        // snapshot so the next tick re-sends inventory_state.
        using var debugListener = new TcpListener(IPAddress.Loopback, 0);
        debugListener.Start();
        int debugPort = ((IPEndPoint)debugListener.LocalEndpoint).Port;
        CompanionRuntime? debugRuntime = null;
        using var debugClient = new TcpLineClient(debugPort, token, line => debugRuntime!.Receive(line));
        debugRuntime = new CompanionRuntime(debugClient, key, 0);
        debugClient.Start();
        using (var socket = await debugListener.AcceptTcpClientAsync().WaitAsync(TimeSpan.FromSeconds(8)))
        using (var reader = new StreamReader(socket.GetStream(), new UTF8Encoding(false, true)))
        {
            Check(await Line(reader) == token, "token must be first for debug reload");
            using (var state = JsonDocument.Parse(await Line(reader)))
                Check(state.RootElement.GetProperty("type").GetString() == "dd_state", "dd_state must follow token");
            debugRuntime.Receive(Hello(key, "map", "journal", "cards"));
            debugRuntime.PublishInventory(snapshotA);
            using (var first = JsonDocument.Parse(await Line(reader)))
            {
                Check(first.RootElement.GetProperty("type").GetString() == "inventory_state", "initial debug publish must send inventory_state");
                Check(first.RootElement.GetProperty("version").GetInt64() == 1, "initial debug version must be 1");
            }
            debugRuntime.Receive(Hello(key, "map", "journal", "cards"));
            debugRuntime.PublishInventory(snapshotA);
            using (var resent = JsonDocument.Parse(await Line(reader)))
            {
                var root = resent.RootElement;
                Check(root.GetProperty("type").GetString() == "inventory_state",
                    "a repeated assets_hello must make the next publish resend inventory_state");
                Check(root.GetProperty("items").GetArrayLength() == 1, "resent inventory_state must carry the items");
            }
            Check(await Quiet(reader) == null, "nothing extra after the reload resend");
            socket.Client.LingerState = new LingerOption(true, 0);
        }
        Console.WriteLine("PASS: DEBUG repeated assets_hello resends inventory_state on the next tick");
#endif
    }
}
