using ZTX16;
using ZTX16.Collections;

namespace ZTX16Sound;

/// <summary>
/// The SOUND screen: everything about one sound, on three pages. MAIN: the source, the two ADSRs and the two LFOs.
/// MOD: how much each ADSR and LFO moves each parameter (pitch, volume, cutoff, pan, resonance, effect mixes, LFO 2).
/// FX: the filter and the two effects. Below MAIN, the sample with its loop points or the wavetable's cycle.
/// </summary>
public sealed partial class App
{
    private const int WaveX = 2, WaveY = 36, WaveHeight = 50;
    private const int PageMain = 0, PageMod = 1, PageFx = 2;

    private static readonly string[] WaveNames = { "SINE", "TRIANGLE", "SAW", "REV SAW", "SQUARE", "NOISE" };
    private static readonly string[] TableShapes = { "SINE", "TRI", "SAW", "SQUARE", "ORGAN", "SMOOTH" };
    private static readonly string[] Pages = { "MAIN", "MOD", "FX" };
    private static readonly string[] LfoNames = { "TRI", "SAW", "RSAW", "SQR", "SINE" };
    private static readonly string[] FilterNames = { "LOW PASS", "HIGH PASS", "BAND PASS", "OFF" };
    private static readonly string[] ShortFilterNames = { "LOW", "HIGH", "BAND", "OFF" };
    private static readonly string[] EffectNames = { "CHORUS", "DELAY", "REVERB", "NONE" };
    private static readonly string[] SourceNames = { "ADSR 1", "ADSR 2", "LFO 1", "LFO 2" };
    private static readonly string[] ParameterNames = { "PITCH", "VOLUME", "CUTOFF", "PAN", "RESONANCE", "FX1 MIX", "FX2 MIX", "LFO2 RATE", "LFO2 DEPTH" };

    // Lowest and highest value per column of the sample being shown.
    private readonly int[] _peakLow = new int[250];
    private readonly int[] _peakHigh = new int[250];
    private Wave? _peakWave;
    private int _peakVersion;
    private int _tableLast = -1;
    private int _page;

    private void SoundScreen()
    {
        ItemRow(222, KindSound, 1, 84);
        Patch? p = _library.FindPatch(_patch);
        if (p == null)
        {
            _ui.Label("NO SOUNDS YET: PRESS NEW", 80, 130, Ui.Soft);
            Piano(1, 1, 252, 30);
            return;
        }

        SourceButton(p, 144, 26, "WAVE", Patch.BuiltIn);
        SourceButton(p, 171, 30, "SAMPLE", Patch.Sample);
        SourceButton(p, 202, 52, "WAVETABLE", Patch.Table);
        for (int i = 0; i < Pages.Length; i++)
        {
            if (_ui.Button(1 + (i * 31), 212, 30, Pages[i], _page == i, i == 0 ? "SOURCE, ADSRS AND LFOS" : i == 1 ? "HOW MUCH EACH ADSR AND LFO MOVES EACH PARAMETER" : "FILTER AND EFFECTS"))
            {
                _page = i;
                _ui.EditId = 0;
            }
        }

        _ui.Label("VOL", 98, 213, Ui.Soft);
        float volume = _ui.Cell(701, 112, 212, 26, p.Volume, 0f, 1f, 2, "VOLUME OF THE SOUND");
        _ui.Label("PAN", 142, 213, Ui.Soft);
        float pan = _ui.Cell(702, 156, 212, 26, p.Pan, -1f, 1f, 2, "PAN: LEFT -1, RIGHT 1");
        if (volume != p.Volume || pan != p.Pan)
        {
            p.Volume = volume;
            p.Pan = pan;
            p.Touch();
        }

        if (_page == PageMain)
        {
            Envelope(p, 0, 3);
            Envelope(p, 1, 131);
            Lfo(p, 0, 3);
            Lfo(p, 1, 131);
            if (p.Source == Patch.Sample) SamplePanel(p);
            else if (p.Source == Patch.Table) TablePanel(p);
            else WaveButtons(p);
        }
        else if (_page == PageMod)
        {
            Matrix(p);
        }
        else
        {
            Effects(p);
        }

        Piano(1, 1, 252, 30);
    }

    private void SourceButton(Patch p, int x, int w, string label, int source)
    {
        string tip = source == Patch.BuiltIn ? "A BUILT-IN WAVE" : source == Patch.Sample ? "A RECORDED SOUND (WAV)" : "A 64-STEP WAVE YOU DRAW";
        if (!_ui.Button(x, 222, w, label, p.Source == source, tip) || p.Source == source)
        {
            return;
        }

        p.Source = source;
        p.Resource = "";
        p.Loop = false;
        for (int i = 0; i < _library.Waves.Count; i++)
        {
            if (source != Patch.BuiltIn && p.Resource.Length == 0 && _library.Waves[i].Table == (source == Patch.Table))
            {
                p.Resource = _library.Waves[i].Name;
            }
        }

        if (source == Patch.Table && p.Resource.Length == 0)
        {
            NewTable(p);
        }

        p.Touch();
    }

    // ---- MAIN: envelopes and LFOs ---------------------------------------------------------------------------

    // An ADSR's four times and its shape. What it moves is set on the MOD page.
    private void Envelope(Patch p, int e, int x)
    {
        _ui.Rect(x - 3, 140, 128, 70, e == 0 ? 13 : 16);
        int number = e + 1, at = e * 4;
        _ui.Label("ADSR " + number.ToString(), x, 202, Ui.Cyan);
        _ui.Label(LevelSummary(p, e), x + 30, 202, Ui.Soft, 92);
        float a = _ui.Slider(x, 191, 122, "ATTACK", p.Env[at], 0f, 10f, 3, true, "SECONDS");
        float d = _ui.Slider(x, 180, 122, "DECAY", p.Env[at + 1], 0f, 10f, 3, true, "SECONDS");
        float s = _ui.Slider(x, 169, 122, "SUSTAIN", p.Env[at + 2], 0f, 1f, 2, false, "LEVEL WHILE THE KEY IS HELD");
        float r = _ui.Slider(x, 158, 122, "RELEASE", p.Env[at + 3], 0.005f, 10f, 3, true, "SECONDS AFTER THE KEY IS LET GO (AT LEAST 0.005)");
        if (a != p.Env[at] || d != p.Env[at + 1] || s != p.Env[at + 2] || r != p.Env[at + 3])
        {
            p.Env[at] = a;
            p.Env[at + 1] = d;
            p.Env[at + 2] = s;
            p.Env[at + 3] = r;
            p.Touch();
        }

        EnvelopePicture(x, 142, 122, 14, a, d, s, r);
    }

    // "VOL 1, CUT 6": what a source moves (its non-zero levels), short.
    private static string LevelSummary(Patch p, int source)
    {
        string text = "";
        for (int d = 0; d < Patch.Destinations; d++)
        {
            float level = p.Level(source, d);
            if (level != 0f)
            {
                string name = Strings.Sub(ParameterNames[d], 0, 3);
                text = text + (text.Length > 0 ? " " : "") + name;
            }
        }

        return text.Length > 0 ? text : "MOVES NOTHING";
    }

    // The envelope's shape: times share the width in proportion, the held part takes a fixed piece.
    private void EnvelopePicture(int x, int y, int w, int h, float a, float d, float s, float r)
    {
        _ui.Rect(x, y, w, h, Ui.Back);
        float total = a + d + r + 0.05f;
        int hold = 16, room = w - hold - 4;
        int x1 = x + 1 + (int)(room * a / total), x2 = x1 + 1 + (int)(room * d / total), x3 = x2 + hold, x4 = x3 + 1 + (int)(room * r / total);
        int top = y + h - 2, sustain = y + 1 + (int)(s * (h - 3));
        _ui.Line(x + 1, y + 1, x1, top, Ui.Accent);
        _ui.Line(x1, top, x2, sustain, Ui.Accent);
        _ui.Line(x2, sustain, x3, sustain, Ui.Accent);
        _ui.Line(x3, sustain, x4, y + 1, Ui.Accent);
    }

    // An LFO's shape and speed. What it moves is set on the MOD page.
    private void Lfo(Patch p, int l, int x)
    {
        _ui.Rect(x - 3, 100, 128, 39, l == 0 ? 26 : 18);
        int number = l + 1;
        _ui.Label("LFO " + number.ToString(), x, 130, Ui.Cyan);
        int wave = Choices(LfoNames, x + 26, 129, 96, p.LfoWave[l], "THE SHAPE OF ITS SWING");
        float hz = _ui.Slider(x, 118, 122, "SPEED", p.LfoHz[l], 0.01f, 60f, 2, true, "SWINGS A SECOND");
        if (wave != p.LfoWave[l] || hz != p.LfoHz[l])
        {
            p.LfoWave[l] = wave;
            p.LfoHz[l] = hz;
            p.Touch();
        }

        _ui.Label(LevelSummary(p, Patch.Lfo1 + l), x, 104, Ui.Soft, 60);
        _ui.Rect(x + 62, 102, 60, 13, Ui.Back);
        for (int c = 0; c < 60; c++)
        {
            int v = SynthShape(wave == 0 ? 1 : wave == 1 ? 2 : wave == 2 ? 3 : wave == 3 ? 4 : 0, (c * 2) % 60, 60);
            _ui.Rect(x + 62 + c, 108 + (v / 3), 1, 1, Ui.Accent);
        }
    }

    // A row of choice buttons; returns the choice.
    private int Choices(string[] names, int x, int y, int w, int value, string tip)
    {
        int width = w / names.Length;
        for (int i = 0; i < names.Length; i++)
        {
            if (_ui.Button(x + (i * width), y, width - 1, names[i], value == i, tip))
            {
                value = i;
            }
        }

        return value;
    }

    // ---- MOD: the levels ------------------------------------------------------------------------------------

    // A row per parameter: its base value, then the level from ADSR 1, ADSR 2, LFO 1 and LFO 2.
    private void Matrix(Patch p)
    {
        _ui.Rect(0, 88, 256, 122, 26);
        _ui.Label("PARAMETER", 3, 201, Ui.Cyan);
        _ui.Label("BASE", 70, 201, Ui.Cyan);
        for (int s = 0; s < 4; s++)
        {
            _ui.Label(SourceNames[s], 108 + (s * 37), 201, Ui.Cyan);
        }

        bool changed = false;
        for (int d = 0; d < Patch.Destinations; d++)
        {
            int y = 189 - (d * 10);
            _ui.Label(ParameterNames[d], 3, y + 1, Ui.Light);
            changed |= BaseCell(p, d, y);
            for (int s = 0; s < 4; s++)
            {
                // Only LFO 1 can move LFO 2.
                if (d >= Patch.Lfo2Rate && s != Patch.Lfo1)
                {
                    continue;
                }

                float limit = Patch.Limit(d);
                float level = p.Level(s, d);
                float value = _ui.Cell(800 + (s * 10) + d, 106 + (s * 37), y, 35, level, -limit, limit, limit > 1f ? 1 : 2,
                    SourceNames[s] + " ON " + ParameterNames[d] + (limit > 1f ? ": SEMITONES, AT MOST AN OCTAVE" : ": -1..1"));
                if (value != level)
                {
                    p.SetLevel(s, d, value);
                    changed = true;
                }
            }
        }

        if (changed)
        {
            p.Touch();
        }

        _ui.Label("WHEEL, A CLICK (TYPE) OR A RIGHT CLICK (0) CHANGES A LEVEL", 3, 92, Ui.Soft);
    }

    // The value a parameter has before the ADSRs and LFOs move it.
    private bool BaseCell(Patch p, int d, int y)
    {
        float before = 0f, after = 0f;
        if (d == Patch.Pitch && p.Source == Patch.Sample)
        {
            before = p.Rate;
            after = p.Rate = _ui.Cell(780, 64, y, 38, p.Rate, 0.05f, 4f, 2, "PLAYBACK SPEED OF THE SAMPLE AT ITS BASE NOTE");
        }
        else if (d == Patch.Loud)
        {
            before = p.Volume;
            after = p.Volume = _ui.Cell(781, 64, y, 38, p.Volume, 0f, 1f, 2, "VOLUME");
        }
        else if (d == Patch.CutoffTarget)
        {
            before = p.Cutoff;
            after = p.Cutoff = _ui.Cell(782, 64, y, 38, p.Cutoff, 20f, 20000f, 0, "CUTOFF IN HERTZ (THE FILTER IS ON THE FX PAGE)");
        }
        else if (d == Patch.PanTarget)
        {
            before = p.Pan;
            after = p.Pan = _ui.Cell(783, 64, y, 38, p.Pan, -1f, 1f, 2, "PAN");
        }
        else if (d == Patch.ResonanceTarget)
        {
            before = p.Resonance;
            after = p.Resonance = _ui.Cell(784, 64, y, 38, p.Resonance, 0f, 1f, 2, "RESONANCE");
        }
        else if (d == Patch.Mix1 || d == Patch.Mix2)
        {
            int at = d == Patch.Mix1 ? 2 : 5;
            before = p.Fx[at];
            after = p.Fx[at] = _ui.Cell(785 + d, 64, y, 38, p.Fx[at], 0f, 1f, 2, "MIX OF THE EFFECT (THE EFFECT IS ON THE FX PAGE)");
        }
        else if (d == Patch.Lfo2Rate)
        {
            before = p.LfoHz[1];
            after = p.LfoHz[1] = _ui.Cell(790, 64, y, 38, p.LfoHz[1], 0.01f, 60f, 2, "LFO 2 SPEED IN HERTZ");
        }
        else
        {
            _ui.Label("-", 96, y + 1, Ui.Mid);
        }

        return before != after;
    }

    // ---- FX: filter and effects ----------------------------------------------------------------------------

    private void Effects(Patch p)
    {
        _ui.Rect(0, 160, 256, 50, 13);
        _ui.Label("FILTER", 4, 201, Ui.Cyan);
        int mode = Choices(FilterNames, 40, 200, 212, p.FilterMode, "WHICH PART OF THE SOUND IT LETS THROUGH");
        float cutoff = _ui.Slider(4, 187, 248, "CUTOFF", p.Cutoff, 20f, 20000f, 0, true, "HERTZ. THE MOD PAGE SETS WHAT MOVES IT");
        float resonance = _ui.Slider(4, 176, 248, "RESONANCE", p.Resonance, 0f, 1f, 2, false, "A PEAK AT THE CUTOFF");
        if (mode != p.FilterMode || cutoff != p.Cutoff || resonance != p.Resonance)
        {
            p.FilterMode = mode;
            p.Cutoff = cutoff;
            p.Resonance = resonance;
            p.Touch();
        }

        Effect(p, 0, 108);
        Effect(p, 1, 56);
    }

    private void Effect(Patch p, int slot, int y)
    {
        _ui.Rect(0, y, 256, 50, slot == 0 ? 26 : 13);
        int number = slot + 1;
        _ui.Label("EFFECT " + number.ToString(), 4, y + 41, Ui.Cyan);
        int at = slot * 3;
        float v1 = p.Fx[at], v2 = p.Fx[at + 1], mix = p.Fx[at + 2];
        int type = Choices(EffectNames, 52, y + 40, 200, p.FxType[slot], "WHAT IT DOES TO THE SOUND");
        if (type != p.FxType[slot] && type != 3)
        {
            // A new kind of effect starts from its usual values.
            v1 = type == 0 ? 15f : type == 1 ? 300f : 0.6f;
            v2 = type == 0 ? 3f : type == 1 ? 0.4f : 0.5f;
            mix = mix == 0f ? 0.3f : mix;
        }

        if (type != 3)
        {
            EffectValues(type, 4, y + 28, 248, ref v1, ref v2, ref mix);
        }
        else
        {
            _ui.Label("NO EFFECT IN THIS SLOT", 4, y + 18, Ui.Soft);
        }

        if (type != p.FxType[slot] || v1 != p.Fx[at] || v2 != p.Fx[at + 1] || mix != p.Fx[at + 2])
        {
            p.FxType[slot] = type;
            p.Fx[at] = v1;
            p.Fx[at + 1] = v2;
            p.Fx[at + 2] = mix;
            p.Touch();
        }
    }

    // The two values of an effect type and its mix (or level): three sliders from y downwards.
    private void EffectValues(int type, int x, int y, int w, ref float v1, ref float v2, ref float mix)
    {
        if (type == 0)
        {
            v1 = _ui.Slider(x, y, w, "DELAY", v1, 1f, 40f, 1, false, "MILLISECONDS");
            v2 = _ui.Slider(x, y - 11, w, "DEPTH", v2, 0f, 20f, 1, false, "HOW FAR THE DELAY SWINGS, MILLISECONDS");
        }
        else if (type == 1)
        {
            v1 = _ui.Slider(x, y, w, "TIME", v1, 1f, 1000f, 0, false, "MILLISECONDS BETWEEN ECHOES");
            v2 = _ui.Slider(x, y - 11, w, "FEEDBACK", v2, 0f, 0.95f, 2, false, "HOW LONG THE ECHOES LAST");
        }
        else
        {
            v1 = _ui.Slider(x, y, w, "SIZE", v1, 0f, 1f, 2, false, "HOW BIG THE ROOM IS");
            v2 = _ui.Slider(x, y - 11, w, "DECAY", v2, 0f, 1f, 2, false, "HOW LONG IT RINGS");
        }

        mix = _ui.Slider(x, y - 22, w, "MIX", mix, 0f, 1f, 2, false, "0: ONLY THE DRY SOUND, 1: ONLY THE EFFECT");
    }

    private void WaveButtons(Patch p)
    {
        _ui.Label("WAVE", 3, 90, Ui.Soft);
        for (int i = 0; i < 6; i++)
        {
            int x = 2 + (i * 42);
            if (_ui.Button(x, 78, 40, WaveNames[i], p.Waveform == i))
            {
                p.Waveform = i;
                p.Touch();
            }

            _ui.Rect(x, 38, 40, 38, Ui.Back);
            for (int c = 0; c < 38; c++)
            {
                int v = SynthShape(i, c, 38);
                _ui.Rect(x + 1 + c, 57 + v, 1, 1, p.Waveform == i ? Ui.Accent : Ui.Mid);
            }

            if (_ui.Over(x, 38, 40, 38) && _ui.LeftHit)
            {
                p.Waveform = i;
                p.Touch();
            }
        }
    }

    // A picture of a synth wave: -15..15 at column c.
    private static int SynthShape(int wave, int c, int width)
    {
        if (wave == 0) return (int)(Sine(c / (float)width) * 15f);
        int x = c * 60 / width;                             // 0..59
        if (wave == 1) return x < 15 ? x : x < 45 ? 30 - x : x - 60;
        if (wave == 2) return (x / 2) - 15;
        if (wave == 3) return 15 - (x / 2);
        if (wave == 4) return x < 30 ? 15 : -15;
        return (((c * 7919) + ((c * c) * 31)) % 31) - 15;
    }

    // Sine of a whole turn 0..1 (Bhaskara's formula: the VM has no math library).
    private static float Sine(float turn)
    {
        bool second = turn >= 0.5f;
        float t = (second ? turn - 0.5f : turn) * 2f;       // half a turn 0..1
        float q = t * (1f - t);
        float v = 16f * q / (5f - (4f * q));
        return second ? -v : v;
    }

    // ---- sample -------------------------------------------------------------------------------------------

    // The chooser of the sample or wavetable: previous, name, next.
    private void WaveRow(Patch p)
    {
        int y = 89;
        if (_ui.Button(2, y, 8, "<", false, "PREVIOUS")) StepWave(p, -1);
        _ui.Rect(11, y, 76, 9, Ui.Dark);
        _ui.Label(p.Resource.Length == 0 ? "NONE" : p.Resource, 13, y + 1, Ui.Accent, 73);
        if (_ui.Button(88, y, 8, ">", false, "NEXT")) StepWave(p, 1);
        if (p.Source == 1 && _ui.Button(98, y, 42, "IMPORT", false, "IMPORT A WAV FILE")) Tool(4);
        if (p.Source == 2 && _ui.Button(98, y, 42, "NEW", false, "NEW WAVETABLE")) NewTable(p);
    }

    private void StepWave(Patch p, int delta)
    {
        var names = new List<string>();
        int at = 0;
        for (int i = 0; i < _library.Waves.Count; i++)
        {
            if (_library.Waves[i].Table == (p.Source == 2))
            {
                if (_library.Waves[i].Name == p.Resource) at = names.Count;
                names.Add(_library.Waves[i].Name);
            }
        }

        if (names.Count == 0)
        {
            Status(p.Source == 1 ? "No samples: IMPORT a WAV file" : "No wavetables: press NEW");
            return;
        }

        p.Resource = names[(at + delta + names.Count) % names.Count];
        p.Loop = false;
        p.LoopStart = 0;
        p.LoopEnd = -1;
        p.Touch();
    }

    private void SamplePanel(Patch p)
    {
        WaveRow(p);
        Wave? w = _library.FindWave(false, p.Resource);
        _ui.Rect(WaveX, WaveY, 250, WaveHeight, Ui.Back);
        if (w == null || w.Data.Length == 0)
        {
            _ui.Label("IMPORT A WAV FILE", 94, WaveY + 22, Ui.Soft);
            return;
        }

        if (_ui.Button(142, 89, 24, "LOOP", p.Loop, "REPEAT THE PART BETWEEN THE GREEN LINES"))
        {
            p.Loop = !p.Loop;
            p.Touch();
        }

        int frames = w.Data.Length, end = p.LoopEnd > p.LoopStart ? Util.Min(p.LoopEnd, frames) : frames;
        _ui.Label(Util.Number(frames / 44100f, 2) + " S", 172, 90, Ui.Soft);
        int start = Util.Min(p.LoopStart, frames - 1);
        int x0 = Column(start, frames), x1 = Column(end, frames);
        if (p.Loop)
        {
            _ui.Rect(WaveX + x0, WaveY, x1 - x0, WaveHeight, 13);
        }

        Peaks(w);
        _ui.Rect(WaveX, WaveY + (WaveHeight / 2), 250, 1, Ui.Panel);
        for (int c = 0; c < 250; c++)
        {
            int lo = _peakLow[c] * (WaveHeight - 1) / 255, hi = _peakHigh[c] * (WaveHeight - 1) / 255;
            _ui.Rect(WaveX + c, WaveY + lo, 1, hi - lo + 1, Ui.Cyan);
        }

        if (!p.Loop)
        {
            return;
        }

        _ui.Rect(WaveX + x0, WaveY, 1, WaveHeight, Ui.Green);
        _ui.Rect(WaveX + Util.Min(249, x1), WaveY, 1, WaveHeight, Ui.Green);
        if (_ui.Over(WaveX, WaveY, 250, WaveHeight))
        {
            _ui.Tip = "DRAG: START OF THE LOOP, RIGHT DRAG: ITS END";
            if (_ui.LeftHit || _ui.RightHit) _ui.Hold(_ui.LeftHit ? 921 : 922);
        }

        int frame = FrameAt(_ui.X - WaveX, frames);
        if (_ui.Held(921) && _ui.Left && Util.Min(frame, end - 1) != p.LoopStart)
        {
            p.LoopStart = Util.Max(0, Util.Min(frame, end - 1));
            p.Touch();
        }

        if (_ui.Held(922) && _ui.Right)
        {
            int newEnd = frame >= frames - 1 ? -1 : Util.Max(p.LoopStart + 1, frame);
            if (newEnd != p.LoopEnd)
            {
                p.LoopEnd = newEnd;
                p.Touch();
            }
        }
    }

    // Columns and frames; in floating point, since frames × 250 is too large for an integer.
    private static int Column(int frame, int frames) => (int)(frame * 250f / frames);

    private static int FrameAt(int column, int frames) => (int)(Util.Clamp(column, 0, 250) / 250f * frames);

    // A long sample is looked at in 40 places per column.
    private void Peaks(Wave w)
    {
        if (_peakWave == w && _peakVersion == w.Version)
        {
            return;
        }

        _peakWave = w;
        _peakVersion = w.Version;
        int frames = w.Data.Length;
        for (int c = 0; c < 250; c++)
        {
            int from = FrameAt(c, frames), to = Util.Max(from + 1, FrameAt(c + 1, frames));
            int step = Util.Max(1, (to - from) / 40), lo = 255, hi = 0;
            for (int f = from; f < to && f < frames; f += step)
            {
                int v = w.Data[f];
                lo = Util.Min(lo, v);
                hi = Util.Max(hi, v);
            }

            _peakLow[c] = hi < lo ? 128 : lo;
            _peakHigh[c] = hi < lo ? 128 : hi;
        }
    }

    // ---- wavetable ----------------------------------------------------------------------------------------

    private void NewTable(Patch p)
    {
        var w = new Wave();
        w.Name = _library.FreeName(6, "wave");
        w.Table = true;
        w.Loaded = true;
        w.Data = new byte[64];
        _library.Waves.Add(w);
        FillTable(w, 0);
        p.Resource = w.Name;
        p.Touch();
    }

    private void TablePanel(Patch p)
    {
        WaveRow(p);
        Wave? w = _library.FindWave(true, p.Resource);
        _ui.Rect(WaveX, WaveY, 194, WaveHeight, Ui.Back);
        if (w == null)
        {
            _ui.Label("PRESS NEW", 70, WaveY + 22, Ui.Soft);
            return;
        }

        _ui.Rect(WaveX, WaveY + (WaveHeight / 2), 194, 1, Ui.Mid);
        for (int i = 0; i < 64; i++)
        {
            int v = w.Data[i] * (WaveHeight - 1) / 255, middle = WaveHeight / 2;
            _ui.Rect(WaveX + 1 + (i * 3), WaveY + Util.Min(v, middle), 2, Util.Max(1, v > middle ? v - middle : middle - v), Ui.Cyan);
        }

        for (int i = 0; i < TableShapes.Length; i++)
        {
            if (_ui.Button(199 + ((i % 2) * 28), 77 - ((i / 2) * 11), 27, TableShapes[i], false))
            {
                FillTable(w, i);
            }
        }

        if (_ui.Over(WaveX, WaveY, 194, WaveHeight))
        {
            _ui.Tip = "DRAW THE WAVE, RIGHT BUTTON: ZERO";
            if (_ui.LeftHit || _ui.RightHit)
            {
                _ui.Hold(923);
                _tableLast = -1;
            }
        }

        if (_ui.Held(923))
        {
            int column = Util.Clamp((_ui.X - WaveX - 1) / 3, 0, 63);
            int value = _ui.Right ? 128 : Util.Clamp((_ui.Y - WaveY) * 255 / (WaveHeight - 1), 0, 255);
            int from = _tableLast < 0 ? column : _tableLast;
            int first = w.Data[from];
            int steps = column > from ? column - from : from - column;
            for (int i = 0; i <= steps; i++)
            {
                int at = column >= from ? from + i : from - i;
                w.Data[at] = (byte)(steps == 0 ? value : first + ((value - first) * i / steps));
            }

            _tableLast = column;
            w.Touch();
        }
    }

    private static void FillTable(Wave w, int shape)
    {
        byte[] old = new byte[64];
        for (int i = 0; i < 64; i++)
        {
            old[i] = w.Data[i];
        }

        for (int i = 0; i < 64; i++)
        {
            float t = i / 64f;
            float v = shape == 0 ? Sine(t)
                : shape == 1 ? (i < 16 ? i / 16f : i < 48 ? (32 - i) / 16f : (i - 64) / 16f)
                : shape == 2 ? (i / 31.5f) - 1f
                : shape == 3 ? (i < 32 ? 1f : -1f)
                : (Sine(t) * 0.6f) + (Sine(((i * 2) % 64) / 64f) * 0.3f) + (Sine(((i * 4) % 64) / 64f) * 0.2f);
            int value = 128 + (int)(Util.ClampF(v, -1f, 1f) * 127f);
            if (shape == 5)
            {
                value = (old[(i + 63) % 64] + (old[i] * 2) + old[(i + 1) % 64]) / 4;
            }

            w.Data[i] = (byte)value;
        }

        w.Touch();
    }
}
