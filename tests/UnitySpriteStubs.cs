using System;

public enum ItemCategory
{
    EQUIPMENT = 0,
    ACCESSORY = 1,
    USEABLE = 2,
    SPELL = 3,
    KEY = 4,
    AIRSHIP = 5
}

public enum SubItemCategory
{
    Useable = 0
}

public enum ItemRarity
{
    Poor = 0,
    Common = 1,
    Fine = 2,
    Shroomweave = 3,
    Clockwork = 4,
    Void = 5,
    Emberian = 6,
    // Only used by the existing quick-slot/spell test fixtures; the real game enum ends at Emberian.
    Rare = 7
}

public sealed class ItemDefinition
{
    public string? itemID;
    public ItemCategory itemCategory = ItemCategory.EQUIPMENT;
    public bool isStackable;
}

public sealed class ItemInstance
{
    public UnityEngine.Sprite? Sprite;
    public string? itemInstanceID;
    public ItemDefinition? item;
    public ItemRarity rarity = ItemRarity.Poor;
    public int amount;
    public string? Name;
    public string? Description;
    public int StatValue;
    public bool throwOnReturnItemName;
    public bool throwOnReturnItemDescription;
    public bool throwOnReturnStatValue;
    public UnityEngine.Sprite? ReturnItemSprite() => Sprite;
    public string? ReturnItemName() => throwOnReturnItemName ? throw new InvalidOperationException("item name unavailable") : Name;
    public string? ReturnItemDescription() => throwOnReturnItemDescription ? throw new InvalidOperationException("item description unavailable") : Description;
    public int ReturnStatValue() => throwOnReturnStatValue ? throw new InvalidOperationException("stat value unavailable") : StatValue;
}

namespace UnityEngine
{
    public class Object
    {
        public int Id;
        public int GetInstanceID() => Id;
        public static void Destroy(Object value) { }
        public static Object? FindObjectOfTypeResult;
        public static T? FindObjectOfType<T>() where T : Object => FindObjectOfTypeResult as T;
    }
    public enum SpritePackingRotation { None, Other }
    public enum RenderTextureFormat { ARGB32 }
    public enum TextureFormat { RGBA32 }
    public struct Rect
    {
        public float x, y, width, height;
        public Rect(float x, float y, float width, float height) { this.x = x; this.y = y; this.width = width; this.height = height; }
    }
    public struct Color
    {
        public float r, g, b, a;
        public Color(float r, float g, float b, float a = 1f) { this.r = r; this.g = g; this.b = b; this.a = a; }
    }
    public struct Color32 { public byte r, g, b, a; }
    public class Texture : Object
    {
        public int width = 1, height = 1;
        public uint updateCount;
    }
    public sealed class Sprite : Object
    {
        public string name = "";
        public bool packed;
        public SpritePackingRotation packingRotation;
        public Texture texture = new();
        public Rect textureRect = new(0, 0, 1, 1);
    }
    public sealed class RenderTexture : Texture
    {
        public static RenderTexture? active;
        public static RenderTexture GetTemporary(int width, int height, int depth, RenderTextureFormat format) => new();
        public static void ReleaseTemporary(RenderTexture value) { }
    }
    public sealed class Texture2D : Texture
    {
        public static int Reads;
        public static bool Fail;
        private readonly int _width, _height;
        public Texture2D(int width, int height, TextureFormat format, bool mipmap) { _width = width; _height = height; }
        public void ReadPixels(Rect rect, int x, int y) { Reads++; if (Fail) throw new InvalidOperationException(); }
        public void Apply() { }
        public Color32[] GetPixels32() => new Color32[_width * _height];
    }
    public static class Graphics { public static void Blit(Texture source, RenderTexture destination) { } }
}
