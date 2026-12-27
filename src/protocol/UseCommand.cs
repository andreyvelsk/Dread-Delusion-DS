using System.Text.Json;

namespace DreadDelusionCompanion.Protocol;

public sealed record UseCommand(string Command, string RequestId, int Index, string ItemId, string InstanceId, long StateVersion, long ExpiresAtMs)
{
    // "quick_select" only makes the slot active (the game's current quick slot); "quick_use" also
    // uses the item in it. The page sends "quick_select" on the first tap of a card and "quick_use"
    // on the second tap of the already-active card. "spell_select" is the spell-row equivalent of
    // "quick_select": it makes the requested spell slot the game's current spell quick slot.
    public const string Select = "quick_select";
    public const string Use = "quick_use";
    public const string SpellSelect = "spell_select";
    public const string InventoryUse = "inventory_use";

    public static bool TryParse(string line, out UseCommand? command)
    {
        command = null;
        try
        {
            using var doc = JsonDocument.Parse(line);
            var root = doc.RootElement;
            if (root.GetProperty("v").GetInt32() != 1 || root.GetProperty("type").GetString() != "command") return false;
            var name = root.GetProperty("command").GetString();
            if (name != Select && name != Use && name != SpellSelect && name != InventoryUse) return false;
            var id = root.GetProperty("requestId").GetString();
            var item = root.GetProperty("itemId").GetString();
            var instance = root.GetProperty("instanceId").GetString();
            int index = root.GetProperty("index").GetInt32();
            long version = root.GetProperty("stateVersion").GetInt64();
            long expires = root.TryGetProperty("expiresAtMs", out var expiry) ? expiry.GetInt64() : DateTimeOffset.UtcNow.AddSeconds(5).ToUnixTimeMilliseconds();
            int maxIndexExclusive = name == InventoryUse ? 1024 : 6;
            if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(item) || string.IsNullOrWhiteSpace(instance) || index < 0 || index >= maxIndexExclusive || version < 0) return false;
            command = new UseCommand(name, id, index, item, instance, version, expires);
            return true;
        }
        catch { return false; }
    }
}

public sealed class CommandDeduplicator
{
    private readonly int _capacity;
    private readonly TimeSpan _ttl;
    private readonly Dictionary<string, DateTimeOffset> _seen = new();
    public CommandDeduplicator(int capacity, TimeSpan ttl) { _capacity = capacity; _ttl = ttl; }
    public bool TryAccept(string requestId, DateTimeOffset now)
    {
        foreach (var key in _seen.Where(x => now - x.Value >= _ttl).Select(x => x.Key).ToArray()) _seen.Remove(key);
        if (_seen.ContainsKey(requestId) || _seen.Count >= _capacity) return false;
        _seen[requestId] = now;
        return true;
    }
}
