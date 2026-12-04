using System.Text.Json.Nodes;

namespace ZTX16.Cartridge;

/// <summary>One scheduled Song event: at a song tick, a physical channel starts a sequence (or stops, with no name).</summary>
public sealed record SongEvent(int At, int Channel, string? Name);

/// <summary>A channel strip of the mixer: volume, mute, whether it passes the global filter, sends to the global FX.</summary>
public sealed record MixerChannel(float Volume, bool Muted, bool Filter, float Fx1, float Fx2);

/// <summary>The mixer a song sets up: master volume, eight channel strips, the global filter and two global FX units.</summary>
public sealed record MixerSetting(float Master, IReadOnlyList<MixerChannel> Channels, FilterSetting Filter, EffectSetting Fx1, EffectSetting Fx2)
{
    /// <summary>Equal when every value is equal.</summary>
    public bool Equals(MixerSetting? other) => other is not null && Master == other.Master && Channels.SequenceEqual(other.Channels)
        && Filter == other.Filter && Fx1 == other.Fx1 && Fx2 == other.Fx2;

    /// <inheritdoc />
    public override int GetHashCode() => HashCode.Combine(Master, Channels.Count, Filter, Fx1, Fx2);
}

/// <summary>An immutable song: its mixer and timed sequence events over the eight physical channels.</summary>
public sealed record SongDefinition(int TicksPerBeat, float Bpm, int Length, bool Loop, SongEvent[] Events, MixerSetting Mixer);

/// <summary>
/// Song resources. Project side (<c>.song</c>): JSON with <c>ticksPerBeat</c> (4), <c>bpm</c> (120), <c>length</c>
/// (song ticks), <c>loop</c>, <c>events</c> — each <c>{ "at": 0, "channel": 0, "sequence": "bass" }</c> (null stops
/// the channel) — and <c>mixer</c>:
/// <c>{ "master": 1, "channels": [ { "volume": 1, "mute": false, "filter": false, "fx1": 0, "fx2": 0 }, … ],
/// "filter": { "mode": "off", "cutoff": 20000, "resonance": 0 }, "fx1": { "type": "reverb", … }, "fx2": { … } }</c>.
/// Missing mixer values take their defaults; a global FX unit's <c>mix</c> is the level it returns at.
/// LFOs, filters and effects of channels belong to instruments.
/// </summary>
public static class SongFormat
{
    private const int Version = 2;

    /// <summary>The mixer of a song that sets nothing.</summary>
    public static readonly MixerSetting DefaultMixer = new(1f, Enumerable.Repeat(new MixerChannel(1f, false, false, 0f, 0f), 8).ToArray(),
        InstrumentFormat.NoFilter, InstrumentFormat.NoEffect, InstrumentFormat.NoEffect);

    /// <summary>Parses the project JSON.</summary>
    public static SongDefinition ParseJson(string json, string file)
    {
        JsonObject o = SpriteFormat.ParseObject(json, file);
        int tpb = SpriteFormat.OptionalInt(o, "ticksPerBeat", 4, file);
        float bpm = MusicJson.Float(o, "bpm", 120f, file);
        int length = SpriteFormat.RequiredInt(o, "length", file);
        bool loop = o["loop"] is JsonValue lv && lv.TryGetValue(out bool b) ? b
            : o["loop"] is null ? false : throw new ProjectException($"{file}: 'loop' must be true or false.");
        var events = new List<SongEvent>();
        if (o["events"] is JsonArray list)
        {
            for (int i = 0; i < list.Count; i++)
            {
                string where = $"{file}: events[{i}]";
                JsonObject e = list[i] as JsonObject ?? throw new ProjectException($"{where} must be an object.");
                if (!e.ContainsKey("sequence") || e["channel"] is null || e["lfo"] is not null)
                {
                    throw new ProjectException($"{where}: expected {{ \"at\", \"channel\", \"sequence\" }}. LFOs, filters and effects belong to instruments and the mixer now.");
                }

                string? sequence = e["sequence"] is null ? null : SpriteFormat.RequiredString(e, "sequence", where);
                events.Add(new SongEvent(SpriteFormat.RequiredInt(e, "at", where), SpriteFormat.RequiredInt(e, "channel", where), sequence));
            }
        }

        var song = new SongDefinition(tpb, bpm, length, loop, events.OrderBy(e => e.At).ToArray(), Mixer(o["mixer"], $"{file}: mixer"));
        Validate(song, file);
        return song;
    }

    private static MixerSetting Mixer(JsonNode? node, string where)
    {
        if (node is null)
        {
            return DefaultMixer;
        }

        JsonObject m = node as JsonObject ?? throw new ProjectException($"{where} must be an object.");
        var channels = DefaultMixer.Channels.ToArray();
        if (m["channels"] is JsonArray list)
        {
            if (list.Count > 8)
            {
                throw new ProjectException($"{where}: 'channels' has at most 8 entries.");
            }

            for (int i = 0; i < list.Count; i++)
            {
                JsonObject c = list[i] as JsonObject ?? throw new ProjectException($"{where}: channels[{i}] must be an object.");
                channels[i] = new MixerChannel(MusicJson.Float(c, "volume", 1f, where), Bool(c, "mute", where), Bool(c, "filter", where),
                    MusicJson.Float(c, "fx1", 0f, where), MusicJson.Float(c, "fx2", 0f, where));
            }
        }

        return new MixerSetting(MusicJson.Float(m, "master", 1f, where), channels,
            InstrumentFormat.Filter(m["filter"], InstrumentFormat.NoFilter, $"{where}: filter"),
            InstrumentFormat.Effect(m["fx1"], InstrumentFormat.NoEffect, $"{where}: fx1"),
            InstrumentFormat.Effect(m["fx2"], InstrumentFormat.NoEffect, $"{where}: fx2"));
    }

    private static bool Bool(JsonObject o, string key, string where) =>
        o[key] is null ? false : o[key] is JsonValue v && v.TryGetValue(out bool b) ? b : throw new ProjectException($"{where}: '{key}' must be true or false.");

    /// <summary>Formats project JSON.</summary>
    public static string FormatJson(SongDefinition s)
    {
        var events = new JsonArray();
        foreach (SongEvent e in s.Events)
        {
            events.Add(new JsonObject { ["at"] = e.At, ["channel"] = e.Channel, ["sequence"] = e.Name });
        }

        var channels = new JsonArray();
        foreach (MixerChannel c in s.Mixer.Channels)
        {
            channels.Add(new JsonObject { ["volume"] = c.Volume, ["mute"] = c.Muted, ["filter"] = c.Filter, ["fx1"] = c.Fx1, ["fx2"] = c.Fx2 });
        }

        var mixer = new JsonObject
        {
            ["master"] = s.Mixer.Master,
            ["channels"] = channels,
            ["filter"] = InstrumentFormat.FilterJson(s.Mixer.Filter),
            ["fx1"] = InstrumentFormat.EffectJson(s.Mixer.Fx1),
            ["fx2"] = InstrumentFormat.EffectJson(s.Mixer.Fx2),
        };
        var root = new JsonObject { ["ticksPerBeat"] = s.TicksPerBeat, ["bpm"] = s.Bpm, ["length"] = s.Length, ["loop"] = s.Loop, ["events"] = events, ["mixer"] = mixer };
        return root.ToJsonString(MusicJson.Indented) + "\n";
    }

    /// <summary>
    /// The runtime stream: version, ticksPerBeat, bpm, length, loop, the mixer (master; per channel volume, mute,
    /// filter, fx1, fx2; the global filter and FX units), event count, then per event at, channel, sequence name.
    /// </summary>
    public static ValueStream ToStream(SongDefinition s)
    {
        var w = new ValueStreamWriter().Int(Version).Int(s.TicksPerBeat).Float(s.Bpm).Int(s.Length).Int(s.Loop ? 1 : 0).Float(s.Mixer.Master);
        foreach (MixerChannel c in s.Mixer.Channels)
        {
            w.Float(c.Volume).Int(c.Muted ? 1 : 0).Int(c.Filter ? 1 : 0).Float(c.Fx1).Float(c.Fx2);
        }

        InstrumentFormat.WriteFilter(w, s.Mixer.Filter);
        InstrumentFormat.WriteEffect(w, s.Mixer.Fx1);
        InstrumentFormat.WriteEffect(w, s.Mixer.Fx2);
        w.Int(s.Events.Length);
        foreach (SongEvent e in s.Events)
        {
            w.Int(e.At).Int(e.Channel).String(e.Name);
        }

        return w.ToStream();
    }

    /// <summary>Rebuilds a song from its stream.</summary>
    public static SongDefinition FromStream(ValueStream stream, string where)
    {
        var r = new ValueStreamReader(stream, where);
        if (r.Int() != Version)
        {
            throw new ProjectException($"{where}: unsupported song data version.");
        }

        int tpb = r.Int();
        float bpm = r.Float();
        int length = r.Int();
        bool loop = r.Int() != 0;
        float master = r.Float();
        var channels = new MixerChannel[8];
        for (int i = 0; i < 8; i++)
        {
            channels[i] = new MixerChannel(r.Float(), r.Int() != 0, r.Int() != 0, r.Float(), r.Float());
        }

        var mixer = new MixerSetting(master, channels, InstrumentFormat.ReadFilter(r), InstrumentFormat.ReadEffect(r), InstrumentFormat.ReadEffect(r));
        int count = r.Int();
        if (count is < 0 or > 65535)
        {
            throw new ProjectException($"{where}: bad event count.");
        }

        var events = new SongEvent[count];
        for (int i = 0; i < count; i++)
        {
            events[i] = new SongEvent(r.Int(), r.Int(), r.String());
        }

        r.End();
        var s = new SongDefinition(tpb, bpm, length, loop, events, mixer);
        Validate(s, where);
        return s;
    }

    /// <summary>Encodes cartridge data.</summary>
    public static byte[] Encode(SongDefinition s) => ValueStreamWriter.Encode(ToStream(s));

    /// <summary>Decodes cartridge data.</summary>
    public static SongDefinition Decode(ReadOnlySpan<byte> data, string name) =>
        FromStream(ValueStreamWriter.Decode(data, $"Song '{name}'"), $"Song '{name}'");

    private static void Validate(SongDefinition s, string where)
    {
        if (s.TicksPerBeat is < 1 or > 960 || !(s.Bpm is >= 1 and <= 1000) || s.Length < 1)
        {
            throw new ProjectException($"{where}: a song needs ticksPerBeat 1..960, bpm 1..1000 and a length ≥ 1.");
        }

        MixerSetting m = s.Mixer;
        bool mixerOk = m.Master is >= 0 and <= 1 && m.Channels.Count == 8
            && m.Channels.All(c => c.Volume is >= 0 and <= 1 && c.Fx1 is >= 0 and <= 1 && c.Fx2 is >= 0 and <= 1)
            && InstrumentFormat.ValidFilter(m.Filter) && InstrumentFormat.ValidEffect(m.Fx1) && InstrumentFormat.ValidEffect(m.Fx2);
        if (!mixerOk)
        {
            throw new ProjectException($"{where}: mixer values out of range (volumes, sends and levels 0..1, cutoff 20..20000 Hz).");
        }

        for (int i = 0; i < s.Events.Length; i++)
        {
            SongEvent e = s.Events[i];
            bool ok = e.At >= 0 && e.At < s.Length && (i == 0 || e.At >= s.Events[i - 1].At) && e.Channel is >= 0 and <= 7 && (e.Name is null || e.Name.Length > 0);
            if (!ok)
            {
                throw new ProjectException($"{where}: event {i} is invalid (at must be 0..length-1, channel 0..7).");
            }
        }
    }
}
