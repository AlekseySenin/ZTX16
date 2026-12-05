namespace ZTX16;

/// <summary>A built-in wavetable: 64-sample cycles every channel can play without a Wavetable resource.</summary>
public enum Waveform
{
    /// <summary>Sine.</summary>
    Sine = 0,

    /// <summary>Triangle.</summary>
    Triangle = 1,

    /// <summary>Rising saw.</summary>
    Saw = 2,

    /// <summary>Falling saw.</summary>
    ReverseSaw = 3,

    /// <summary>Square (50% duty; there is no pulse width).</summary>
    Square = 4,

    /// <summary>Noise: a new random cycle each time the cycle ends.</summary>
    Noise = 5,
}

/// <summary>Waveform of a channel LFO.</summary>
public enum LfoWaveform
{
    /// <summary>Triangle.</summary>
    Triangle = 0,

    /// <summary>Rising saw.</summary>
    Saw = 1,

    /// <summary>Falling saw.</summary>
    ReverseSaw = 2,

    /// <summary>Square.</summary>
    Square = 3,

    /// <summary>Sine.</summary>
    Sine = 4,
}

/// <summary>What an ADSR or LFO drives. Each source has its own amount for every destination.</summary>
public enum ModulationDestination
{
    /// <summary>Frequency (wavetable) or Playback Rate (sample). Amount in semitones, ±12.</summary>
    Pitch = 0,

    /// <summary>Volume. Amount is a factor: −1..1.</summary>
    Volume = 1,

    /// <summary>The cutoff of the channel's filter. Amount in semitones, ±12.</summary>
    Cutoff = 2,

    /// <summary>Pan. Amount −1..1, added.</summary>
    Pan = 3,

    /// <summary>The resonance of the channel's filter. Amount −1..1, added.</summary>
    Resonance = 4,

    /// <summary>The mix of FX slot 0. Amount −1..1, added.</summary>
    Effect1Mix = 5,

    /// <summary>The mix of FX slot 1. Amount −1..1, added.</summary>
    Effect2Mix = 6,

    /// <summary>The speed of LFO 1 (only LFO 0 can drive it). Amount −1..1: the rate is multiplied by 1 + amount × LFO 0.</summary>
    Lfo2Rate = 7,

    /// <summary>The depth of LFO 1 (only LFO 0 can drive it). Amount −1..1: LFO 1 is multiplied by 1 + amount × LFO 0.</summary>
    Lfo2Depth = 8,
}

/// <summary>What a channel plays.</summary>
public enum ChannelState
{
    /// <summary>Silent.</summary>
    Idle = 0,

    /// <summary>ADSR attack.</summary>
    Attack = 1,

    /// <summary>ADSR decay.</summary>
    Decay = 2,

    /// <summary>ADSR sustain.</summary>
    Sustain = 3,

    /// <summary>ADSR release.</summary>
    Release = 4,
}

/// <summary>Filter mode.</summary>
public enum FilterMode
{
    /// <summary>Low-pass.</summary>
    LowPass = 0,

    /// <summary>High-pass.</summary>
    HighPass = 1,

    /// <summary>Band-pass.</summary>
    BandPass = 2,

    /// <summary>The filter lets everything through.</summary>
    Off = 3,
}

/// <summary>What an FX slot or global FX unit does.</summary>
public enum EffectType
{
    /// <summary>Chorus: Delay (1..40 ms), Depth (0..20 ms), Mix (0..1).</summary>
    Chorus = 0,

    /// <summary>Delay: Time (1..1000 ms), Feedback (0..0.95), Mix (0..1).</summary>
    Delay = 1,

    /// <summary>Reverb: Size (0..1), Decay (0..1), Mix (0..1).</summary>
    Reverb = 2,

    /// <summary>Nothing.</summary>
    None = 3,
}
