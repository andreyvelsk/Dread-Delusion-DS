using System.Collections.Generic;

namespace DreadDelusionCompanion.Protocol;

/// <summary>
/// The cache key the game hands to the page together with the static assets. The key is
/// <c>{Generation}:{pluginVersion}</c>: the generation is bumped whenever the extraction logic or
/// the set of extracted assets changes, and the plugin version makes an updated companion produce a
/// new key. The page keeps exactly one cache record and drops the old groups when the key changes,
/// so a companion update never grows the cache — it replaces it.
/// </summary>
public static class AssetCache
{
    /// <summary>Bumped whenever the extracted assets (or the way they are extracted) change.</summary>
    public const string Generation = "dd-assets-1";

    /// <summary>
    /// Version used when the plugin does not set one (tests, tools). Mirrors
    /// <c>CompanionPlugin.PluginVersion</c>; the plugin overwrites <see cref="Current"/> with
    /// <c>Key(PluginVersion)</c> in <c>Load</c>.
    /// </summary>
    public const string DefaultPluginVersion = "0.5.0";

    /// <summary>
    /// The key the runtime currently advertises and stores in the <c>*_assets</c> messages. It is a
    /// full key (already produced by <see cref="Key"/>); the plugin sets it from its version constant.
    /// </summary>
    public static string Current { get; set; } = Key(DefaultPluginVersion);

    /// <summary>
    /// Builds the cache key for a plugin version. A missing or blank version degrades to
    /// <c>unknown</c> so the key is always well-formed.
    /// </summary>
    public static string Key(string? pluginVersion)
    {
        var version = string.IsNullOrWhiteSpace(pluginVersion) ? "unknown" : pluginVersion.Trim();
        return Generation + ":" + version;
    }
}

/// <summary>
/// The page → game handshake: <c>{"v":1,"type":"assets_hello","cacheKey":"...","have":[...]}</c>.
/// It tells the game which asset groups the page already holds for which key, so the game can skip
/// extracting and sending them. Parsing is done by hand (like <see cref="UseCommand.TryParse"/>) so
/// it stays tolerant of whitespace, unknown fields and field order without allocating a DOM.
/// </summary>
public sealed class AssetsHello
{
    // Hard limits so a malformed or hostile line cannot make the game allocate or loop.
    private const int MaxLineLength = 4096;
    private const int MaxHaveCount = 16;
    private const int MaxKindLength = 32;

    private readonly string[] _have;

    public AssetsHello(string? cacheKey, string[]? have)
    {
        CacheKey = cacheKey ?? "";
        _have = have ?? System.Array.Empty<string>();
    }

    /// <summary>The key the page's cached assets are stored under; empty when the page has no cache.</summary>
    public string CacheKey { get; }

    /// <summary>The asset groups the page holds for <see cref="CacheKey"/> (e.g. <c>map</c>).</summary>
    public IReadOnlyList<string> Have => _have;

    /// <summary>Whether the page declared the given asset group (ordinal comparison).</summary>
    public bool Has(string kind)
    {
        for (int i = 0; i < _have.Length; i++)
            if (string.Equals(_have[i], kind, System.StringComparison.Ordinal)) return true;
        return false;
    }

    /// <summary>
    /// Parses an <c>assets_hello</c> line. Returns <c>false</c> for anything that is not exactly one
    /// well-formed <c>assets_hello</c> object (wrong <c>v</c>, missing/other <c>type</c>, a non-object
    /// or broken JSON, a non-string <c>cacheKey</c>, a <c>have</c> that is not an array of short
    /// strings, trailing garbage). A missing <c>cacheKey</c> means <c>""</c>, a missing <c>have</c>
    /// means an empty set.
    /// </summary>
    public static bool TryParse(string line, out AssetsHello? hello)
    {
        hello = null;
        if (line == null || line.Length == 0 || line.Length > MaxLineLength) return false;

        int index = 0;
        SkipWhitespace(line, ref index);
        if (index >= line.Length || line[index] != '{') return false;
        index++;

        int version = -1;
        bool hasVersion = false;
        bool hasType = false;
        string cacheKey = "";
        string[] have = System.Array.Empty<string>();

        SkipWhitespace(line, ref index);
        if (index < line.Length && line[index] == '}')
        {
            index++;
        }
        else
        {
            while (true)
            {
                SkipWhitespace(line, ref index);
                if (index >= line.Length || line[index] != '"') return false;
                if (!TryReadString(line, ref index, out string name)) return false;
                SkipWhitespace(line, ref index);
                if (index >= line.Length || line[index] != ':') return false;
                index++;
                SkipWhitespace(line, ref index);
                switch (name)
                {
                    case "v":
                        if (!TryReadInt(line, ref index, out version)) return false;
                        hasVersion = true;
                        break;
                    case "type":
                        if (!TryReadString(line, ref index, out string type)) return false;
                        if (type != "assets_hello") return false;
                        hasType = true;
                        break;
                    case "cacheKey":
                        if (!TryReadString(line, ref index, out string key)) return false;
                        cacheKey = key;
                        break;
                    case "have":
                        if (!TryReadStringArray(line, ref index, out string[] items)) return false;
                        have = items;
                        break;
                    default:
                        if (!SkipValue(line, ref index)) return false;
                        break;
                }
                SkipWhitespace(line, ref index);
                if (index >= line.Length) return false;
                if (line[index] == ',') { index++; continue; }
                if (line[index] == '}') { index++; break; }
                return false;
            }
        }

        SkipWhitespace(line, ref index);
        if (index != line.Length) return false;
        if (!hasVersion || version != 1 || !hasType) return false;
        hello = new AssetsHello(cacheKey, have);
        return true;
    }

    private static void SkipWhitespace(string line, ref int index)
    {
        while (index < line.Length)
        {
            char c = line[index];
            if (c == ' ' || c == '\t' || c == '\r' || c == '\n') index++;
            else break;
        }
    }

    private static bool TryReadString(string line, ref int index, out string value)
    {
        value = "";
        if (index >= line.Length || line[index] != '"') return false;
        index++;
        var builder = new System.Text.StringBuilder();
        while (index < line.Length)
        {
            char c = line[index++];
            if (c == '"') { value = builder.ToString(); return true; }
            if (c < ' ') return false;
            if (c != '\\') { builder.Append(c); continue; }
            if (index >= line.Length) return false;
            char escape = line[index++];
            switch (escape)
            {
                case '"': builder.Append('"'); break;
                case '\\': builder.Append('\\'); break;
                case '/': builder.Append('/'); break;
                case 'b': builder.Append('\b'); break;
                case 'f': builder.Append('\f'); break;
                case 'n': builder.Append('\n'); break;
                case 'r': builder.Append('\r'); break;
                case 't': builder.Append('\t'); break;
                case 'u':
                    if (index + 4 > line.Length) return false;
                    if (!TryReadHex4(line, index, out char code)) return false;
                    index += 4;
                    builder.Append(code);
                    break;
                default: return false;
            }
        }
        return false;
    }

    private static bool TryReadHex4(string line, int index, out char value)
    {
        int code = 0;
        for (int i = 0; i < 4; i++)
        {
            char c = line[index + i];
            int digit;
            if (c >= '0' && c <= '9') digit = c - '0';
            else if (c >= 'a' && c <= 'f') digit = c - 'a' + 10;
            else if (c >= 'A' && c <= 'F') digit = c - 'A' + 10;
            else { value = '\0'; return false; }
            code = (code << 4) | digit;
        }
        value = (char)code;
        return true;
    }

    private static bool TryReadInt(string line, ref int index, out int value)
    {
        value = 0;
        bool negative = false;
        if (index < line.Length && line[index] == '-') { negative = true; index++; }
        long result = 0;
        int digits = 0;
        while (index < line.Length && line[index] >= '0' && line[index] <= '9')
        {
            result = result * 10 + (line[index] - '0');
            if (result > int.MaxValue) return false;
            index++;
            digits++;
        }
        if (digits == 0) return false;
        value = negative ? -(int)result : (int)result;
        return true;
    }

    private static bool TryReadStringArray(string line, ref int index, out string[] values)
    {
        values = System.Array.Empty<string>();
        if (index >= line.Length || line[index] != '[') return false;
        index++;
        var list = new List<string>();
        SkipWhitespace(line, ref index);
        if (index < line.Length && line[index] == ']')
        {
            index++;
            values = list.ToArray();
            return true;
        }
        while (true)
        {
            SkipWhitespace(line, ref index);
            if (!TryReadString(line, ref index, out string item)) return false;
            if (item.Length > MaxKindLength || list.Count >= MaxHaveCount) return false;
            list.Add(item);
            SkipWhitespace(line, ref index);
            if (index >= line.Length) return false;
            if (line[index] == ',') { index++; continue; }
            if (line[index] == ']') { index++; break; }
            return false;
        }
        values = list.ToArray();
        return true;
    }

    // Skips one JSON value of an unknown field. Values we never read may be of any type, so this
    // accepts strings, numbers, literals, arrays and objects (with a small depth limit).
    private static bool SkipValue(string line, ref int index, int depth = 0)
    {
        if (depth > 8 || index >= line.Length) return false;
        char c = line[index];
        if (c == '"') return TryReadString(line, ref index, out _);
        if (c == '{' || c == '[')
        {
            char close = c == '{' ? '}' : ']';
            index++;
            SkipWhitespace(line, ref index);
            if (index < line.Length && line[index] == close) { index++; return true; }
            while (true)
            {
                if (c == '{')
                {
                    SkipWhitespace(line, ref index);
                    if (!TryReadString(line, ref index, out _)) return false;
                    SkipWhitespace(line, ref index);
                    if (index >= line.Length || line[index] != ':') return false;
                    index++;
                    SkipWhitespace(line, ref index);
                }
                if (!SkipValue(line, ref index, depth + 1)) return false;
                SkipWhitespace(line, ref index);
                if (index >= line.Length) return false;
                if (line[index] == ',') { index++; continue; }
                if (line[index] == close) { index++; return true; }
                return false;
            }
        }
        if (c == '-' || (c >= '0' && c <= '9'))
        {
            index++;
            while (index < line.Length)
            {
                char d = line[index];
                if ((d >= '0' && d <= '9') || d == '.' || d == 'e' || d == 'E' || d == '+' || d == '-') index++;
                else break;
            }
            return true;
        }
        if (TryLiteral(line, ref index, "true")) return true;
        if (TryLiteral(line, ref index, "false")) return true;
        if (TryLiteral(line, ref index, "null")) return true;
        return false;
    }

    private static bool TryLiteral(string line, ref int index, string literal)
    {
        if (index + literal.Length > line.Length) return false;
        if (string.CompareOrdinal(line, index, literal, 0, literal.Length) != 0) return false;
        index += literal.Length;
        return true;
    }
}