using System.Text.Json.Nodes;

namespace ZTX16.Cartridge;

/// <summary>Where an instrument's sound comes from. Every channel can play every kind.</summary>
public enum InstrumentSourceKind
{
    /// <summary>A built-in wavetable (sine, triangle, saw, reverse saw, square, noise).</summary>
    BuiltIn = 0,

    /// <summary>A Sample resource.</summary>
    Sample = 1,

    /// <summary>A Wavetable resource.</summary>
    Wavetable = 2,
}

/// <summary>
/// How much one ADSR or LFO drives each parameter: pitch and cutoff in semitones (±12), the others −1..1. LFO 1 may
/// also drive LFO 2's rate and depth.
/// </summary>
public sealed record ModAmounts(float Pitch, float Volume, float Cutoff, float Pan, float Resonance, float Fx1Mix, float Fx2Mix, float Lfo2Rate, float Lfo2Depth)
{
    /// <summary>Nothing driven.</summary>
    public static readonly ModAmounts None = new(0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f);

    /// <summary>JSON keys, in destination order.</summary>
    public static readonly string[] Keys = ["pitch", "volume", "cutoff", "pan", "resonance", "fx1Mix", "fx2Mix", "lfo2Rate", "lfo2Depth"];

    /// <summary>The amounts in destination order.</summary>
    public float[] ToArray() => [Pitch, Volume, Cutoff, Pan, Resonance, Fx1Mix, Fx2Mix, Lfo2Rate, Lfo2Depth];

    /// <summary>Amounts from an array in destination order.</summary>
    public static ModAmounts From(float[] a) => new(a[0], a[1], a[2], a[3], a[4], a[5], a[6], a[7], a[8]);
}

/// <summary>An ADSR: times in seconds, sustain level, and how much it drives each parameter.</summary>
public sealed record EnvelopeSetting(float Attack, float Decay, float Sustain, float Release, ModAmounts Amounts);

/// <summary>An LFO: waveform (0 triangle, 1 saw, 2 reverse saw, 3 square, 4 sine), rate, and how much it drives each parameter.</summary>
public sealed record LfoSetting(int Waveform, float Hz, ModAmounts Amounts);

/// <summary>A filter: mode (0 low-pass, 1 high-pass, 2 band-pass, 3 off), cutoff in Hz, resonance.</summary>
public sealed record FilterSetting(int Mode, float Cutoff, float Resonance);

/// <summary>An effect: type (0 chorus, 1 delay, 2 reverb, 3 none), its two values and the mix (or return level).</summary>
public sealed record EffectSetting(int Type, float Value1, float Value2, float Mix);

/// <summary>An immutable instrument: the whole configuration of a channel that a Voice or Song applies.</summary>
public sealed record InstrumentDefinition(
    InstrumentSourceKind Source,
    int Waveform,
    string? Resource,
    float Volume,
    float Pan,
    EnvelopeSetting Adsr1,
    EnvelopeSetting Adsr2,
    LfoSetting Lfo1,
    LfoSetting Lfo2,
    FilterSetting Filter,
    EffectSetting Fx1,
    EffectSetting Fx2,
    bool Loop,
    int LoopStart,
    int LoopEnd,
    float PlaybackRate,
    int BaseNote);

/// <summary>
/// Instrument resources. Project side (<c>.instrument</c>): JSON with exactly one source — <c>"waveform": "square"</c>
/// (a built-in wavetable: sine, triangle, saw, reverseSaw, square, noise), <c>"sample": "name"</c> or
/// <c>"wavetable": "name"</c> — and optional <c>volume</c> (0.5), <c>pan</c> (0),
/// <c>adsr1</c>/<c>adsr2</c> <c>{ "adsr": [attack, decay, sustain, release], "target": "volume", "amount": 1 }</c>,
/// <c>lfo1</c>/<c>lfo2</c> <c>{ "waveform": "triangle", "hz": 5, "target": "pitch", "amount": 0.3 }</c>,
/// <c>filter</c> <c>{ "mode": "lowpass", "cutoff": 2000, "resonance": 0.2 }</c> (off by default),
/// <c>fx1</c>/<c>fx2</c> <c>{ "type": "delay", "parameters": [300, 0.4], "mix": 0.3 }</c> (none by default), and
/// for samples <c>loop</c> <c>[start, end]</c> (end −1 = sample end), <c>rate</c> (1) and <c>baseNote</c> (60).
/// Each ADSR and LFO has <c>amounts</c> — <c>{ "pitch": 0.3, "cutoff": 6 }</c> — for pitch, volume, cutoff, pan,
/// resonance, fx1Mix and fx2Mix (LFO 1 also lfo2Rate and lfo2Depth); pitch and cutoff in semitones (±12), the others
/// −1..1. The older keys <c>adsr</c>, <c>adsrTarget</c>, <c>adsrAmount</c>, <c>target</c>/<c>amount</c> and
/// <c>lfo1: { "pitch", "volume" }</c> are still read.
/// </summary>
public static class InstrumentFormat
{
    private const int Version = 3;

    /// <summary>The largest pitch or cutoff amount of an ADSR or LFO, in semitones.</summary>
    public const float MaxSemitones = 12f;

    internal static readonly string[] Waveforms = ["sine", "triangle", "saw", "reverseSaw", "square", "noise"];
    internal static readonly string[] LfoWaveforms = ["triangle", "saw", "reverseSaw", "square", "sine"];
    internal static readonly string[] Targets = ["pitch", "volume", "cutoff", "pan", "resonance", "fx1Mix", "fx2Mix"];
    internal static readonly string[] FilterModes = ["lowpass", "highpass", "bandpass", "off"];
    internal static readonly string[] EffectTypes = ["chorus", "delay", "reverb", "none"];

    /// <summary>ADSR 1 when none is given: drives the volume.</summary>
    public static readonly EnvelopeSetting DefaultAdsr1 = new(0.005f, 0f, 1f, 0.05f, ModAmounts.None with { Volume = 1f });
    /// <summary>ADSR 2 when none is given: drives nothing.</summary>
    public static readonly EnvelopeSetting DefaultAdsr2 = new(0f, 0f, 1f, 0f, ModAmounts.None);
    /// <summary>An LFO when none is given: drives nothing.</summary>
    public static readonly LfoSetting DefaultLfo = new(0, 5f, ModAmounts.None);
    /// <summary>A filter that is off.</summary>
    public static readonly FilterSetting NoFilter = new(3, 20000f, 0f);
    /// <summary>An empty effect slot.</summary>
    public static readonly EffectSetting NoEffect = new(3, 0f, 0f, 0f);

    /// <summary>Parses the project JSON.</summary>
    public static InstrumentDefinition ParseJson(string json, string file)
    {
        JsonObject o = SpriteFormat.ParseObject(json, file);
        int sources = (o["waveform"] is null ? 0 : 1) + (o["sample"] is null ? 0 : 1) + (o["wavetable"] is null ? 0 : 1);
        if (sources != 1)
        {
            throw new ProjectException($"{file}: an instrument needs exactly one of 'waveform', 'sample' and 'wavetable'.");
        }

        var source = InstrumentSourceKind.BuiltIn;
        int waveform = 0;
        string? resource = null;
        if (o["waveform"] is not null)
        {
            waveform = Choice(o, "waveform", Waveforms, 0, file);
        }
        else if (o["sample"] is not null)
        {
            source = InstrumentSourceKind.Sample;
            resource = SpriteFormat.RequiredString(o, "sample", file);
        }
        else
        {
            source = InstrumentSourceKind.Wavetable;
            resource = SpriteFormat.RequiredString(o, "wavetable", file);
        }

        int[] loop = o["loop"] is null ? [-2, -2] : MusicJson.Ints(o, "loop", 2, file);
        if (o["loop"] is not null && source != InstrumentSourceKind.Sample)
        {
            throw new ProjectException($"{file}: 'loop' is only for sample instruments.");
        }

        var instrument = new InstrumentDefinition(source, waveform, resource,
            MusicJson.Float(o, "volume", 0.5f, file), MusicJson.Float(o, "pan", 0f, file),
            Adsr1(o, file), Envelope(o, "adsr2", DefaultAdsr2, file), Lfo(o, "lfo1", file), Lfo(o, "lfo2", file),
            Filter(o["filter"], NoFilter, $"{file}: filter"), Effect(o["fx1"], NoEffect, $"{file}: fx1"), Effect(o["fx2"], NoEffect, $"{file}: fx2"),
            o["loop"] is not null, loop[0] < 0 ? 0 : loop[0], o["loop"] is null ? -1 : loop[1],
            MusicJson.Float(o, "rate", 1f, file), SpriteFormat.OptionalInt(o, "baseNote", 60, file));
        Validate(instrument, file);
        return instrument;
    }

    // ADSR 1, also from the older keys adsr / adsrTarget / adsrAmount.
    private static EnvelopeSetting Adsr1(JsonObject o, string file)
    {
        if (o["adsr1"] is not null || (o["adsr"] is null && o["adsrTarget"] is null))
        {
            return Envelope(o, "adsr1", DefaultAdsr1, file);
        }

        float[] t = o["adsr"] is null ? [0.005f, 0f, 1f, 0.05f] : MusicJson.Floats(o, "adsr", 4, file);
        int target = o["adsrTarget"] is null ? 1 : Choice(o, "adsrTarget", Targets, 1, file);
        float amount = MusicJson.Float(o, "adsrAmount", target == 1 ? 1f : MaxSemitones, file);
        return new EnvelopeSetting(t[0], t[1], t[2], t[3], One(target, Math.Clamp(amount, -MaxSemitones, MaxSemitones)));
    }

    private static EnvelopeSetting Envelope(JsonObject o, string key, EnvelopeSetting fallback, string file)
    {
        if (o[key] is null)
        {
            return fallback;
        }

        JsonObject e = o[key] as JsonObject ?? throw new ProjectException($"{file}: '{key}' must be an object.");
        float[] t = e["adsr"] is null ? [fallback.Attack, fallback.Decay, fallback.Sustain, fallback.Release] : MusicJson.Floats(e, "adsr", 4, file);
        return new EnvelopeSetting(t[0], t[1], t[2], t[3], Amounts(e, fallback.Amounts, file));
    }

    // An LFO, also in the older form { "pitch": semitones, "volume": factor } (the global LFO it used ran at 5 Hz).
    private static LfoSetting Lfo(JsonObject o, string key, string file)
    {
        if (o[key] is null)
        {
            return DefaultLfo;
        }

        JsonObject e = o[key] as JsonObject ?? throw new ProjectException($"{file}: '{key}' must be an object.");
        if (e["target"] is null && (e["pitch"] is not null || e["volume"] is not null))
        {
            float pitch = MusicJson.Float(e, "pitch", 0f, file), volume = MusicJson.Float(e, "volume", 0f, file);
            return DefaultLfo with { Amounts = ModAmounts.None with { Pitch = Math.Clamp(pitch, -MaxSemitones, MaxSemitones), Volume = Math.Clamp(volume, -1f, 1f) } };
        }

        return new LfoSetting(Choice(e, "waveform", LfoWaveforms, 0, file), MusicJson.Float(e, "hz", 5f, file), Amounts(e, ModAmounts.None, file));
    }

    // "amounts": { "pitch": 1, … }, or the older "target" and "amount".
    private static ModAmounts Amounts(JsonObject e, ModAmounts fallback, string file)
    {
        if (e["amounts"] is JsonObject a)
        {
            foreach (KeyValuePair<string, JsonNode?> pair in a)
            {
                if (Array.IndexOf(ModAmounts.Keys, pair.Key) < 0)
                {
                    throw new ProjectException($"{file}: amounts can be {string.Join(", ", ModAmounts.Keys)}.");
                }
            }

            float[] values = new float[ModAmounts.Keys.Length];
            for (int i = 0; i < values.Length; i++)
            {
                values[i] = MusicJson.Float(a, ModAmounts.Keys[i], 0f, file);
            }

            return ModAmounts.From(values);
        }

        if (e["target"] is null && e["amount"] is null)
        {
            return fallback;
        }

        return One(Choice(e, "target", Targets, 0, file), MusicJson.Float(e, "amount", 0f, file));
    }

    private static ModAmounts One(int target, float amount)
    {
        float[] values = new float[ModAmounts.Keys.Length];
        values[target] = amount;
        return ModAmounts.From(values);
    }

    /// <summary>Reads a filter object (missing: the fallback).</summary>
    internal static FilterSetting Filter(JsonNode? node, FilterSetting fallback, string where)
    {
        if (node is null)
        {
            return fallback;
        }

        JsonObject e = node as JsonObject ?? throw new ProjectException($"{where} must be an object.");
        return new FilterSetting(Choice(e, "mode", FilterModes, 0, where), MusicJson.Float(e, "cutoff", 20000f, where), MusicJson.Float(e, "resonance", 0f, where));
    }

    /// <summary>Reads an effect object (missing: the fallback).</summary>
    internal static EffectSetting Effect(JsonNode? node, EffectSetting fallback, string where)
    {
        if (node is null)
        {
            return fallback;
        }

        JsonObject e = node as JsonObject ?? throw new ProjectException($"{where} must be an object.");
        int type = Choice(e, "type", EffectTypes, 3, where);
        float[] p = e["parameters"] is null ? DefaultValues(type) : MusicJson.Floats(e, "parameters", 2, where);
        return new EffectSetting(type, p[0], p[1], MusicJson.Float(e, "mix", 0.3f, where));
    }

    /// <summary>Usual values of an effect type.</summary>
    public static float[] DefaultValues(int type) => type switch
    {
        0 => [15f, 3f],
        1 => [300f, 0.4f],
        2 => [0.6f, 0.5f],
        _ => [0f, 0f],
    };

    internal static int Choice(JsonObject e, string key, string[] options, int fallback, string where)
    {
        if (e[key] is null)
        {
            return fallback;
        }

        int i = Array.IndexOf(options, SpriteFormat.RequiredString(e, key, where));
        return i >= 0 ? i : throw new ProjectException($"{where}: '{key}' must be one of {string.Join(", ", options)}.");
    }

    /// <summary>Formats project JSON.</summary>
    public static string FormatJson(InstrumentDefinition i)
    {
        var o = new JsonObject();
        switch (i.Source)
        {
            case InstrumentSourceKind.BuiltIn:
                o["waveform"] = Waveforms[i.Waveform];
                break;
            case InstrumentSourceKind.Sample:
                o["sample"] = i.Resource;
                break;
            default:
                o["wavetable"] = i.Resource;
                break;
        }

        o["volume"] = i.Volume;
        o["pan"] = i.Pan;
        o["adsr1"] = EnvelopeJson(i.Adsr1);
        o["adsr2"] = EnvelopeJson(i.Adsr2);
        o["lfo1"] = LfoJson(i.Lfo1);
        o["lfo2"] = LfoJson(i.Lfo2);
        o["filter"] = FilterJson(i.Filter);
        o["fx1"] = EffectJson(i.Fx1);
        o["fx2"] = EffectJson(i.Fx2);
        if (i.Source == InstrumentSourceKind.Sample)
        {
            if (i.Loop)
            {
                o["loop"] = new JsonArray(i.LoopStart, i.LoopEnd);
            }

            o["rate"] = i.PlaybackRate;
            o["baseNote"] = i.BaseNote;
        }

        return o.ToJsonString(MusicJson.Indented) + "\n";
    }

    private static JsonObject EnvelopeJson(EnvelopeSetting e) =>
        new() { ["adsr"] = new JsonArray(e.Attack, e.Decay, e.Sustain, e.Release), ["amounts"] = AmountsJson(e.Amounts) };

    private static JsonObject LfoJson(LfoSetting l) =>
        new() { ["waveform"] = LfoWaveforms[l.Waveform], ["hz"] = l.Hz, ["amounts"] = AmountsJson(l.Amounts) };

    // Only the amounts that drive something.
    private static JsonObject AmountsJson(ModAmounts amounts)
    {
        var o = new JsonObject();
        float[] values = amounts.ToArray();
        for (int i = 0; i < values.Length; i++)
        {
            if (values[i] != 0f)
            {
                o[ModAmounts.Keys[i]] = values[i];
            }
        }

        return o;
    }

    internal static JsonObject FilterJson(FilterSetting f) =>
        new() { ["mode"] = FilterModes[f.Mode], ["cutoff"] = f.Cutoff, ["resonance"] = f.Resonance };

    internal static JsonObject EffectJson(EffectSetting e) =>
        new() { ["type"] = EffectTypes[e.Type], ["parameters"] = new JsonArray(e.Value1, e.Value2), ["mix"] = e.Mix };

    /// <summary>The runtime stream.</summary>
    public static ValueStream ToStream(InstrumentDefinition i)
    {
        var w = new ValueStreamWriter().Int(Version).Int((int)i.Source).Int(i.Waveform).String(i.Resource).Float(i.Volume).Float(i.Pan);
        foreach (EnvelopeSetting e in new[] { i.Adsr1, i.Adsr2 })
        {
            w.Float(e.Attack).Float(e.Decay).Float(e.Sustain).Float(e.Release);
            WriteAmounts(w, e.Amounts);
        }

        foreach (LfoSetting l in new[] { i.Lfo1, i.Lfo2 })
        {
            w.Int(l.Waveform).Float(l.Hz);
            WriteAmounts(w, l.Amounts);
        }

        WriteFilter(w, i.Filter);
        WriteEffect(w, i.Fx1);
        WriteEffect(w, i.Fx2);
        return w.Int(i.Loop ? 1 : 0).Int(i.LoopStart).Int(i.LoopEnd).Float(i.PlaybackRate).Int(i.BaseNote).ToStream();
    }

    private static void WriteAmounts(ValueStreamWriter w, ModAmounts amounts)
    {
        foreach (float value in amounts.ToArray())
        {
            w.Float(value);
        }
    }

    private static ModAmounts ReadAmounts(ValueStreamReader r)
    {
        float[] values = new float[ModAmounts.Keys.Length];
        for (int i = 0; i < values.Length; i++)
        {
            values[i] = r.Float();
        }

        return ModAmounts.From(values);
    }

    internal static void WriteFilter(ValueStreamWriter w, FilterSetting f) => w.Int(f.Mode).Float(f.Cutoff).Float(f.Resonance);

    internal static void WriteEffect(ValueStreamWriter w, EffectSetting e) => w.Int(e.Type).Float(e.Value1).Float(e.Value2).Float(e.Mix);

    internal static FilterSetting ReadFilter(ValueStreamReader r) => new(r.Int(), r.Float(), r.Float());

    internal static EffectSetting ReadEffect(ValueStreamReader r) => new(r.Int(), r.Float(), r.Float(), r.Float());

    /// <summary>Rebuilds an instrument from its stream.</summary>
    public static InstrumentDefinition FromStream(ValueStream stream, string where)
    {
        var r = new ValueStreamReader(stream, where);
        if (r.Int() != Version)
        {
            throw new ProjectException($"{where}: unsupported instrument data version.");
        }

        var source = (InstrumentSourceKind)r.Int();
        int waveform = r.Int();
        string? resource = r.String();
        float volume = r.Float(), pan = r.Float();
        var adsr1 = new EnvelopeSetting(r.Float(), r.Float(), r.Float(), r.Float(), ReadAmounts(r));
        var adsr2 = new EnvelopeSetting(r.Float(), r.Float(), r.Float(), r.Float(), ReadAmounts(r));
        var lfo1 = new LfoSetting(r.Int(), r.Float(), ReadAmounts(r));
        var lfo2 = new LfoSetting(r.Int(), r.Float(), ReadAmounts(r));
        FilterSetting filter = ReadFilter(r);
        EffectSetting fx1 = ReadEffect(r), fx2 = ReadEffect(r);
        var i = new InstrumentDefinition(source, waveform, resource, volume, pan, adsr1, adsr2, lfo1, lfo2, filter, fx1, fx2,
            r.Int() != 0, r.Int(), r.Int(), r.Float(), r.Int());
        r.End();
        Validate(i, where);
        return i;
    }

    /// <summary>Encodes cartridge data.</summary>
    public static byte[] Encode(InstrumentDefinition i) => ValueStreamWriter.Encode(ToStream(i));

    /// <summary>Decodes cartridge data.</summary>
    public static InstrumentDefinition Decode(ReadOnlySpan<byte> data, string name) =>
        FromStream(ValueStreamWriter.Decode(data, $"Instrument '{name}'"), $"Instrument '{name}'");

    internal static bool ValidFilter(FilterSetting f) => f.Mode is >= 0 and <= 3 && f.Cutoff is >= 20 and <= 20000 && f.Resonance is >= 0 and <= 1;

    internal static bool ValidEffect(EffectSetting e) => e.Type is >= 0 and <= 3 && float.IsFinite(e.Value1) && float.IsFinite(e.Value2) && e.Mix is >= 0 and <= 1;

    // Pitch and cutoff: ±12 semitones; the others ±1. ADSRs and LFO 2 cannot drive LFO 2.
    private static bool ValidAmounts(ModAmounts amounts, bool lfo1)
    {
        float[] values = amounts.ToArray();
        for (int i = 0; i < values.Length; i++)
        {
            float limit = i is 0 or 2 ? MaxSemitones : 1f;
            if (!(values[i] >= -limit && values[i] <= limit) || (i >= 7 && !lfo1 && values[i] != 0f))
            {
                return false;
            }
        }

        return true;
    }

    private static bool ValidEnvelope(EnvelopeSetting e) =>
        e.Attack is >= 0 and <= 10 && e.Decay is >= 0 and <= 10 && e.Sustain is >= 0 and <= 1 && e.Release is >= 0 and <= 10 && ValidAmounts(e.Amounts, false);

    private static bool ValidLfo(LfoSetting l, bool first) => l.Waveform is >= 0 and <= 4 && l.Hz is >= 0.01f and <= 60f && ValidAmounts(l.Amounts, first);

    private static void Validate(InstrumentDefinition i, string where)
    {
        bool ok = Enum.IsDefined(i.Source) && i.Waveform is >= 0 and <= 5
            && (i.Source == InstrumentSourceKind.BuiltIn) == (i.Resource is null)
            && i.Volume is >= 0 and <= 1 && i.Pan is >= -1 and <= 1
            && ValidEnvelope(i.Adsr1) && ValidEnvelope(i.Adsr2) && ValidLfo(i.Lfo1, true) && ValidLfo(i.Lfo2, false)
            && ValidFilter(i.Filter) && ValidEffect(i.Fx1) && ValidEffect(i.Fx2)
            && i.LoopStart >= 0 && (i.LoopEnd == -1 || i.LoopEnd > i.LoopStart)
            && i.PlaybackRate is > 0 and <= 64 && i.BaseNote is >= 0 and <= 127;
        if (!ok)
        {
            throw new ProjectException($"{where}: instrument values out of range (volume 0..1, pan -1..1, ADSR times 0..10 s, sustain 0..1, "
                + "pitch and cutoff amounts ±12 semitones, other amounts ±1 (only LFO 1 drives LFO 2), LFO 0.01..60 Hz, cutoff 20..20000 Hz, mix 0..1, loop end > start, "
                + "rate 0..64, baseNote 0..127).");
        }
    }
}
