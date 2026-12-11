using ZTX16;
using ZTX16.Authoring;
using ZTX16.Collections;

namespace ZTX16Sound;

/// <summary>
/// Built-in presets: ready sounds, a drum kit and loops. Sounds on built-in waves need nothing else; sounds on samples
/// (drums, piano, guitar, bass, strings) bring their sample, made by the platform, into the project. Adding a preset
/// copies it into the project under a free name; a loop brings its sounds along if the project lacks them.
/// </summary>
public static class Presets
{
    private static readonly string[] Sounds =
    {
        "kick", "snare", "clap", "hihat", "openhat", "tom", "crash", "rim", "piano", "guitar", "bass", "strings",
        "synbass", "lead", "pad", "pluck", "bell", "organ", "wobble",
        "epiano", "eguitar", "flute", "brass", "marimba", "choir",
        // made from the ready samples
        "fingerbass", "pickbass", "rockbass", "vibes", "softpiano", "choirpad",
        // made from built-in waves
        "subbass", "acidbass", "squarebass", "reesebass", "chiplead", "supersaw", "brasssynth",
        // made from wavetables (drawn 64-step waves)
        "glasstab", "hollowtab", "pulsetab", "vocaltab", "drawbar",
        "jump", "coin", "laser", "explosion", "hit", "powerup", "blip", "step", "alarm", "scream",
    };

    /// <summary>The sampled instruments every new project gets.</summary>
    public static readonly string[] Instruments = { "piano", "epiano", "guitar", "eguitar", "bass", "strings", "flute", "brass", "marimba", "choir" };

    /// <summary>The sound effects every new project gets ("scream" is a made-up scream in the style of the film one).</summary>
    public static readonly string[] Effects = { "jump", "coin", "laser", "explosion", "hit", "powerup", "blip", "step", "alarm", "scream" };

    /// <summary>Puts the instruments and sound effects (sounds with their samples) into a project.</summary>
    public static void Seed(Library library)
    {
        for (int i = 0; i < Instruments.Length; i++)
        {
            EnsureSound(library, Instruments[i]);
        }

        for (int i = 0; i < Effects.Length; i++)
        {
            EnsureSound(library, Effects[i]);
        }
    }

    // The drum kit: its sounds in track order.
    private static readonly string[] Drums = { "kick", "snare", "hihat", "openhat", "clap", "tom", "crash", "rim" };
    private static readonly float[] DrumVolumes = { 1f, 0.8f, 0.5f, 0.5f, 0.7f, 0.8f, 0.6f, 0.6f };

    // Loops: name, sound, bars, then notes as "pitch start length" (ticks of a 4/4 bar of 16). A sound "drums" makes a
    // sequencer pattern of the drum kit, the pitch being the track number.
    private static readonly string[] Loops =
    {
        "drum beat|drums|1|0 0 1 2 2 1 1 4 1 2 6 1 0 8 1 0 10 1 1 12 1 3 14 1",
        "four on the floor|drums|1|0 0 1 3 2 1 0 4 1 3 6 1 0 8 1 3 10 1 0 12 1 3 14 1",
        "bass line|bass|2|36 0 3 36 4 2 48 6 2 36 8 3 34 12 2 34 14 2 32 16 3 32 20 2 44 22 2 32 24 3 34 28 2 38 30 2",
        "piano chords|piano|2|57 0 8 60 8 8 53 16 8 55 24 8",
        "guitar riff|guitar|1|52 0 2 55 2 2 57 4 4 55 8 2 52 10 2 50 12 4",
        "arpeggio|pluck|1|57 0 2 60 2 2 64 4 2 69 6 2 64 8 2 60 10 2 57 12 2 52 14 2",
        "pad|strings|2|57 0 16 53 16 16",
        "melody|lead|2|76 0 4 74 4 2 72 6 2 74 8 6 69 16 4 72 20 4 71 24 8",
        "synth bass|synbass|2|33 0 3 33 4 2 45 6 2 33 8 3 31 12 2 31 14 2 29 16 3 29 20 2 41 22 2 29 24 3 31 28 2 35 30 2",
        "wobble bass|wobble|2|33 0 8 31 8 8 29 16 8 28 24 8",
    };

    public static int SoundCount => Sounds.Length;

    public static int LoopCount => Loops.Length;

    public static string SoundName(int i) => Sounds[i];

    public const int OnWave = 0, OnSample = 1, OnTable = 2;

    /// <summary>What a sound template plays: a built-in wave, a sample or a wavetable.</summary>
    public static int Category(int i) => IsTable(Sounds[i]) ? OnTable : SampleOf(Sounds[i]).Length > 0 ? OnSample : OnWave;

    private static bool IsTable(string name) => name == "glasstab" || name == "hollowtab" || name == "pulsetab" || name == "vocaltab" || name == "drawbar";

    /// <summary>A template's wavetable in the project (made if missing). Returns its name.</summary>
    public static string EnsureTable(Library library, string name)
    {
        if (library.FindWave(true, name) != null)
        {
            return name;
        }

        var w = new Wave();
        w.Name = name;
        w.Table = true;
        w.Loaded = true;
        w.Data = new byte[64];
        for (int i = 0; i < 64; i++)
        {
            float t = i / 64f;
            // Sums of sines: each template is its own mix of overtones.
            float v = name == "glasstab" ? (Sine(t) * 0.6f) + (Sine(Turn(i, 3)) * 0.3f) + (Sine(Turn(i, 5)) * 0.2f)
                : name == "hollowtab" ? (Sine(t) * 0.7f) + (Sine(Turn(i, 2)) * 0.35f) + (Sine(Turn(i, 4)) * 0.15f)
                : name == "pulsetab" ? (i < 16 ? 0.9f : -0.3f)
                : name == "vocaltab" ? (Sine(t) * 0.5f) + (Sine(Turn(i, 5)) * 0.45f) + (Sine(Turn(i, 6)) * 0.25f)
                : (Sine(t) * 0.45f) + (Sine(Turn(i, 2)) * 0.3f) + (Sine(Turn(i, 3)) * 0.2f) + (Sine(Turn(i, 4)) * 0.15f) + (Sine(Turn(i, 8)) * 0.1f);
            w.Data[i] = (byte)(128 + (int)(Util.ClampF(v, -1f, 1f) * 127f));
        }

        w.Touch();
        library.Waves.Add(w);
        return name;
    }

    // Step i of overtone n, as a part of a turn.
    private static float Turn(int i, int n) => ((i * n) % 64) / 64f;

    private static float Sine(float turn)
    {
        bool second = turn >= 0.5f;
        float t = (second ? turn - 0.5f : turn) * 2f;
        float q = t * (1f - t);
        float v = 16f * q / (5f - (4f * q));
        return second ? -v : v;
    }

    public static string LoopName(int i) => Strings.Split(Loops[i], '|')[0];

    /// <summary>The names of the built-in kits.</summary>
    public static readonly string[] Kits = { "drums" };

    /// <summary>The ready-made samples the platform makes.</summary>
    public static readonly string[] Samples =
    {
        "kick", "snare", "clap", "hihat", "openhat", "tom", "crash", "rim",
        "piano", "epiano", "guitar", "eguitar", "bass", "strings", "flute", "brass", "marimba", "choir",
        "jump", "coin", "laser", "explosion", "hit", "powerup", "blip", "step", "alarm", "scream",
    };

    /// <summary>The ready sample a sound template plays ("" for a sound on a built-in wave).</summary>
    public static string SampleOf(string name)
    {
        if (name == "fingerbass") return "bass";
        if (name == "pickbass") return "guitar";
        if (name == "rockbass") return "eguitar";
        if (name == "vibes") return "marimba";
        if (name == "softpiano") return "piano";
        if (name == "choirpad") return "choir";
        return IsSample(name) ? name : "";
    }

    /// <summary>The note a ready sample plays as recorded.</summary>
    public static int BaseNoteOf(string sample) => sample == "guitar" || sample == "eguitar" ? 48 : sample == "bass" ? 36 : 60;

    private static bool IsEffect(string name)
    {
        for (int i = 0; i < Effects.Length; i++)
        {
            if (Effects[i] == name)
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsSample(string name)
    {
        for (int i = 0; i < Samples.Length; i++)
        {
            if (Samples[i] == name)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Adds sound preset <paramref name="index"/> to the project (and its sample, if it has none of that name).</summary>
    public static Patch AddSound(Library library, int index)
    {
        string name = Sounds[index];
        Patch p = Sound(name);
        if (p.Source == Patch.Sample)
        {
            p.Resource = EnsureSample(library, SampleOf(name));
        }
        else if (p.Source == Patch.Table)
        {
            p.Resource = EnsureTable(library, name);
        }

        p.Name = library.Taken(3, name) ? library.FreeName(3, name) : name;
        p.Touch();
        library.Patches.Add(p);
        return p;
    }

    /// <summary>The project's sound of that name; a preset of that name is added if there is none.</summary>
    public static Patch? EnsureSound(Library library, string name)
    {
        Patch? found = library.FindPatch(name);
        for (int i = 0; i < Sounds.Length && found == null; i++)
        {
            if (Sounds[i] == name)
            {
                found = AddSound(library, i);
            }
        }

        return found;
    }

    /// <summary>A ready-made sample in the project; made if the project has none of that name. Returns its name.</summary>
    public static string EnsureSample(Library library, string name)
    {
        if (library.FindWave(false, name) != null)
        {
            return name;
        }

        var w = new Wave();
        w.Name = name;
        w.Data = ZTX16.Authoring.Sounds.MakeSample(name) ?? new byte[0];
        w.Loaded = true;
        w.Touch();
        library.Waves.Add(w);
        return name;
    }

    /// <summary>A built-in kit (its sounds are added to the project if missing), or null.</summary>
    public static Kit? BuiltInKit(Library library, string name)
    {
        if (name != "drums")
        {
            return null;
        }

        var kit = new Kit();
        kit.Name = name;
        for (int i = 0; i < Drums.Length; i++)
        {
            EnsureSound(library, Drums[i]);
            var t = new KitTrack();
            t.Patch = Drums[i];
            t.Pitch = 60;
            t.Volume = DrumVolumes[i];
            kit.Tracks.Add(t);
        }

        return kit;
    }

    /// <summary>Adds loop preset <paramref name="index"/> to the project, with the sounds it needs.</summary>
    public static Pattern AddLoop(Library library, int index)
    {
        List<string> parts = Strings.Split(Loops[index], '|');
        string sound = parts[1];
        bool drums = sound == "drums";
        Kit? kit = drums ? BuiltInKit(library, "drums") : null;
        if (!drums)
        {
            EnsureSound(library, sound);
        }

        var p = new Pattern();
        string stem = Strings.Replace(parts[0], " ", "_");
        p.Name = library.Taken(4, stem) ? library.FreeName(4, stem) : stem;
        p.Patch = kit != null ? kit.Tracks[0].Patch : sound;
        int bars;
        Strings.TryParseInt(parts[2], out bars);
        p.Length = bars * p.BarTicks;
        p.Color = drums ? 8 : 11 + ((library.Patterns.Count * 3) % 13);
        for (int i = 0; kit != null && i < kit.Tracks.Count; i++)
        {
            p.Tracks.Add(kit.Tracks[i].Copy());
        }

        List<string> numbers = Strings.Words(parts[3]);
        for (int i = 0; i + 2 < numbers.Count; i += 3)
        {
            int pitch, start, length;
            Strings.TryParseInt(numbers[i], out pitch);
            Strings.TryParseInt(numbers[i + 1], out start);
            Strings.TryParseInt(numbers[i + 2], out length);
            if (kit != null)
            {
                KitTrack t = kit.Tracks[pitch];
                p.PlaceWith(t.Patch, start, length, t.Pitch, t.Volume);
            }
            else
            {
                p.Place(start, length, pitch, 1f);
            }
        }

        if (kit != null)
        {
            p.Choke();
        }

        p.Touch();
        library.Patterns.Add(p);
        return p;
    }

    private static Patch Sound(string name)
    {
        string sample = SampleOf(name);
        if (sample.Length > 0)
        {
            Patch p = SampleSound(sample);
            Variant(p, name);
            return p;
        }

        if (IsTable(name))
        {
            return TableSound(name);
        }

        return WaveSound(name);
    }

    private static Patch TableSound(string name)
    {
        var p = new Patch();
        p.Source = Patch.Table;
        p.Volume = 0.35f;
        if (name == "glasstab")
        {
            Env(p, 0, 0f, 0.8f, 0.3f, 0.6f);
            Fx(p, 0, 2, 0.7f, 0.6f, 0.3f);
        }
        else if (name == "hollowtab")
        {
            Env(p, 0, 0.02f, 0f, 1f, 0.2f);
            Filter(p, 0, 3000f, 0.1f);
        }
        else if (name == "pulsetab")
        {
            // A thin pulse with a short pluck: game-like.
            Env(p, 0, 0f, 0.15f, 0.5f, 0.05f);
            p.Volume = 0.25f;
        }
        else if (name == "vocaltab")
        {
            Env(p, 0, 0.1f, 0f, 1f, 0.4f);
            Lfo(p, 0, 0, 5f);
            p.SetLevel(Patch.Lfo1, Patch.Pitch, 0.15f);
            Fx(p, 0, 0, 12f, 3f, 0.3f);
        }
        else
        {
            // drawbar: an organ, held as long as the key.
            Env(p, 0, 0.01f, 0f, 1f, 0.08f);
            Fx(p, 0, 0, 10f, 4f, 0.4f);
        }

        return p;
    }

    // Templates made from a ready sample: the sample's own sound, then changed.
    private static void Variant(Patch p, string name)
    {
        if (name == "fingerbass")
        {
            Env(p, 0, 0f, 0f, 1f, 0.1f);
            Filter(p, 0, 900f, 0.1f);
        }
        else if (name == "pickbass")
        {
            Env(p, 0, 0f, 0f, 1f, 0.15f);
            Filter(p, 0, 1500f, 0.2f);
            p.FxType[0] = 3;
        }
        else if (name == "rockbass")
        {
            Env(p, 0, 0f, 0f, 1f, 0.12f);
            Filter(p, 0, 1200f, 0.3f);
            p.FxType[0] = 3;
        }
        else if (name == "vibes")
        {
            // LFO 1 makes the volume tremble.
            Lfo(p, 0, 0, 5f);
            p.SetLevel(Patch.Lfo1, Patch.Loud, 0.3f);
            Fx(p, 0, 2, 0.6f, 0.5f, 0.25f);
        }
        else if (name == "softpiano")
        {
            Env(p, 0, 0.04f, 0f, 1f, 0.5f);
            Filter(p, 0, 2500f, 0f);
            Fx(p, 0, 2, 0.7f, 0.5f, 0.3f);
        }
        else if (name == "choirpad")
        {
            Env(p, 0, 0.5f, 0f, 1f, 1.2f);
            Fx(p, 1, 0, 15f, 4f, 0.4f);
        }
    }

    private static Patch SampleSound(string name)
    {
        var p = new Patch();
        {
            // Sample sounds: the sample plays at its base note; ADSR 1 lets it ring out.
            p.Source = Patch.Sample;
            p.BaseNote = BaseNoteOf(name);
            p.Volume = name == "hihat" || name == "openhat" ? 0.5f : 0.8f;
            bool rings = name == "piano" || name == "epiano" || name == "guitar" || name == "eguitar" || name == "marimba" || name == "strings";
            Env(p, 0, 0f, 0f, 1f, rings ? 0.4f : 0.1f);
            if (IsEffect(name))
            {
                // Effects play to their end, as recorded.
                Env(p, 0, 0f, 0f, 1f, 0.05f);
            }
            else if (name == "strings" || name == "choir" || name == "flute" || name == "brass")
            {
                // Held notes: the middle of the sample repeats while the key is down.
                bool slow = name == "strings" || name == "choir";
                Env(p, 0, slow ? 0.2f : 0.03f, 0f, 1f, slow ? 0.6f : 0.15f);
                p.Loop = true;
                p.LoopStart = slow ? 30000 : 20000;
                p.LoopEnd = slow ? 80000 : 60000;
                Fx(p, 0, 2, 0.7f, 0.6f, slow ? 0.3f : 0.15f);
            }
            else if (name == "piano" || name == "epiano")
            {
                Fx(p, 0, 2, 0.5f, 0.4f, 0.15f);
            }
            else if (name == "eguitar")
            {
                Fx(p, 0, 1, 300f, 0.3f, 0.2f);
            }

            return p;
        }
    }

    private static Patch WaveSound(string name)
    {
        var p = new Patch();
        if (name == "subbass")
        {
            // A plain sine, felt more than heard.
            Wave(p, 0, 0.6f);
            Env(p, 0, 0.005f, 0f, 1f, 0.08f);
        }
        else if (name == "acidbass")
        {
            // A saw through a resonant low-pass that ADSR 2 snaps open at each note.
            Wave(p, 2, 0.4f);
            Env(p, 0, 0f, 0.2f, 0.7f, 0.05f);
            Env(p, 1, 0f, 0.2f, 0f, 0.05f);
            p.SetLevel(Patch.Adsr2, Patch.CutoffTarget, 12f);
            Filter(p, 0, 300f, 0.7f);
        }
        else if (name == "squarebass")
        {
            Wave(p, 4, 0.35f);
            Env(p, 0, 0f, 0.1f, 0.8f, 0.06f);
            Filter(p, 0, 800f, 0.2f);
        }
        else if (name == "reesebass")
        {
            // A saw whose pitch wobbles slowly, thickened by chorus.
            Wave(p, 2, 0.35f);
            Env(p, 0, 0.01f, 0f, 1f, 0.15f);
            Lfo(p, 0, 0, 0.4f);
            p.SetLevel(Patch.Lfo1, Patch.Pitch, 0.1f);
            Filter(p, 0, 700f, 0.2f);
            Fx(p, 0, 0, 12f, 4f, 0.5f);
        }
        else if (name == "chiplead")
        {
            // A game-console square with a little vibrato.
            Wave(p, 4, 0.25f);
            Env(p, 0, 0f, 0.05f, 0.8f, 0.05f);
            Lfo(p, 0, 0, 6f);
            p.SetLevel(Patch.Lfo1, Patch.Pitch, 0.15f);
        }
        else if (name == "supersaw")
        {
            Wave(p, 2, 0.3f);
            Env(p, 0, 0.02f, 0f, 1f, 0.3f);
            Fx(p, 0, 0, 15f, 5f, 0.6f);
            Fx(p, 1, 2, 0.6f, 0.5f, 0.25f);
        }
        else if (name == "brasssynth")
        {
            Wave(p, 2, 0.35f);
            Env(p, 0, 0.05f, 0.2f, 0.8f, 0.15f);
            Env(p, 1, 0.05f, 0.3f, 0.4f, 0.1f);
            p.SetLevel(Patch.Adsr2, Patch.CutoffTarget, 8f);
            Filter(p, 0, 800f, 0.2f);
        }
        else if (name == "synbass")
        {
            // A saw through a low-pass that ADSR 2 opens at each note.
            Wave(p, 2, 0.45f);
            Env(p, 0, 0f, 0.3f, 0.6f, 0.08f);
            Env(p, 1, 0f, 0.18f, 0f, 0.05f);
            p.SetLevel(Patch.Adsr2, Patch.CutoffTarget, 12f);
            Filter(p, 0, 400f, 0.3f);
        }
        else if (name == "lead")
        {
            // A square with vibrato from LFO 1 and an echo.
            Wave(p, 4, 0.3f);
            Env(p, 0, 0.01f, 0.1f, 0.8f, 0.15f);
            Lfo(p, 0, 4, 5.5f);
            p.SetLevel(Patch.Lfo1, Patch.Pitch, 0.25f);
            Fx(p, 0, 1, 280f, 0.35f, 0.25f);
        }
        else if (name == "pad")
        {
            // A slow triangle; LFO 1 moves the filter and, slowly, the speed of LFO 2, which pans it.
            Wave(p, 1, 0.35f);
            Env(p, 0, 0.6f, 0.5f, 0.8f, 1.2f);
            Lfo(p, 0, 0, 0.3f);
            Lfo(p, 1, 4, 1f);
            p.SetLevel(Patch.Lfo1, Patch.CutoffTarget, 4f);
            p.SetLevel(Patch.Lfo1, Patch.Lfo2Rate, 0.5f);
            p.SetLevel(Patch.Lfo2, Patch.PanTarget, 0.4f);
            Filter(p, 0, 1800f, 0.2f);
            Fx(p, 0, 0, 15f, 4f, 0.5f);
            Fx(p, 1, 2, 0.8f, 0.6f, 0.4f);
        }
        else if (name == "pluck")
        {
            // A short saw whose filter closes quickly.
            Wave(p, 2, 0.35f);
            Env(p, 0, 0f, 0.25f, 0f, 0.2f);
            Env(p, 1, 0f, 0.12f, 0f, 0.05f);
            p.SetLevel(Patch.Adsr2, Patch.CutoffTarget, 12f);
            Filter(p, 0, 900f, 0.4f);
        }
        else if (name == "bell")
        {
            // A sine that rings out in a reverb.
            Wave(p, 0, 0.4f);
            Env(p, 0, 0f, 1.2f, 0f, 1.2f);
            Fx(p, 0, 2, 0.7f, 0.7f, 0.35f);
        }
        else if (name == "organ")
        {
            // A softened square with chorus.
            Wave(p, 4, 0.25f);
            Env(p, 0, 0.01f, 0f, 1f, 0.08f);
            Filter(p, 0, 2500f, 0f);
            Fx(p, 0, 0, 12f, 3f, 0.4f);
        }
        else
        {
            // Wobble: LFO 1 swings the filter of a saw.
            Wave(p, 2, 0.35f);
            Env(p, 0, 0f, 0f, 1f, 0.1f);
            Lfo(p, 0, 4, 4f);
            p.SetLevel(Patch.Lfo1, Patch.CutoffTarget, 12f);
            Filter(p, 0, 600f, 0.6f);
        }

        return p;
    }

    private static void Wave(Patch p, int waveform, float volume)
    {
        p.Source = Patch.BuiltIn;
        p.Waveform = waveform;
        p.Volume = volume;
    }

    private static void Env(Patch p, int e, float a, float d, float s, float r)
    {
        p.Env[e * 4] = a;
        p.Env[(e * 4) + 1] = d;
        p.Env[(e * 4) + 2] = s;
        p.Env[(e * 4) + 3] = r;
    }

    private static void Lfo(Patch p, int l, int wave, float hz)
    {
        p.LfoWave[l] = wave;
        p.LfoHz[l] = hz;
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
