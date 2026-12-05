using ZTX16;
using ZTX16.Authoring;
using ZTX16.Collections;

namespace ZTX16Sound;

/// <summary>A loop playing on a channel.</summary>
public sealed class Track
{
    public Pattern? Pattern;
    public float Time;
    public bool NoteOn;
}

/// <summary>
/// Plays the project's unsaved state on the hardware: the piano, one loop, or the song with its mixer. The song follows
/// the same rules as the runtime's SongPlayback. A channel the piano holds is skipped by loops and the song.
/// </summary>
public sealed class Engine
{
    public const int Stopped = 0, PlayLoop = 1, PlaySong = 2;

    private readonly Library _library;
    private readonly Track[] _tracks = new Track[8];
    private readonly Patch?[] _patches = new Patch?[8];
    private readonly int[] _versions = new int[8];
    private readonly Wave?[] _waves = new Wave?[8];
    private readonly int[] _waveVersions = new int[8];
    private readonly float[] _factors = new float[8];
    private readonly int[] _pianoNote = new int[8];
    private readonly int[] _ages = new int[8];
    private List<SongEv> _events = new();
    private int _eventIndex;
    private int _songVersion;
    private SongDoc? _mixerSong;
    private int _mixerVersion = -1;
    private int _clickChannel = -1;
    private int _clickTicks;
    private int _age;

    public int Mode;
    public float Time;
    public bool Paused;
    public bool Metronome;

    /// <summary>A stretch of the song (ticks) that playing repeats while <see cref="LoopOn"/>.</summary>
    public int LoopStart, LoopEnd;
    public bool LoopOn;

    /// <summary>True for one tick after playing jumped back to the start of the repeated stretch.</summary>
    public bool Wrapped;

    public Engine(Library library)
    {
        _library = library;
        for (int i = 0; i < 8; i++)
        {
            _tracks[i] = new Track();
            _pianoNote[i] = -1;
        }
    }

    public bool Playing => Mode != Stopped && !Paused;

    // ---- channels -----------------------------------------------------------------------------------------

    private void Use(int channel, Patch p, float factor)
    {
        // The source is chosen again only when it changed: choosing it restarts the sound.
        Wave? wave = p.Direct ?? (p.Source == Patch.BuiltIn ? null : _library.FindWave(p.Source == Patch.Table, p.Resource));
        int waveVersion = wave == null ? -1 - p.Waveform : wave.Version;
        bool fresh = _waves[channel] != wave || _waveVersions[channel] != waveVersion || _patches[channel] == null;
        if (fresh)
        {
            if (wave == null)
            {
                Audio.SetWaveform(channel, (Waveform)p.Waveform);
            }
            else if (wave.Table)
            {
                Sounds.UseWavetable(channel, wave.Data);
            }
            else
            {
                Sounds.UseSample(channel, wave.Data);
            }

            _waves[channel] = wave;
            _waveVersions[channel] = waveVersion;
        }

        if (!fresh && _patches[channel] == p && _versions[channel] == p.Version && _factors[channel] == factor)
        {
            return;
        }

        _patches[channel] = p;
        _versions[channel] = p.Version;
        _factors[channel] = factor;
        if (p.Source == Patch.Sample)
        {
            int end = p.LoopEnd > p.LoopStart ? p.LoopEnd : -1;
            Audio.SetSampleLoop(channel, p.Loop, p.LoopStart, end);
        }

        Audio.SetVolume(channel, p.Volume * factor);
        Audio.SetPan(channel, p.Pan);
        for (int e = 0; e < 2; e++)
        {
            Audio.SetAdsr(channel, e, p.Env[e * 4], p.Env[(e * 4) + 1], p.Env[(e * 4) + 2], p.Env[(e * 4) + 3]);
            Audio.SetLfo(channel, e, (LfoWaveform)p.LfoWave[e], p.LfoHz[e]);
            for (int d = 0; d < Patch.Lfo2Rate; d++)
            {
                Audio.RouteAdsr(channel, e, (ModulationDestination)d, p.Level(Patch.Adsr1 + e, d));
                Audio.RouteLfo(channel, e, (ModulationDestination)d, p.Level(Patch.Lfo1 + e, d));
            }

            Audio.SetEffect(channel, e, (EffectType)p.FxType[e], p.Fx[e * 3], p.Fx[(e * 3) + 1], p.Fx[(e * 3) + 2]);
        }

        Audio.RouteLfo(channel, 0, ModulationDestination.Lfo2Rate, p.Level(Patch.Lfo1, Patch.Lfo2Rate));
        Audio.RouteLfo(channel, 0, ModulationDestination.Lfo2Depth, p.Level(Patch.Lfo1, Patch.Lfo2Depth));
        Audio.SetFilter(channel, (FilterMode)p.FilterMode, p.Cutoff, p.Resonance);
    }

    private bool CanPlay(Patch p)
    {
        if (p.Source == Patch.BuiltIn)
        {
            return true;
        }

        Wave? w = p.Direct ?? _library.FindWave(p.Source == Patch.Table, p.Resource);
        return w != null && w.Data.Length > 0;
    }

    private void Start(int channel, Patch p, int note, float factor)
    {
        Use(channel, p, factor);
        if (p.Source == Patch.Sample)
        {
            Audio.SetPlaybackRate(channel, p.Rate * Instrument.Ratio(note - p.BaseNote));
        }
        else
        {
            Audio.SetFrequency(channel, Instrument.NoteFrequency(note));
        }

        Audio.NoteOn(channel);
        _age++;
        _ages[channel] = _age;
    }

    /// <summary>Forgets what the channels hold (another project).</summary>
    public void Reset()
    {
        Stop();
        _mixerSong = null;
        for (int c = 0; c < 8; c++)
        {
            Audio.Stop(c);
            _patches[c] = null;
            _waves[c] = null;
            _pianoNote[c] = -1;
        }
    }

    /// <summary>The song's mixer: master, channel strips, global filter and effects.</summary>
    private void ApplyMixer(SongDoc s)
    {
        _mixerSong = s;
        _mixerVersion = s.MixerVersion;
        Audio.SetMasterVolume(s.Master);
        for (int c = 0; c < 8; c++)
        {
            Audio.SetMixerVolume(c, s.ChannelVolume[c]);
            Audio.SetMuted(c, s.Muted[c]);
            Audio.SetFilterSend(c, s.Filtered[c]);
            Audio.SetEffectSend(c, 0, s.Send1[c]);
            Audio.SetEffectSend(c, 1, s.Send2[c]);
        }

        Audio.SetGlobalFilter((FilterMode)s.FilterMode, s.Cutoff, s.Resonance);
        for (int u = 0; u < 2; u++)
        {
            Audio.SetGlobalEffect(u, (EffectType)s.FxType[u], s.Fx[u * 3], s.Fx[(u * 3) + 1], s.Fx[(u * 3) + 2]);
        }
    }

    // ---- piano --------------------------------------------------------------------------------------------

    /// <summary>
    /// Plays a piano note, on <paramref name="channel"/> if one is given (recording into a song channel), else on the
    /// channel that is least in use. False if the sound cannot play (no wave chosen).
    /// </summary>
    public bool PianoOn(Patch p, int note, int channel, float factor = 1f)
    {
        if (!CanPlay(p))
        {
            return false;
        }

        int best = channel, score = 0;
        for (int c = 7; c >= 0 && channel < 0; c--)
        {
            int s = _pianoNote[c] >= 0 ? 400000000 : 0;
            s += _tracks[c].Pattern != null && Mode != Stopped ? 200000000 : 0;
            s += _library.Song.Muted[c] ? 100000000 : 0;
            s += Audio.GetChannelState(c) != ChannelState.Idle ? 50000000 + _ages[c] : 0;
            if (best < 0 || s < score)
            {
                best = c;
                score = s;
            }
        }

        for (int c = 0; c < 8; c++)
        {
            if (c == best || _pianoNote[c] == note)
            {
                _pianoNote[c] = -1;
            }
        }

        _pianoNote[best] = note;
        Start(best, p, note, factor);
        return true;
    }

    public void PianoOff(int note)
    {
        for (int c = 0; c < 8; c++)
        {
            if (_pianoNote[c] == note)
            {
                _pianoNote[c] = -1;
                Audio.NoteOff(c);
            }
        }
    }

    public bool PianoHolds(int note)
    {
        for (int c = 0; c < 8; c++)
        {
            if (_pianoNote[c] == note)
            {
                return true;
            }
        }

        return false;
    }

    // ---- loop and song ------------------------------------------------------------------------------------

    /// <summary>Starts a loop from a tick, on channel 0.</summary>
    public void StartLoop(Pattern p, float from)
    {
        Stop();
        Track t = _tracks[0];
        t.Pattern = p;
        t.Time = from;
        Time = from;
        Mode = PlayLoop;
    }

    /// <summary>Starts the song from a tick.</summary>
    public void StartSong(float from)
    {
        Stop();
        Mode = PlaySong;
        Chase(from);
    }

    // Everything the song set before the position takes effect, then playing goes on from there.
    private void Chase(float from)
    {
        for (int c = 0; c < 8; c++)
        {
            Release(c);
            _tracks[c].Pattern = null;
        }

        _events = _library.Compile();
        _songVersion = _library.Song.Version;
        _eventIndex = 0;
        Time = from;
        while (_eventIndex < _events.Count && _events[_eventIndex].At < from)
        {
            Apply(_events[_eventIndex], from);
            _eventIndex++;
        }
    }

    public void Stop()
    {
        for (int c = 0; c < 8; c++)
        {
            Release(c);
            _tracks[c].Pattern = null;
        }

        Mode = Stopped;
        Paused = false;
        Time = 0f;
    }

    public void Pause()
    {
        Paused = !Paused;
        for (int c = 0; c < 8 && Paused; c++)
        {
            Release(c);
        }
    }

    private void Release(int c)
    {
        Track t = _tracks[c];
        if (t.NoteOn && _pianoNote[c] < 0)
        {
            Audio.NoteOff(c);
        }

        t.NoteOn = false;
    }

    private void Apply(SongEv e, float now)
    {
        Release(e.Channel);
        Pattern? p = e.Name.Length == 0 ? null : _library.FindPattern(e.Name);
        Track t = _tracks[e.Channel];
        t.Pattern = p;
        t.Time = p == null ? 0f : (now - e.At) * p.TicksPerBeat / _library.Song.TicksPerBeat;
        while (p != null && p.Loop && t.Time >= p.Length)
        {
            t.Time -= p.Length;
        }
    }

    /// <summary>Advances by one runtime tick.</summary>
    public void Update()
    {
        // Changes of a sound and of the mixer are heard at once.
        SongDoc song = _library.Song;
        if (_mixerSong != song || _mixerVersion != song.MixerVersion)
        {
            ApplyMixer(song);
        }

        for (int c = 0; c < 8; c++)
        {
            Patch? p = _patches[c];
            if (p != null && CanPlay(p))
            {
                Use(c, p, _factors[c]);
            }
        }

        if (_clickChannel >= 0)
        {
            _clickTicks--;
            if (_clickTicks <= 0)
            {
                Audio.NoteOff(_clickChannel);
                _clickChannel = -1;
            }
        }

        if (!Playing)
        {
            return;
        }

        if (Mode == PlayLoop)
        {
            UpdateLoop();
        }
        else
        {
            UpdateSong();
        }
    }

    private void UpdateLoop()
    {
        Pattern p = _tracks[0].Pattern!;
        float step = p.Bpm * p.TicksPerBeat / 3600f;
        Beat(Time, step, p.TicksPerBeat, p.Beats);
        Advance(0, step);
        Time = _tracks[0].Time;
    }

    private void UpdateSong()
    {
        SongDoc s = _library.Song;
        if (s.Version != _songVersion)
        {
            Chase(Time);
        }

        float step = s.Bpm * s.TicksPerBeat / 3600f;
        while (_eventIndex < _events.Count && _events[_eventIndex].At <= Time)
        {
            Apply(_events[_eventIndex], Time);
            _eventIndex++;
        }

        Beat(Time, step, s.TicksPerBeat, s.Beats);
        for (int c = 0; c < 8; c++)
        {
            Pattern? p = _tracks[c].Pattern;
            if (p != null)
            {
                Advance(c, step * p.TicksPerBeat / s.TicksPerBeat);
            }
        }

        Time += step;
        Wrapped = false;
        if (LoopOn && LoopEnd > LoopStart && Time >= LoopEnd)
        {
            Chase(LoopStart + (Time - LoopEnd));
            Wrapped = true;
            return;
        }

        if (Time >= s.Length)
        {
            if (s.Loop)
            {
                Time -= s.Length;
                _eventIndex = 0;
            }
            else
            {
                Stop();
            }
        }
    }

    private void Advance(int c, float step)
    {
        Track t = _tracks[c];
        Pattern p = t.Pattern!;
        float end = t.Time + step;
        Span(c, t.Time, end);
        t.Time = end;

        // A loop set to repeat starts over; the rest of the step belongs to the next round.
        if (end >= p.Length && (p.Loop || Mode == PlayLoop))
        {
            t.Time = Util.ClampF(end - p.Length, 0f, step);
            Span(c, 0f, t.Time);
        }
    }

    // The notes that end or start in [from, to).
    private void Span(int c, float from, float to)
    {
        Track t = _tracks[c];
        Pattern p = t.Pattern!;
        for (int i = 0; i < p.Notes.Count; i++)
        {
            Note n = p.Notes[i];
            Patch? patch = _library.FindPatch(p.PatchOf(n));
            if (patch == null || !CanPlay(patch))
            {
                continue;
            }

            if (n.Start < from && n.End > from && n.End <= to)
            {
                Release(c);
            }

            if (n.Start >= from && n.Start < to && _pianoNote[c] < 0)
            {
                Start(c, patch, n.Pitch, n.Volume);
                t.NoteOn = true;
                if (n.End < to)
                {
                    Release(c);
                }
            }
        }
    }

    private void Beat(float time, float step, int ticksPerBeat, int beats)
    {
        int beat = (int)(time / ticksPerBeat);
        bool hit = time - (beat * ticksPerBeat) < step;
        if (!hit || !Metronome)
        {
            return;
        }

        for (int c = 7; c >= 0; c--)
        {
            if (_tracks[c].Pattern == null && _pianoNote[c] < 0)
            {
                Audio.SetWaveform(c, Waveform.Square);
                Audio.SetVolume(c, 0.25f);
                Audio.SetPan(c, 0f);
                Audio.SetAdsr(c, 0, 0f, 0.03f, 0f, 0.01f);
                Audio.RouteAdsr(c, 0, ModulationDestination.Volume, 1f);
                Audio.RouteAdsr(c, 1, ModulationDestination.Pitch, 0f);
                Audio.RouteLfo(c, 0, ModulationDestination.Pitch, 0f);
                Audio.RouteLfo(c, 1, ModulationDestination.Pitch, 0f);
                Audio.SetFilter(c, FilterMode.Off, 20000f, 0f);
                Audio.SetEffect(c, 0, EffectType.None, 0f, 0f, 0f);
                Audio.SetEffect(c, 1, EffectType.None, 0f, 0f, 0f);
                Audio.SetFrequency(c, beat % beats == 0 ? 1760f : 1175f);
                Audio.NoteOn(c);
                _patches[c] = null;
                _waves[c] = null;
                _clickChannel = c;
                _clickTicks = 3;
                return;
            }
        }
    }
}
