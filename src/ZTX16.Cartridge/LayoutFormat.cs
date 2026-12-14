using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace ZTX16.Cartridge;

/// <summary>
/// An alternative keyboard layout: for the typing keys, the character each one types on four levels — plain, with
/// Shift, with Right Alt (AltGr), with Right Alt and Shift. Keys are physical positions (named as on US-QWERTY), so a
/// layout says "the key where U is types г". A plain or Shift level without a character keeps its US-QWERTY
/// character; a Right Alt level without one types nothing.
/// </summary>
/// <param name="Keys">The listed keys, each with its four code points (0: none).</param>
public sealed record LayoutDefinition(IReadOnlyList<LayoutKey> Keys);

/// <summary>One key of a layout: its <see cref="ZTX16.Key"/> value and the code point of each level (0: none).</summary>
public sealed record LayoutKey(int Key, int Plain, int Shift, int Alt, int AltShift)
{
    /// <summary>The code point of a level: 0 plain, 1 Shift, 2 Right Alt, 3 Right Alt + Shift.</summary>
    public int Level(int level) => level switch { 0 => Plain, 1 => Shift, 2 => Alt, _ => AltShift };
}

/// <summary>
/// Keyboard layout resources. Project side (<c>layouts/&lt;name&gt;.layout</c>): JSON
/// <c>{ "keys": [ { "key": "U", "plain": "г", "shift": "Г", "alt": "ґ", "altShift": "Ґ" } ] }</c>; every level is
/// optional. Keys are named as <see cref="ZTX16.Key"/> members; only the typing keys (letters, digits and the
/// punctuation keys) can be listed.
/// </summary>
public static class LayoutFormat
{
    /// <summary>Number of levels per key.</summary>
    public const int Levels = 4;

    private static readonly string[] LevelNames = ["plain", "shift", "alt", "altShift"];

    private static readonly JsonSerializerOptions UnicodeJson = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>The keys a layout may define: letters, digits and the punctuation keys of the main block.</summary>
    public static bool IsTypingKey(Key key) =>
        key is (>= ZTX16.Key.A and <= ZTX16.Key.Digit0) or (>= ZTX16.Key.Minus and <= ZTX16.Key.Slash);

    /// <summary>Parses the project JSON.</summary>
    /// <exception cref="ProjectException">The JSON is invalid.</exception>
    public static LayoutDefinition ParseJson(string json, string file)
    {
        JsonObject root = SpriteFormat.ParseObject(json, file);
        var keys = new List<LayoutKey>();
        if (root["keys"] is JsonArray array)
        {
            foreach (JsonNode? node in array)
            {
                JsonObject entry = node as JsonObject ?? throw new ProjectException($"{file}: each key must be an object.");
                string name = SpriteFormat.RequiredString(entry, "key", file);
                if (!Enum.TryParse(name, ignoreCase: false, out Key key) || !IsTypingKey(key))
                {
                    throw new ProjectException($"{file}: \"{name}\" is not a typing key (letters, digits, Minus .. Slash).");
                }

                int[] points = new int[Levels];
                for (int level = 0; level < Levels; level++)
                {
                    if (entry[LevelNames[level]] is JsonValue v && v.TryGetValue(out string? text) && text.Length > 0)
                    {
                        points[level] = CodePoint(text, file);
                    }
                }

                keys.Add(new LayoutKey((int)key, points[0], points[1], points[2], points[3]));
            }
        }

        var layout = new LayoutDefinition(keys);
        Validate(layout, file);
        return layout;
    }

    /// <summary>Formats project JSON.</summary>
    public static string FormatJson(LayoutDefinition layout)
    {
        var text = new StringBuilder("{\n  \"keys\": [\n");
        var lines = new List<string>();
        foreach (LayoutKey key in layout.Keys)
        {
            var parts = new List<string> { $"\"key\": \"{(Key)key.Key}\"" };
            for (int level = 0; level < Levels; level++)
            {
                if (key.Level(level) != 0)
                {
                    parts.Add($"\"{LevelNames[level]}\": {JsonSerializer.Serialize(char.ConvertFromUtf32(key.Level(level)), UnicodeJson)}");
                }
            }

            lines.Add("    { " + string.Join(", ", parts) + " }");
        }

        return text.Append(string.Join(",\n", lines)).Append("\n  ]\n}\n").ToString();
    }

    /// <summary>Encodes cartridge data: count, then per key its value and four code points.</summary>
    public static byte[] Encode(LayoutDefinition layout)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write((ushort)layout.Keys.Count);
        foreach (LayoutKey key in layout.Keys)
        {
            writer.Write((ushort)key.Key);
            for (int level = 0; level < Levels; level++)
            {
                writer.Write(key.Level(level));
            }
        }

        writer.Flush();
        return stream.ToArray();
    }

    /// <summary>Decodes cartridge data.</summary>
    public static LayoutDefinition Decode(ReadOnlySpan<byte> data, string name)
    {
        try
        {
            using var reader = new BinaryReader(new MemoryStream(data.ToArray()));
            int count = reader.ReadUInt16();
            var keys = new List<LayoutKey>(count);
            for (int i = 0; i < count; i++)
            {
                int key = reader.ReadUInt16();
                keys.Add(new LayoutKey(key, reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32()));
            }

            var layout = new LayoutDefinition(keys);
            Validate(layout, $"Layout '{name}'");
            return layout;
        }
        catch (EndOfStreamException e)
        {
            throw new ProjectException($"Layout '{name}' data is truncated.", e);
        }
    }

    private static int CodePoint(string text, string file)
    {
        if (text.Length == 1 && !char.IsSurrogate(text[0]))
        {
            return text[0];
        }

        if (text.Length == 2 && char.IsSurrogatePair(text[0], text[1]))
        {
            return char.ConvertToUtf32(text[0], text[1]);
        }

        throw new ProjectException($"{file}: a key level must be exactly one character, not \"{text}\".");
    }

    private static void Validate(LayoutDefinition layout, string where)
    {
        var seen = new HashSet<int>();
        foreach (LayoutKey key in layout.Keys)
        {
            if (!IsTypingKey((Key)key.Key))
            {
                throw new ProjectException($"{where}: key {key.Key} is not a typing key.");
            }

            if (!seen.Add(key.Key))
            {
                throw new ProjectException($"{where}: key {(Key)key.Key} is listed twice.");
            }

            for (int level = 0; level < Levels; level++)
            {
                int point = key.Level(level);
                if (point != 0 && (point < 32 || point > 0x10FFFF || point is >= 0xD800 and <= 0xDFFF || point == 127))
                {
                    throw new ProjectException($"{where}: key {(Key)key.Key} has U+{point:X4}, which is not a printable character.");
                }
            }
        }
    }
}
