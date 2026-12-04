using ZTX16;
using ZTX16.Collections;

namespace ZTX16Sound;

/// <summary>
/// The SOUND screen: a sound's source and its two ADSRs, its volume and pan, and below them the sample with its loop
/// points or the wavetable's cycle, drawn with the mouse.
/// </summary>
public sealed partial class App
{
    private const int WaveX = 2, WaveY = 36, WaveHeight = 50;

    private static readonly string[] WaveNames = { "SINE", "TRIANGLE", "SAW", "REV SAW", "SQUARE", "NOISE" };
    private static readonly string[] TableShapes = { "SINE", "TRI", "SAW", "SQUARE", "ORGAN", "SMOOTH" };

    // Lowest and highest value per column of the sample being shown.
    private readonly int[] _peakLow = new int[250];
    private readonly int[] _peakHigh = new int[250];
    private Wave? _peakWave;
    private int _peakVersion;
    private int _tableLast = -1;

    private static readonly string[] TargetNames = { "PITCH", "VOLUME", "CUTOFF" };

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
        _ui.Rect(0, 134, 256, 86, 13);
        Envelope(p, 0, 3);
        Envelope(p, 1, 131);
        Settings(p);
        if (p.Source == Patch.Sample) SamplePanel(p);
        else if (p.Source == Patch.Table) TablePanel(p);
        else WaveButtons(p);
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

    // ---- envelopes ----------------------------------------------------------------------------------------

    // An ADSR: what it drives, its four times and how much it drives.
    private void Envelope(Patch p, int e, int x)
    {
        int at = e * 5;
        int number = e + 1;
        _ui.Label("ADSR " + number.ToString(), x, 211, Ui.Cyan);
        for (int t = 0; t < 3; t++)
        {
            if (_ui.Button(x + 30 + (t * 31), 210, 30, TargetNames[t], p.EnvTarget[e] == t, "WHAT ADSR " + number.ToString() + " DRIVES") && p.EnvTarget[e] != t)
            {
                p.EnvTarget[e] = t;
                p.Env[at + 4] = Util.ClampF(p.Env[at + 4], t == Patch.TargetVolume ? -1f : -12f, t == Patch.TargetVolume ? 1f : 12f);
                p.Touch();
            }
        }

        bool loud = p.EnvTarget[e] == Patch.TargetVolume;
        float a = _ui.Slider(x, 198, 122, "ATTACK", p.Env[at], 0f, 10f, 3, true, "SECONDS");
        float d = _ui.Slider(x, 187, 122, "DECAY", p.Env[at + 1], 0f, 10f, 3, true, "SECONDS");
        float s = _ui.Slider(x, 176, 122, "SUSTAIN", p.Env[at + 2], 0f, 1f, 2, false, "LEVEL WHILE THE KEY IS HELD");
        float r = _ui.Slider(x, 165, 122, "RELEASE", p.Env[at + 3], 0f, 10f, 3, true, "SECONDS");
        float amount = _ui.Slider(x, 154, 122, "AMOUNT", p.Env[at + 4], loud ? -1f : -12f, loud ? 1f : 12f, loud ? 2 : 1, false,
            loud ? "HOW MUCH IT SHAPES THE VOLUME" : "SEMITONES, AT MOST ONE OCTAVE");
        SetEnv(p, at, a, d, s, r, amount);
        EnvelopePicture(x, 136, 122, 15, a, d, s, r);
    }

    private static void SetEnv(Patch p, int at, float a, float d, float s, float r, float amount)
    {
        if (a != p.Env[at] || d != p.Env[at + 1] || s != p.Env[at + 2] || r != p.Env[at + 3] || amount != p.Env[at + 4])
        {
            p.Env[at] = a;
            p.Env[at + 1] = d;
            p.Env[at + 2] = s;
            p.Env[at + 3] = r;
            p.Env[at + 4] = amount;
            p.Touch();
        }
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

    // ---- level and pan ------------------------------------------------------------------------------------

    private void Settings(Patch p)
    {
        _ui.Rect(0, 100, 256, 33, 26);
        float volume = _ui.Slider(3, 121, 122, "VOLUME", p.Volume, 0f, 1f, 2);
        float pan = _ui.Slider(3, 110, 122, "PAN", p.Pan, -1f, 1f, 2, false, "LEFT -1, RIGHT 1, RIGHT CLICK: 0");
        bool changed = volume != p.Volume || pan != p.Pan;
        p.Volume = volume;
        p.Pan = pan;
        if (p.Source == Patch.Sample)
        {
            float rate = _ui.Slider(131, 121, 122, "SPEED", p.Rate, 0.05f, 4f, 2, false, "PLAYBACK SPEED AT THE BASE NOTE");
            int baseNote = _ui.Stepper(175, 109, 60, Util.NoteName(p.BaseNote), p.BaseNote, 0, 127, "THE NOTE THAT PLAYS THE SAMPLE AT THIS SPEED");
            _ui.Label("BASE", 131, 110, Ui.Soft);
            changed |= rate != p.Rate || baseNote != p.BaseNote;
            p.Rate = rate;
            p.BaseNote = baseNote;
        }
        else
        {
            _ui.Label("LFO AND FX: ON THEIR SCREENS", 131, 116, Ui.Soft);
        }

        if (changed)
        {
            p.Touch();
        }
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
