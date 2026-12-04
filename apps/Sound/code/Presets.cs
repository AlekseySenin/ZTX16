using ZTX16;
using ZTX16.Collections;

namespace ZTX16Sound;

/// <summary>
/// Built-in presets: ready sounds (built-in waves, so they need no samples) and loops that use them. Adding a preset
/// copies it into the project under a free name; a loop brings its sound along if the project lacks it.
/// </summary>
public static class Presets
{
    private static readonly string[] Sounds = { "bass", "lead", "pad", "pluck", "bell", "organ", "wobble", "kick", "snare", "hihat" };

    // Loops: name, sound, bars, then notes as "pitch start length" (ticks of a 4/4 bar of 16).
    private static readonly string[] Loops =
    {
        "drums kick|kick|1|36 0 2 36 4 2 36 8 2 36 12 2",
        "drums snare|snare|1|50 4 2 50 12 2",
        "drums hihat|hihat|1|78 0 1 78 2 1 78 4 1 78 6 1 78 8 1 78 10 1 78 12 1 78 14 1",
        "bass line|bass|2|33 0 3 33 4 2 45 6 2 33 8 3 31 12 2 31 14 2 29 16 3 29 20 2 41 22 2 29 24 3 31 28 2 35 30 2",
        "arpeggio|pluck|1|57 0 2 60 2 2 64 4 2 69 6 2 64 8 2 60 10 2 57 12 2 52 14 2",
        "pad chords|pad|2|57 0 16 53 16 16",
        "melody|lead|2|76 0 4 74 4 2 72 6 2 74 8 6 69 16 4 72 20 4 71 24 8",
        "bells|bell|2|84 0 4 79 6 2 76 8 4 79 16 4 72 24 8",
        "wobble bass|wobble|2|33 0 8 31 8 8 29 16 8 28 24 8",
    };

    public static int SoundCount => Sounds.Length;

    public static int LoopCount => Loops.Length;

    public static string SoundName(int i) => Sounds[i];

    public static string LoopName(int i) => Strings.Split(Loops[i], '|')[0];

    /// <summary>Adds sound preset <paramref name="index"/> to the project.</summary>
    public static Patch AddSound(Library library, int index)
    {
        Patch p = Sound(index);
        p.Name = library.Taken(3, Sounds[index]) ? library.FreeName(3, Sounds[index]) : Sounds[index];
        p.Touch();
        library.Patches.Add(p);
        return p;
    }

    /// <summary>Adds loop preset <paramref name="index"/> to the project, and its sound if the project has none of that name.</summary>
    public static Pattern AddLoop(Library library, int index)
    {
        List<string> parts = Strings.Split(Loops[index], '|');
        string sound = parts[1];
        if (library.FindPatch(sound) == null)
        {
            for (int i = 0; i < Sounds.Length; i++)
            {
                if (Sounds[i] == sound)
                {
                    AddSound(library, i);
                }
            }
        }

        var p = new Pattern();
        string stem = Strings.Replace(parts[0], " ", "_");
        p.Name = library.Taken(4, stem) ? library.FreeName(4, stem) : stem;
        p.Patch = sound;
        int bars;
        Strings.TryParseInt(parts[2], out bars);
        p.Length = bars * p.BarTicks;
        p.Color = 11 + ((library.Patterns.Count * 3) % 13);
        List<string> numbers = Strings.Words(parts[3]);
        for (int i = 0; i + 2 < numbers.Count; i += 3)
        {
            int pitch, start, length;
            Strings.TryParseInt(numbers[i], out pitch);
            Strings.TryParseInt(numbers[i + 1], out start);
            Strings.TryParseInt(numbers[i + 2], out length);
            p.Place(start, length, pitch, 1f);
        }

        p.Touch();
        library.Patterns.Add(p);
        return p;
    }

    private static Patch Sound(int index)
    {
        var p = new Patch();
        if (index == 0)
        {
            // Bass: a saw through a low-pass that ADSR 2 opens at each note.
            Wave(p, 2, 0.45f);
            Env(p, 0, 0f, 0.3f, 0.6f, 0.08f, Patch.TargetVolume, 1f);
            Env(p, 1, 0f, 0.18f, 0f, 0f, Patch.TargetCutoff, 12f);
            Filter(p, 0, 400f, 0.3f);
        }
        else if (index == 1)
        {
            // Lead: a square with vibrato and an echo.
            Wave(p, 4, 0.3f);
            Env(p, 0, 0.01f, 0.1f, 0.8f, 0.15f, Patch.TargetVolume, 1f);
            Lfo(p, 0, 4, 5.5f, Patch.TargetPitch, 0.25f);
            Fx(p, 0, 1, 280f, 0.35f, 0.25f);
        }
        else if (index == 2)
        {
            // Pad: a slow triangle, a moving filter, chorus and reverb.
            Wave(p, 1, 0.35f);
            Env(p, 0, 0.6f, 0.5f, 0.8f, 1.2f, Patch.TargetVolume, 1f);
            Lfo(p, 0, 0, 0.3f, Patch.TargetCutoff, 4f);
            Filter(p, 0, 1800f, 0.2f);
            Fx(p, 0, 0, 15f, 4f, 0.5f);
            Fx(p, 1, 2, 0.8f, 0.6f, 0.4f);
        }
        else if (index == 3)
        {
            // Pluck: a short saw whose filter closes quickly.
            Wave(p, 2, 0.35f);
            Env(p, 0, 0f, 0.25f, 0f, 0.2f, Patch.TargetVolume, 1f);
            Env(p, 1, 0f, 0.12f, 0f, 0f, Patch.TargetCutoff, 12f);
            Filter(p, 0, 900f, 0.4f);
        }
        else if (index == 4)
        {
            // Bell: a sine that rings out in a reverb.
            Wave(p, 0, 0.4f);
            Env(p, 0, 0f, 1.2f, 0f, 1.2f, Patch.TargetVolume, 1f);
            Fx(p, 0, 2, 0.7f, 0.7f, 0.35f);
        }
        else if (index == 5)
        {
            // Organ: a softened square with chorus.
            Wave(p, 4, 0.25f);
            Env(p, 0, 0.01f, 0f, 1f, 0.08f, Patch.TargetVolume, 1f);
            Filter(p, 0, 2500f, 0f);
            Fx(p, 0, 0, 12f, 3f, 0.4f);
        }
        else if (index == 6)
        {
            // Wobble: an LFO swings the filter of a saw.
            Wave(p, 2, 0.35f);
            Env(p, 0, 0f, 0f, 1f, 0.1f, Patch.TargetVolume, 1f);
            Lfo(p, 0, 4, 4f, Patch.TargetCutoff, 12f);
            Filter(p, 0, 600f, 0.6f);
        }
        else if (index == 7)
        {
            // Kick: a sine that drops an octave fast.
            Wave(p, 0, 0.8f);
            Env(p, 0, 0f, 0.25f, 0f, 0.05f, Patch.TargetVolume, 1f);
            Env(p, 1, 0f, 0.08f, 0f, 0f, Patch.TargetPitch, 12f);
        }
        else if (index == 8)
        {
            // Snare: a short burst of noise without the lows.
            Wave(p, 5, 0.45f);
            Env(p, 0, 0f, 0.15f, 0f, 0.05f, Patch.TargetVolume, 1f);
            Filter(p, 1, 1200f, 0.2f);
        }
        else
        {
            // Hi-hat: a very short, high noise.
            Wave(p, 5, 0.25f);
            Env(p, 0, 0f, 0.05f, 0f, 0.02f, Patch.TargetVolume, 1f);
            Filter(p, 1, 6000f, 0.1f);
        }

        return p;
    }

    private static void Wave(Patch p, int waveform, float volume)
    {
        p.Source = Patch.BuiltIn;
        p.Waveform = waveform;
        p.Volume = volume;
    }

    private static void Env(Patch p, int e, float a, float d, float s, float r, int target, float amount)
    {
        p.Env[e * 5] = a;
        p.Env[(e * 5) + 1] = d;
        p.Env[(e * 5) + 2] = s;
        p.Env[(e * 5) + 3] = r;
        p.Env[(e * 5) + 4] = amount;
        p.EnvTarget[e] = target;
    }

    private static void Lfo(Patch p, int l, int wave, float hz, int target, float amount)
    {
        p.LfoWave[l] = wave;
        p.LfoHz[l] = hz;
        p.LfoTarget[l] = target;
        p.LfoAmount[l] = amount;
    }

    private static void Filter(Patch p, int mode, float cutoff, float resonance)
    {
        p.FilterMode = mode;
        p.Cutoff = cutoff;
        p.Resonance = resonance;
    }

    private static void Fx(Patch p, int slot, int type, float v1, float v2, float mix)
    {
        p.FxType[slot] = type;
        p.Fx[slot * 3] = v1;
        p.Fx[(slot * 3) + 1] = v2;
        p.Fx[(slot * 3) + 2] = mix;
    }
}
