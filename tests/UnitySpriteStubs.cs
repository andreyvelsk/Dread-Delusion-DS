using System;

public sealed class ItemDefinition
{
    public string? itemID;
    public bool isStackable;
}

public sealed class ItemInstance
{
    public UnityEngine.Sprite? Sprite;
    public string? itemInstanceID;
    public ItemDefinition? item;
    public string rarity = "";
    public int amount;
    public string? Name;
    public UnityEngine.Sprite? ReturnItemSprite() => Sprite;
    public string? ReturnItemName() => Name;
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
