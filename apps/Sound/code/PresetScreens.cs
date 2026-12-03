using ZTX16;

namespace ZTX16Sound;

/// <summary>
/// The EFFECTS, FILTERS and LFO screens: presets that the SONG screen places on the shared units. TEST puts the preset
/// on the whole output, so that the piano is heard through it.
/// </summary>
public sealed partial class App
{
    private static readonly string[] EffectNames = { "CHORUS", "DELAY", "REVERB" };
    private static readonly string[] FilterNames = { "LOW PASS", "HIGH PASS", "BAND PASS" };
    private static readonly string[] LfoNames = { "TRIANGLE", "SAW", "REV SAW", "SQUARE" };

    private static readonly string[] RouteNames =
    {
        "FLT1 CUT", "FLT1 RES", "FLT2 CUT", "FLT2 RES", "FX1 VAL1", "FX1 VAL2", "FX1 MIX", "FX2 VAL1", "FX2 VAL2", "FX2 MIX",
    };

    private bool _test;

    private Preset? PresetTop(int kind)
    {
        ItemRow(222, kind, 1, 110);
        Preset? p = _library.FindPreset(kind, _preset[kind]);
        if (p == null)
        {
            _ui.Label("NO PRESETS YET: PRESS NEW", 78, 130, Ui.Soft);
        }
        else if (_ui.Button(226, 222, 28, "TEST", _test, "HEAR THE PIANO THROUGH THIS PRESET"))
        {
            if (_test)
            {
                StopTest();
            }
            else
            {
                StopPlaying();
                _test = true;
            }
        }

        Piano(1, 1, 252, 40);
        return p;
    }

    private void SetValue(Preset p, int index, float value)
    {
        if (value != p.V[index])
        {
            p.V[index] = value;
            p.Touch();
            _library.PresetsDirty = true;
            // The song holds the values, not the preset's name.
            for (int l = SongDoc.FirstUnit; l < SongDoc.FirstTarget; l++)
            {
                for (int i = 0; i < _library.Song.Lanes[l].Count; i++)
                {
                    _library.Song.Dirty |= PresetKind(l) == p.Kind && _library.Song.Lanes[l][i].Name == p.Name;
                }
            }

            _engine.Refresh();
        }
    }

    private void ChoiceRow(Preset p, string[] names, int y)
    {
        int w = 246 / names.Length;
        for (int i = 0; i < names.Length; i++)
        {
            if (_ui.Button(4 + (i * w), y, w - 2, names[i], (int)p.V[0] == i) && (int)p.V[0] != i)
            {
                SetValue(p, 0, i);
                if (p.Kind == Preset.Effect)
                {
                    SetValue(p, 1, i == 0 ? 15f : i == 1 ? 300f : 0.6f);
                    SetValue(p, 2, i == 0 ? 3f : i == 1 ? 0.4f : 0.5f);
                }
            }
        }
    }

    private void EffectScreen()
    {
        Preset? p = PresetTop(Preset.Effect);
        if (p == null)
        {
            return;
        }

        _ui.Rect(0, 130, 256, 90, 13);
        ChoiceRow(p, EffectNames, 206);
        int type = (int)p.V[0];
        if (type == 0)
        {
            SetValue(p, 1, _ui.Slider(6, 184, 244, "DELAY", p.V[1], 1f, 40f, 1, false, "MILLISECONDS"));
            SetValue(p, 2, _ui.Slider(6, 168, 244, "DEPTH", p.V[2], 0f, 20f, 1));
        }
        else if (type == 1)
        {
            SetValue(p, 1, _ui.Slider(6, 184, 244, "TIME", p.V[1], 1f, 1000f, 0, false, "MILLISECONDS"));
            SetValue(p, 2, _ui.Slider(6, 168, 244, "FEEDBACK", p.V[2], 0f, 0.95f, 2));
        }
        else
        {
            SetValue(p, 1, _ui.Slider(6, 184, 244, "SIZE", p.V[1], 0f, 1f, 2));
            SetValue(p, 2, _ui.Slider(6, 168, 244, "DECAY", p.V[2], 0f, 1f, 2));
        }

        SetValue(p, 3, _ui.Slider(6, 152, 244, "MIX", p.V[3], 0f, 1f, 2, false, "0: DRY, 1: ONLY THE EFFECT"));
        if (type == 0)
        {
            _ui.Label("A CHORUS MOVES WHEN AN LFO DRIVES ITS DELAY (VAL1)", 6, 136, Ui.Soft);
        }

        EffectPicture(p, type);
    }

    // Echoes over time.
    private void EffectPicture(Preset p, int type)
    {
        _ui.Rect(4, 48, 248, 76, Ui.Back);
        _ui.Rect(8, 52, 2, 66, Ui.Light);
        float level = p.V[3];
        if (type == 0)
        {
            _ui.Rect(10 + (int)(p.V[1] * 5f), 52, 2, (int)(66f * level), Ui.Purple);
        }
        else if (type == 1)
        {
            for (float x = p.V[1] * 0.2f; x < 236f && level > 0.02f; x += Util.ClampF(p.V[1] * 0.2f, 3f, 300f))
            {
                _ui.Rect(8 + (int)x, 52, 2, (int)(66f * level), Ui.Purple);
                level *= p.V[2];
            }
        }
        else
        {
            for (int x = 4 + (int)(p.V[1] * 12f); x < 236; x += 2)
            {
                _ui.Rect(8 + x, 52, 1, (int)(66f * level), Ui.Purple);
                level *= 0.9f + (p.V[2] * 0.095f);
            }
        }
    }

    private void FilterScreen()
    {
        Preset? p = PresetTop(Preset.Filter);
        if (p == null)
        {
            return;
        }

        _ui.Rect(0, 150, 256, 70, 13);
        ChoiceRow(p, FilterNames, 206);
        SetValue(p, 1, _ui.Slider(6, 184, 244, "CUTOFF", p.V[1], 20f, 20000f, 0, true, "HERTZ"));
        SetValue(p, 2, _ui.Slider(6, 168, 244, "RESONANCE", p.V[2], 0f, 1f, 2));

        // A sketch of the response over ten octaves from 20 Hz.
        _ui.Rect(4, 48, 248, 96, Ui.Back);
        float f = 20f;
        int before = -1;
        for (int x = 0; x < 248; x++)
        {
            float r = f / p.V[1], q = 0.5f + (p.V[2] * 4f);
            float a = 1f - (r * r), b = r / q, d = (a * a) + (b * b);
            float top = (int)p.V[0] == 0 ? 1f : (int)p.V[0] == 1 ? r * r * r * r : b * b;
            float power = top / Util.ClampF(d, 0.0001f, 1000000f);

            // Height by the power in steps of 3 dB: the VM has no logarithm.
            float level = 60f, v = power;
            while (v > 2f && level < 92f)
            {
                v *= 0.5f;
                level += 6f;
            }

            while (v < 1f && level > 0f)
            {
                v *= 2f;
                level -= 6f;
            }

            int y = 48 + Util.Clamp((int)(level + ((v - 1f) * 6f)), 0, 95);
            _ui.Line(4 + x, before < 0 ? y : before, 4 + x, y, Ui.Accent);
            before = y;
            f *= 1.02825f;
        }
    }

    private void LfoScreen()
    {
        Preset? p = PresetTop(Preset.Lfo);
        if (p == null)
        {
            return;
        }

        _ui.Rect(0, 184, 256, 36, 13);
        ChoiceRow(p, LfoNames, 208);
        SetValue(p, 1, _ui.Slider(6, 192, 180, "SPEED", p.V[1], 0.01f, 60f, 2, true, "HERTZ"));
        _ui.Rect(192, 187, 60, 19, Ui.Back);
        for (int x = 0; x < 60; x++)
        {
            int t = (x * 2) % 60;
            int wave = (int)p.V[0];
            int v = SynthShape(wave == 0 ? 1 : wave == 1 ? 2 : wave == 2 ? 3 : 4, t, 60);
            _ui.Rect(192 + x, 196 + (v / 2), 1, 1, Ui.Accent);
        }

        _ui.Label("DRIVES (RIGHT CLICK: 0). SOUNDS HAVE THEIR OWN LFO AMOUNTS.", 6, 174, Ui.Cyan);
        for (int r = 0; r < Preset.Routes; r++)
        {
            bool second = r >= 5;
            int x = second ? 131 : 3, y = 160 - ((r % 5) * 22);
            bool cutoff = r == 0 || r == 2;
            bool mix = r == 1 || r == 3 || r == 6 || r == 9;
            float range = cutoff ? 96f : mix ? 1f : 100f;
            SetValue(p, 2 + r, _ui.Slider(x, y, 122, RouteNames[r], p.V[2 + r], -range, range, mix ? 2 : 1, false,
                cutoff ? "SEMITONES" : mix ? "AMOUNT" : "IN THE VALUE'S OWN UNITS"));
        }
    }

    // ---- test ---------------------------------------------------------------------------------------------

    private void StopTest()
    {
        if (_test)
        {
            _test = false;
            _engine.ClearUnits();
        }
    }

    // Filter 1, effect 1 and LFO 1 carry the presets being tested; LFO 1 is heard on what it drives.
    private void UpdateTest()
    {
        if (!_test)
        {
            return;
        }

        Preset? fx = _library.FindPreset(Preset.Effect, _preset[0]), filter = _library.FindPreset(Preset.Filter, _preset[1]);
        Preset? lfo = _tab == TabLfo ? _library.FindPreset(Preset.Lfo, _preset[2]) : null;
        if (fx != null && _tab != TabFilters)
        {
            Audio.SetEffect(0, (EffectType)(int)fx.V[0], fx.V[1], fx.V[2], fx.V[3]);
            Audio.AssignProcessor(ProcessorUnit.Fx1, 8);
        }

        if (filter != null && _tab != TabEffects)
        {
            Audio.SetFilter(0, (FilterMode)(int)filter.V[0], filter.V[1], filter.V[2]);
            Audio.AssignProcessor(ProcessorUnit.Filter1, 8);
        }

        if (lfo != null)
        {
            Audio.SetLfo(0, (LfoWaveform)(int)lfo.V[0], lfo.V[1]);
            Audio.RouteLfoToProcessor(0, ProcessorUnit.Filter1, ProcessorParameter.Cutoff, lfo.V[2]);
            Audio.RouteLfoToProcessor(0, ProcessorUnit.Filter1, ProcessorParameter.Resonance, lfo.V[3]);
            for (int i = 0; i < 3; i++)
            {
                Audio.RouteLfoToProcessor(0, ProcessorUnit.Fx1, (ProcessorParameter)i, lfo.V[6 + i]);
            }
        }
    }
}
