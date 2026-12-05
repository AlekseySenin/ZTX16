namespace ZTX16.Platform.Audio;

/// <summary>
/// The physical audio hardware state and DSP: eight identical channels (each with a sample or wavetable source,
/// two ADSRs, two LFOs, a filter and two FX slots), the mixer bus with one global filter and two global FX units,
/// master volume and the safety limiter. Not thread-safe: <see cref="AudioEngine"/> guards it.
/// </summary>
internal sealed class AudioHardware
{
    public const int ChannelCount = 8;
    public const int EnvelopeCount = 2;
    public const int LfoCount = 2;
    public const int EffectSlots = 2;
    public const double MinFrequency = 0.01;
    public const double MaxFrequency = 20000;

    /// <summary>The largest pitch and cutoff swing of an ADSR or LFO, in semitones: one octave.</summary>
    public const float MaxSemitones = 12f;

    public AudioHardware(int sampleRate)
    {
        SampleRate = sampleRate;
        for (int i = 0; i < ChannelCount; i++)
        {
            Channels[i] = new Channel(sampleRate, (uint)(0x1234567 + (i * 7919)));
        }

        GlobalEffects[0] = new Effect(sampleRate) { Send = true, Type = Effect.None };
        GlobalEffects[1] = new Effect(sampleRate) { Send = true, Type = Effect.None };
    }

    public int SampleRate { get; }

    public Channel[] Channels { get; } = new Channel[ChannelCount];

    /// <summary>The mixer's filter: channels with their filter send on pass through it.</summary>
    public Filter GlobalFilter { get; } = new();

    /// <summary>The mixer's two FX units: each channel sends a part of its output to them.</summary>
    public Effect[] GlobalEffects { get; } = new Effect[EffectSlots];

    public float MasterVolume { get; set; } = 1f;

    /// <summary>Current gain of the safety limiter (1 = not limiting).</summary>
    public float LimiterGain { get; private set; } = 1f;

    /// <summary>Renders interleaved stereo frames, adding nothing else.</summary>
    public void Render(Span<float> interleaved)
    {
        double rate = SampleRate;
        for (int i = 0; i + 1 < interleaved.Length; i += 2)
        {
            float dryL = 0, dryR = 0, filterL = 0, filterR = 0, fx0L = 0, fx0R = 0, fx1L = 0, fx1R = 0;
            for (int c = 0; c < ChannelCount; c++)
            {
                Channel channel = Channels[c];
                channel.Next(rate, out float left, out float right);
                if (channel.Muted)
                {
                    continue;
                }

                left *= channel.MixerVolume;
                right *= channel.MixerVolume;
                if (channel.FilterSend)
                {
                    filterL += left;
                    filterR += right;
                }
                else
                {
                    dryL += left;
                    dryR += right;
                }

                fx0L += left * channel.EffectSends[0];
                fx0R += right * channel.EffectSends[0];
                fx1L += left * channel.EffectSends[1];
                fx1R += right * channel.EffectSends[1];
            }

            GlobalFilter.Process(ref filterL, ref filterR, SampleRate, 0f, 0f);
            GlobalEffects[0].Process(ref fx0L, ref fx0R);
            GlobalEffects[1].Process(ref fx1L, ref fx1R);
            float l = (dryL + filterL + fx0L + fx1L) * MasterVolume;
            float r = (dryR + filterR + fx0R + fx1R) * MasterVolume;

            // Safety limiter: instant attack, ~0.1 s release, then a hard clamp.
            float peak = MathF.Max(MathF.Abs(l), MathF.Abs(r)) * LimiterGain;
            if (peak > 1f)
            {
                LimiterGain /= peak;
            }
            else
            {
                LimiterGain = MathF.Min(1f, LimiterGain + (float)(10.0 / rate));
            }

            interleaved[i] = Math.Clamp(l * LimiterGain, -1f, 1f);
            interleaved[i + 1] = Math.Clamp(r * LimiterGain, -1f, 1f);
        }
    }
}

internal enum SourceKind
{
    None,
    Sample,
    Wavetable,
    BuiltIn,
}

/// <summary>Modulation destinations of ADSRs and LFOs.</summary>
internal static class Destination
{
    public const int Pitch = 0, Volume = 1, Cutoff = 2, Pan = 3, Resonance = 4, Fx1Mix = 5, Fx2Mix = 6, Lfo2Rate = 7, Lfo2Depth = 8;
    public const int Count = 9;

    /// <summary>The largest amount for a destination: semitones for pitch and cutoff, factors for the rest.</summary>
    public static float Limit(int destination) => destination is Pitch or Cutoff ? AudioHardware.MaxSemitones : 1f;
}

/// <summary>An ADSR envelope and how much it drives each destination.</summary>
internal sealed class Envelope
{
    /// <summary>The shortest release, in seconds.</summary>
    public const float MinRelease = 0.005f;

    private double _releaseStep;

    public float AttackTime { get; set; } = 0.005f;

    public float DecayTime { get; set; }

    public float SustainLevel { get; set; } = 1f;

    public float ReleaseTime { get; set; } = 0.05f;

    /// <summary>How much it drives each destination (see <see cref="Destination"/>).</summary>
    public float[] Amounts { get; } = new float[Destination.Count];

    /// <summary>0 idle, 1 attack, 2 decay, 3 sustain, 4 release.</summary>
    public int State { get; private set; }

    /// <summary>True if any of its amounts is not 0.</summary>
    public bool MovesAnything
    {
        get
        {
            foreach (float amount in Amounts)
            {
                if (amount != 0f)
                {
                    return true;
                }
            }

            return false;
        }
    }

    public float Value { get; private set; }

    public void Start() => State = 1;

    public void Release()
    {
        if (State is 1 or 2 or 3)
        {
            State = 4;
            _releaseStep = -1;
        }
    }

    public void Stop()
    {
        State = 0;
        Value = 0f;
    }

    public float Advance(double rate)
    {
        switch (State)
        {
            case 1:
                Value = AttackTime <= 0 ? 1f : Value + (float)(1.0 / (AttackTime * rate));
                if (Value >= 1f)
                {
                    Value = 1f;
                    State = 2;
                }

                break;
            case 2:
                Value = DecayTime <= 0 ? SustainLevel : Value - (float)((1.0 - SustainLevel) / (DecayTime * rate));
                if (Value <= SustainLevel)
                {
                    Value = SustainLevel;
                    State = 3;
                }

                break;
            case 3:
                Value = SustainLevel;
                break;
            case 4:
                if (_releaseStep < 0)
                {
                    // A release is never instant: a sound cut to silence in one sample clicks.
                    _releaseStep = Value / (Math.Max(MinRelease, ReleaseTime) * rate);
                }

                Value = (float)(Value - _releaseStep);
                if (Value <= 0f)
                {
                    Stop();
                }

                break;
        }

        return Value;
    }
}

/// <summary>A channel's LFO: it runs continuously, notes do not restart it. It drives each destination by its own amount.</summary>
internal sealed class Lfo
{
    private double _phase;

    /// <summary>0 triangle, 1 saw, 2 reverse saw, 3 square, 4 sine.</summary>
    public int Waveform { get; set; }

    public double Frequency { get; set; } = 5;

    public float[] Amounts { get; } = new float[Destination.Count];

    public float Value { get; private set; }

    /// <summary>The next value; <paramref name="speed"/> scales the frequency (LFO 1 can speed LFO 2 up).</summary>
    public float Advance(double rate, double speed)
    {
        double p = _phase;
        Value = Waveform switch
        {
            0 => (float)(p < 0.5 ? (4 * p) - 1 : 3 - (4 * p)),
            1 => (float)((2 * p) - 1),
            2 => (float)(1 - (2 * p)),
            3 => p < 0.5 ? 1f : -1f,
            _ => (float)Math.Sin(2 * Math.PI * p),
        };
        _phase += Frequency * speed / rate;
        _phase -= Math.Floor(_phase);
        return Value;
    }
}

/// <summary>One physical channel: source, two ADSRs, two LFOs, filter, two FX slots, levels and sends.</summary>
internal sealed class Channel
{
    private uint _lfsr;
    private readonly float[] _values = new float[4];
    private readonly sbyte[] _noise = new sbyte[64];
    private double _phase;
    private double _position;
    private float _pan;

    public Channel(int sampleRate, uint seed)
    {
        _lfsr = seed;
        Pan = 0f;
        Envelopes[0] = new Envelope();
        Envelopes[0].Amounts[Destination.Volume] = 1f;
        Envelopes[1] = new Envelope { AttackTime = 0f, ReleaseTime = 0f };
        Lfos[0] = new Lfo();
        Lfos[1] = new Lfo();
        Effects[0] = new Effect(sampleRate);
        Effects[1] = new Effect(sampleRate);
    }

    public SourceKind Source { get; private set; }

    /// <summary>Built-in wavetable: 0 sine, 1 triangle, 2 saw, 3 reverse saw, 4 square, 5 noise.</summary>
    public int Waveform { get; private set; }

    public double Frequency { get; set; } = 440;

    public float Volume { get; set; } = 1f;

    public float Pan
    {
        get => _pan;
        set
        {
            _pan = value;
            double angle = (value + 1) * Math.PI / 4;
            PanLeft = (float)Math.Cos(angle);
            PanRight = (float)Math.Sin(angle);
        }
    }

    public float PanLeft { get; private set; }

    public float PanRight { get; private set; }

    public float MixerVolume { get; set; } = 1f;

    public bool Muted { get; set; }

    public bool FilterSend { get; set; }

    public float[] EffectSends { get; } = new float[AudioHardware.EffectSlots];

    public Envelope[] Envelopes { get; } = new Envelope[AudioHardware.EnvelopeCount];

    public Lfo[] Lfos { get; } = new Lfo[AudioHardware.LfoCount];

    public Filter Filter { get; } = new();

    public Effect[] Effects { get; } = new Effect[AudioHardware.EffectSlots];

    public sbyte[]? Data { get; private set; }

    public bool Loop { get; set; }

    public int LoopStart { get; set; }

    public int LoopEnd { get; set; } = -1;

    public float PlaybackRate { get; set; } = 1f;

    /// <summary>
    /// The voice state: that of ADSR 1 while it runs; after it, that of ADSR 2 if ADSR 2 moves anything. So a note
    /// lasts until both have ended.
    /// </summary>
    public int State => Envelopes[0].State != 0 ? Envelopes[0].State : Envelopes[1].MovesAnything ? Envelopes[1].State : 0;

    public float EffectivePitch { get; private set; }

    public float EffectiveVolume { get; private set; }

    public void UseSample(sbyte[] data)
    {
        StopNow();
        Source = SourceKind.Sample;
        Data = data;
        Loop = false;
        LoopStart = 0;
        LoopEnd = -1;
    }

    public void UseWavetable(sbyte[] table)
    {
        StopNow();
        Source = SourceKind.Wavetable;
        Data = table;
    }

    public void UseBuiltIn(int waveform)
    {
        StopNow();
        Source = SourceKind.BuiltIn;
        Waveform = waveform;
        Data = waveform == 5 ? _noise : BuiltInTables.Get(waveform);
    }

    public void NoteOn()
    {
        if (Source == SourceKind.None)
        {
            return;
        }

        if (State == 0)
        {
            _phase = 0;
        }

        _position = 0;
        Envelopes[0].Start();
        Envelopes[1].Start();
    }

    public void NoteOff()
    {
        Envelopes[0].Release();
        Envelopes[1].Release();
    }

    public void StopNow()
    {
        Envelopes[0].Stop();
        Envelopes[1].Stop();
    }

    /// <summary>Next stereo frame after modulation, filter, FX slots and pan; before the mixer volume.</summary>
    public void Next(double rate, out float left, out float right)
    {
        // Sources in the fixed order LFO 1 → LFO 2 → ADSR 1 → ADSR 2. LFO 1 may speed up, slow down and
        // deepen LFO 2. Pitch and cutoff add semitones, volume multiplies, the others add.
        float lfo1 = Lfos[0].Advance(rate, 1.0);
        float[] l1 = Lfos[0].Amounts;
        double speed = Math.Max(0.0, 1.0 + (l1[Destination.Lfo2Rate] * lfo1));
        float lfo2 = Lfos[1].Advance(rate, speed) * Math.Max(0f, 1f + (l1[Destination.Lfo2Depth] * lfo1));
        float env1 = Envelopes[0].Advance(rate), env2 = Envelopes[1].Advance(rate);
        _values[0] = lfo1;
        _values[1] = lfo2;
        _values[2] = env1;
        _values[3] = env2;

        double semitones = 0, cutoff = 0;
        float volume = Volume, pan = Pan, resonance = 0f, mix1 = 0f, mix2 = 0f;
        for (int s = 0; s < 4; s++)
        {
            float[] a = s < 2 ? Lfos[s].Amounts : Envelopes[s - 2].Amounts;
            float v = _values[s];
            semitones += a[Destination.Pitch] * v;
            cutoff += a[Destination.Cutoff] * v;
            pan += a[Destination.Pan] * v;
            resonance += a[Destination.Resonance] * v;
            mix1 += a[Destination.Fx1Mix] * v;
            mix2 += a[Destination.Fx2Mix] * v;
            float amount = a[Destination.Volume];
            if (amount != 0f)
            {
                volume = s < 2 ? MathF.Max(0f, volume * (1f + (amount * v)))
                    : volume * (amount >= 0 ? 1f - amount + (amount * v) : 1f + (amount * v));
            }
        }

        volume = Math.Clamp(volume, 0f, 1f);
        double factor = semitones == 0 ? 1.0 : Math.Pow(2.0, semitones / 12.0);
        double pitch = Source == SourceKind.Sample
            ? Math.Clamp(PlaybackRate * factor, 0.0, 64.0)
            : Math.Clamp(Frequency * factor, AudioHardware.MinFrequency, AudioHardware.MaxFrequency);
        EffectivePitch = (float)pitch;
        EffectiveVolume = volume;

        float mono = 0f;
        if (State != 0)
        {
            mono = Source switch
            {
                SourceKind.Wavetable or SourceKind.BuiltIn => WavetableValue(pitch / rate),
                SourceKind.Sample => SampleValue(pitch * Cartridge.SampleFormat.SampleRate / rate),
                _ => 0f,
            };
        }

        float panLeft = PanLeft, panRight = PanRight;
        if (pan != Pan)
        {
            double angle = (Math.Clamp(pan, -1f, 1f) + 1) * Math.PI / 4;
            panLeft = (float)Math.Cos(angle);
            panRight = (float)Math.Sin(angle);
        }

        left = mono * volume * panLeft;
        right = mono * volume * panRight;
        Filter.Process(ref left, ref right, (int)rate, (float)cutoff, resonance);
        Effects[0].Process(ref left, ref right, mix1);
        Effects[1].Process(ref left, ref right, mix2);
    }

    private float WavetableValue(double step)
    {
        sbyte[] table = Data!;
        double position = _phase * table.Length;
        int a = (int)position;
        int b = (a + 1) % table.Length;
        float value = (float)((table[a] + ((table[b] - table[a]) * (position - a))) / 128.0);
        _phase += step;
        if (_phase >= 1.0)
        {
            _phase -= Math.Floor(_phase);
            if (Source == SourceKind.BuiltIn && Waveform == 5)
            {
                RefreshNoise();
            }
        }

        return value;
    }

    // Built-in noise: a new random cycle every time the old one ends.
    private void RefreshNoise()
    {
        for (int i = 0; i < _noise.Length; i++)
        {
            // xorshift32: deterministic per channel.
            _lfsr ^= _lfsr << 13;
            _lfsr ^= _lfsr >> 17;
            _lfsr ^= _lfsr << 5;
            _noise[i] = (sbyte)((int)(_lfsr >> 24) - 128);
        }
    }

    private float SampleValue(double step)
    {
        sbyte[] data = Data!;
        int end = LoopEnd < 0 || LoopEnd > data.Length ? data.Length : LoopEnd;
        int start = Math.Clamp(LoopStart, 0, Math.Max(0, end - 1));
        if (_position >= data.Length)
        {
            StopNow();
            return 0f;
        }

        int a = (int)_position;
        int b = a + 1;
        if (Loop && b >= end)
        {
            b = start;
        }
        else if (b >= data.Length)
        {
            b = a;
        }

        float value = (float)((data[a] + ((data[b] - data[a]) * (_position - a))) / 128.0);
        _position += step;
        if (Loop && _position >= end)
        {
            double length = end - start;
            _position = start + ((_position - start) % length);
        }

        return value;
    }
}

/// <summary>The built-in 64-sample wavetables: sine, triangle, saw, reverse saw and square.</summary>
internal static class BuiltInTables
{
    private static readonly sbyte[][] Tables = Build();

    public static sbyte[] Get(int waveform) => Tables[waveform];

    private static sbyte[][] Build()
    {
        var tables = new sbyte[5][];
        for (int w = 0; w < 5; w++)
        {
            tables[w] = new sbyte[64];
            for (int i = 0; i < 64; i++)
            {
                double p = i / 64.0;
                double v = w switch
                {
                    0 => Math.Sin(2 * Math.PI * p),
                    1 => p < 0.25 ? 4 * p : p < 0.75 ? 2 - (4 * p) : (4 * p) - 4,
                    2 => (2 * p) - 1,
                    3 => 1 - (2 * p),
                    _ => p < 0.5 ? 1 : -1,
                };
                tables[w][i] = (sbyte)Math.Clamp((int)Math.Round(v * 127), -127, 127);
            }
        }

        return tables;
    }
}

/// <summary>Stereo state-variable filter (topology-preserving transform). Mode 3 lets the sound through.</summary>
internal sealed class Filter
{
    public const int Off = 3;

    private double _l1, _l2, _r1, _r2;

    public int Mode { get; set; } = Off;

    public double Cutoff { get; set; } = 20000;

    public float Resonance { get; set; }

    public void Reset() => _l1 = _l2 = _r1 = _r2 = 0;

    // cutoffSemitones and resonanceOffset: modulation by the channel's ADSRs and LFOs.
    public void Process(ref float left, ref float right, int sampleRate, float cutoffSemitones, float resonanceOffset)
    {
        if (Mode == Off)
        {
            return;
        }

        double cutoff = cutoffSemitones == 0 ? Cutoff : Cutoff * Math.Pow(2.0, cutoffSemitones / 12.0);
        cutoff = Math.Clamp(cutoff, 20.0, Math.Min(20000.0, sampleRate * 0.45));
        double g = Math.Tan(Math.PI * cutoff / sampleRate);
        double k = 2.0 - (1.96 * Math.Clamp(Resonance + resonanceOffset, 0f, 1f));
        double a1 = 1.0 / (1.0 + (g * (g + k)));
        double a2 = g * a1;
        double a3 = g * a2;
        left = Step(left, ref _l1, ref _l2, a1, a2, a3, k);
        right = Step(right, ref _r1, ref _r2, a1, a2, a3, k);
    }

    private float Step(float x, ref double ic1, ref double ic2, double a1, double a2, double a3, double k)
    {
        double v3 = x - ic2;
        double v1 = (a1 * ic1) + (a2 * v3);
        double v2 = ic2 + (a2 * ic1) + (a3 * v3);
        ic1 = (2 * v1) - ic1;
        ic2 = (2 * v2) - ic2;
        return Mode switch
        {
            0 => (float)v2,
            1 => (float)(x - (k * v1) - v2),
            _ => (float)v1,
        };
    }
}

/// <summary>
/// A stereo FX unit: Chorus, Delay, Reverb or none. In a channel it mixes the effect into the sound; as a global unit
/// (<see cref="Send"/>) it returns only the effect, at the Mix level.
/// </summary>
internal sealed class Effect
{
    public const int None = 3;

    private static readonly int[] CombLengths = [1116, 1188, 1277, 1356];
    private static readonly int[] AllpassLengths = [556, 441];
    private const int StereoSpread = 23;

    private readonly int _sampleRate;
    private float[]? _lineL, _lineR;
    private int _write;
    private float[][]? _combs;
    private readonly int[] _combPos = new int[8];
    private readonly float[] _combFilter = new float[8];
    private float[][]? _allpasses;
    private readonly int[] _allpassPos = new int[4];

    public Effect(int sampleRate)
    {
        _sampleRate = sampleRate;
    }

    public int Type { get; set; } = None;

    public float Parameter1 { get; set; } = 15f;

    public float Parameter2 { get; set; } = 3f;

    public float Mix { get; set; } = 0.5f;

    public bool Send { get; init; }

    public void Reset()
    {
        if (_lineL is not null)
        {
            Array.Clear(_lineL);
            Array.Clear(_lineR!);
        }

        foreach (float[] comb in _combs ?? [])
        {
            Array.Clear(comb);
        }

        foreach (float[] allpass in _allpasses ?? [])
        {
            Array.Clear(allpass);
        }

        Array.Clear(_combFilter);
    }

    // Buffers are made the first time an effect needs them: most channels never use all their slots.
    private void Prepare()
    {
        if (Type <= 1 && _lineL is null)
        {
            int lineLength = (int)(_sampleRate * 1.1) + 4; // up to 1 s delay plus modulation
            _lineL = new float[lineLength];
            _lineR = new float[lineLength];
        }

        if (Type == 2 && _combs is null)
        {
            double scale = _sampleRate / 44100.0;
            _combs = new float[8][];
            for (int i = 0; i < 8; i++)
            {
                _combs[i] = new float[(int)((CombLengths[i % 4] + (i >= 4 ? StereoSpread : 0)) * scale) + 1];
            }

            _allpasses = new float[4][];
            for (int i = 0; i < 4; i++)
            {
                _allpasses[i] = new float[(int)((AllpassLengths[i % 2] + (i >= 2 ? StereoSpread : 0)) * scale) + 1];
            }
        }
    }

    public void Process(ref float left, ref float right, float mixOffset = 0f)
    {
        if (Type == None)
        {
            if (Send)
            {
                left = right = 0f;
            }

            return;
        }

        Prepare();
        float mix = Math.Clamp(Mix + mixOffset, 0f, 1f);
        float wetL, wetR;
        switch (Type)
        {
            case 0:
            {
                // Chorus: the delay swings slowly (0.8 Hz) by ±Depth ms around Delay.
                float delayMs = Math.Clamp(Parameter1, 1f, 40f);
                float depthMs = Math.Clamp(Parameter2, 0f, 20f);
                _chorusPhase += 0.8 / _sampleRate;
                _chorusPhase -= Math.Floor(_chorusPhase);
                float swing = (float)Math.Sin(2 * Math.PI * _chorusPhase);
                float time = Math.Clamp(delayMs + (depthMs * swing), 0.5f, 60f) * _sampleRate / 1000f;
                Write(left, right);
                wetL = Read(_lineL!, time);
                wetR = Read(_lineR!, time);
                break;
            }

            case 1:
            {
                float time = Math.Clamp(Parameter1, 1f, 1000f) * _sampleRate / 1000f;
                float feedback = Math.Clamp(Parameter2, 0f, 0.95f);
                wetL = Read(_lineL!, time + 1);
                wetR = Read(_lineR!, time + 1);
                Write(left + (wetL * feedback), right + (wetR * feedback));
                break;
            }

            default:
            {
                float size = Math.Clamp(Parameter1, 0f, 1f);
                float decay = Math.Clamp(Parameter2, 0f, 1f);
                float feedback = 0.7f + (0.28f * decay);
                float input = (left + right) * 0.03f;
                wetL = 0f;
                wetR = 0f;
                for (int i = 0; i < 8; i++)
                {
                    float[] comb = _combs![i];
                    int length = Math.Max(1, (int)(comb.Length * (0.5f + (0.5f * size))));
                    int pos = _combPos[i] % length;
                    float output = comb[pos];
                    _combFilter[i] = (output * 0.8f) + (_combFilter[i] * 0.2f);
                    comb[pos] = input + (_combFilter[i] * feedback);
                    _combPos[i] = (pos + 1) % length;
                    if (i < 4)
                    {
                        wetL += output;
                    }
                    else
                    {
                        wetR += output;
                    }
                }

                for (int i = 0; i < 4; i++)
                {
                    float[] allpass = _allpasses![i];
                    int pos = _allpassPos[i];
                    float buffered = allpass[pos];
                    ref float signal = ref (i < 2 ? ref wetL : ref wetR);
                    float output = buffered - signal;
                    allpass[pos] = signal + (buffered * 0.5f);
                    signal = output;
                    _allpassPos[i] = (pos + 1) % allpass.Length;
                }

                break;
            }
        }

        if (Send)
        {
            left = wetL * mix;
            right = wetR * mix;
            return;
        }

        left = (left * (1f - mix)) + (wetL * mix);
        right = (right * (1f - mix)) + (wetR * mix);
    }

    private double _chorusPhase;

    private void Write(float left, float right)
    {
        _lineL![_write] = left;
        _lineR![_write] = right;
        _write = (_write + 1) % _lineL.Length;
    }

    // Reads the line 'delay' samples behind the most recent write, with linear interpolation.
    private float Read(float[] line, float delay)
    {
        double position = _write - 1 - delay;
        while (position < 0)
        {
            position += line.Length;
        }

        int a = (int)position;
        int b = (a + 1) % line.Length;
        float t = (float)(position - a);
        return line[a] + ((line[b] - line[a]) * t);
    }
}
