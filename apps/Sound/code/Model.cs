using ZTX16;
using ZTX16.Authoring;
using ZTX16.Collections;

namespace ZTX16Sound;

/// <summary>Number and path helpers.</summary>
public static class Util
{
    private static readonly string[] NoteNames = { "C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B" };

    public static int Min(int a, int b) => a < b ? a : b;

    public static int Max(int a, int b) => a > b ? a : b;

    public static int Clamp(int v, int lo, int hi) => v < lo ? lo : v > hi ? hi : v;

    public static float ClampF(float v, float lo, float hi) => v < lo ? lo : v > hi ? hi : v;

    public static int Round(float v) => v >= 0f ? (int)(v + 0.5f) : -(int)(0.5f - v);

    public static int FloorDiv(int a, int b) => a >= 0 ? a / b : -(((-a) + b - 1) / b);

    public static int Fix(float v) => Round(v * Sounds.Scale);

    public static float Unfix(int v) => v / Sounds.Scale;

    public static bool Near(float a, float b)
    {
        float d = a - b;
        return d < 0.0002f && d > -0.0002f;
    }

    /// <summary>A number with the given count of decimals.</summary>
    public static string Number(float v, int decimals)
    {
        int scale = 1;
        for (int i = 0; i < decimals; i++)
        {
            scale *= 10;
        }

        int n = Round(v * scale);
        string sign = n < 0 ? "-" : "";
        n = n < 0 ? -n : n;
        int whole = n / scale, part = n % scale;
        string fraction = part.ToString();
        return decimals == 0 ? sign + whole.ToString() : sign + whole.ToString() + "." + Strings.Repeat('0', decimals - fraction.Length) + fraction;
    }

    public static string Two(int v) => v < 10 ? "0" + v.ToString() : v.ToString();

    public static string FileName(string path) => Strings.Sub(path, Strings.LastIndexOf(path, '/') + 1);

    public static string Stem(string path)
    {
        string name = FileName(path);
        int dot = Strings.LastIndexOf(name, '.');
        return dot < 0 ? name : Strings.Sub(name, 0, dot);
    }

    public static string Parent(string path)
    {
        int slash = Strings.LastIndexOf(path, '/');
        return slash <= 0 ? "/" : Strings.Sub(path, 0, slash);
    }

    public static string NoteName(int note)
    {
        int octave = (note / 12) - 1;
        return NoteNames[note % 12] + octave.ToString();
    }

    public static bool IsBlack(int note)
    {
        int n = note % 12;
        return n == 1 || n == 3 || n == 6 || n == 8 || n == 10;
    }
}

/// <summary>Anything listed by name: a sound, loop, preset, sample or wavetable.</summary>
public class Item
{
    public string Name = "";
    public bool Dirty;

    /// <summary>Grows with every change, so that players notice edits.</summary>
    public int Version;

    public void Touch()
    {
        Dirty = true;
        Version++;
    }
}

/// <summary>An instrument resource ("sound").</summary>
public sealed class Patch : Item
{
    public int Source;                  // 0 synth, 1 sample, 2 wavetable
    public int Waveform = 4;
    public string Resource = "";
    public float Volume = 0.5f, Pan, Attack = 0.005f, Decay, Sustain = 1f, Release = 0.05f;
    public int AdsrTarget = 1;          // 0 pitch, 1 volume
    public float AdsrAmount = 1f;
    public float Lfo1Pitch, Lfo1Volume, Lfo2Pitch, Lfo2Volume;
    public bool Loop;
    public int LoopStart, LoopEnd = -1;
    public float Rate = 1f;
    public int BaseNote = 60;

    public bool Synth => Source == 0;
}

/// <summary>A note of a loop, in ticks.</summary>
public sealed class Note
{
    public int Start, Length, Pitch;
    public float Volume = 1f;

    public int End => Start + Length;
}

/// <summary>A sequence resource ("loop"): one line of notes played by one sound.</summary>
public sealed class Pattern : Item
{
    public string Patch = "";
    public int TicksPerBeat = 4;
    public int Beats = 4;               // per bar
    public float Bpm = 120f;
    public bool Loop = true;
    public int Color = 14;
    public int Length = 16;
    public readonly List<Note> Notes = new();

    public int BarTicks => TicksPerBeat * Beats;

    public int Bars => Util.Max(1, (Length + BarTicks - 1) / BarTicks);

    /// <summary>Adds a note. A loop sounds one note at a time: notes it covers are cut short or removed.</summary>
    public Note? Place(int start, int length, int pitch, float volume)
    {
        start = Util.Max(0, start);
        length = Util.Min(length, Length - start);
        if (length < 1)
        {
            return null;
        }

        for (int i = Notes.Count - 1; i >= 0; i--)
        {
            Note n = Notes[i];
            if (n.Start >= start && n.Start < start + length)
            {
                Notes.RemoveAt(i);
            }
            else if (n.Start < start && n.End > start)
            {
                n.Length = start - n.Start;
            }
        }

        var note = new Note();
        note.Start = start;
        note.Length = length;
        note.Pitch = Util.Clamp(pitch, 0, 127);
        note.Volume = volume;
        int at = 0;
        while (at < Notes.Count && Notes[at].Start < start)
        {
            at++;
        }

        Notes.Insert(at, note);
        Touch();
        return note;
    }

    public void SetLength(int ticks)
    {
        Length = Util.Max(1, ticks);
        for (int i = Notes.Count - 1; i >= 0; i--)
        {
            if (Notes[i].Start >= Length)
            {
                Notes.RemoveAt(i);
            }
            else if (Notes[i].End > Length)
            {
                Notes[i].Length = Length - Notes[i].Start;
            }
        }

        Touch();
    }
}

/// <summary>An effect, filter or LFO setting that songs place on their shared units.</summary>
public sealed class Preset : Item
{
    public const int Effect = 0, Filter = 1, Lfo = 2;

    /// <summary>LFO targets: both filters' cutoff and resonance, then both effects' three values.</summary>
    public const int Routes = 10;

    public int Kind;

    /// <summary>Effect: type, value 1, value 2, mix. Filter: mode, cutoff, resonance. LFO: waveform, hz, then the routes.</summary>
    public readonly float[] V = new float[12];

    public int Count => Kind == Effect ? 4 : Kind == Filter ? 3 : 12;

    public bool Same(Preset other)
    {
        if (Kind != other.Kind)
        {
            return false;
        }

        for (int i = 0; i < Count; i++)
        {
            if (!Util.Near(V[i], other.V[i]))
            {
                return false;
            }
        }

        return true;
    }
}

/// <summary>A sample's PCM or a wavetable's cycle: one byte per value, 128 = zero.</summary>
public sealed class Wave : Item
{
    public bool Table;
    public byte[] Data = new byte[0];
    public bool Loaded;
}

/// <summary>A stretch of a song lane: a loop, a preset, or a unit's target.</summary>
public sealed class Clip
{
    public int Start, Length;
    public string Name = "";
    public int Target;                  // target lanes: channel 0..7, 8 = global

    public int End => Start + Length;
}

/// <summary>A scheduled song event (see the platform's song format).</summary>
public sealed class SongEv
{
    public int At, Kind, P0, P1, Assign = -2;
    public string Name = "";
    public float F0, F1, F2;
}

/// <summary>A song as lanes of clips.</summary>
public sealed class SongDoc : Item
{
    // Lanes: 0..7 channels, 8-9 effects, 10-11 filters, 12-13 LFOs, 14-17 targets of lanes 8..11.
    public const int LaneCount = 18, FirstUnit = 8, FirstLfo = 12, FirstTarget = 14;

    public int TicksPerBeat = 4;
    public int Beats = 4;
    public float Bpm = 120f;
    public bool Loop = true;
    public int Length = 256;
    public readonly List<Clip>[] Lanes = new List<Clip>[LaneCount];

    /// <summary>Events the lanes do not show (LFO to channel routes of hand-written songs), kept as they are.</summary>
    public readonly List<SongEv> Other = new();

    public SongDoc()
    {
        for (int i = 0; i < LaneCount; i++)
        {
            Lanes[i] = new List<Clip>();
        }
    }

    public int BarTicks => TicksPerBeat * Beats;

    public static Clip? ClipAt(List<Clip> lane, int tick)
    {
        for (int i = 0; i < lane.Count; i++)
        {
            if (tick >= lane[i].Start && tick < lane[i].End)
            {
                return lane[i];
            }
        }

        return null;
    }

    /// <summary>Puts a clip on a lane; clips it covers are cut short or removed.</summary>
    public Clip Put(int laneIndex, int start, int length, string name, int target)
    {
        List<Clip> lane = Lanes[laneIndex];
        for (int i = lane.Count - 1; i >= 0; i--)
        {
            Clip c = lane[i];
            if (c.Start >= start && c.Start < start + length)
            {
                lane.RemoveAt(i);
            }
            else if (c.Start < start && c.End > start)
            {
                c.Length = start - c.Start;
            }
        }

        var clip = new Clip();
        clip.Start = start;
        clip.Length = Util.Max(1, length);
        clip.Name = name;
        clip.Target = target;
        int at = 0;
        while (at < lane.Count && lane[at].Start < start)
        {
            at++;
        }

        lane.Insert(at, clip);
        if (clip.End > Length)
        {
            Length = clip.End;
        }

        Touch();
        return clip;
    }
}

/// <summary>Everything the editor works on: the audio resources of one project.</summary>
public sealed class Library
{
    public string Project = "";
    public readonly List<Patch> Patches = new();
    public readonly List<Pattern> Patterns = new();
    public readonly List<Preset> Presets = new();
    public readonly List<Wave> Waves = new();
    public readonly List<string> Songs = new();
    public SongDoc Song = new();
    public bool PresetsDirty;

    public string Path(string folder, string name, string extension) => Project + "/" + folder + "/" + name + extension;

    public Patch? FindPatch(string name)
    {
        for (int i = 0; i < Patches.Count; i++)
        {
            if (Patches[i].Name == name)
            {
                return Patches[i];
            }
        }

        return null;
    }

    public Pattern? FindPattern(string name)
    {
        for (int i = 0; i < Patterns.Count; i++)
        {
            if (Patterns[i].Name == name)
            {
                return Patterns[i];
            }
        }

        return null;
    }

    public Preset? FindPreset(int kind, string name)
    {
        for (int i = 0; i < Presets.Count; i++)
        {
            if (Presets[i].Kind == kind && Presets[i].Name == name)
            {
                return Presets[i];
            }
        }

        return null;
    }

    /// <summary>A sample or wavetable with its data read in, or null.</summary>
    public Wave? FindWave(bool table, string name)
    {
        for (int i = 0; i < Waves.Count; i++)
        {
            Wave w = Waves[i];
            if (w.Table == table && w.Name == name)
            {
                if (!w.Loaded)
                {
                    LoadWave(w);
                }

                return w;
            }
        }

        return null;
    }

    private void LoadWave(Wave w)
    {
        w.Loaded = true;
        if (!w.Table)
        {
            w.Data = Sounds.LoadSample(Path("samples", w.Name, ".wav")) ?? new byte[0];
            return;
        }

        w.Data = new byte[64];
        int[]? d = Sounds.Load(Path("wavetables", w.Name, ".wavetable"));
        for (int i = 0; i < 64; i++)
        {
            w.Data[i] = (byte)(d == null ? 128 : d[i] + 128);
        }
    }

    public bool Dirty
    {
        get
        {
            bool dirty = Song.Dirty || PresetsDirty;
            for (int i = 0; i < Patches.Count; i++)
            {
                dirty |= Patches[i].Dirty;
            }

            for (int i = 0; i < Patterns.Count; i++)
            {
                dirty |= Patterns[i].Dirty;
            }

            for (int i = 0; i < Waves.Count; i++)
            {
                dirty |= Waves[i].Dirty;
            }

            return dirty;
        }
    }

    // ---- loading ------------------------------------------------------------------------------------------

    /// <summary>Opens a project's audio resources. Returns the first error, or "".</summary>
    public string Open(string project)
    {
        Project = project;
        Patches.Clear();
        Patterns.Clear();
        Presets.Clear();
        Waves.Clear();
        Songs.Clear();
        PresetsDirty = false;
        string error = "";
        List<string> files = Files("instruments", ".instrument");
        for (int i = 0; i < files.Count; i++)
        {
            string e = LoadPatch(files[i]);
            error = error.Length > 0 ? error : e;
        }

        files = Files("sequences", ".sequence");
        for (int i = 0; i < files.Count; i++)
        {
            string e = LoadPattern(files[i]);
            error = error.Length > 0 ? error : e;
        }

        AddWaves(Files("samples", ".wav"), false);
        AddWaves(Files("wavetables", ".wavetable"), true);
        LoadPresets();
        files = Files("songs", ".song");
        for (int i = 0; i < files.Count; i++)
        {
            Songs.Add(files[i]);
        }

        Song = new SongDoc();
        Song.Name = "song00";
        if (Songs.Count > 0)
        {
            string e = LoadSong(Songs[0]);
            error = error.Length > 0 ? error : e;
        }

        return error;
    }

    // Names (without extension) of the files in a project folder. Resources in subfolders are not listed.
    private List<string> Files(string folder, string extension)
    {
        var result = new List<string>();
        string? list = Workspace.List(Project + "/" + folder);
        if (list == null)
        {
            return result;
        }

        List<string> lines = Strings.Split(list, '\n');
        for (int i = 0; i < lines.Count; i++)
        {
            if (Strings.EndsWith(Strings.ToLower(lines[i]), extension))
            {
                result.Add(Util.Stem(lines[i]));
            }
        }

        return result;
    }

    private void AddWaves(List<string> names, bool table)
    {
        for (int i = 0; i < names.Count; i++)
        {
            var w = new Wave();
            w.Name = names[i];
            w.Table = table;
            Waves.Add(w);
        }
    }

    public string LoadPatch(string name)
    {
        int[]? d = Sounds.Load(Path("instruments", name, ".instrument"));
        if (d == null)
        {
            return Sounds.Error();
        }

        var p = new Patch();
        p.Name = name;
        p.Resource = Sounds.Text();
        p.Source = d[0];
        p.Waveform = d[1];
        p.Volume = Util.Unfix(d[2]);
        p.Pan = Util.Unfix(d[3]);
        p.Attack = Util.Unfix(d[4]);
        p.Decay = Util.Unfix(d[5]);
        p.Sustain = Util.Unfix(d[6]);
        p.Release = Util.Unfix(d[7]);
        p.AdsrTarget = d[8];
        p.AdsrAmount = Util.Unfix(d[9]);
        p.Lfo1Pitch = Util.Unfix(d[10]);
        p.Lfo1Volume = Util.Unfix(d[11]);
        p.Lfo2Pitch = Util.Unfix(d[12]);
        p.Lfo2Volume = Util.Unfix(d[13]);
        p.Loop = d[14] != 0;
        p.LoopStart = d[15];
        p.LoopEnd = d[16];
        p.Rate = Util.Unfix(d[17]);
        p.BaseNote = d[18];
        Patches.Add(p);
        return "";
    }

    public string LoadPattern(string name)
    {
        int[]? d = Sounds.Load(Path("sequences", name, ".sequence"));
        if (d == null)
        {
            return Sounds.Error();
        }

        var p = new Pattern();
        p.Name = name;
        p.Patch = Sounds.Text();
        p.TicksPerBeat = d[0];
        p.Bpm = Util.Unfix(d[1]);
        p.Loop = d[2] != 0;
        p.Color = d[3];
        p.Beats = d[4];
        int time = 0;
        float volume = 1f;
        for (int i = 0; i < d[5]; i++)
        {
            int at = 6 + (i * 5);
            if (d[at] == 2)
            {
                volume = Util.Unfix(d[at + 4]);
                continue;
            }

            if (d[at] == 0)
            {
                var n = new Note();
                n.Start = time;
                n.Pitch = d[at + 1];
                n.Length = d[at + 3];
                n.Volume = volume;
                p.Notes.Add(n);
            }

            time += d[at + 2];
        }

        p.Length = Util.Max(1, time);
        Patterns.Add(p);
        return "";
    }

    // Presets live in one text file of the project: kind, name and values per line, separated by tabs.
    private string PresetFile() => Project + "/sound.presets";

    private void LoadPresets()
    {
        string? text = Workspace.ReadText(PresetFile());
        if (text == null)
        {
            return;
        }

        List<string> lines = Strings.Split(Strings.Replace(text, "\r", ""), '\n');
        for (int i = 0; i < lines.Count; i++)
        {
            List<string> parts = Strings.Split(lines[i], '\t');
            int kind;
            if (parts.Count < 5 || !Strings.TryParseInt(parts[0], out kind) || kind < 0 || kind > 2)
            {
                continue;
            }

            var p = new Preset();
            p.Kind = kind;
            p.Name = parts[1];
            for (int v = 0; v < p.Count && v + 2 < parts.Count; v++)
            {
                int value;
                if (Strings.TryParseInt(parts[v + 2], out value))
                {
                    p.V[v] = Util.Unfix(value);
                }
            }

            p.V[0] = Util.Clamp(Util.Round(p.V[0]), 0, kind == Preset.Lfo ? 3 : 2);
            Presets.Add(p);
        }
    }

    /// <summary>An unused name: kinds 0..2 presets, 3 sound, 4 loop, 5 song, 6 sample or wavetable.</summary>
    public string FreeName(int kind, string stem)
    {
        int i = 0;
        while (Taken(kind, stem + Util.Two(i)))
        {
            i++;
        }

        return stem + Util.Two(i);
    }

    public bool Taken(int kind, string name)
    {
        if (kind < 3) return FindPreset(kind, name) != null;
        if (kind == 3) return FindPatch(name) != null;
        if (kind == 4) return FindPattern(name) != null;
        if (kind == 5) return HasSong(name);
        for (int i = 0; i < Waves.Count; i++)
        {
            if (Waves[i].Name == name)
            {
                return true;
            }
        }

        return false;
    }

    private bool HasSong(string name)
    {
        for (int i = 0; i < Songs.Count; i++)
        {
            if (Songs[i] == name)
            {
                return true;
            }
        }

        return Song.Name == name;
    }

    // The preset with these values; one is made for settings that have no preset yet.
    private string PresetName(Preset values)
    {
        for (int i = 0; i < Presets.Count; i++)
        {
            if (Presets[i].Same(values))
            {
                return Presets[i].Name;
            }
        }

        var p = new Preset();
        p.Kind = values.Kind;
        p.Name = FreeName(p.Kind, p.Kind == Preset.Effect ? "fx" : p.Kind == Preset.Filter ? "filter" : "lfo");
        for (int i = 0; i < p.Count; i++)
        {
            p.V[i] = values.V[i];
        }

        Presets.Add(p);
        return p.Name;
    }

    public string LoadSong(string name)
    {
        int[]? d = Sounds.Load(Path("songs", name, ".song"));
        if (d == null)
        {
            return Sounds.Error();
        }

        List<string> names = Strings.Split(Sounds.Text(), '\n');
        var s = new SongDoc();
        s.Name = name;
        s.TicksPerBeat = d[0];
        s.Bpm = Util.Unfix(d[1]);
        s.Length = d[2];
        s.Loop = d[3] != 0;
        s.Beats = d[4];
        Clip?[] open = new Clip?[SongDoc.LaneCount];
        float[] lfo0 = new float[12], lfo1 = new float[12];
        lfo0[1] = 1f;
        lfo1[1] = 1f;
        int[] target = new int[4];
        for (int i = 0; i < 4; i++)
        {
            target[i] = -1;
        }

        int count = d[5];
        for (int i = 0; i < count; i++)
        {
            int p = 6 + (i * 8);
            int at = d[p], kind = d[p + 1], p0 = d[p + 2], p1 = d[p + 3], assign = d[p + 7];
            float f0 = Util.Unfix(d[p + 4]), f1 = Util.Unfix(d[p + 5]), f2 = Util.Unfix(d[p + 6]);
            if (kind == 0)
            {
                Close(s, open, p0, at);
                if (names[i].Length > 0)
                {
                    Begin(s, open, p0, at, names[i], 0);
                }
            }
            else if (kind == 2)
            {
                var e = new SongEv();
                e.At = at;
                e.Kind = kind;
                e.P0 = p0;
                e.P1 = p1;
                e.F0 = f0;
                e.Assign = assign;
                s.Other.Add(e);
            }
            else if (kind == 4 || kind == 5)
            {
                int unit = kind == 4 ? p0 + 2 : p0;
                if (assign != -2)
                {
                    target[unit] = assign;
                }

                var v = new Preset();
                v.Kind = kind == 4 ? Preset.Filter : Preset.Effect;
                v.V[0] = p1;
                v.V[1] = f0;
                v.V[2] = f1;
                v.V[3] = kind == 5 ? f2 : 0f;
                UnitSetting(s, open, unit, at, v, target[unit]);
            }
            else
            {
                // All events of one LFO at one tick make one setting.
                float[] lfo = p0 == 0 ? lfo0 : lfo1;
                if (kind == 1)
                {
                    lfo[0] = p1;
                    lfo[1] = f0;
                }
                else
                {
                    lfo[2 + RouteIndex(p1, assign)] = f0;
                }

                if (LastOfLfo(d, i, count))
                {
                    LfoSetting(s, open, d, i, p0, at, lfo);
                }
            }
        }

        for (int i = 0; i < SongDoc.LaneCount; i++)
        {
            Close(s, open, i, s.Length);
        }

        Song = s;
        return "";
    }

    // A filter or effect event: a unit without a target is silent, so its preset clip ends there.
    private void UnitSetting(SongDoc s, Clip?[] open, int unit, int at, Preset values, int target)
    {
        int lane = SongDoc.FirstUnit + unit, targetLane = SongDoc.FirstTarget + unit;
        Clip? t = open[targetLane];
        if (t == null || t.Target != target)
        {
            Close(s, open, targetLane, at);
            if (target >= 0)
            {
                Begin(s, open, targetLane, at, "", target);
            }
        }

        if (target < 0)
        {
            Close(s, open, lane, at);
            return;
        }

        string preset = PresetName(values);
        Clip? c = open[lane];
        if (c == null || c.Name != preset)
        {
            Close(s, open, lane, at);
            Begin(s, open, lane, at, preset, 0);
        }
    }

    private static int RouteIndex(int unit, int parameter) => unit < 2 ? (unit * 2) + parameter : 4 + ((unit - 2) * 3) + parameter;

    private static bool LastOfLfo(int[] d, int index, int count)
    {
        int p = 6 + (index * 8);
        for (int i = index + 1; i < count; i++)
        {
            int q = 6 + (i * 8);
            if (d[q] != d[p])
            {
                return true;
            }

            if ((d[q + 1] == 1 || d[q + 1] == 3) && d[q + 2] == d[p + 2])
            {
                return false;
            }
        }

        return true;
    }

    private void LfoSetting(SongDoc s, Clip?[] open, int[] d, int index, int lfo, int at, float[] values)
    {
        // Routes set to zero with no new wave end the clip.
        bool wave = false, routed = false;
        for (int i = index; i >= 0 && d[6 + (i * 8)] == at; i--)
        {
            int p = 6 + (i * 8);
            wave |= d[p + 1] == 1 && d[p + 2] == lfo;
        }

        for (int i = 2; i < 12; i++)
        {
            routed |= !Util.Near(values[i], 0f);
        }

        int lane = SongDoc.FirstLfo + lfo;
        Close(s, open, lane, at);
        if (!wave && !routed)
        {
            return;
        }

        var v = new Preset();
        v.Kind = Preset.Lfo;
        for (int i = 0; i < 12; i++)
        {
            v.V[i] = values[i];
        }

        Begin(s, open, lane, at, PresetName(v), 0);
    }

    private static void Begin(SongDoc s, Clip?[] open, int lane, int at, string name, int target)
    {
        var c = new Clip();
        c.Start = at;
        c.Name = name;
        c.Target = target;
        open[lane] = c;
        s.Lanes[lane].Add(c);
    }

    private static void Close(SongDoc s, Clip?[] open, int lane, int at)
    {
        Clip? c = open[lane];
        if (c == null)
        {
            return;
        }

        c.Length = at - c.Start;
        if (c.Length <= 0)
        {
            s.Lanes[lane].RemoveAt(s.Lanes[lane].Count - 1);
        }

        open[lane] = null;
    }

    // ---- saving -------------------------------------------------------------------------------------------

    /// <summary>Saves everything that changed. Returns an error, or "".</summary>
    public string Save()
    {
        string error = "";
        for (int i = 0; i < Patches.Count && error.Length == 0; i++)
        {
            if (Patches[i].Dirty)
            {
                error = Failure(Patches[i], SavePatch(Patches[i], Patches[i].Name));
            }
        }

        for (int i = 0; i < Patterns.Count && error.Length == 0; i++)
        {
            if (Patterns[i].Dirty)
            {
                error = Failure(Patterns[i], SavePattern(Patterns[i], Patterns[i].Name));
            }
        }

        for (int i = 0; i < Waves.Count && error.Length == 0; i++)
        {
            if (Waves[i].Dirty)
            {
                error = Failure(Waves[i], SaveWave(Waves[i], Waves[i].Name));
            }
        }

        if (error.Length == 0 && (PresetsDirty || Song.Dirty))
        {
            error = SavePresets();
            PresetsDirty = error.Length > 0;
        }

        if (error.Length == 0 && Song.Dirty)
        {
            error = Failure(Song, SaveSong(Song.Name));
        }

        return error;
    }

    private static string Failure(Item item, string error)
    {
        item.Dirty = error.Length > 0;
        return error.Length > 0 ? item.Name + ": " + error : "";
    }

    private void Folder(string folder)
    {
        if (!Workspace.IsDirectory(Project + "/" + folder))
        {
            Workspace.CreateDirectory(Project + "/" + folder);
        }
    }

    public string SavePatch(Patch p, string name)
    {
        Folder("instruments");
        int[] d = new int[19];
        d[0] = p.Source;
        d[1] = p.Waveform;
        d[2] = Util.Fix(p.Volume);
        d[3] = Util.Fix(p.Pan);
        d[4] = Util.Fix(p.Attack);
        d[5] = Util.Fix(p.Decay);
        d[6] = Util.Fix(p.Sustain);
        d[7] = Util.Fix(p.Release);
        d[8] = p.AdsrTarget;
        d[9] = Util.Fix(p.AdsrAmount);
        d[10] = Util.Fix(p.Lfo1Pitch);
        d[11] = Util.Fix(p.Lfo1Volume);
        d[12] = Util.Fix(p.Lfo2Pitch);
        d[13] = Util.Fix(p.Lfo2Volume);
        d[14] = p.Loop ? 1 : 0;
        d[15] = p.LoopStart;
        d[16] = p.LoopEnd;
        d[17] = Util.Fix(p.Rate);
        d[18] = p.BaseNote;
        return Sounds.Save(Path("instruments", name, ".instrument"), d, p.Resource);
    }

    public string SavePattern(Pattern p, string name)
    {
        Folder("sequences");
        var e = new List<int>();
        int time = 0;

        // Volume changes stay on when a loop restarts, so once any note has its own volume the first one sets it too.
        float volume = 1f;
        for (int i = 0; i < p.Notes.Count; i++)
        {
            if (!Util.Near(p.Notes[i].Volume, 1f))
            {
                volume = -1f;
            }
        }

        for (int i = 0; i < p.Notes.Count; i++)
        {
            Note n = p.Notes[i];
            if (n.Start > time)
            {
                Event(e, 1, 0, n.Start - time, 0, 0f);
            }

            if (!Util.Near(volume, n.Volume))
            {
                Event(e, 2, 0, 0, 0, n.Volume);
                volume = n.Volume;
            }

            int next = i + 1 < p.Notes.Count ? p.Notes[i + 1].Start : p.Length;
            int length = Util.Max(1, next - n.Start);
            Event(e, 0, n.Pitch, length, Util.Clamp(n.Length, 1, length), 0f);
            time = n.Start + length;
        }

        if (time < p.Length)
        {
            Event(e, 1, 0, p.Length - time, 0, 0f);
        }

        int[] d = new int[6 + e.Count];
        d[0] = p.TicksPerBeat;
        d[1] = Util.Fix(p.Bpm);
        d[2] = p.Loop ? 1 : 0;
        d[3] = p.Color;
        d[4] = p.Beats;
        d[5] = e.Count / 5;
        for (int i = 0; i < e.Count; i++)
        {
            d[6 + i] = e[i];
        }

        return Sounds.Save(Path("sequences", name, ".sequence"), d, p.Patch);
    }

    private static void Event(List<int> e, int kind, int note, int length, int gate, float volume)
    {
        e.Add(kind);
        e.Add(note);
        e.Add(length);
        e.Add(gate);
        e.Add(Util.Fix(volume));
    }

    public string SaveWave(Wave w, string name)
    {
        if (!w.Table)
        {
            Folder("samples");
            return Sounds.SaveSample(Path("samples", name, ".wav"), w.Data);
        }

        Folder("wavetables");
        int[] d = new int[64];
        for (int i = 0; i < 64; i++)
        {
            d[i] = w.Data[i] - 128;
        }

        return Sounds.Save(Path("wavetables", name, ".wavetable"), d, "");
    }

    private string SavePresets()
    {
        var lines = new List<string>();
        for (int i = 0; i < Presets.Count; i++)
        {
            Preset p = Presets[i];
            int kind = p.Kind;
            string line = kind.ToString() + "\t" + p.Name;
            for (int v = 0; v < p.Count; v++)
            {
                int value = Util.Fix(p.V[v]);
                line = line + "\t" + value.ToString();
            }

            lines.Add(line);
        }

        return Workspace.WriteText(PresetFile(), Strings.Join(lines, "\n") + "\n");
    }

    public string SaveSong(string name)
    {
        Folder("songs");
        List<SongEv> events = Compile();
        int[] d = new int[6 + (events.Count * 8)];
        d[0] = Song.TicksPerBeat;
        d[1] = Util.Fix(Song.Bpm);
        d[2] = Song.Length;
        d[3] = Song.Loop ? 1 : 0;
        d[4] = Song.Beats;
        d[5] = events.Count;
        var names = new List<string>();
        for (int i = 0; i < events.Count; i++)
        {
            SongEv e = events[i];
            int p = 6 + (i * 8);
            d[p] = e.At;
            d[p + 1] = e.Kind;
            d[p + 2] = e.P0;
            d[p + 3] = e.P1;
            d[p + 4] = Util.Fix(e.F0);
            d[p + 5] = Util.Fix(e.F1);
            d[p + 6] = Util.Fix(e.F2);
            d[p + 7] = e.Assign;
            names.Add(e.Name);
        }

        string error = Sounds.Save(Path("songs", name, ".song"), d, Strings.Join(names, "\n"));
        if (error.Length == 0 && !SongListed(name))
        {
            Songs.Add(name);
        }

        return error;
    }

    private bool SongListed(string name)
    {
        for (int i = 0; i < Songs.Count; i++)
        {
            if (Songs[i] == name)
            {
                return true;
            }
        }

        return false;
    }

    // ---- lanes to events ----------------------------------------------------------------------------------

    /// <summary>The song's events in time order: what is saved and what plays.</summary>
    public List<SongEv> Compile()
    {
        var list = new List<SongEv>();
        for (int c = 0; c < 8; c++)
        {
            List<Clip> lane = Song.Lanes[c];
            if (lane.Count > 0 && lane[0].Start > 0)
            {
                Add(list, 0, 0, c, 0, "", 0f, 0f, 0f, -2);
            }

            for (int i = 0; i < lane.Count; i++)
            {
                Add(list, lane[i].Start, 0, c, 0, lane[i].Name, 0f, 0f, 0f, -2);
                if (i + 1 >= lane.Count || lane[i + 1].Start > lane[i].End)
                {
                    Add(list, lane[i].End, 0, c, 0, "", 0f, 0f, 0f, -2);
                }
            }
        }

        for (int u = 0; u < 4; u++)
        {
            CompileUnit(list, u);
        }

        for (int l = 0; l < 2; l++)
        {
            CompileLfo(list, l);
        }

        for (int i = 0; i < Song.Other.Count; i++)
        {
            Insert(list, Song.Other[i]);
        }

        return list;
    }

    private void CompileUnit(List<SongEv> list, int unit)
    {
        List<Clip> lane = Song.Lanes[SongDoc.FirstUnit + unit], targets = Song.Lanes[SongDoc.FirstTarget + unit];
        if (lane.Count == 0)
        {
            return;
        }

        int kind = unit < 2 ? Preset.Effect : Preset.Filter;
        Preset? last = FindPreset(kind, lane[0].Name);
        var times = new List<int>();
        AddTime(times, 0);
        for (int i = 0; i < lane.Count; i++)
        {
            AddTime(times, lane[i].Start);
            AddTime(times, lane[i].End);
        }

        for (int i = 0; i < targets.Count; i++)
        {
            AddTime(times, targets[i].Start);
            AddTime(times, targets[i].End);
        }

        for (int i = 0; i < times.Count; i++)
        {
            Clip? clip = SongDoc.ClipAt(lane, times[i]);
            Clip? target = SongDoc.ClipAt(targets, times[i]);
            Preset? preset = clip == null ? null : FindPreset(kind, clip.Name);
            if (preset != null)
            {
                last = preset;
            }

            if (last == null)
            {
                continue;
            }

            int assign = preset != null && target != null ? target.Target : -1;
            Add(list, times[i], kind == Preset.Filter ? 4 : 5, unit % 2, (int)last.V[0], "", last.V[1], last.V[2], kind == Preset.Effect ? last.V[3] : 0f, assign);
        }
    }

    private void CompileLfo(List<SongEv> list, int lfo)
    {
        List<Clip> lane = Song.Lanes[SongDoc.FirstLfo + lfo];
        bool[] used = new bool[Preset.Routes];
        for (int i = 0; i < lane.Count; i++)
        {
            Preset? p = FindPreset(Preset.Lfo, lane[i].Name);
            for (int r = 0; p != null && r < Preset.Routes; r++)
            {
                used[r] = used[r] || !Util.Near(p.V[2 + r], 0f);
            }
        }

        if (lane.Count > 0 && lane[0].Start > 0)
        {
            AddRoutes(list, 0, lfo, null, used);
        }

        for (int i = 0; i < lane.Count; i++)
        {
            Preset? p = FindPreset(Preset.Lfo, lane[i].Name);
            if (p == null)
            {
                continue;
            }

            Add(list, lane[i].Start, 1, lfo, (int)p.V[0], "", p.V[1], 0f, 0f, -2);
            AddRoutes(list, lane[i].Start, lfo, p, used);
            if (i + 1 >= lane.Count || lane[i + 1].Start > lane[i].End)
            {
                AddRoutes(list, lane[i].End, lfo, null, used);
            }
        }
    }

    private void AddRoutes(List<SongEv> list, int at, int lfo, Preset? preset, bool[] used)
    {
        for (int r = 0; r < Preset.Routes; r++)
        {
            if (used[r])
            {
                int unit = r < 4 ? r / 2 : 2 + ((r - 4) / 3), parameter = r < 4 ? r % 2 : (r - 4) % 3;
                Add(list, at, 3, lfo, unit, "", preset == null ? 0f : preset.V[2 + r], 0f, 0f, parameter);
            }
        }
    }

    private static void AddTime(List<int> times, int t)
    {
        int at = 0;
        while (at < times.Count && times[at] < t)
        {
            at++;
        }

        if (at >= times.Count || times[at] != t)
        {
            times.Insert(at, t);
        }
    }

    private void Add(List<SongEv> list, int at, int kind, int p0, int p1, string name, float f0, float f1, float f2, int assign)
    {
        var e = new SongEv();
        e.At = at;
        e.Kind = kind;
        e.P0 = p0;
        e.P1 = p1;
        e.Name = name;
        e.F0 = f0;
        e.F1 = f1;
        e.F2 = f2;
        e.Assign = assign;
        Insert(list, e);
    }

    private void Insert(List<SongEv> list, SongEv e)
    {
        if (e.At >= Song.Length)
        {
            return;
        }

        int at = list.Count;
        while (at > 0 && list[at - 1].At > e.At)
        {
            at--;
        }

        list.Insert(at, e);
    }
}
