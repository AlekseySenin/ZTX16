using ZTX16;

namespace ZTX16Sound;

/// <summary>
/// The LFO screen (the sound's two LFOs) and the FX screen (the sound's filter and two effects). Both belong to the
/// selected sound: whichever channel plays it gets them.
/// </summary>
public sealed partial class App
{
    private static readonly string[] LfoNames = { "TRI", "SAW", "R.SAW", "SQUARE", "SINE" };
    private static readonly string[] FilterNames = { "LOW PASS", "HIGH PASS", "BAND PASS", "OFF" };
    private static readonly string[] ShortFilterNames = { "LOW", "HIGH", "BAND", "OFF" };
    private static readonly string[] EffectNames = { "CHORUS", "DELAY", "REVERB", "NONE" };

    // The sound being edited, after the row that chooses it; null if there is none.
    private Patch? SoundTop()
    {
        ItemRow(222, KindSound, 1, 84);
        Patch? p = _library.FindPatch(_patch);
        if (p == null)
        {
            _ui.Label("NO SOUNDS YET: PRESS NEW", 80, 130, Ui.Soft);
        }

        Piano(1, 1, 252, 30);
        return p;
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

    // ---- LFO ----------------------------------------------------------------------------------------------

    private void LfoScreen()
    {
        Patch? p = SoundTop();
        if (p == null)
        {
            return;
        }

        Lfo(p, 0, 129);
        Lfo(p, 1, 36);
    }

    private void Lfo(Patch p, int l, int y)
    {
        _ui.Rect(0, y, 256, 90, l == 0 ? 13 : 26);
        int number = l + 1;
        _ui.Label("LFO " + number.ToString(), 4, y + 80, Ui.Cyan);
        int wave = Choices(LfoNames, 40, y + 79, 212, p.LfoWave[l], "THE SHAPE OF ITS SWING");
        int target = Choices(TargetNames, 40, y + 67, 212, p.LfoTarget[l], "WHAT IT DRIVES");
        _ui.Label("DRIVES", 4, y + 68, Ui.Soft);
        bool loud = target == Patch.TargetVolume;
        float amount = p.LfoAmount[l];
        if (target != p.LfoTarget[l])
        {
            amount = Util.ClampF(amount, loud ? -1f : -12f, loud ? 1f : 12f);
        }

        float hz = _ui.Slider(4, y + 54, 248, "SPEED", p.LfoHz[l], 0.01f, 60f, 2, true, "SWINGS A SECOND");
        amount = _ui.Slider(4, y + 43, 248, "AMOUNT", amount, loud ? -1f : -12f, loud ? 1f : 12f, loud ? 2 : 1, false,
            loud ? "HOW MUCH THE VOLUME SWINGS, RIGHT CLICK: 0" : "SEMITONES, AT MOST ONE OCTAVE, RIGHT CLICK: 0");
        if (wave != p.LfoWave[l] || target != p.LfoTarget[l] || hz != p.LfoHz[l] || amount != p.LfoAmount[l])
        {
            p.LfoWave[l] = wave;
            p.LfoTarget[l] = target;
            p.LfoHz[l] = hz;
            p.LfoAmount[l] = amount;
            p.Touch();
        }

        // Two seconds of the swing (or as much as fits).
        _ui.Rect(4, y + 4, 248, 34, Ui.Back);
        _ui.Rect(4, y + 20, 248, 1, Ui.Panel);
        float cycles = Util.ClampF(hz * 2f, 0.5f, 60f);
        for (int x = 0; x < 248; x++)
        {
            float t = x * cycles / 248f;
            int column = (int)((t - (int)t) * 60f);
            int v = SynthShape(wave == 0 ? 1 : wave == 1 ? 2 : wave == 2 ? 3 : wave == 3 ? 4 : 0, column, 60);
            _ui.Rect(4 + x, y + 20 + v, 1, 1, amount == 0f ? Ui.Mid : Ui.Accent);
        }
    }

    // ---- FX -----------------------------------------------------------------------------------------------

    private void FxScreen()
    {
        Patch? p = SoundTop();
        if (p == null)
        {
            return;
        }

        _ui.Rect(0, 172, 256, 48, 13);
        _ui.Label("FILTER", 4, 211, Ui.Cyan);
        int mode = Choices(FilterNames, 40, 210, 212, p.FilterMode, "WHICH PART OF THE SOUND IT LETS THROUGH");
        float cutoff = _ui.Slider(4, 197, 248, "CUTOFF", p.Cutoff, 20f, 20000f, 0, true, "HERTZ. AN ADSR OR LFO CAN MOVE IT (TARGET CUTOFF)");
        float resonance = _ui.Slider(4, 186, 248, "RESONANCE", p.Resonance, 0f, 1f, 2, false, "A PEAK AT THE CUTOFF");
        if (mode != p.FilterMode || cutoff != p.Cutoff || resonance != p.Resonance)
        {
            p.FilterMode = mode;
            p.Cutoff = cutoff;
            p.Resonance = resonance;
            p.Touch();
        }

        Effect(p, 0, 120);
        Effect(p, 1, 68);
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
}
