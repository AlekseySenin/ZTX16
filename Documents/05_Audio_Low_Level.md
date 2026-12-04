# ZTX16 — Low-Level Audio API

## Hardware model

Exactly eight persistent physical audio channels, all of the same kind.

Channels are fixed hardware resources. They are not dynamically allocated or destroyed.

Every channel has its own:

- source (a sample or a wavetable);
- two ADSRs;
- two LFOs;
- filter;
- two FX slots;
- volume, pan, mixer volume and mute.

The mixer adds shared units after the channels:

- one global filter;
- two global FX units;
- master volume and a safety limiter.

## Sources

A channel plays a Sample or a Wavetable. Any channel can play either.

Sample:

- mono;
- 44.1 kHz;
- 8-bit PCM;
- one-shot or loop;
- loop start/end;
- Playback Rate multiplier, nominal 1.0.

Wavetable:

- single cycle;
- exactly 64 PCM samples;
- 8-bit PCM;
- cyclic playback;
- frequency 0.01 Hz–20 kHz.

Built-in wavetables are always available without a resource: Sine, Triangle, Saw, Reverse Saw, Square and Noise.
Noise is a built-in table that gets new random values every cycle.

A sample reaching its physical end becomes Idle. A wavetable has no natural end.

Common channel controls:

- Frequency (wavetable) or Playback Rate (sample)
- Volume
- Pan
- NoteOn
- NoteOff
- Stop
- Mute/Unmute
- Mixer Volume

## ADSR

Every channel owns two ADSRs: ADSR 1 and ADSR 2.

ADSR stages:

- Attack
- Decay
- Sustain
- Release

An ADSR is a modulation source, not only a volume envelope. Each ADSR drives one destination with its own amount.

Defaults: ADSR 1 drives Volume with amount 1; ADSR 2 drives nothing (amount 0).

NoteOn starts both ADSRs. NoteOff releases both. ADSR 1 decides the voice state: the channel becomes Idle when
ADSR 1 finishes its release.

## LFO

Every channel owns two LFOs: LFO 1 and LFO 2.

Waveforms:

- Triangle
- Saw
- Reverse Saw
- Square
- Sine

Frequency range: 0.01–60 Hz.

LFOs run continuously. NoteOn and NoteOff do not restart them.

Each LFO drives one destination with its own amount.

## Modulation destinations and limits

ADSRs and LFOs can drive:

- Pitch — amount in semitones, at most ±12 (one octave);
- Volume — amount as a factor, −1..1;
- Cutoff of the channel's filter — amount in semitones, at most ±12 (one octave).

Larger amounts are clamped to these limits.

## Modulation order

For a modulated parameter, hardware order is fixed:

Base → LFO 1 → LFO 2 → ADSR 1 → ADSR 2 → Final Value

The developer cannot reorder these sources.

## Channel filter and FX slots

The channel filter supports:

- Low-pass
- High-pass
- Band-pass
- Off (default)
- Cutoff
- Resonance

Each FX slot can be one of:

- Chorus: Delay, Depth, Mix
- Delay: Time, Feedback, Mix
- Reverb: Size, Decay, Mix
- None (default)

Order inside a channel: filter, then FX slot 1, then FX slot 2.

## Mixer

Every channel has:

- a Mixer Volume (after its own processing);
- Mute;
- a Filter Send switch: on means the channel passes through the global filter;
- two Effect Sends (0..1): how much of the channel goes to global FX unit 1 and 2.

The global filter has the same modes and values as a channel filter.

Global FX units have the same types as FX slots. They return only the effect (wet signal); their Mix value is the
level the effect comes back at.

There is no Audio Bus/Mixer Group hierarchy beyond this.

## Signal path

Conceptually:

Channel source → ADSRs/volume/pan → channel filter → FX slot 1 → FX slot 2 → Mixer Volume → Mute →

- channels with the Filter Send on → global filter → mix;
- the others → mix directly;
- each channel × Effect Send 1 → global FX 1 → mix;
- each channel × Effect Send 2 → global FX 2 → mix.

Mix → Master Volume → Safety Limiter → Output

## Effective values

For modulated parameters, the low-level API exposes read-only Effective Values: effective pitch and volume of a
channel, and the current output of each of its LFOs and ADSRs.

Effective Value never becomes Base Value.

## Voice state

NoteOn starts/retriggers Attack.

NoteOff begins Release.

Stop terminates immediately without Release.

A channel becomes Idle after ADSR 1's Release completes.

High-level allocation policy is not part of this low-level API.
