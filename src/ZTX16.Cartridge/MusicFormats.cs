using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace ZTX16.Cartridge;

/// <summary>
/// A flat runtime stream of 32-bit values (integers or float bits) and a string table, served to the Core
/// library through the <c>data.*</c> syscalls. Instrument, Sequence and Song resources use it.
/// </summary>
public sealed record ValueStream(int[] Data, string[] Strings);

/// <summary>Builds and reads <see cref="ValueStream"/>s and their cartridge encoding.</summary>
public sealed class ValueStreamWriter
{
    private readonly List<int> _data = new();
    private readonly List<string> _strings = new();
    private readonly Dictionary<string, int> _index = new(StringComparer.Ordinal);

    /// <summary>Appends an integer.</summary>
    public ValueStreamWriter Int(int value)
    {
        _data.Add(value);
        return this;
    }

    /// <summary>Appends a float (as bits).</summary>
    public ValueStreamWriter Float(float value) => Int(BitConverter.SingleToInt32Bits(value));

    /// <summary>Appends a string index (−1 for null).</summary>
    public ValueStreamWriter String(string? value)
    {
        if (value is null)
        {
            return Int(-1);
        }

        if (!_index.TryGetValue(value, out int i))
        {
            i = _strings.Count;
            _strings.Add(value);
            _index[value] = i;
        }

        return Int(i);
    }

    /// <summary>The finished stream.</summary>
    public ValueStream ToStream() => new(_data.ToArray(), _strings.ToArray());

    /// <summary>Cartridge encoding: u16 string count and strings, i32 value count and values.</summary>
    public static byte[] Encode(ValueStream stream)
    {
        using var memory = new MemoryStream();
        using var writer = new BinaryWriter(memory);
        writer.Write((ushort)stream.Strings.Length);
        foreach (string s in stream.Strings)
        {
            FormatHelpers.WriteName(writer, s);
        }

        writer.Write(stream.Data.Length);
        foreach (int value in stream.Data)
        {
            writer.Write(value);
        }

        writer.Flush();
        return memory.ToArray();
    }

    /// <summary>Decodes the cartridge encoding.</summary>
    public static ValueStream Decode(ReadOnlySpan<byte> data, string where)
    {
        try
        {
            using var reader = new BinaryReader(new MemoryStream(data.ToArray()));
            var strings = new string[reader.ReadUInt16()];
            for (int i = 0; i < strings.Length; i++)
            {
                strings[i] = FormatHelpers.ReadName(reader);
            }

            int count = reader.ReadInt32();
            if (count < 0 || count > (reader.BaseStream.Length - reader.BaseStream.Position) / 4)
            {
                throw new EndOfStreamException();
            }

            int[] values = new int[count];
            for (int i = 0; i < count; i++)
            {
                values[i] = reader.ReadInt32();
            }

            return new ValueStream(values, strings);
        }
        catch (EndOfStreamException e)
        {
            throw new ProjectException($"{where}: data is truncated.", e);
        }
    }
}

/// <summary>Sequential reader of a <see cref="ValueStream"/>, used when validating decoded resources.</summary>
internal sealed class ValueStreamReader(ValueStream stream, string where)
{
    private int _position;

    public int Int() => _position < stream.Data.Length ? stream.Data[_position++] : throw new ProjectException($"{where}: data is truncated.");

    public float Float() => BitConverter.Int32BitsToSingle(Int());

    public string? String()
    {
        int i = Int();
        return i == -1 ? null
            : (uint)i < (uint)stream.Strings.Length ? stream.Strings[i]
            : throw new ProjectException($"{where}: bad string index.");
    }

    public void End()
    {
        if (_position != stream.Data.Length)
        {
            throw new ProjectException($"{where}: data has trailing values.");
        }
    }
}

/// <summary>Note names: <c>C4</c> = 60, <c>A4</c> = 69 (440 Hz), with <c>#</c> or <c>b</c>; or MIDI numbers 0..127.</summary>
public static partial class NoteNames
{
    /// <summary>Parses a note name or number.</summary>
    /// <exception cref="ProjectException">Not a note.</exception>
    public static int Parse(JsonNode? node, string where)
    {
        if (node is JsonValue v && v.TryGetValue(out int number))
        {
            return number is >= 0 and <= 127 ? number : throw new ProjectException($"{where}: note numbers are 0..127.");
        }

        if (node is JsonValue s && s.TryGetValue(out string? text) && Pattern().Match(text) is { Success: true } m)
        {
            int semitone = "C D EF G A B".IndexOf(char.ToUpperInvariant(m.Groups[1].Value[0]));
            semitone += m.Groups[2].Value switch { "#" => 1, "b" => -1, _ => 0 };
            int note = ((int.Parse(m.Groups[3].Value) + 1) * 12) + semitone;
            return note is >= 0 and <= 127 ? note : throw new ProjectException($"{where}: note '{text}' is outside 0..127.");
        }

        throw new ProjectException($"{where}: expected a note name like \"C4\", \"F#3\", \"Bb2\" or a number 0..127.");
    }

    /// <summary>Formats a note number as a name (sharps).</summary>
    public static string Format(int note) =>
        new[] { "C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B" }[note % 12] + ((note / 12) - 1).ToString(System.Globalization.CultureInfo.InvariantCulture);

    [GeneratedRegex("^([A-Ga-g])([#b]?)(-?[0-9])$")]
    private static partial Regex Pattern();
}

/// <summary>One sequence event.</summary>
/// <param name="Kind">0 = note, 1 = rest, 2 = volume change, 3 = instrument change.</param>
/// <param name="Note">MIDI note for a note event.</param>
/// <param name="Length">Sequence ticks until the next event (note, rest); 0 for a volume change.</param>
/// <param name="Gate">Sequence ticks the note is held before NoteOff (1..Length).</param>
/// <param name="Volume">Volume factor for a volume change (0..1, multiplies the instrument volume).</param>
/// <param name="Instrument">The instrument an instrument change switches to (null for the other kinds).</param>
public sealed record SequenceEvent(int Kind, int Note, int Length, int Gate, float Volume, string? Instrument = null);

/// <summary>An immutable monophonic sequence with its instrument.</summary>
public sealed record SequenceDefinition(string Instrument, int TicksPerBeat, float Bpm, bool Loop, SequenceEvent[] Events);

/// <summary>
/// Sequence resources. Project side (<c>.sequence</c>): JSON
/// <c>{ "instrument": "lead", "ticksPerBeat": 4, "bpm": 120, "loop": false, "events": [ ["C4", 2], ["E4", 2, 1],
/// ["rest", 4], { "volume": 0.5 }, { "note": "G4", "length": 4, "gate": 3 } ] }</c>. A note is
/// <c>[note, length]</c> or <c>[note, length, gate]</c> (gate defaults to the length), a rest
/// <c>["rest", length]</c>; lengths are in Sequence Ticks. <c>{ "instrument": "snare" }</c> switches the instrument for
/// the notes after it (a drum pattern plays several instruments on one channel, each new note cutting the last).
/// </summary>
public static class SequenceFormat
{
    private const int Version = 2;

    /// <summary>Parses the project JSON.</summary>
    public static SequenceDefinition ParseJson(string json, string file)
    {
        JsonObject o = SpriteFormat.ParseObject(json, file);
        string instrument = SpriteFormat.RequiredString(o, "instrument", file);
        int tpb = SpriteFormat.OptionalInt(o, "ticksPerBeat", 4, file);
        float bpm = MusicJson.Float(o, "bpm", 120f, file);
        bool loop = o["loop"] is JsonValue lv && lv.TryGetValue(out bool b) ? b
            : o["loop"] is null ? false : throw new ProjectException($"{file}: 'loop' must be true or false.");
        if (o["events"] is not JsonArray list || list.Count == 0)
        {
            throw new ProjectException($"{file}: 'events' must be a non-empty array.");
        }

        var events = new List<SequenceEvent>();
        for (int i = 0; i < list.Count; i++)
        {
            string where = $"{file}: events[{i}]";
            events.Add(list[i] switch
            {
                JsonArray a when a.Count >= 2 && a[0] is JsonValue first && first.TryGetValue(out string? word) && word == "rest" =>
                    new SequenceEvent(1, 0, Int(a[1], where), 0, 0f),
                JsonArray a when a.Count is 2 or 3 =>
                    Note(NoteNames.Parse(a[0], where), Int(a[1], where), a.Count == 3 ? Int(a[2], where) : -1),
                JsonObject e when e["rest"] is not null => new SequenceEvent(1, 0, SpriteFormat.RequiredInt(e, "rest", where), 0, 0f),
                JsonObject e when e["volume"] is not null => new SequenceEvent(2, 0, 0, 0, MusicJson.Float(e, "volume", 1f, where)),
                JsonObject e when e["instrument"] is not null => new SequenceEvent(3, 0, 0, 0, 0f, SpriteFormat.RequiredString(e, "instrument", where)),
                JsonObject e when e["note"] is not null =>
                    Note(NoteNames.Parse(e["note"], where), SpriteFormat.RequiredInt(e, "length", where), SpriteFormat.OptionalInt(e, "gate", -1, where)),
                _ => throw new ProjectException($"{where}: expected [note, length(, gate)], [\"rest\", length] or an object with note, rest, volume or instrument."),
            });
        }

        var sequence = new SequenceDefinition(instrument, tpb, bpm, loop, events.ToArray());
        Validate(sequence, file);
        return sequence;

        static SequenceEvent Note(int note, int length, int gate) => new(0, note, length, gate < 0 ? length : gate, 0f);

        static int Int(JsonNode? node, string where) =>
            node is JsonValue v && v.TryGetValue(out int n) ? n : throw new ProjectException($"{where}: lengths must be integers.");
    }

    /// <summary>Formats project JSON.</summary>
    public static string FormatJson(SequenceDefinition s)
    {
        var events = new JsonArray();
        foreach (SequenceEvent e in s.Events)
        {
            events.Add(e.Kind switch
            {
                0 when e.Gate == e.Length => new JsonArray(NoteNames.Format(e.Note), e.Length),
                0 => new JsonArray(NoteNames.Format(e.Note), e.Length, e.Gate),
                1 => new JsonArray("rest", e.Length),
                3 => new JsonObject { ["instrument"] = e.Instrument },
                _ => (JsonNode)new JsonObject { ["volume"] = e.Volume },
            });
        }

        var o = new JsonObject { ["instrument"] = s.Instrument, ["ticksPerBeat"] = s.TicksPerBeat, ["bpm"] = s.Bpm, ["loop"] = s.Loop, ["events"] = events };
        return o.ToJsonString(MusicJson.Indented) + "\n";
    }

    /// <summary>
    /// The runtime stream: version, instrument, ticksPerBeat, bpm, loop, event count, then per event kind,
    /// note, length, gate, volume, instrument name.
    /// </summary>
    public static ValueStream ToStream(SequenceDefinition s)
    {
        var w = new ValueStreamWriter().Int(Version).String(s.Instrument).Int(s.TicksPerBeat).Float(s.Bpm).Int(s.Loop ? 1 : 0).Int(s.Events.Length);
        foreach (SequenceEvent e in s.Events)
        {
            w.Int(e.Kind).Int(e.Note).Int(e.Length).Int(e.Gate).Float(e.Volume).String(e.Instrument);
        }

        return w.ToStream();
    }

    /// <summary>Rebuilds a sequence from its stream.</summary>
    public static SequenceDefinition FromStream(ValueStream stream, string where)
    {
        var r = new ValueStreamReader(stream, where);
        if (r.Int() != Version)
        {
            throw new ProjectException($"{where}: unsupported sequence data version.");
        }

        string instrument = r.String() ?? throw new ProjectException($"{where}: missing instrument.");
        int tpb = r.Int();
        float bpm = r.Float();
        bool loop = r.Int() != 0;
        int count = r.Int();
        if (count is < 0 or > 65535)
        {
            throw new ProjectException($"{where}: bad event count.");
        }

        var events = new SequenceEvent[count];
        for (int i = 0; i < count; i++)
        {
            events[i] = new SequenceEvent(r.Int(), r.Int(), r.Int(), r.Int(), r.Float(), r.String());
        }

        r.End();
        var s = new SequenceDefinition(instrument, tpb, bpm, loop, events);
        Validate(s, where);
        return s;
    }

    /// <summary>Encodes cartridge data.</summary>
    public static byte[] Encode(SequenceDefinition s) => ValueStreamWriter.Encode(ToStream(s));

    /// <summary>Decodes cartridge data.</summary>
    public static SequenceDefinition Decode(ReadOnlySpan<byte> data, string name) =>
        FromStream(ValueStreamWriter.Decode(data, $"Sequence '{name}'"), $"Sequence '{name}'");

    private static void Validate(SequenceDefinition s, string where)
    {
        if (string.IsNullOrEmpty(s.Instrument) || s.TicksPerBeat is < 1 or > 960 || !(s.Bpm is >= 1 and <= 1000) || s.Events.Length == 0)
        {
            throw new ProjectException($"{where}: a sequence needs an instrument, ticksPerBeat 1..960, bpm 1..1000 and at least one event.");
        }

        for (int i = 0; i < s.Events.Length; i++)
        {
            SequenceEvent e = s.Events[i];
            bool ok = e.Kind switch
            {
                0 => e.Note is >= 0 and <= 127 && e.Length >= 1 && e.Gate >= 1 && e.Gate <= e.Length,
                1 => e.Length >= 1,
                2 => e.Volume is >= 0 and <= 1,
                3 => !string.IsNullOrEmpty(e.Instrument),
                _ => false,
            };
            if (!ok)
            {
                throw new ProjectException($"{where}: event {i}: lengths must be ≥ 1, gate 1..length, notes 0..127, volume 0..1.");
            }
        }

        if (s.Loop && s.Events.All(e => e.Length == 0))
        {
            throw new ProjectException($"{where}: a looping sequence needs a note or rest.");
        }
    }
}

internal static class MusicJson
{
    public static readonly System.Text.Json.JsonSerializerOptions Indented = new() { WriteIndented = true };

    public static float Float(JsonObject o, string key, float fallback, string where) =>
        o[key] is null ? fallback
        : o[key] is JsonValue v && v.TryGetValue(out float f) && float.IsFinite(f) ? f
        : throw new ProjectException($"{where}: '{key}' must be a number.");

    public static float[] Floats(JsonObject o, string key, int count, string where)
    {
        if (o[key] is not JsonArray a || a.Count != count)
        {
            throw new ProjectException($"{where}: '{key}' must be an array of {count} numbers.");
        }

        return a.Select(n => n is JsonValue v && v.TryGetValue(out float f) && float.IsFinite(f) ? f
            : throw new ProjectException($"{where}: '{key}' must be an array of {count} numbers.")).ToArray();
    }

    public static int[] Ints(JsonObject o, string key, int count, string where)
    {
        if (o[key] is not JsonArray a || a.Count != count)
        {
            throw new ProjectException($"{where}: '{key}' must be an array of {count} integers.");
        }

        return a.Select(n => n is JsonValue v && v.TryGetValue(out int i) ? i
            : throw new ProjectException($"{where}: '{key}' must be an array of {count} integers.")).ToArray();
    }
}
