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
using UnityEngine.UI;

static class PlayerTests
{
    private static void Check(bool value, string message) { if (!value) throw new Exception(message); }

    private static readonly (string Id, CharStatSlot.CharSlotSkillType Skill, string Title, string Description, string SpriteName, int W, int H)[] Specs =
    {
        ("armour", CharStatSlot.CharSlotSkillType.Armour, "Броня",
            "Показатель Брони, зависящий от надетой одежды и экипировки. Снижает урон от вражеских атак.", "EmblemArmour", 4, 4),
        ("weapon1", CharStatSlot.CharSlotSkillType.Weapon1, "Урон один",
            "Полный урон оружия в этой ячейке. Складывается из навыка Атаки и базового урона самого оружия.", "swordRusty", 7, 4),
        ("weapon2", CharStatSlot.CharSlotSkillType.Weapon2, "Урон два",
            "Полный урон оружия в этой ячейке. Складывается из навыка Атаки и базового урона самого оружия.", "swordFine", 4, 7),
        ("attack", CharStatSlot.CharSlotSkillType.Attack, "Атака", "Повышает урон от любого физического оружия.", "IconDamage", 4, 4),
        ("defence", CharStatSlot.CharSlotSkillType.Defence, "Защита", "Снижает урон, получаемый от противников.", "IconStatus", 4, 4),
        ("lockpick", CharStatSlot.CharSlotSkillType.Lockpick, "Взлом",
            "Повышает шанс вскрыть замок или обезвредить ловушку. Нужны отмычки: при неудаче они ломаются.", "IconPick", 4, 4),
        ("agility", CharStatSlot.CharSlotSkillType.Agility, "Ловкость",
            "Повышает скорость передвижения и высоту прыжка.", "IconAgility", 4, 4),
        ("lore", CharStatSlot.CharSlotSkillType.Lore, "Знание",
            "Знание древних истин. Позволяет обращаться со скрытыми механизмами и раскрывать спрятанные тайны.", "IconLore", 4, 4),
        ("casting", CharStatSlot.CharSlotSkillType.Cast, "Колдовство",
            "Повышает силу заклинаний и скорость их сотворения.", "IconCasting", 4, 4),
        ("charm", CharStatSlot.CharSlotSkillType.Charm, "Обаяние",
            "Умение влиять на других в разговоре. Помогает выведать важные сведения или разойтись миром при непростой встрече.", "IconCharm", 4, 4),
        ("barter", CharStatSlot.CharSlotSkillType.Barter, "Торговля",
            "Позволяет заключать более выгодные сделки. Покупайте дешевле, продавайте дороже.", "IconBuy", 4, 4)
    };

    private sealed class Fixture
    {
        public DelusionStats Stats = null!;
        public DelusionEquipment Equipment = null!;
        public DelusionCharPanels Panels = null!;
        public readonly Dictionary<string, CharStatSlot> Slots = new(StringComparer.Ordinal);
        public readonly Dictionary<string, Sprite> SlotSprites = new(StringComparer.Ordinal);
        public Sprite WeaponNullSprite = null!;
        public Sprite Weapon1Sprite = null!;
        public Sprite Weapon2Sprite = null!;
        public ItemInstance Weapon1 = null!;
        public ItemInstance Weapon2 = null!;
        public QuickSlotSpriteProvider Sprites = new();
        public DreadDelusionV1Reader Reader = new();
    }

    public static async System.Threading.Tasks.Task Main()
    {
        PlayerSnapshotProvider.Log = _ => { };
        JournalSpriteProvider.Log = _ => { };
        ReadsAllFields();
        Console.WriteLine("PASS: player provider reads 3 cards + 8 stats in order with localized texts, icons and colours");
        RefreshCachingAndRetry();
        Console.WriteLine("PASS: player RefreshValues runs once per context, retries missing contexts and clears on context change/Clear");
        WeaponDynamicsAndFallback();
        Console.WriteLine("PASS: weapon values/icons follow equipment, empty weapon falls back to nullSprite");
        UnavailableCases();
        Console.WriteLine("PASS: player unavailable cases degrade safely");
        Comparer();
        Console.WriteLine("PASS: player snapshot comparer ignores version and detects content changes");
        Serializer();
        Console.WriteLine("PASS: player_state serializer exact shape incl unavailable");
        JournalTabs();
        Console.WriteLine("PASS: journal provider yields 4 tabs incl player/player-active");
        await RuntimePublish();
        Console.WriteLine("PASS: runtime publishes player_state versions, dedups, resends on reconnect and reload");
    }

    private static Sprite MakeSprite(string name, int w, int h, int id) => new()
    {
        name = name,
        Id = id,
        texture = new Texture { Id = 1000 + id, width = w, height = h },
        textureRect = new Rect(0, 0, w, h)
    };

    private static CharacterStats MakeStats() => new()
    {
        armour = new Stat { Value = 40, NoBuffs = 0 },
        damage = new Stat { Value = 30, NoBuffs = 35 },
        defence = new Stat { Value = 10, NoBuffs = 15 },
        lockpick = new Stat { Value = 55, NoBuffs = 20 },
        agility = new Stat { Value = 15, NoBuffs = 20 },
        lore = new Stat { Value = 35, NoBuffs = 30 },
        casting = new Stat { Value = 75, NoBuffs = 50 },
        charm = new Stat { Value = 50, NoBuffs = 45 },
        barter = new Stat { Value = 40, NoBuffs = 45 }
    };

    private static ItemInstance MakeWeapon(string name, int statValue, Sprite? sprite)
    {
        return new ItemInstance
        {
            itemInstanceID = name,
            item = new ItemDefinition { itemID = name, itemCategory = ItemCategory.EQUIPMENT },
            Name = name,
            StatValue = statValue,
            Sprite = sprite
        };
    }

    private static Fixture CreateFixture(int region = 1, int contextId = 7, bool populateOnRefresh = true)
    {
        var fixture = new Fixture();
        UnityEngine.Time.timeScale = 1f;
        DelusionRegions.instance = new DelusionRegions { currentMasterRegion = region };

        fixture.Stats = new DelusionStats { Id = contextId, characterStats = MakeStats() };
        fixture.Weapon1Sprite = MakeSprite("gSwordFine", 5, 4, 201);
        fixture.Weapon2Sprite = MakeSprite("bowFine", 4, 5, 202);
        fixture.WeaponNullSprite = MakeSprite("IconWeapons", 3, 3, 203);
        fixture.Weapon1 = MakeWeapon("greatsword", 18, fixture.Weapon1Sprite);
        fixture.Weapon2 = MakeWeapon("bow", 30, fixture.Weapon2Sprite);
        fixture.Equipment = new DelusionEquipment { eqpWeapons = new ItemInstance?[] { fixture.Weapon1, fixture.Weapon2 } };
        DelusionEquipment.instance = fixture.Equipment;

        var panel = new GameObject { name = "Character", activeSelf = true };
        fixture.Panels = new DelusionCharPanels { characterPanel = panel };
        DelusionCharPanels.instance = fixture.Panels;

        // Add slots in reverse order: the provider must identify them by enum, not hierarchy order.
        int id = 1;
        for (int i = Specs.Length - 1; i >= 0; i--)
        {
            var spec = Specs[i];
            var slotSprite = MakeSprite(spec.SpriteName, spec.W, spec.H, id++);
            fixture.SlotSprites[spec.Id] = slotSprite;
            bool weapon = spec.Id == "weapon1" || spec.Id == "weapon2";
            var slot = new CharStatSlot
            {
                charSlotType = CharStatSlot.CharSlotCategory.Skill,
                typeIfSkill = spec.Skill,
                image = new Image { sprite = slotSprite },
                nullSprite = weapon ? fixture.WeaponNullSprite : null
            };
            if (populateOnRefresh)
            {
                slot.onRefresh = () =>
                {
                    slot.contextTitle = spec.Title;
                    slot.contextString = spec.Description;
                };
            }
            fixture.Slots[spec.Id] = slot;
            var go = new GameObject { name = spec.Id, activeSelf = false };
            go.Add(slot);
            panel.AddChild(go);
        }
        return fixture;
    }

    private static PlayerStatItem Card(PlayerSnapshot snapshot, string id) =>
        snapshot.Cards.First(item => item.Id == id);

    private static PlayerStatItem Stat(PlayerSnapshot snapshot, string id) =>
        snapshot.Stats.First(item => item.Id == id);

    private static void ReadsAllFields()
    {
        var fixture = CreateFixture();
        var snapshot = fixture.Reader.ReadPlayer(fixture.Stats);
        Check(snapshot.Available, "player snapshot must be available");
        Check(snapshot.Reason == null, "available player snapshot reason must be null");
        Check(snapshot.Cards.Count == 3, "three cards must be read");
        Check(snapshot.Stats.Count == 8, "eight stat rows must be read");
        Check(string.Join(",", snapshot.Cards.Select(c => c.Id)) == "armour,weapon1,weapon2",
            "cards must be in armour, weapon1, weapon2 order");
        Check(string.Join(",", snapshot.Stats.Select(s => s.Id)) == "attack,defence,lockpick,agility,lore,casting,charm,barter",
            "stats must be in visual row-major order");

        foreach (var spec in Specs)
        {
            var item = snapshot.Cards.Concat(snapshot.Stats).First(x => x.Id == spec.Id);
            Check(item.Name == spec.Title, spec.Id + " name must come from slot contextTitle");
            Check(item.Description == spec.Description, spec.Id + " description must come from slot contextString");
            Check(item.Icon != null && item.Icon.StartsWith("data:image/png;base64,"), spec.Id + " icon must be a PNG data URL");
        }

        // Card values/colours.
        var armour = Card(snapshot, "armour");
        Check(armour.Value == 40 && armour.Color == "#FFEB04", "armour must be 40 and good colour #FFEB04");
        Check(armour.Icon == fixture.Sprites.TryGetDataUrl(fixture.SlotSprites["armour"]),
            "armour icon must be the slot's static image sprite");
        var weapon1 = Card(snapshot, "weapon1");
        Check(weapon1.Value == 18 && weapon1.Color == "#FFFFFF", "weapon1 must be equipped item StatValue 18 and white");
        Check(weapon1.Icon == fixture.Sprites.TryGetDataUrl(fixture.Weapon1Sprite),
            "weapon1 icon must be the equipped item sprite, not the stale slot image");
        Check(weapon1.Icon != fixture.Sprites.TryGetDataUrl(fixture.SlotSprites["weapon1"]),
            "weapon1 icon must differ from the stale placeholder slot image");
        var weapon2 = Card(snapshot, "weapon2");
        Check(weapon2.Value == 30 && weapon2.Color == "#FFFFFF", "weapon2 must be equipped item StatValue 30 and white");
        Check(weapon2.Icon == fixture.Sprites.TryGetDataUrl(fixture.Weapon2Sprite),
            "weapon2 icon must be the equipped item sprite, not the stale slot image");

        // Stat values and colour rules.
        var expected = new (string Id, int Value, int NoBuffs, string Color)[]
        {
            ("attack", 30, 35, "#FF0000"),
            ("defence", 10, 15, "#FF0000"),
            ("lockpick", 55, 20, "#FFEB04"),
            ("agility", 15, 20, "#FF0000"),
            ("lore", 35, 30, "#FFEB04"),
            ("casting", 75, 50, "#FFEB04"),
            ("charm", 50, 45, "#FFEB04"),
            ("barter", 40, 45, "#FF0000")
        };
        foreach (var row in expected)
        {
            var item = Stat(snapshot, row.Id);
            Check(item.Value == row.Value, row.Id + " value must be " + row.Value);
            Check(item.Color == row.Color, row.Id + " colour must be " + row.Color);
            Check(item.Icon == fixture.Sprites.TryGetDataUrl(fixture.SlotSprites[row.Id]),
                row.Id + " icon must be the slot's static image sprite");
        }

        // Equal GetValue / GetValueNoBuffs uses normalColour.
        fixture.Stats.characterStats!.damage!.Value = 35;
        var equal = fixture.Reader.ReadPlayer(fixture.Stats);
        Check(Stat(equal, "attack").Color == "#FFFFFF", "equal value/no-buffs must use normal colour #FFFFFF");
        Check(equal.Cards.Count == 3 && equal.Stats.Count == 8, "reread keeps all items");

        // Colour fallback constants when the slot colour read throws.
        fixture.Slots["armour"].throwOnGoodColour = true;
        fixture.Reader.ClearContext();
        var fallback = fixture.Reader.ReadPlayer(fixture.Stats);
        Check(Card(fallback, "armour").Color == "#FFEB04", "unreadable good colour must fall back to #FFEB04");

        DelusionCharPanels.instance = null;
        DelusionEquipment.instance = null;
        DelusionRegions.instance = null;
    }

    private static void RefreshCachingAndRetry()
    {
        var fixture = CreateFixture(populateOnRefresh: false);
        foreach (var spec in Specs)
        {
            var slot = fixture.Slots[spec.Id];
            slot.onRefresh = () =>
            {
                slot.contextTitle = spec.Title;
                slot.contextString = spec.Description;
            };
        }
        // One slot stays unpopulated on the first RefreshValues call; it is populated on the second.
        var retrySlot = fixture.Slots["lore"];
        var loreSpec = Specs.First(s => s.Id == "lore");
        int attempts = 0;
        retrySlot.onRefresh = () =>
        {
            attempts++;
            if (attempts >= 2)
            {
                retrySlot.contextTitle = loreSpec.Title;
                retrySlot.contextString = loreSpec.Description;
            }
        };

        var provider = new PlayerSnapshotProvider();
        var sprites = fixture.Sprites;
        var first = provider.Read(fixture.Stats, sprites);
        Check(!first.Available && first.Reason == "player stats unavailable",
            "missing refreshed context must yield unavailable");
        Check(fixture.Slots.Values.All(s => s.refreshValuesCalls == 1),
            "every mapped slot must have RefreshValues called on the first attempt");

        var second = provider.Read(fixture.Stats, sprites);
        Check(second.Available, "retry must succeed once contexts are populated");
        Check(fixture.Slots.Values.All(s => s.refreshValuesCalls == 2),
            "a failed refresh must retry RefreshValues for the mapped slots on the next tick");
        int reads = Texture2D.Reads;
        var third = provider.Read(fixture.Stats, sprites);
        Check(third.Available, "subsequent read stays available");
        Check(fixture.Slots.Values.All(s => s.refreshValuesCalls == 2),
            "a ready context must not call RefreshValues again");
        Check(Texture2D.Reads == reads, "a ready context must reuse cached icons");

        // Context change (new DelusionStats instance id) refreshes again.
        fixture.Stats.Id = 8;
        var other = provider.Read(fixture.Stats, sprites);
        Check(other.Available, "new context must be available");
        Check(fixture.Slots.Values.All(s => s.refreshValuesCalls == 3),
            "a new game context must call RefreshValues again");
        var fourth = provider.Read(fixture.Stats, sprites);
        Check(fourth.Available && fixture.Slots.Values.All(s => s.refreshValuesCalls == 3),
            "new context must only refresh once");

        // Clear() forces a refresh for the same context id.
        provider.Clear();
        var cleared = provider.Read(fixture.Stats, sprites);
        Check(cleared.Available, "read after Clear must be available");
        Check(fixture.Slots.Values.All(s => s.refreshValuesCalls == 4),
            "Clear must force a fresh RefreshValues for the same context");

        // Reader.ClearContext also clears the player provider cache.
        var reader = new DreadDelusionV1Reader();
        var readerFirst = reader.ReadPlayer(fixture.Stats);
        int calls = fixture.Slots.Values.First().refreshValuesCalls;
        reader.ReadPlayer(fixture.Stats);
        Check(fixture.Slots.Values.First().refreshValuesCalls == calls, "reader read reuses refreshed context");
        reader.ClearContext();
        reader.ReadPlayer(fixture.Stats);
        Check(fixture.Slots.Values.First().refreshValuesCalls == calls + 1,
            "reader ClearContext must clear the player cache");

        // No log flood: diagnostic only fired once per successful refresh.
        DelusionCharPanels.instance = null;
        DelusionEquipment.instance = null;
        DelusionRegions.instance = null;
    }

    private static void WeaponDynamicsAndFallback()
    {
        var fixture = CreateFixture();
        var provider = new PlayerSnapshotProvider();
        var sprites = fixture.Sprites;
        var first = provider.Read(fixture.Stats, sprites);
        Check(first.Available, "fixture must read");
        string oldIcon = Card(first, "weapon1").Icon!;
        string nullIcon = sprites.TryGetDataUrl(fixture.WeaponNullSprite)!;
        Check(oldIcon != nullIcon, "equipped weapon icon must differ from empty fallback");

        // Equip a new weapon with a different sprite and stat value -> icon and value change.
        var newSprite = MakeSprite("daggerFine", 6, 4, 300);
        fixture.Weapon1 = MakeWeapon("dagger", 25, newSprite);
        fixture.Equipment.eqpWeapons![0] = fixture.Weapon1;
        var changed = provider.Read(fixture.Stats, sprites);
        Check(Card(changed, "weapon1").Value == 25, "weapon1 value must follow equipped item");
        Check(Card(changed, "weapon1").Icon != oldIcon, "weapon1 icon must change with equipped weapon");
        Check(Card(changed, "weapon1").Icon == sprites.TryGetDataUrl(newSprite),
            "weapon1 icon must match the new equipped weapon sprite");

        // Empty weapon slot -> value 0 and nullSprite fallback icon.
        fixture.Equipment.eqpWeapons[0] = null;
        var empty = provider.Read(fixture.Stats, sprites);
        Check(Card(empty, "weapon1").Value == 0, "empty weapon slot must read value 0");
        Check(Card(empty, "weapon1").Icon == nullIcon, "empty weapon slot must use slot nullSprite icon");
        Check(Card(empty, "weapon1").Color == "#FFFFFF", "weapon card stays white");

        // Missing/short weapon array -> both weapon cards degrade to 0 + fallback icon.
        fixture.Equipment.eqpWeapons = null;
        var missing = provider.Read(fixture.Stats, sprites);
        Check(missing.Available, "missing weapon array still returns an available snapshot");
        Check(Card(missing, "weapon1").Value == 0 && Card(missing, "weapon2").Value == 0,
            "missing weapon array yields 0 for both weapons");
        Check(Card(missing, "weapon1").Icon == nullIcon && Card(missing, "weapon2").Icon == nullIcon,
            "missing weapon array uses nullSprite fallback icons");

        fixture.Equipment.eqpWeapons = new ItemInstance?[] { MakeWeapon("bad", 18, sprite: null) };
        DelusionEquipment.instance = fixture.Equipment;
        var thrown = MakeWeapon("throws", 0, newSprite);
        thrown.throwOnReturnStatValue = true;
        fixture.Equipment.eqpWeapons = new ItemInstance?[] { thrown, fixture.Weapon2 };
        var safe = provider.Read(fixture.Stats, sprites);
        Check(safe.Available && Card(safe, "weapon1").Value == 0,
            "a throwing ReturnStatValue degrades to 0");

        DelusionCharPanels.instance = null;
        DelusionEquipment.instance = null;
        DelusionRegions.instance = null;
    }

    private static void ExpectUnavailable(PlayerSnapshotProvider provider, DelusionStats? stats, QuickSlotSpriteProvider sprites, string what)
    {
        var snapshot = provider.Read(stats!, sprites);
        Check(!snapshot.Available && snapshot.Reason == "player stats unavailable"
            && snapshot.Cards.Count == 0 && snapshot.Stats.Count == 0,
            what + " must yield PlayerSnapshot.Unavailable(\"player stats unavailable\")");
    }

    private static void UnavailableCases()
    {
        var provider = new PlayerSnapshotProvider();
        var sprites = new QuickSlotSpriteProvider();

        var fixture = CreateFixture();
        fixture.Stats.characterStats = null;
        ExpectUnavailable(provider, fixture.Stats, sprites, "missing characterStats");
        fixture = CreateFixture();
        DelusionRegions.instance = null;
        ExpectUnavailable(provider, fixture.Stats, sprites, "missing regions");
        fixture = CreateFixture(region: 0);
        ExpectUnavailable(provider, fixture.Stats, sprites, "unloaded region");
        fixture = CreateFixture();
        DelusionEquipment.instance = null;
        ExpectUnavailable(provider, fixture.Stats, sprites, "missing equipment");
        fixture = CreateFixture();
        DelusionCharPanels.instance = null;
        ExpectUnavailable(provider, fixture.Stats, sprites, "missing panels");
        fixture = CreateFixture();
        fixture.Panels.characterPanel = null;
        ExpectUnavailable(provider, fixture.Stats, sprites, "missing characterPanel");
        fixture = CreateFixture();
        ExpectUnavailable(provider, null, sprites, "missing component");

        // Missing one of the 11 skill slots (panel has only 10).
        fixture = CreateFixture();
        var partial = new GameObject { name = "Character", activeSelf = true };
        foreach (var kv in fixture.Slots)
        {
            if (kv.Key == "barter") continue;
            var go = new GameObject { name = kv.Key, activeSelf = false };
            go.Add(kv.Value);
            partial.AddChild(go);
        }
        DelusionCharPanels.instance = new DelusionCharPanels { characterPanel = partial };
        ExpectUnavailable(new PlayerSnapshotProvider(), fixture.Stats, sprites, "missing one skill slot");

        // Non-skill slots are ignored.
        fixture = CreateFixture();
        var wrongCategory = new GameObject { name = "Wrong", activeSelf = true };
        var wrongSlot = new CharStatSlot
        {
            charSlotType = CharStatSlot.CharSlotCategory.CoreStat,
            typeIfSkill = CharStatSlot.CharSlotSkillType.Armour
        };
        wrongSlot.onRefresh = () => { wrongSlot.contextTitle = "x"; wrongSlot.contextString = "y"; };
        wrongCategory.Add(wrongSlot);
        fixture.Panels.characterPanel!.AddChild(wrongCategory);
        Check(new PlayerSnapshotProvider().Read(fixture.Stats, sprites).Available,
            "non-skill slots must be ignored");

        // Throwing RefreshValues degrades to unavailable.
        fixture = CreateFixture();
        fixture.Slots["attack"].throwOnRefresh = true;
        ExpectUnavailable(new PlayerSnapshotProvider(), fixture.Stats, sprites, "throwing RefreshValues");

        DelusionCharPanels.instance = null;
        DelusionEquipment.instance = null;
        DelusionRegions.instance = null;
    }

    private static PlayerStatItem SampleCard(string id = "armour", int value = 40, string color = "#FFEB04", string? icon = "data:image/png;base64,ICON") =>
        new(id, "Name " + id, "Desc " + id, value, color, icon);

    private static PlayerStatItem SampleStat(string id = "attack", int value = 30, string color = "#FF0000", string? icon = "data:image/png;base64,SICON") =>
        new(id, "Name " + id, "Desc " + id, value, color, icon);

    private static PlayerSnapshot SampleSnapshot(long version = 0) => new(true,
        new[] { SampleCard(), SampleCard("weapon1", 18, "#FFFFFF"), SampleCard("weapon2", 30, "#FFFFFF") },
        new[] { SampleStat(), SampleStat("defence", 10, "#FF0000", null) }, version);

    private static void Comparer()
    {
        var a = SampleSnapshot(0);
        var b = SampleSnapshot(99);
        Check(PlayerSnapshotComparer.StructuralEquals(a, b), "snapshots differing only by Version must be equal");
        Check(PlayerSnapshotComparer.StructuralEquals(null, null), "null must equal null");
        Check(!PlayerSnapshotComparer.StructuralEquals(a, null), "snapshot must not equal null");
        Check(!PlayerSnapshotComparer.StructuralEquals(a, SampleSnapshot() with { Available = false }),
            "availability change must not compare equal");
        Check(!PlayerSnapshotComparer.StructuralEquals(a, SampleSnapshot() with { Reason = "x" }),
            "reason change must not compare equal");

        PlayerSnapshot WithCards(params PlayerStatItem[] cards) => SampleSnapshot() with { Cards = cards };
        PlayerSnapshot WithStats(params PlayerStatItem[] stats) => SampleSnapshot() with { Stats = stats };

        var card = a.Cards[0];
        Check(!PlayerSnapshotComparer.StructuralEquals(a, WithCards(card with { Value = 41 }, a.Cards[1], a.Cards[2])),
            "card value change must not compare equal");
        Check(!PlayerSnapshotComparer.StructuralEquals(a, WithCards(card with { Color = "#FFFFFF" }, a.Cards[1], a.Cards[2])),
            "card color change must not compare equal");
        Check(!PlayerSnapshotComparer.StructuralEquals(a, WithCards(card with { Icon = null }, a.Cards[1], a.Cards[2])),
            "card icon change must not compare equal");
        Check(!PlayerSnapshotComparer.StructuralEquals(a, WithCards(card with { Name = "Other" }, a.Cards[1], a.Cards[2])),
            "card name change must not compare equal");
        Check(!PlayerSnapshotComparer.StructuralEquals(a, WithCards(card with { Description = "Other" }, a.Cards[1], a.Cards[2])),
            "card description change must not compare equal");
        Check(!PlayerSnapshotComparer.StructuralEquals(a, WithCards(a.Cards[1], a.Cards[0], a.Cards[2])),
            "card order change must not compare equal");
        Check(!PlayerSnapshotComparer.StructuralEquals(a, WithCards(a.Cards[0], a.Cards[1])),
            "card list length change must not compare equal");

        var stat = a.Stats[0];
        Check(!PlayerSnapshotComparer.StructuralEquals(a, WithStats(stat with { Value = 31 }, a.Stats[1])),
            "stat value change must not compare equal");
        Check(!PlayerSnapshotComparer.StructuralEquals(a, WithStats(stat with { Color = "#FFFFFF" }, a.Stats[1])),
            "stat color change must not compare equal");
        Check(!PlayerSnapshotComparer.StructuralEquals(a, WithStats(stat with { Icon = "data:image/png;base64,OTHER" }, a.Stats[1])),
            "stat icon change must not compare equal");
        Check(!PlayerSnapshotComparer.StructuralEquals(a, WithStats(stat with { Name = "Other" }, a.Stats[1])),
            "stat name change must not compare equal");
        Check(!PlayerSnapshotComparer.StructuralEquals(a, WithStats(stat with { Description = "Other" }, a.Stats[1])),
            "stat description change must not compare equal");
        Check(!PlayerSnapshotComparer.StructuralEquals(a, WithStats(a.Stats[1], a.Stats[0])),
            "stat order change must not compare equal");
        Check(!PlayerSnapshotComparer.StructuralEquals(a, WithStats(a.Stats[0])),
            "stat list length change must not compare equal");
    }

    private static void Serializer()
    {
        var snapshot = SampleSnapshot(3) with
        {
            Cards = new[]
            {
                new PlayerStatItem("armour", "Броня", "Показатель Брони, <b>raw</b>", 40, "#FFEB04", "data:image/png;base64,A"),
                new PlayerStatItem("weapon1", "Урон один", "Desc", 18, "#FFFFFF", "data:image/png;base64,B"),
                new PlayerStatItem("weapon2", "Урон два", "Desc", 30, "#FFFFFF", null)
            },
            Stats = Enumerable.Range(0, 8).Select(i =>
                new PlayerStatItem("stat" + i, "Name " + i, "Desc " + i, i, i == 0 ? "#FF0000" : "#FFFFFF", i == 1 ? null : "data:image/png;base64,S" + i)).ToArray()
        };
        using (var doc = JsonDocument.Parse(StateSerializer.SerializePlayerState(snapshot)))
        {
            var root = doc.RootElement;
            Check(root.GetProperty("v").GetInt32() == 1, "player_state v must be 1");
            Check(root.GetProperty("type").GetString() == "player_state", "type must be player_state");
            Check(root.GetProperty("available").GetBoolean(), "available must serialize");
            Check(root.TryGetProperty("reason", out var reason) && reason.ValueKind == JsonValueKind.Null,
                "available snapshot must serialize null reason");
            Check(root.GetProperty("version").GetInt64() == 3, "version must serialize");
            var cards = root.GetProperty("cards");
            Check(cards.GetArrayLength() == 3, "three cards must serialize");
            var fields = cards[0].EnumerateObject().Select(p => p.Name).ToArray();
            Check(fields.SequenceEqual(new[] { "id", "name", "description", "value", "color", "icon" }),
                "card fields must be id/name/description/value/color/icon");
            var armour = cards[0];
            Check(armour.GetProperty("id").GetString() == "armour"
                && armour.GetProperty("name").GetString() == "Броня"
                && armour.GetProperty("description").GetString() == "Показатель Брони, <b>raw</b>"
                && armour.GetProperty("value").GetInt32() == 40
                && armour.GetProperty("color").GetString() == "#FFEB04"
                && armour.GetProperty("icon").GetString() == "data:image/png;base64,A",
                "armour card must serialize all fields verbatim");
            Check(cards[1].GetProperty("id").GetString() == "weapon1" && cards[2].GetProperty("id").GetString() == "weapon2",
                "card order must serialize");
            Check(cards[2].GetProperty("icon").ValueKind == JsonValueKind.Null, "null icon must serialize as null");
            var stats = root.GetProperty("stats");
            Check(stats.GetArrayLength() == 8, "eight stats must serialize");
            var sfields = stats[0].EnumerateObject().Select(p => p.Name).ToArray();
            Check(sfields.SequenceEqual(new[] { "id", "name", "description", "value", "color", "icon" }),
                "stat fields must be id/name/description/value/color/icon");
            Check(stats[1].GetProperty("icon").ValueKind == JsonValueKind.Null, "stat null icon must serialize as null");
        }
        using (var doc = JsonDocument.Parse(StateSerializer.SerializePlayerState(PlayerSnapshot.Unavailable("player stats unavailable"))))
        {
            var root = doc.RootElement;
            Check(root.GetProperty("v").GetInt32() == 1, "unavailable v must be 1");
            Check(root.GetProperty("type").GetString() == "player_state", "unavailable type");
            Check(!root.GetProperty("available").GetBoolean(), "unavailable must serialize false");
            Check(root.GetProperty("reason").GetString() == "player stats unavailable", "unavailable reason must serialize");
            Check(root.GetProperty("version").GetInt64() == 0, "unavailable version must serialize 0");
            Check(root.GetProperty("cards").GetArrayLength() == 0, "unavailable cards must be []");
            Check(root.GetProperty("stats").GetArrayLength() == 0, "unavailable stats must be []");
        }
        // Unavailable snapshot must not leak cards/stats even if lists were supplied.
        var hidden = StateSerializer.SerializePlayerState(new PlayerSnapshot(false, new[] { SampleCard() }, new[] { SampleStat() }, 5, "reason"));
        using (var doc = JsonDocument.Parse(hidden))
        {
            Check(doc.RootElement.GetProperty("cards").GetArrayLength() == 0
                && doc.RootElement.GetProperty("stats").GetArrayLength() == 0,
                "unavailable snapshot must serialize empty cards/stats arrays");
        }
    }

    private static Button MakeTabButton(string name, int w, int h, int id, int? activeId = null)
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
                texture = new Texture { Id = id + 100, width = w, height = h },
                textureRect = new Rect(0, 0, w, h)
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
                    texture = new Texture { Id = active + 100, width = w, height = h },
                    textureRect = new Rect(0, 0, w, h)
                }
            };
        }
        return button;
    }

    private static void JournalTabs()
    {
        var mainGo = new GameObject { name = "Main", activeSelf = true };
        var frameImage = new Image
        {
            sprite = new Sprite { name = "Main-Journal-Panel", Id = 1, texture = new Texture { Id = 101, width = 8, height = 8 }, textureRect = new Rect(0, 0, 8, 8) }
        };
        mainGo.Add(frameImage);
        var panels = new DelusionCharPanels
        {
            mainPanel = mainGo,
            mainTabButtons = new[]
            {
                MakeTabButton("Inventory neutral", 66, 32, 2, 16),
                MakeTabButton("Equip neutral", 66, 32, 3, 6),
                MakeTabButton("Character neutral", 66, 32, 4, 7),
                MakeTabButton("Quests neutral", 66, 32, 5, 8)
            }
        };
        DelusionItemDatabase.instance = null;
        var snapshot = new JournalSpriteProvider().TryRead(panels, 1);
        Check(snapshot != null && snapshot!.Tabs.Count == 4, "journal provider must extract four top tabs");
        Check(string.Join(",", snapshot.Tabs.Select(t => t.Id)) == "backpack,inventory,player,quest",
            "journal provider tab ids/order");
        Check(snapshot.Tabs[2].ActiveId == "player-active", "player tab active asset id must be player-active");
        Check(snapshot.Tabs[2].Icon.StartsWith("data:image/png;base64,")
            && snapshot.Tabs[2].ActiveIcon != null && snapshot.Tabs[2].ActiveIcon!.StartsWith("data:image/png;base64,"),
            "player neutral and active icons must be PNG data URLs");

        // Serializer layout lists all four tabs.
        using var layout = JsonDocument.Parse(StateSerializer.SerializeJournalAssets(snapshot));
        Check(layout.RootElement.GetProperty("tabs").GetArrayLength() == 4, "journal_assets must list four tabs");
        Check(layout.RootElement.GetProperty("tabs")[2].GetProperty("id").GetString() == "player",
            "journal_assets third tab must be player");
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
        const string token = "player-runtime-token";
        const string key = "dd-assets-1:0.9.0";
        var armour = new PlayerStatItem("armour", "Броня", "Desc", 40, "#FFEB04", "data:image/png;base64,A");
        var weapon1 = new PlayerStatItem("weapon1", "Урон один", "Desc", 18, "#FFFFFF", "data:image/png;base64,B");
        var weapon2 = new PlayerStatItem("weapon2", "Урон два", "Desc", 30, "#FFFFFF", null);
        var attack = new PlayerStatItem("attack", "Атака", "Desc", 30, "#FF0000", "data:image/png;base64,C");
        var snapshotA = new PlayerSnapshot(true, new[] { armour, weapon1, weapon2 }, new[] { attack });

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

            runtime.PublishPlayer(snapshotA);
            using (var first = JsonDocument.Parse(await Line(reader)))
            {
                var root = first.RootElement;
                Check(root.GetProperty("type").GetString() == "player_state", "first publish must send player_state");
                Check(root.GetProperty("version").GetInt64() == 1, "first publish must use version 1");
                Check(root.GetProperty("available").GetBoolean(), "first publish must be available");
                Check(root.GetProperty("cards").GetArrayLength() == 3 && root.GetProperty("stats").GetArrayLength() == 1,
                    "first publish must carry cards and stats");
                Check(runtime.LastPlayer is { Version: 1 } && runtime.LastPlayer.Cards.Count == 3 && runtime.LastPlayer.Stats.Count == 1,
                    "LastPlayer must remember the published snapshot and version");
            }

            // Structurally identical snapshot with fresh lists must not be sent again.
            runtime.PublishPlayer(new PlayerSnapshot(true,
                new[] { armour with { }, weapon1 with { }, weapon2 with { } },
                new[] { attack with { } }));
            Check(await Quiet(reader) == null, "an unchanged player snapshot must not be re-published");
            socket.Client.LingerState = new LingerOption(true, 0);
        }

        // Reconnect: same snapshot is re-sent with the same version.
        using (var socket = await listener.AcceptTcpClientAsync().WaitAsync(TimeSpan.FromSeconds(8)))
        using (var reader = new StreamReader(socket.GetStream(), new UTF8Encoding(false, true)))
        {
            Check(await Line(reader) == token, "token must be first after reconnect");
            using (var replay = JsonDocument.Parse(await Line(reader)))
                Check(replay.RootElement.GetProperty("type").GetString() == "dd_state", "dd_state must be replayed");
            runtime.PublishPlayer(snapshotA);
            using (var resent = JsonDocument.Parse(await Line(reader)))
            {
                var root = resent.RootElement;
                Check(root.GetProperty("type").GetString() == "player_state", "reconnect must resend player_state");
                Check(root.GetProperty("version").GetInt64() == 1, "reconnect must resend the same version");
            }

            // Value change: version increments and the change is sent.
            runtime.PublishPlayer(new PlayerSnapshot(true, new[] { armour, weapon1, weapon2 }, new[] { attack with { Value = 31 } }));
            using (var changed = JsonDocument.Parse(await Line(reader)))
            {
                var root = changed.RootElement;
                Check(root.GetProperty("type").GetString() == "player_state", "value change must publish");
                Check(root.GetProperty("version").GetInt64() == 2, "value change must increment the version");
                Check(root.GetProperty("stats")[0].GetProperty("value").GetInt32() == 31, "changed value must be published");
            }

            // Colour change also increments and publishes; icon change too.
            runtime.PublishPlayer(new PlayerSnapshot(true, new[] { armour with { Color = "#FFFFFF" }, weapon1, weapon2 }, new[] { attack with { Value = 31 } }));
            using (var changedColor = JsonDocument.Parse(await Line(reader)))
            {
                var root = changedColor.RootElement;
                Check(root.GetProperty("version").GetInt64() == 3, "colour change must increment the version");
                Check(root.GetProperty("cards")[0].GetProperty("color").GetString() == "#FFFFFF", "changed colour must be published");
            }

            // null is normalized to unavailable and increments the version.
            runtime.PublishPlayer(null);
            using (var unavailable = JsonDocument.Parse(await Line(reader)))
            {
                var root = unavailable.RootElement;
                Check(!root.GetProperty("available").GetBoolean(), "null snapshot must publish unavailable");
                Check(root.GetProperty("reason").GetString() == "player stats unavailable", "null snapshot reason must be normalized");
                Check(root.GetProperty("cards").GetArrayLength() == 0 && root.GetProperty("stats").GetArrayLength() == 0,
                    "unavailable cards/stats must be []");
                Check(root.GetProperty("version").GetInt64() == 4, "availability change must increment the version");
            }
            runtime.PublishPlayer(null);
            Check(await Quiet(reader) == null, "an unchanged normalized unavailable snapshot must not be re-published");
            socket.Client.LingerState = new LingerOption(true, 0);
        }

#if DEBUG
        // Repeated assets_hello on the same connection (page reload) resets the cached player
        // snapshot so the next tick re-sends player_state.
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
            debugRuntime.PublishPlayer(snapshotA);
            using (var first = JsonDocument.Parse(await Line(reader)))
            {
                Check(first.RootElement.GetProperty("type").GetString() == "player_state", "initial debug publish must send player_state");
                Check(first.RootElement.GetProperty("version").GetInt64() == 1, "initial debug version must be 1");
            }
            debugRuntime.Receive(Hello(key, "map", "journal", "cards"));
            debugRuntime.PublishPlayer(snapshotA);
            using (var resent = JsonDocument.Parse(await Line(reader)))
            {
                var root = resent.RootElement;
                Check(root.GetProperty("type").GetString() == "player_state",
                    "a repeated assets_hello must make the next publish resend player_state");
                Check(root.GetProperty("cards").GetArrayLength() == 3, "resent player_state must carry the cards");
                Check(root.GetProperty("stats").GetArrayLength() == 1, "resent player_state must carry the stats");
            }
            Check(await Quiet(reader) == null, "nothing extra after the reload resend");
            socket.Client.LingerState = new LingerOption(true, 0);
        }
        Console.WriteLine("PASS: DEBUG repeated assets_hello resends player_state on the next tick");
#endif
    }
}
