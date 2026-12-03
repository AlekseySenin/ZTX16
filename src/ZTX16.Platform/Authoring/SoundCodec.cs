using System.Text.Json.Nodes;
using ZTX16.Cartridge;

namespace ZTX16.Platform.Authoring;

/// <summary>
/// Audio resources for the sound editor, exchanged as flat integer arrays (the VM has no JSON) plus one text.
/// Fractional values are multiplied by <see cref="Scale"/>. Layouts by file extension:
/// <list type="bullet">
/// <item><c>.instrument</c>: source, waveform, volume, pan, attack, decay, sustain, release, ADSR target, ADSR amount,
/// LFO 1 pitch, LFO 1 volume, LFO 2 pitch, LFO 2 volume, loop, loop start, loop end, rate, base note. Text: the sample
/// or wavetable name.</item>
/// <item><c>.sequence</c>: ticks per beat, bpm, loop, color, beats per bar, event count, then per event kind, note,
/// length, gate, volume. Text: the instrument name.</item>
/// <item><c>.song</c>: ticks per beat, bpm, length, loop, beats per bar, event count, then per event at, kind, P0, P1,
/// F0, F1, F2, assign. Text: one line per event, its sequence name or empty.</item>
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
                    InstrumentDefinition i = InstrumentFormat.ParseJson(json, path);
                    text = i.Resource ?? string.Empty;
                    return [(int)i.Source, i.Waveform, F(i.Volume), F(i.Pan), F(i.Attack), F(i.Decay), F(i.Sustain), F(i.Release), i.AdsrTarget, F(i.AdsrAmount),
                        F(i.Lfo1Pitch), F(i.Lfo1Volume), F(i.Lfo2Pitch), F(i.Lfo2Volume), i.Loop ? 1 : 0, i.LoopStart, i.LoopEnd, F(i.PlaybackRate), i.BaseNote];
                case ".sequence":
                {
                    SequenceDefinition s = SequenceFormat.ParseJson(json, path);
                    text = s.Instrument;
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
                    var data = new List<int> { s.TicksPerBeat, F(s.Bpm), s.Length, s.Loop ? 1 : 0, Extra(json, "beats", 4, 1, 16), s.Events.Length };
                    foreach (SongEvent e in s.Events)
                    {
                        data.AddRange([e.At, e.Kind, e.P0, e.P1, F(e.F0), F(e.F1), F(e.F2), e.Assign]);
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
                string json = InstrumentFormat.FormatJson(new InstrumentDefinition(source, d[1], source == InstrumentSourceKind.Synth ? null : text,
                    U(d[2]), U(d[3]), U(d[4]), U(d[5]), U(d[6]), U(d[7]), d[8], U(d[9]), U(d[10]), U(d[11]), U(d[12]), U(d[13]), d[14] != 0, d[15], d[16], U(d[17]), d[18]));
                InstrumentFormat.ParseJson(json, path);
                return json;
            }

            case ".sequence":
            {
                var events = new SequenceEvent[d[5]];
                for (int i = 0, p = 6; i < events.Length; i++, p += 5)
                {
                    events[i] = new SequenceEvent(d[p], d[p + 1], d[p + 2], d[p + 3], U(d[p + 4]));
                }

                string json = SequenceFormat.FormatJson(new SequenceDefinition(text, d[0], U(d[1]), d[2] != 0, events));
                SequenceFormat.ParseJson(json, path);
                return WithExtras(json, ("color", d[3]), ("beats", d[4]));
            }

            case ".song":
            {
                string[] names = text.Split('\n');
                var events = new SongEvent[d[5]];
                for (int i = 0, p = 6; i < events.Length; i++, p += 8)
                {
                    string? name = i < names.Length && names[i].Length > 0 ? names[i] : null;
                    events[i] = new SongEvent(d[p], d[p + 1], d[p + 2], d[p + 3], name, U(d[p + 4]), U(d[p + 5]), U(d[p + 6]), d[p + 7]);
                }

                string json = SongFormat.FormatJson(new SongDefinition(d[0], U(d[1]), d[2], d[3] != 0, events));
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
