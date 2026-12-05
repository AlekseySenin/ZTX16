namespace ZTX16.Platform.Audio;

/// <summary>
/// The ZTX16 Audio Engine: the low-level audio hardware (eight identical channels, each with a sample or wavetable
/// source, two ADSRs, two LFOs, a filter and two FX slots; the mixer with one global filter and two global FX units;
/// master volume, safety limiter) and the PCM stream the host sends to its device.
/// </summary>
/// <remarks>
/// <para>
/// Threading: control calls run on the runtime thread. They are validated at once (an invalid argument
/// throws, which traps the cartridge) and queued; <see cref="Update"/> — the Audio Update phase of the tick —
/// applies the whole batch to the hardware under a lock, so a tick's changes take effect together.
/// <see cref="Render"/> runs on the host audio thread under the same lock. Reads return the state after the
/// last rendered audio.
/// </para>
/// <para>
/// Numeric values outside their documented range are clamped; non-finite values and bad channel or unit indices are
/// errors.
/// </para>
/// </remarks>
public sealed class AudioEngine
{
    /// <summary>Output channel count (interleaved stereo).</summary>
    public const int OutputChannels = 2;

    private readonly DiagnosticTone _diagnosticTone = new();
    private readonly AudioHardware _hardware;
    private readonly object _lock = new();
    private readonly List<Action<AudioHardware>> _pending = new();

    internal AudioEngine(int sampleRate)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(sampleRate, 8000);
        SampleRate = sampleRate;
        _hardware = new AudioHardware(sampleRate);
    }

    /// <summary>Output sample rate in Hz, as negotiated with the host device.</summary>
    public int SampleRate { get; }

    /// <summary>Host diagnostics: a sine test tone mixed into the output.</summary>
    internal DiagnosticTone DiagnosticTone => _diagnosticTone;

    // ---- Source ----

    /// <summary>Makes a channel play a built-in wavetable (0..5: sine, triangle, saw, reverse saw, square, noise).</summary>
    public void SetWaveform(int channel, int waveform)
    {
        Channel(channel);
        Range(waveform, 0, 5, "waveform");
        Queue(h => h.Channels[channel].UseBuiltIn(waveform));
    }

    /// <summary>Makes a channel play a sample (one-shot, whole sample).</summary>
    public void UseSample(int channel, sbyte[] pcm)
    {
        Channel(channel);
        Queue(h => h.Channels[channel].UseSample(pcm));
    }

    /// <summary>Makes a channel play a wavetable.</summary>
    public void UseWavetable(int channel, sbyte[] table)
    {
        Channel(channel);
        Queue(h => h.Channels[channel].UseWavetable(table));
    }

    /// <summary>Base frequency of a wavetable (0.01..20000 Hz).</summary>
    public void SetFrequency(int channel, float hz)
    {
        Channel(channel);
        double value = Math.Clamp(Finite(hz), AudioHardware.MinFrequency, AudioHardware.MaxFrequency);
        Queue(h => h.Channels[channel].Frequency = value);
    }

    /// <summary>Sample looping; end −1 = sample end. Start and end are clamped to the sample when it plays.</summary>
    public void SetSampleLoop(int channel, bool loop, int start, int end)
    {
        Channel(channel);
        if (start < 0 || end < -1 || (end >= 0 && end <= start))
        {
            throw new ArgumentOutOfRangeException(nameof(start), "Loop start must be ≥ 0 and loop end > start (or -1 for the sample end).");
        }

        Queue(h =>
        {
            Channel c = h.Channels[channel];
            (c.Loop, c.LoopStart, c.LoopEnd) = (loop, start, end);
        });
    }

    /// <summary>Sample playback rate multiplier (0..64).</summary>
    public void SetPlaybackRate(int channel, float rate)
    {
        Channel(channel);
        float value = Math.Clamp(Finite(rate), 0f, 64f);
        Queue(h => h.Channels[channel].PlaybackRate = value);
    }

    // ---- Levels and notes ----

    /// <summary>Base volume 0..1.</summary>
    public void SetVolume(int channel, float volume)
    {
        Channel(channel);
        float value = Math.Clamp(Finite(volume), 0f, 1f);
        Queue(h => h.Channels[channel].Volume = value);
    }

    /// <summary>Pan −1..1.</summary>
    public void SetPan(int channel, float pan)
    {
        Channel(channel);
        float value = Math.Clamp(Finite(pan), -1f, 1f);
        Queue(h => h.Channels[channel].Pan = value);
    }

    /// <summary>Starts or retriggers both ADSRs.</summary>
    public void NoteOn(int channel)
    {
        Channel(channel);
        Queue(h => h.Channels[channel].NoteOn());
    }

    /// <summary>Begins the release of both ADSRs.</summary>
    public void NoteOff(int channel)
    {
        Channel(channel);
        Queue(h => h.Channels[channel].NoteOff());
    }

    /// <summary>Silences at once.</summary>
    public void Stop(int channel)
    {
        Channel(channel);
        Queue(h => h.Channels[channel].StopNow());
    }

    // ---- Modulation ----

    /// <summary>ADSR 0 or 1: times (0..10 s; a release is at least 5 ms) and sustain level (0..1).</summary>
    public void SetAdsr(int channel, int adsr, float attack, float decay, float sustain, float release)
    {
        Channel(channel);
        Range(adsr, 0, AudioHardware.EnvelopeCount - 1, "ADSR");
        float a = Math.Clamp(Finite(attack), 0f, 10f), d = Math.Clamp(Finite(decay), 0f, 10f);
        float s = Math.Clamp(Finite(sustain), 0f, 1f), r = Math.Clamp(Finite(release), 0f, 10f);
        Queue(h =>
        {
            Envelope e = h.Channels[channel].Envelopes[adsr];
            (e.AttackTime, e.DecayTime, e.SustainLevel, e.ReleaseTime) = (a, d, s, r);
        });
    }

    /// <summary>
    /// How much ADSR 0 or 1 drives one destination (0..6): pitch or cutoff in semitones (±12), the others as factors
    /// (±1). Each destination has its own amount; 0 disconnects it.
    /// </summary>
    public void RouteAdsr(int channel, int adsr, int destination, float amount)
    {
        Channel(channel);
        Range(adsr, 0, AudioHardware.EnvelopeCount - 1, "ADSR");
        Range(destination, 0, Destination.Lfo2Rate - 1, "ADSR destination");
        float value = ClampAmount(destination, amount);
        Queue(h => h.Channels[channel].Envelopes[adsr].Amounts[destination] = value);
    }

    /// <summary>LFO 0 or 1 of a channel: waveform (0..4) and frequency (0.01..60 Hz).</summary>
    public void SetLfo(int channel, int lfo, int waveform, float hz)
    {
        Channel(channel);
        Range(lfo, 0, AudioHardware.LfoCount - 1, "LFO");
        Range(waveform, 0, 4, "LFO waveform");
        double value = Math.Clamp(Finite(hz), 0.01, 60.0);
        Queue(h => (h.Channels[channel].Lfos[lfo].Waveform, h.Channels[channel].Lfos[lfo].Frequency) = (waveform, value));
    }

    /// <summary>
    /// How much LFO 0 or 1 drives one destination, as <see cref="RouteAdsr"/>; LFO 0 may also drive LFO 1's rate (7)
    /// and depth (8).
    /// </summary>
    public void RouteLfo(int channel, int lfo, int destination, float amount)
    {
        Channel(channel);
        Range(lfo, 0, AudioHardware.LfoCount - 1, "LFO");
        Range(destination, 0, lfo == 0 ? Destination.Count - 1 : Destination.Lfo2Rate - 1, "LFO destination");
        float value = ClampAmount(destination, amount);
        Queue(h => h.Channels[channel].Lfos[lfo].Amounts[destination] = value);
    }

    // ---- Processing ----

    /// <summary>The channel's filter: mode (0..2, 3 off), cutoff (20..20000 Hz), resonance (0..1).</summary>
    public void SetFilter(int channel, int mode, float cutoff, float resonance)
    {
        Channel(channel);
        (int m, double c, float r) = FilterValues(mode, cutoff, resonance);
        Queue(h => ApplyFilter(h.Channels[channel].Filter, m, c, r));
    }

    /// <summary>FX slot 0 or 1 of a channel: type (0..2, 3 none) and parameters; changing the type clears its buffers.</summary>
    public void SetEffect(int channel, int slot, int type, float parameter1, float parameter2, float mix)
    {
        Channel(channel);
        Range(slot, 0, AudioHardware.EffectSlots - 1, "FX slot");
        (int t, float p1, float p2, float m) = EffectValues(type, parameter1, parameter2, mix);
        Queue(h => ApplyEffect(h.Channels[channel].Effects[slot], t, p1, p2, m));
    }

    /// <summary>The mixer's filter: same values as a channel's filter.</summary>
    public void SetGlobalFilter(int mode, float cutoff, float resonance)
    {
        (int m, double c, float r) = FilterValues(mode, cutoff, resonance);
        Queue(h => ApplyFilter(h.GlobalFilter, m, c, r));
    }

    /// <summary>Global FX unit 0 or 1: type, parameters and the level of what it returns to the mix.</summary>
    public void SetGlobalEffect(int fx, int type, float parameter1, float parameter2, float level)
    {
        Range(fx, 0, AudioHardware.EffectSlots - 1, "global FX unit");
        (int t, float p1, float p2, float m) = EffectValues(type, parameter1, parameter2, level);
        Queue(h => ApplyEffect(h.GlobalEffects[fx], t, p1, p2, m));
    }

    // ---- Mixer ----

    /// <summary>Finalizing mixer volume 0..1.</summary>
    public void SetMixerVolume(int channel, float volume)
    {
        Channel(channel);
        float value = Math.Clamp(Finite(volume), 0f, 1f);
        Queue(h => h.Channels[channel].MixerVolume = value);
    }

    /// <summary>Mutes or unmutes.</summary>
    public void SetMuted(int channel, bool muted)
    {
        Channel(channel);
        Queue(h => h.Channels[channel].Muted = muted);
    }

    /// <summary>Whether the channel passes through the mixer's global filter.</summary>
    public void SetFilterSend(int channel, bool on)
    {
        Channel(channel);
        Queue(h => h.Channels[channel].FilterSend = on);
    }

    /// <summary>How much (0..1) of the channel goes to global FX unit 0 or 1.</summary>
    public void SetEffectSend(int channel, int fx, float amount)
    {
        Channel(channel);
        Range(fx, 0, AudioHardware.EffectSlots - 1, "global FX unit");
        float value = Math.Clamp(Finite(amount), 0f, 1f);
        Queue(h => h.Channels[channel].EffectSends[fx] = value);
    }

    /// <summary>Master volume 0..1.</summary>
    public void SetMasterVolume(float volume)
    {
        float value = Math.Clamp(Finite(volume), 0f, 1f);
        Queue(h => h.MasterVolume = value);
    }

    private static (int, double, float) FilterValues(int mode, float cutoff, float resonance)
    {
        Range(mode, 0, Filter.Off, "filter mode");
        return (mode, Math.Clamp(Finite(cutoff), 20f, 20000f), Math.Clamp(Finite(resonance), 0f, 1f));
    }

    private static void ApplyFilter(Filter f, int mode, double cutoff, float resonance)
    {
        if (f.Mode != mode)
        {
            f.Reset();
        }

        (f.Mode, f.Cutoff, f.Resonance) = (mode, cutoff, resonance);
    }

    private static (int, float, float, float) EffectValues(int type, float parameter1, float parameter2, float mix)
    {
        Range(type, 0, Effect.None, "effect type");
        (float lo1, float hi1, float lo2, float hi2) = type switch
        {
            0 => (1f, 40f, 0f, 20f),
            1 => (1f, 1000f, 0f, 0.95f),
            _ => (0f, 1f, 0f, 1f),
        };
        return (type, Math.Clamp(Finite(parameter1), lo1, hi1), Math.Clamp(Finite(parameter2), lo2, hi2), Math.Clamp(Finite(mix), 0f, 1f));
    }

    private static void ApplyEffect(Effect e, int type, float p1, float p2, float mix)
    {
        if (e.Type != type)
        {
            e.Reset();
        }

        (e.Type, e.Parameter1, e.Parameter2, e.Mix) = (type, p1, p2, mix);
    }

    // ---- Readback ----

    /// <summary>Voice state (0 Idle, 1 Attack, 2 Decay, 3 Sustain, 4 Release): that of ADSR 0.</summary>
    public int GetChannelState(int channel)
    {
        Channel(channel);
        lock (_lock)
        {
            return _hardware.Channels[channel].State;
        }
    }

    /// <summary>Effective frequency (Hz) or playback rate.</summary>
    public float GetEffectivePitch(int channel)
    {
        Channel(channel);
        lock (_lock)
        {
            return _hardware.Channels[channel].EffectivePitch;
        }
    }

    /// <summary>Effective volume after modulation.</summary>
    public float GetEffectiveVolume(int channel)
    {
        Channel(channel);
        lock (_lock)
        {
            return _hardware.Channels[channel].EffectiveVolume;
        }
    }

    /// <summary>Current output of a channel's LFO.</summary>
    public float GetLfoValue(int channel, int lfo)
    {
        Channel(channel);
        Range(lfo, 0, AudioHardware.LfoCount - 1, "LFO");
        lock (_lock)
        {
            return _hardware.Channels[channel].Lfos[lfo].Value;
        }
    }

    /// <summary>Current output of a channel's ADSR.</summary>
    public float GetAdsrValue(int channel, int adsr)
    {
        Channel(channel);
        Range(adsr, 0, AudioHardware.EnvelopeCount - 1, "ADSR");
        lock (_lock)
        {
            return _hardware.Channels[channel].Envelopes[adsr].Value;
        }
    }

    /// <summary>Audio Update phase of the tick: applies the tick's queued changes together.</summary>
    internal void Update()
    {
        if (_pending.Count == 0)
        {
            return;
        }

        lock (_lock)
        {
            foreach (Action<AudioHardware> change in _pending)
            {
                change(_hardware);
            }
        }

        _pending.Clear();
    }

    /// <summary>
    /// Renders interleaved stereo float samples in -1..1. Called from the audio thread.
    /// </summary>
    internal void Render(Span<float> interleaved)
    {
        lock (_lock)
        {
            _hardware.Render(interleaved);
        }

        _diagnosticTone.MixInto(interleaved, SampleRate);
    }

    private void Queue(Action<AudioHardware> change) => _pending.Add(change);

    private static void Channel(int channel) => Range(channel, 0, AudioHardware.ChannelCount - 1, "channel");

    private static void Range(int value, int min, int max, string what)
    {
        if (value < min || value > max)
        {
            throw new ArgumentOutOfRangeException(what, value, $"The {what} must be {min}..{max}.");
        }
    }

    private static float Finite(float value) =>
        float.IsFinite(value) ? value : throw new ArgumentException("Audio values must be finite numbers.");

    private static float ClampAmount(int destination, float amount) => Math.Clamp(Finite(amount), -Destination.Limit(destination), Destination.Limit(destination));
}

/// <summary>Sine test tone for verifying the host audio path. Not part of the platform API.</summary>
internal sealed class DiagnosticTone
{
    private volatile bool _enabled;
    private volatile float _frequency = 440f;
    private volatile float _volume = 0.15f;
    private double _phase;

    public bool Enabled
    {
        get => _enabled;
        set => _enabled = value;
    }

    public float Frequency
    {
        get => _frequency;
        set => _frequency = Math.Clamp(value, 20f, 20000f);
    }

    public float Volume
    {
        get => _volume;
        set => _volume = Math.Clamp(value, 0f, 1f);
    }

    public void MixInto(Span<float> interleaved, int sampleRate)
    {
        if (!_enabled)
        {
            return;
        }

        double step = 2.0 * Math.PI * _frequency / sampleRate;
        float volume = _volume;
        for (int i = 0; i + 1 < interleaved.Length; i += AudioEngine.OutputChannels)
        {
            float sample = (float)Math.Sin(_phase) * volume;
            interleaved[i] += sample;
            interleaved[i + 1] += sample;
            _phase += step;
            if (_phase >= 2.0 * Math.PI)
            {
                _phase -= 2.0 * Math.PI;
            }
        }
    }
}
