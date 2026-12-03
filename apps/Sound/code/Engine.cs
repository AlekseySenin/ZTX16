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
/// Plays the project's unsaved state on the hardware: the piano, one loop, or the song. The song follows the same
/// rules as the runtime's SongPlayback. A channel the piano holds is skipped by loops and the song.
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
    private float _doneTime;            // events up to here were applied
    private int _clickChannel = -1;
    private int _clickTicks;
    private int _age;

    public readonly bool[] Muted = new bool[8];
    public int Mode;
    public float Time;
    public bool Paused;
    public bool Metronome;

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

    /// <summary>The song's settings changed without its lanes changing (a preset): play them now.</summary>
    public void Refresh()
    {
        if (Mode != PlaySong)
        {
            return;
        }

        _events = _library.Compile();
        _eventIndex = 0;
        while (_eventIndex < _events.Count && _events[_eventIndex].At <= _doneTime)
        {
            if (_events[_eventIndex].Kind != 0)
            {
                Apply(_events[_eventIndex], Time);
            }

            _eventIndex++;
        }
    }

    // ---- channels -----------------------------------------------------------------------------------------

    private void Use(int channel, Patch p, float factor)
    {
        // The wave is chosen again only when it changed: choosing it restarts the sound.
        Wave? wave = p.Synth ? null : _library.FindWave(p.Source == 2, p.Resource);
        bool fresh = false;
        if (wave != null && (_waves[channel] != wave || _waveVersions[channel] != wave.Version))
        {
            if (wave.Table)
            {
                Sounds.UseWavetable(channel, wave.Data);
            }
            else
            {
                Sounds.UseSample(channel, wave.Data);
            }

            _waves[channel] = wave;
            _waveVersions[channel] = wave.Version;
            fresh = true;
        }

        if (!fresh && _patches[channel] == p && _versions[channel] == p.Version && _factors[channel] == factor)
        {
            return;
        }

        _patches[channel] = p;
        _versions[channel] = p.Version;
        _factors[channel] = factor;
        if (p.Synth)
        {
            Audio.SetWaveform(channel, (Waveform)p.Waveform);
        }
        else if (p.Source == 1)
        {
            int end = p.LoopEnd > p.LoopStart ? p.LoopEnd : -1;
            Audio.SetSampleLoop(channel, p.Loop, p.LoopStart, end);
        }

        Audio.SetVolume(channel, p.Volume * factor);
        Audio.SetPan(channel, p.Pan);
        Audio.SetAdsr(channel, p.Attack, p.Decay, p.Sustain, p.Release);
        Audio.RouteAdsr(channel, (ModulationDestination)p.AdsrTarget, p.AdsrAmount);
        Audio.RouteLfo(0, channel, ModulationDestination.Pitch, p.Lfo1Pitch);
        Audio.RouteLfo(0, channel, ModulationDestination.Volume, p.Lfo1Volume);
        Audio.RouteLfo(1, channel, ModulationDestination.Pitch, p.Lfo2Pitch);
        Audio.RouteLfo(1, channel, ModulationDestination.Volume, p.Lfo2Volume);
    }

    private bool CanPlay(int channel, Patch p) => p.Synth ? channel < 6 : channel >= 6 && HasWave(p);

    private bool HasWave(Patch p)
    {
        Wave? w = _library.FindWave(p.Source == 2, p.Resource);
        return w != null && w.Data.Length > 0;
    }

    private void Start(int channel, Patch p, int note, float factor)
    {
        Use(channel, p, factor);
        if (p.Source == 1)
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
        ClearUnits();
        for (int c = 0; c < 8; c++)
        {
            Audio.Stop(c);
            _patches[c] = null;
            _waves[c] = null;
            _pianoNote[c] = -1;
        }
    }

    // ---- piano --------------------------------------------------------------------------------------------

    /// <summary>Plays a piano note. False if the sound cannot play (no wave chosen).</summary>
    public bool PianoOn(Patch p, int note)
    {
        // Best: a channel nothing uses; then one of the song; then the oldest piano note.
        int best = -1, score = 0;
        for (int c = p.Synth ? 5 : 7; c >= (p.Synth ? 0 : 6); c--)
        {
            if (!CanPlay(c, p))
            {
                return false;
            }

            int s = _pianoNote[c] >= 0 ? 400000000 : 0;
            s += _tracks[c].Pattern != null && Mode != Stopped ? 200000000 : 0;
            s += Audio.GetChannelState(c) != ChannelState.Idle ? 100000000 + _ages[c] : 0;
            if (best < 0 || s < score)
            {
                best = c;
                score = s;
            }
        }

        _pianoNote[best] = note;
        Start(best, p, note, 1f);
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

    /// <summary>Starts a loop from a tick.</summary>
    public void StartLoop(Pattern p, float from)
    {
        Stop();
        Patch? patch = _library.FindPatch(p.Patch);
        Track t = _tracks[patch == null || patch.Synth ? 0 : 6];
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
        ClearUnits();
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

        if (Mode == PlaySong)
        {
            ClearUnits();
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

    public void ClearUnits()
    {
        for (int u = 0; u < 4; u++)
        {
            Audio.AssignProcessor((ProcessorUnit)u, -1);
            int parameters = u < 2 ? 2 : 3;
            for (int p = 0; p < parameters; p++)
            {
                Audio.RouteLfoToProcessor(0, (ProcessorUnit)u, (ProcessorParameter)p, 0f);
                Audio.RouteLfoToProcessor(1, (ProcessorUnit)u, (ProcessorParameter)p, 0f);
            }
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
        if (e.Kind == 0)
        {
            Release(e.P0);
            Pattern? p = e.Name.Length == 0 ? null : _library.FindPattern(e.Name);
            _tracks[e.P0].Pattern = p;
            _tracks[e.P0].Time = p == null ? 0f : (now - e.At) * p.TicksPerBeat / _library.Song.TicksPerBeat;
            while (p != null && p.Loop && _tracks[e.P0].Time >= p.Length)
            {
                _tracks[e.P0].Time -= p.Length;
            }
        }
        else if (e.Kind == 1)
        {
            Audio.SetLfo(e.P0, (LfoWaveform)e.P1, e.F0);
        }
        else if (e.Kind == 2)
        {
            Audio.RouteLfo(e.P0, e.P1, (ModulationDestination)e.Assign, e.F0);
        }
        else if (e.Kind == 3)
        {
            Audio.RouteLfoToProcessor(e.P0, (ProcessorUnit)e.P1, (ProcessorParameter)e.Assign, e.F0);
        }
        else
        {
            if (e.Kind == 4)
            {
                Audio.SetFilter(e.P0, (FilterMode)e.P1, e.F0, e.F1);
            }
            else
            {
                Audio.SetEffect(e.P0, (EffectType)e.P1, e.F0, e.F1, e.F2);
            }

            if (e.Assign != -2)
            {
                Audio.AssignProcessor((ProcessorUnit)(e.Kind == 4 ? e.P0 : e.P0 + 2), e.Assign);
            }
        }
    }

    /// <summary>Advances by one runtime tick.</summary>
    public void Update()
    {
        // Changes of a sound are heard at once.
        for (int c = 0; c < 8; c++)
        {
            Patch? p = _patches[c];
            if (p != null && CanPlay(c, p))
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
        int c = _tracks[6].Pattern != null ? 6 : 0;
        Pattern p = _tracks[c].Pattern!;
        float step = p.Bpm * p.TicksPerBeat / 3600f;
        Beat(Time, step, p.TicksPerBeat, p.Beats);
        Advance(c, step);
        Time = _tracks[c].Time;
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

        _doneTime = Time;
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
        Patch? patch = _library.FindPatch(p.Patch);
        if (patch == null || !CanPlay(c, patch))
        {
            return;
        }

        for (int i = 0; i < p.Notes.Count; i++)
        {
            Note n = p.Notes[i];
            if (n.Start < from && n.End > from && n.End <= to)
            {
                Release(c);
            }

            if (n.Start >= from && n.Start < to && _pianoNote[c] < 0 && !Muted[c])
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

        for (int c = 5; c >= 0; c--)
        {
            if (_tracks[c].Pattern == null && _pianoNote[c] < 0)
            {
                Audio.SetWaveform(c, Waveform.Square);
                Audio.SetVolume(c, 0.25f);
                Audio.SetPan(c, 0f);
                Audio.SetAdsr(c, 0f, 0.03f, 0f, 0.01f);
                Audio.RouteAdsr(c, ModulationDestination.Volume, 1f);
                Audio.RouteLfo(0, c, ModulationDestination.Pitch, 0f);
                Audio.RouteLfo(0, c, ModulationDestination.Volume, 0f);
                Audio.RouteLfo(1, c, ModulationDestination.Pitch, 0f);
                Audio.RouteLfo(1, c, ModulationDestination.Volume, 0f);
                Audio.SetFrequency(c, beat % beats == 0 ? 1760f : 1175f);
                Audio.NoteOn(c);
                _patches[c] = null;
                _clickChannel = c;
                _clickTicks = 3;
                return;
            }
        }
    }
}
