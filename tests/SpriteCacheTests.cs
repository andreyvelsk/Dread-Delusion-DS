using DreadDelusionCompanion.GameAdapter;
using UnityEngine;

static class SpriteCacheTests
{
    private static void Check(bool value, string message) { if (!value) throw new Exception(message); }
    public static void Main()
    {
        var provider = new QuickSlotSpriteProvider();
        var texture = new Texture { Id = 10, width = 2, height = 1 };
        var sprite = new Sprite { Id = 1, texture = texture };
        var item = new ItemInstance { Sprite = sprite };
        Check(provider.TryGetDataUrl(item) != null, "initial read failed");
        provider.TryGetDataUrl(item);
        Check(Texture2D.Reads == 1, "same sprite must hit cache");
        item.Sprite = new Sprite { Id = 2, texture = texture };
        provider.TryGetDataUrl(item);
        Check(Texture2D.Reads == 2, "changed sprite must miss");
        item.Sprite = sprite;
        texture.updateCount++;
        provider.TryGetDataUrl(item);
        Check(Texture2D.Reads == 3, "updated texture must miss");
        sprite.textureRect = new Rect(1, 0, 1, 1);
        provider.TryGetDataUrl(item);
        Check(Texture2D.Reads == 4, "changed rectangle must miss");
        sprite.texture = new Texture { Id = 11, width = 2, height = 1 };
        provider.TryGetDataUrl(item);
        Check(Texture2D.Reads == 5, "changed texture must miss");
        provider.Clear();
        Texture2D.Fail = true;
        Check(provider.TryGetDataUrl(item) == null, "failure must return null");
        Texture2D.Fail = false;
        Check(provider.TryGetDataUrl(item) != null && Texture2D.Reads == 7, "failure must be retried");
        provider.Clear();
        provider.TryGetDataUrl(item);
        Check(Texture2D.Reads == 8, "clear must invalidate cache");
        provider.Clear();
        for (int i = 0; i < 65; i++) { item.Sprite = new Sprite { Id = 100 + i, texture = texture }; provider.TryGetDataUrl(item); }
        int reads = Texture2D.Reads;
        item.Sprite = new Sprite { Id = 100, texture = texture };
        provider.TryGetDataUrl(item);
        Check(Texture2D.Reads == reads + 1, "cache must evict oldest entry");
        Console.WriteLine("PASS: sprite identity, texture changes, retry, clear, bounded cache");
    }
}
