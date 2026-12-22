using System.Collections.Generic;
using System.Linq;

namespace UnityEngine
{
    public class Component : Object
    {
        public GameObject gameObject = null!;
        public Transform transform = null!;
    }

    public class Behaviour : Component { public bool enabled = true; }

    public class MonoBehaviour : Behaviour { }

    public class Transform : Component
    {
        public string name = "";
        public Vector3 position;
        public Vector3 localPosition;
        public Vector3 lossyScale = new(1, 1, 1);
        public Transform? parent;
        public readonly List<Transform> children = new();
        public int childCount => children.Count;
        public Transform GetChild(int index) => children[index];
        public Vector3 InverseTransformPoint(Vector3 point) => new(point.x - position.x, point.y - position.y, point.z - position.z);
    }

    public class RectTransform : Transform
    {
        public Vector2 anchoredPosition;
        public Vector2 sizeDelta;
        public Vector2 pivot = new(0.5f, 0.5f);
        public Vector2 anchorMin;
        public Vector2 anchorMax;
        public Vector3 localScale = new(1, 1, 1);
        public Quaternion localRotation;
        public Rect rect;
    }

    public class GameObject : Object
    {
        public string name = "";
        public bool activeSelf;
        public Transform transform;
        private readonly List<Component> _components = new();

        public GameObject() { transform = new Transform(); transform.gameObject = this; }

        public void Add(Component component) { component.gameObject = this; component.transform = transform; _components.Add(component); }
        public void AddChild(GameObject child) { transform.children.Add(child.transform); child.transform.parent = transform; }
        public T? GetComponent<T>() where T : Component => _components.OfType<T>().FirstOrDefault();
        public T? GetComponentInChildren<T>(bool includeInactive) where T : Component => _components.OfType<T>().FirstOrDefault();
        // Returns every matching component on this GameObject and its children (the real Unity
        // semantics), so a provider that scans a panel for a named child image (e.g. the card
        // provider's invSlot_*) finds it.
        public T[] GetComponentsInChildren<T>(bool includeInactive) where T : Component
        {
            var found = new List<T>(_components.OfType<T>());
            foreach (var child in transform.children) found.AddRange(child.gameObject.GetComponentsInChildren<T>(includeInactive));
            return found.ToArray();
        }
    }

    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
    }

    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
    }

    public struct Quaternion { public Vector3 eulerAngles; }
}

namespace UnityEngine.UI
{
    public class Image : UnityEngine.Behaviour
    {
        public enum Type { Simple, Sliced, Tiled, Filled }
        public UnityEngine.Sprite? sprite;
        public UnityEngine.RectTransform rectTransform = new();
        public bool preserveAspect;
        public Type type;
    }

    public class Text : UnityEngine.Behaviour
    {
        public string text = "";
    }

    public class Button : UnityEngine.Behaviour
    {
        public struct SpriteState
        {
            public UnityEngine.Sprite? highlightedSprite;
            public UnityEngine.Sprite? pressedSprite;
            public UnityEngine.Sprite? selectedSprite;
            public UnityEngine.Sprite? disabledSprite;
        }
        public Image? targetGraphic;
        public bool interactable = true;
        public SpriteState spriteState;
    }
}

/// <summary>Minimal stub of the game's <c>MapUserInterface</c> for the map provider tests.</summary>
public class MapUserInterface : UnityEngine.MonoBehaviour
{
    public UnityEngine.RectTransform mapFullTransform = new();
    public UnityEngine.GameObject? playerIcon;
    public UnityEngine.RectTransform? playerIconRect;
    public UnityEngine.GameObject? landmarkParent;
    public int hasCompass;

    public UnityEngine.GameObject? hallowMid, hallowWest, hallowEast, hallowSouth;
    public UnityEngine.GameObject? endlessNorth, endlessMid, endlessSouth;
    public UnityEngine.GameObject? clockworkNorth, clockworkMid, clockworkSouth;
    public UnityEngine.GameObject? endgameNE, endgameNW, endgameSE, endgameSW;
    public UnityEngine.GameObject? pwyllNorth, pwyllEast, pwyllWest;

    /// <summary>Regions the game considers discovered; <see cref="RefreshData"/> activates them.</summary>
    public readonly HashSet<string> discovered = new();

    /// <summary>Number of times the game's <c>RefreshData</c> was invoked.</summary>
    public int refreshDataCalls;

    /// <summary>
    /// Stub of the game's <c>MapUserInterface.RefreshData</c>: the real method activates the
    /// discovered region GameObjects (called from <c>OnEnable</c> when the map is opened). The
    /// stub activates the regions listed in <see cref="discovered"/>.
    /// </summary>
    public void RefreshData()
    {
        refreshDataCalls++;
        foreach (var name in discovered)
        {
            var go = GetRegion(name);
            if (go != null) go.activeSelf = true;
        }
    }

    private UnityEngine.GameObject? GetRegion(string name) => name switch
    {
        "hallowMid" => hallowMid,
        "hallowWest" => hallowWest,
        "hallowEast" => hallowEast,
        "hallowSouth" => hallowSouth,
        "endlessNorth" => endlessNorth,
        "endlessMid" => endlessMid,
        "endlessSouth" => endlessSouth,
        "clockworkNorth" => clockworkNorth,
        "clockworkMid" => clockworkMid,
        "clockworkSouth" => clockworkSouth,
        "endgameNE" => endgameNE,
        "endgameNW" => endgameNW,
        "endgameSE" => endgameSE,
        "endgameSW" => endgameSW,
        "pwyllNorth" => pwyllNorth,
        "pwyllEast" => pwyllEast,
        "pwyllWest" => pwyllWest,
        _ => null
    };
}

/// <summary>Minimal stub of the game's <c>MouseOverTooltip</c> (the landmark title key source).</summary>
public sealed class MouseOverTooltip
{
    public string? titleKey;
}

/// <summary>Minimal stub of the game's <c>MapLandmark</c> component (the landmark id source).</summary>
public sealed class MapLandmark : UnityEngine.MonoBehaviour
{
    public MouseOverTooltip? mouseOverTooltip;
}

/// <summary>Minimal stub of the game's <c>DelusionTextFiles</c> localization manager.</summary>
public sealed class DelusionTextFiles
{
    public static DelusionTextFiles? instance;
    public readonly System.Collections.Generic.Dictionary<string, string> texts = new();
    public string? GetText(string key) => texts.TryGetValue(key, out var value) ? value : null;
}

/// <summary>Minimal stub of the game's <c>LocalisedMenuText</c> component (the caption key source).</summary>
public sealed class LocalisedMenuText : UnityEngine.MonoBehaviour
{
    public string? key;
    public bool useBrackets;
    public bool forceUpperCase;
}
