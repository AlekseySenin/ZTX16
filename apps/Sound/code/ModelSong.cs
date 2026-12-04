using ZTX16;
using ZTX16.Authoring;
using ZTX16.Collections;

namespace ZTX16Sound;

/// <summary>
/// An instrument resource ("sound"): the whole setup of a channel. The source is a built-in wave, a sample or a
/// wavetable; then two ADSRs, two LFOs, a filter and two effects.
/// </summary>
public sealed class Patch : Item
{
    public const int BuiltIn = 0, Sample = 1, Table = 2;
    public const int TargetPitch = 0, TargetVolume = 1, TargetCutoff = 2;

    public int Source;
    public int Waveform = 4;
    public string Resource = "";
    public float Volume = 0.5f, Pan;

    /// <summary>Per ADSR: attack, decay, sustain, release, amount (5 values each).</summary>
    public readonly float[] Env = { 0.005f, 0f, 1f, 0.05f, 1f, 0f, 0f, 1f, 0f, 0f };
    public readonly int[] EnvTarget = { TargetVolume, TargetPitch };

    public readonly int[] LfoWave = new int[2];
    public readonly float[] LfoHz = { 5f, 5f };
    public readonly int[] LfoTarget = new int[2];
    public readonly float[] LfoAmount = new float[2];

    public int FilterMode = 3;              // 0 low-pass, 1 high-pass, 2 band-pass, 3 off
    public float Cutoff = 20000f, Resonance;

    public readonly int[] FxType = { 3, 3 };    // 0 chorus, 1 delay, 2 reverb, 3 none
    public readonly float[] Fx = new float[6];  // per slot: value 1, value 2, mix

    public bool Loop;
    public int LoopStart, LoopEnd = -1;
    public float Rate = 1f;
    public int BaseNote = 60;

    /// <summary>A wave in memory only (the microphone recording on the MIC screen), played instead of Resource.</summary>
    public Wave? Direct;

    public void CopyFrom(Patch p)
    {
        Source = p.Source;
        Waveform = p.Waveform;
        Resource = p.Resource;
        Volume = p.Volume;
        Pan = p.Pan;
        for (int i = 0; i < 10; i++) Env[i] = p.Env[i];
        for (int i = 0; i < 6; i++) Fx[i] = p.Fx[i];
        for (int i = 0; i < 2; i++)
        {
            EnvTarget[i] = p.EnvTarget[i];
            LfoWave[i] = p.LfoWave[i];
            LfoHz[i] = p.LfoHz[i];
            LfoTarget[i] = p.LfoTarget[i];
            LfoAmount[i] = p.LfoAmount[i];
            FxType[i] = p.FxType[i];
        }

        FilterMode = p.FilterMode;
        Cutoff = p.Cutoff;
        Resonance = p.Resonance;
        Loop = p.Loop;
        LoopStart = p.LoopStart;
        LoopEnd = p.LoopEnd;
        Rate = p.Rate;
        BaseNote = p.BaseNote;
    }
}

/// <summary>A loop placed on a channel of the song.</summary>
public sealed class Clip
{
    public int Start, Length;
    public string Name = "";

    public int End => Start + Length;
}

/// <summary>A song event: at a tick, a channel starts a loop (or stops, with no name).</summary>
public sealed class SongEv
{
    public int At, Channel;
    public string Name = "";
}

/// <summary>A song: eight channel lanes of loops, and the mixer.</summary>
public sealed class SongDoc : Item
{
    public int TicksPerBeat = 4;
    public int Beats = 4;
    public float Bpm = 120f;
    public bool Loop = true;
    public int Length = 256;
    public readonly List<Clip>[] Lanes = new List<Clip>[8];

    // The mixer: master volume; per channel volume, mute, global filter on, sends to the two global effects.
    public float Master = 1f;
    public readonly float[] ChannelVolume = { 1f, 1f, 1f, 1f, 1f, 1f, 1f, 1f };
    public readonly bool[] Muted = new bool[8];
    public readonly bool[] Filtered = new bool[8];
    public readonly float[] Send1 = new float[8];
    public readonly float[] Send2 = new float[8];
    public int FilterMode = 3;
    public float Cutoff = 20000f, Resonance;
    public readonly int[] FxType = { 3, 3 };
    public readonly float[] Fx = new float[6];  // per unit: value 1, value 2, level

    /// <summary>Grows with every mixer change: the mixer is heard at once, without restarting the song.</summary>
    public int MixerVersion;

    public SongDoc()
    {
        for (int i = 0; i < 8; i++)
        {
            Lanes[i] = new List<Clip>();
        }
    }

    public int BarTicks => TicksPerBeat * Beats;

    public void TouchMixer()
    {
        Dirty = true;
        MixerVersion++;
    }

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
    public Clip Put(int laneIndex, int start, int length, string name)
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
    public readonly List<Wave> Waves = new();
    public readonly List<string> Songs = new();
    public SongDoc Song = new();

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
            bool dirty = Song.Dirty;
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
        Waves.Clear();
        Songs.Clear();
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
        for (int e = 0; e < 2; e++)
        {
            int at = 4 + (e * 6);
            for (int k = 0; k < 4; k++)
            {
                p.Env[(e * 5) + k] = Util.Unfix(d[at + k]);
            }

            p.EnvTarget[e] = d[at + 4];
            p.Env[(e * 5) + 4] = Util.Unfix(d[at + 5]);
        }

        for (int l = 0; l < 2; l++)
        {
            int at = 16 + (l * 4);
            p.LfoWave[l] = d[at];
            p.LfoHz[l] = Util.Unfix(d[at + 1]);
            p.LfoTarget[l] = d[at + 2];
            p.LfoAmount[l] = Util.Unfix(d[at + 3]);
        }

        p.FilterMode = d[24];
        p.Cutoff = Util.Unfix(d[25]);
        p.Resonance = Util.Unfix(d[26]);
        for (int s = 0; s < 2; s++)
        {
            int at = 27 + (s * 4);
            p.FxType[s] = d[at];
            p.Fx[s * 3] = Util.Unfix(d[at + 1]);
            p.Fx[(s * 3) + 1] = Util.Unfix(d[at + 2]);
            p.Fx[(s * 3) + 2] = Util.Unfix(d[at + 3]);
        }

        p.Loop = d[35] != 0;
        p.LoopStart = d[36];
        p.LoopEnd = d[37];
        p.Rate = Util.Unfix(d[38]);
        p.BaseNote = d[39];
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

    /// <summary>An unused name: kinds 3 sound, 4 loop, 5 song, 6 sample or wavetable.</summary>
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
        s.Master = Util.Unfix(d[5]);
        for (int c = 0; c < 8; c++)
        {
            int at = 6 + (c * 5);
            s.ChannelVolume[c] = Util.Unfix(d[at]);
            s.Muted[c] = d[at + 1] != 0;
            s.Filtered[c] = d[at + 2] != 0;
            s.Send1[c] = Util.Unfix(d[at + 3]);
            s.Send2[c] = Util.Unfix(d[at + 4]);
        }

        s.FilterMode = d[46];
        s.Cutoff = Util.Unfix(d[47]);
        s.Resonance = Util.Unfix(d[48]);
        for (int u = 0; u < 2; u++)
        {
            int at = 49 + (u * 4);
            s.FxType[u] = d[at];
            s.Fx[u * 3] = Util.Unfix(d[at + 1]);
            s.Fx[(u * 3) + 1] = Util.Unfix(d[at + 2]);
            s.Fx[(u * 3) + 2] = Util.Unfix(d[at + 3]);
        }

        // Each event ends the clip open on its channel and may start the next one.
        Clip?[] open = new Clip?[8];
        int count = d[57];
        for (int i = 0; i < count; i++)
        {
            int at = d[58 + (i * 2)], channel = d[59 + (i * 2)];
            Close(open, channel, at);
            if (names[i].Length > 0)
            {
                var c = new Clip();
                c.Start = at;
                c.Name = names[i];
                open[channel] = c;
                s.Lanes[channel].Add(c);
            }
        }

        for (int c = 0; c < 8; c++)
        {
            Close(open, c, s.Length);
        }

        for (int c = 0; c < 8; c++)
        {
            for (int i = s.Lanes[c].Count - 1; i >= 0; i--)
            {
                if (s.Lanes[c][i].Length <= 0)
                {
                    s.Lanes[c].RemoveAt(i);
                }
            }
        }

        Song = s;
        return "";
    }

    private static void Close(Clip?[] open, int channel, int at)
    {
        if (open[channel] != null)
        {
            open[channel]!.Length = at - open[channel]!.Start;
            open[channel] = null;
        }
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
        int[] d = new int[40];
        d[0] = p.Source;
        d[1] = p.Waveform;
        d[2] = Util.Fix(p.Volume);
        d[3] = Util.Fix(p.Pan);
        for (int e = 0; e < 2; e++)
        {
            int at = 4 + (e * 6);
            for (int k = 0; k < 4; k++)
            {
                d[at + k] = Util.Fix(p.Env[(e * 5) + k]);
            }

            d[at + 4] = p.EnvTarget[e];
            d[at + 5] = Util.Fix(p.Env[(e * 5) + 4]);
        }

        for (int l = 0; l < 2; l++)
        {
            int at = 16 + (l * 4);
            d[at] = p.LfoWave[l];
            d[at + 1] = Util.Fix(p.LfoHz[l]);
            d[at + 2] = p.LfoTarget[l];
            d[at + 3] = Util.Fix(p.LfoAmount[l]);
        }

        d[24] = p.FilterMode;
        d[25] = Util.Fix(p.Cutoff);
        d[26] = Util.Fix(p.Resonance);
        for (int s = 0; s < 2; s++)
        {
            int at = 27 + (s * 4);
            d[at] = p.FxType[s];
            d[at + 1] = Util.Fix(p.Fx[s * 3]);
            d[at + 2] = Util.Fix(p.Fx[(s * 3) + 1]);
            d[at + 3] = Util.Fix(p.Fx[(s * 3) + 2]);
        }

        d[35] = p.Loop ? 1 : 0;
        d[36] = p.LoopStart;
        d[37] = p.LoopEnd;
        d[38] = Util.Fix(p.Rate);
        d[39] = p.BaseNote;
        return Sounds.Save(Path("instruments", name, ".instrument"), d, p.Source == Patch.BuiltIn ? "" : p.Resource);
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

    public string SaveSong(string name)
    {
        Folder("songs");
        List<SongEv> events = Compile();
        SongDoc s = Song;
        int[] d = new int[58 + (events.Count * 2)];
        d[0] = s.TicksPerBeat;
        d[1] = Util.Fix(s.Bpm);
        d[2] = s.Length;
        d[3] = s.Loop ? 1 : 0;
        d[4] = s.Beats;
        d[5] = Util.Fix(s.Master);
        for (int c = 0; c < 8; c++)
        {
            int at = 6 + (c * 5);
            d[at] = Util.Fix(s.ChannelVolume[c]);
            d[at + 1] = s.Muted[c] ? 1 : 0;
            d[at + 2] = s.Filtered[c] ? 1 : 0;
            d[at + 3] = Util.Fix(s.Send1[c]);
            d[at + 4] = Util.Fix(s.Send2[c]);
        }

        d[46] = s.FilterMode;
        d[47] = Util.Fix(s.Cutoff);
        d[48] = Util.Fix(s.Resonance);
        for (int u = 0; u < 2; u++)
        {
            int at = 49 + (u * 4);
            d[at] = s.FxType[u];
            d[at + 1] = Util.Fix(s.Fx[u * 3]);
            d[at + 2] = Util.Fix(s.Fx[(u * 3) + 1]);
            d[at + 3] = Util.Fix(s.Fx[(u * 3) + 2]);
        }

        d[57] = events.Count;
        var names = new List<string>();
        for (int i = 0; i < events.Count; i++)
        {
            d[58 + (i * 2)] = events[i].At;
            d[59 + (i * 2)] = events[i].Channel;
            names.Add(events[i].Name);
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

    /// <summary>The song's events in time order: what is saved and what plays.</summary>
    public List<SongEv> Compile()
    {
        var list = new List<SongEv>();
        for (int c = 0; c < 8; c++)
        {
            List<Clip> lane = Song.Lanes[c];
            for (int i = 0; i < lane.Count; i++)
            {
                Add(list, lane[i].Start, c, lane[i].Name);
                if (i + 1 >= lane.Count || lane[i + 1].Start > lane[i].End)
                {
                    Add(list, lane[i].End, c, "");
                }
            }
        }

        return list;
    }

    private void Add(List<SongEv> list, int at, int channel, string name)
    {
        if (at >= Song.Length)
        {
            return;
        }

        var e = new SongEv();
        e.At = at;
        e.Channel = channel;
        e.Name = name;
        int index = list.Count;
        while (index > 0 && list[index - 1].At > at)
        {
            index--;
        }

        list.Insert(index, e);
    }
}
