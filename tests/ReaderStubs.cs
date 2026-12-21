// Minimal stubs of the Dread Delusion game types used by DreadDelusionV1Reader, so the reader's
// cache behaviour can be tested without the game. Only the members the reader touches are present.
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
    public bool CheckIfPlayerActive() => active;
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
// equipment panel carries the itemSlot_* quick-use cells the card provider reads (slot, slot-active
// and the empty placeholder).
public sealed class DelusionCharPanels
{
    public static DelusionCharPanels? instance;
    public UnityEngine.GameObject? mainPanel;
    public UnityEngine.UI.Button[]? mainTabButtons;
    public UnityEngine.GameObject? inventoryPanel;
    public UnityEngine.GameObject? equipmentPanel;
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
