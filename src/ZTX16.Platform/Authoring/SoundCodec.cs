using System.Text.Json.Nodes;
using ZTX16.Cartridge;

namespace ZTX16.Platform.Authoring;

/// <summary>
/// Audio resources for the sound editor, exchanged as flat integer arrays (the VM has no JSON) plus one text.
/// Fractional values are multiplied by <see cref="Scale"/>. Layouts by file extension:
/// <list type="bullet">
/// <item><c>.instrument</c> (68 values): source, waveform, volume, pan; ADSR 1 and ADSR 2 (attack, decay, sustain,
/// release, nine amounts); LFO 1 and LFO 2 (waveform, hz, nine amounts); filter (mode, cutoff, resonance); FX 1
/// and FX 2 (type, value 1, value 2, mix); loop, loop start, loop end, rate, base note. Text: the sample or wavetable.</item>
/// <item><c>.sequence</c>: ticks per beat, bpm, loop, color, beats per bar, event count, then per event kind, note,
/// length, gate, volume. Text: the instrument, then a line per event (the instrument of an instrument change, else
/// empty), then a line per sequencer track: T, instrument, note, volume × 10000, separated by tabs.</item>
/// <item><c>.song</c>: ticks per beat, bpm, length, loop, beats per bar, master; per channel volume, mute, filter,
/// fx1, fx2; global filter (3 values), FX 1 and FX 2 (4 values each); event count, then per event at and channel.
/// Text: one line per event, its sequence name or empty.</item>
/// <item><c>.wavetable</c>: 64 samples.</item>
/// </list>
/// Color and beats per bar are editor data: the build ignores those keys.
/// </summary>
internal static class SoundCodec
{
    /// <summary>Fractional values are stored multiplied by this.</summary>
    public const float Scale = 10000f;

    public static int[]? Load(Workspace workspace, string path, out string text, out string error)
    {
        text = string.Empty;
        error = string.Empty;
        string? json = workspace.ReadText(path);
        if (json is null)
        {
            error = "cannot read the file";
            return null;
        }

        try
        {
            switch (Path.GetExtension(path).ToLowerInvariant())
            {
                case ".instrument":
                {
                    InstrumentDefinition i = InstrumentFormat.ParseJson(json, path);
                    text = i.Resource ?? string.Empty;
                    var data = new List<int> { (int)i.Source, i.Waveform, F(i.Volume), F(i.Pan) };
                    foreach (EnvelopeSetting e in new[] { i.Adsr1, i.Adsr2 })
                    {
                        data.AddRange([F(e.Attack), F(e.Decay), F(e.Sustain), F(e.Release)]);
                        data.AddRange(e.Amounts.ToArray().Select(F));
                    }

                    foreach (LfoSetting l in new[] { i.Lfo1, i.Lfo2 })
                    {
                        data.AddRange([l.Waveform, F(l.Hz)]);
                        data.AddRange(l.Amounts.ToArray().Select(F));
                    }

                    AddFilter(data, i.Filter);
                    AddEffect(data, i.Fx1);
                    AddEffect(data, i.Fx2);
                    data.AddRange([i.Loop ? 1 : 0, i.LoopStart, i.LoopEnd, F(i.PlaybackRate), i.BaseNote]);
                    return data.ToArray();
                }

                case ".sequence":
                {
                    SequenceDefinition s = SequenceFormat.ParseJson(json, path);
                    // Text: the instrument, the instrument of each event (instrument changes), then the sequencer's tracks.
                    var lines = new List<string> { s.Instrument };
                    lines.AddRange(s.Events.Select(e => e.Instrument ?? string.Empty));
                    if (SpriteObject(json)?["tracks"] is JsonArray tracks)
                    {
                        foreach (JsonNode? t in tracks)
                        {
                            if (t is JsonObject track)
                            {
                                lines.Add(string.Join((char)9, "T", track["instrument"]?.GetValue<string>() ?? "", (track["note"]?.GetValue<int>() ?? 60).ToString(System.Globalization.CultureInfo.InvariantCulture), F(track["volume"]?.GetValue<float>() ?? 1f).ToString(System.Globalization.CultureInfo.InvariantCulture)));
                            }
                        }
                    }

                    text = string.Join((char)10, lines);
                    var data = new List<int> { s.TicksPerBeat, F(s.Bpm), s.Loop ? 1 : 0, Extra(json, "color", 14, 1, 31), Extra(json, "beats", 4, 1, 16), s.Events.Length };
                    foreach (SequenceEvent e in s.Events)
                    {
                        data.AddRange([e.Kind, e.Note, e.Length, e.Gate, F(e.Volume)]);
                    }

                    return data.ToArray();
                }

                case ".song":
                {
                    SongDefinition s = SongFormat.ParseJson(json, path);
                    text = string.Join("\n", s.Events.Select(e => e.Name ?? string.Empty));
                    var data = new List<int> { s.TicksPerBeat, F(s.Bpm), s.Length, s.Loop ? 1 : 0, Extra(json, "beats", 4, 1, 16), F(s.Mixer.Master) };
                    foreach (MixerChannel c in s.Mixer.Channels)
                    {
                        data.AddRange([F(c.Volume), c.Muted ? 1 : 0, c.Filter ? 1 : 0, F(c.Fx1), F(c.Fx2)]);
                    }

                    AddFilter(data, s.Mixer.Filter);
                    AddEffect(data, s.Mixer.Fx1);
                    AddEffect(data, s.Mixer.Fx2);
                    data.Add(s.Events.Length);
                    foreach (SongEvent e in s.Events)
                    {
                        data.AddRange([e.At, e.Channel]);
                    }

                    return data.ToArray();
                }

                case ".wavetable":
                    return WavetableFormat.ParseJson(json, path).Select(v => (int)v).ToArray();
                default:
                    error = "not an instrument, sequence, song or wavetable";
                    return null;
            }
        }
        catch (ProjectException e)
        {
            error = e.Message;
            return null;
        }
    }

    public static string Save(Workspace workspace, string path, int[] d, string text)
    {
        try
        {
            return workspace.WriteText(path, Format(path, d, text));
        }
        catch (Exception e) when (e is ProjectException or IndexOutOfRangeException or ArgumentException or OverflowException)
        {
            return e is IndexOutOfRangeException ? "malformed sound data" : e.Message;
        }
    }

    // The file's text, after checking that it parses back (the format's validation).
    private static string Format(string path, int[] d, string text)
    {
        switch (Path.GetExtension(path).ToLowerInvariant())
        {
            case ".instrument":
            {
                var source = (InstrumentSourceKind)d[0];
                var instrument = new InstrumentDefinition(source, d[1], source == InstrumentSourceKind.BuiltIn ? null : text, U(d[2]), U(d[3]),
                    Envelope(d, 4), Envelope(d, 17), Lfo(d, 30), Lfo(d, 41), Filter(d, 52), Effect(d, 55), Effect(d, 59),
                    d[63] != 0, d[64], d[65], U(d[66]), d[67]);
                string json = InstrumentFormat.FormatJson(instrument);
                InstrumentFormat.ParseJson(json, path);
                return json;
            }

            case ".sequence":
            {
                string[] lines = text.Split((char)10);
                var events = new SequenceEvent[d[5]];
                for (int i = 0, p = 6; i < events.Length; i++, p += 5)
                {
                    string? name = d[p] == 3 && i + 1 < lines.Length ? lines[i + 1] : null;
                    events[i] = new SequenceEvent(d[p], d[p + 1], d[p + 2], d[p + 3], U(d[p + 4]), name);
                }

                string json = SequenceFormat.FormatJson(new SequenceDefinition(lines[0], d[0], U(d[1]), d[2] != 0, events));
                SequenceFormat.ParseJson(json, path);
                JsonObject root = SpriteObject(WithExtras(json, ("color", d[3]), ("beats", d[4])))!;
                var tracks = new JsonArray();
                foreach (string line in lines.Skip(1 + events.Length))
                {
                    string[] t = line.Split((char)9);
                    if (t.Length == 4 && t[0] == "T")
                    {
                        tracks.Add(new JsonObject { ["instrument"] = t[1], ["note"] = int.Parse(t[2]), ["volume"] = U(int.Parse(t[3])) });
                    }
                }

                if (tracks.Count > 0)
                {
                    root["tracks"] = tracks;
                }

                return root.ToJsonString(new System.Text.Json.JsonSerializerOptions { WriteIndented = true }) + (char)10;
            }

            case ".song":
            {
                string[] names = text.Split('\n');
                var channels = new MixerChannel[8];
                for (int c = 0, p = 6; c < 8; c++, p += 5)
                {
                    channels[c] = new MixerChannel(U(d[p]), d[p + 1] != 0, d[p + 2] != 0, U(d[p + 3]), U(d[p + 4]));
                }

                var mixer = new MixerSetting(U(d[5]), channels, Filter(d, 46), Effect(d, 49), Effect(d, 53));
                var events = new SongEvent[d[57]];
                for (int i = 0, p = 58; i < events.Length; i++, p += 2)
                {
                    string? name = i < names.Length && names[i].Length > 0 ? names[i] : null;
                    events[i] = new SongEvent(d[p], d[p + 1], name);
                }

                string json = SongFormat.FormatJson(new SongDefinition(d[0], U(d[1]), d[2], d[3] != 0, events, mixer));
                SongFormat.ParseJson(json, path);
                return WithExtras(json, ("beats", d[4]));
            }

            case ".wavetable":
                string table = WavetableFormat.FormatJson(d.Select(v => checked((sbyte)v)).ToArray());
                WavetableFormat.ParseJson(table, path);
                return table;
            default:
                throw new ProjectException("not an instrument, sequence, song or wavetable");
        }
    }

    /// <summary>A sample as one byte per frame (signed value + 128), or null.</summary>
    public static byte[]? LoadSample(Workspace workspace, string path, out string error)
    {
        error = string.Empty;
        if (workspace.ReadBytes(path) is not { } wav)
        {
            error = "cannot read the file";
            return null;
        }

        try
        {
            return Array.ConvertAll(SampleFormat.FromWav(wav, path), s => (byte)(s + 128));
        }
        catch (ProjectException e)
        {
            error = e.Message;
            return null;
        }
    }

    public static string SaveSample(Workspace workspace, string path, byte[] pcm) => workspace.WriteBytes(path, SampleFormat.ToWav(Signed(pcm)));

    public static sbyte[] Signed(byte[] pcm) => Array.ConvertAll(pcm, b => (sbyte)(b - 128));

    /// <summary>Copies a host file into the project folder of its kind. Returns the new file's path, or "" and an error.</summary>
    public static string Import(Workspace workspace, string project, string hostPath, out string error)
    {
        error = string.Empty;
        try
        {
            string extension = Path.GetExtension(hostPath).ToLowerInvariant();
            string? folder = extension switch
            {
                ".wav" => "samples",
                ".wavetable" => "wavetables",
                ".instrument" => "instruments",
                ".sequence" => "sequences",
                ".song" => "songs",
                _ => null,
            };
            if (folder is null)
            {
                error = "import a .wav, .wavetable, .instrument, .sequence or .song file";
                return string.Empty;
            }

            string stem = new(Path.GetFileNameWithoutExtension(hostPath).ToLowerInvariant().Select(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-' ? c : '_').ToArray());
            string path = $"{project}/{folder}/{stem}{extension}";
            for (int i = 1; workspace.Exists(path); i++)
            {
                path = $"{project}/{folder}/{stem}{i}{extension}";
            }

            workspace.CreateDirectory($"{project}/{folder}");
            byte[] data = File.ReadAllBytes(hostPath);
            if (extension == ".wav")
            {
                // Kept as platform PCM: what the editor shows is what plays.
                error = workspace.WriteBytes(path, SampleFormat.ToWav(SampleFormat.FromWav(data, Path.GetFileName(hostPath))));
            }
            else
            {
                error = workspace.WriteBytes(path, data);
                if (error.Length == 0 && Load(workspace, path, out _, out error) is null)
                {
                    workspace.Delete(path, false);
                }
            }

            return error.Length == 0 ? path : string.Empty;
        }
        catch (Exception e) when (e is ProjectException or IOException or UnauthorizedAccessException)
        {
            error = e.Message;
            return string.Empty;
        }
    }

    private static void AddFilter(List<int> data, FilterSetting f) => data.AddRange([f.Mode, F(f.Cutoff), F(f.Resonance)]);

    private static void AddEffect(List<int> data, EffectSetting e) => data.AddRange([e.Type, F(e.Value1), F(e.Value2), F(e.Mix)]);

    private static EnvelopeSetting Envelope(int[] d, int p) => new(U(d[p]), U(d[p + 1]), U(d[p + 2]), U(d[p + 3]), Amounts(d, p + 4));

    private static LfoSetting Lfo(int[] d, int p) => new(d[p], U(d[p + 1]), Amounts(d, p + 2));

    private static ModAmounts Amounts(int[] d, int p) => ModAmounts.From(Enumerable.Range(p, ModAmounts.Keys.Length).Select(i => U(d[i])).ToArray());

    private static FilterSetting Filter(int[] d, int p) => new(d[p], U(d[p + 1]), U(d[p + 2]));

    private static EffectSetting Effect(int[] d, int p) => new(d[p], U(d[p + 1]), U(d[p + 2]), U(d[p + 3]));

    private static int F(float value) => checked((int)MathF.Round(value * Scale));

    private static float U(int value) => value / Scale;

    private static int Extra(string json, string key, int fallback, int min, int max) =>
        SpriteObject(json)?[key] is JsonValue v && v.TryGetValue(out int value) ? Math.Clamp(value, min, max) : fallback;

    private static JsonObject? SpriteObject(string json) => JsonNode.Parse(json,
        documentOptions: new System.Text.Json.JsonDocumentOptions { CommentHandling = System.Text.Json.JsonCommentHandling.Skip, AllowTrailingCommas = true }) as JsonObject;

    private static string WithExtras(string json, params (string Key, int Value)[] extras)
    {
        JsonObject root = SpriteObject(json)!;
        foreach ((string key, int value) in extras)
        {
            root[key] = value;
        }

        return root.ToJsonString(new System.Text.Json.JsonSerializerOptions { WriteIndented = true }) + "\n";
    }
}
