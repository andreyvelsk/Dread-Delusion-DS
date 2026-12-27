// Minimal stubs of the Dread Delusion game types used by DreadDelusionV1Reader, so the reader's
// cache behaviour can be tested without the game. Only the members the reader touches are present.
using System;
using System.Collections.Generic;
using UnityEngine;

public sealed class Stat
{
    public float Value;
    public float GetValue() => Value;
}

public sealed class CharacterStats
{
    public float currentHealth, currentMana, currentStamina;
    public Stat? maxHealth, maxMana, maxStamina;
    public int itemQuickSlot;
    public int spellQuickSlot;
    public Stat? casting;
}

public sealed class DelusionStats : UnityEngine.MonoBehaviour
{
    public static DelusionStats? instance;
    public CharacterStats? characterStats;
}

public sealed class DelusionEquipment
{
    public static DelusionEquipment? instance;
    public ItemInstance?[]? eqpUseables;
    public ItemInstance?[]? eqpSpells;
}

public sealed class DelusionPlayerActions
{
    public static DelusionPlayerActions? instance;
    public bool active = true;
    public List<ItemInstance> usedItems = new();
    public int useItemFromInvCalls;
    public bool useItemFromInvResult = true;
    public bool throwOnUseItemFromInv;
    public bool CheckIfPlayerActive() => active;
    public bool UseItemFromInv(ItemInstance item)
    {
        useItemFromInvCalls++;
        usedItems.Add(item);
        if (throwOnUseItemFromInv) throw new InvalidOperationException("use failed");
        return useItemFromInvResult;
    }
}

// Inventory data stubs: DelusionInventory.instance.inventoryData.inventoryDataList holds all
// inventory items (not only useables) in the game's list order.
public sealed class InventoryData
{
    public List<ItemInstance>? inventoryDataList = new();
}

public sealed class DelusionInventory
{
    public static DelusionInventory? instance;
    private InventoryData? _inventoryData;
    public bool throwOnInventoryDataRead;
    public InventoryData? inventoryData
    {
        get
        {
            if (throwOnInventoryDataRead) throw new InvalidOperationException("inventory unavailable");
            return _inventoryData;
        }
        set => _inventoryData = value;
    }
    public int useItemFromJournalCalls;
    public int confirmJournalItemCalls;
    public void UseItemFromJournal(ItemInstance item) { useItemFromJournalCalls++; }
    public void ConfirmJournalItem() { confirmJournalItemCalls++; }
}

public sealed class DelusionRegions
{
    public static DelusionRegions? instance;
    public int currentMasterRegion;
}

public sealed class DelusionBooks
{
    public static DelusionBooks? instance;
    public MapUserInterface? mapUI;
}

// The journal panels carry the frame (mainPanel) and the top-row tab buttons (mainTabButtons); the
// inventory panel carries the invSlot_* cells (card border DarkPaperHighlight) and the equipment
// panel carries the itemSlot_* quick-use cells (slot-active and the empty placeholder).
public sealed class DelusionCharPanels
{
    public static DelusionCharPanels? instance;
    public UnityEngine.GameObject? mainPanel;
    public UnityEngine.UI.Button[]? mainTabButtons;
    public UnityEngine.GameObject? inventoryPanel;
    public UnityEngine.GameObject? equipmentPanel;
    public UnityEngine.GameObject? sidePanel;
    public UnityEngine.GameObject? journalContainer;
    public UnityEngine.GameObject? subcatBotParent;
}

// Quest journal data stubs: DelusionTasks.instance.playerTasks.taskDataList is the active/incomplete
// quest list; each task's icon comes from DelusionItemDatabase.instance.ReturnSprite(taskSpriteID).
public sealed class TaskStage
{
    public string? stageID;
    public string? stageDescription;
}

public sealed class Task
{
    public string? taskID;
    public string? taskTitle;
    public string? taskSpriteID;
    public bool isComplete;
    public int sortNum;
    public TaskStage? activeStage;
    public List<TaskStage>? stages;
}

public sealed class TaskData
{
    public List<global::Task>? taskDataList = new();
}

public sealed class DelusionTasks
{
    public static DelusionTasks? instance;
    private TaskData? _playerTasks;
    public bool throwOnPlayerTasksRead;
    public TaskData? playerTasks
    {
        get
        {
            if (throwOnPlayerTasksRead) throw new InvalidOperationException("tasks unavailable");
            return _playerTasks;
        }
        set => _playerTasks = value;
    }
}

public sealed class DelusionItemDatabase
{
    public static DelusionItemDatabase? instance;
    private readonly Dictionary<string, UnityEngine.Sprite?> _sprites = new(StringComparer.Ordinal);
    public int returnSpriteCalls;
    public Func<string, UnityEngine.Sprite?>? returnSpriteHandler;
    public void SetSprite(string key, UnityEngine.Sprite? sprite) => _sprites[key] = sprite;
    public UnityEngine.Sprite? ReturnSprite(string key)
    {
        returnSpriteCalls++;
        if (returnSpriteHandler != null) return returnSpriteHandler(key);
        return _sprites.TryGetValue(key, out var sprite) ? sprite : null;
    }
}

public sealed class GetPlayerMapPos : UnityEngine.MonoBehaviour
{
    public float southPercentage;
    public float westPercentage;
    public Vector3 playerPosWorld;
    public Vector3 playerPosLocal;
}

namespace UnityEngine
{
    public static class Time
    {
        public static float timeScale = 1f;
    }
}

namespace HarmonyLib
{
    public static class AccessTools
    {
        public static System.Reflection.MethodInfo? Method(System.Type type, string name, System.Type[] parameters) => null;
    }
}
