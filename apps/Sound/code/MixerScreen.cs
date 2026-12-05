using ZTX16;

namespace ZTX16Sound;

/// <summary>
/// The MIXER screen of the song: a strip per channel (volume fader, mute, the global filter switch and how much goes
/// to each global effect), the global filter, the two global effects and the master volume. The mixer is saved with
/// the song and heard at once.
/// </summary>
public sealed partial class App
{
    private int _globalFx;              // which global effect the screen shows

    private void MixerScreen()
    {
        SongDoc s = _library.Song;
        Transport(1, 222, false, "RECORDING IS ON THE SONG SCREEN");
        _ui.Label("MIXER OF " + s.Name, 62, 223, Ui.Light, 190);
        for (int c = 0; c < 8; c++)
        {
            Strip(s, c, 1 + (c * 31));
        }

        GlobalSection(s);
        Piano(1, 1, 252, 30);
    }

    private void Strip(SongDoc s, int c, int x)
    {
        _ui.Rect(x, 104, 30, 116, c % 2 == 0 ? 13 : 16);
        _ui.Label("CH" + c.ToString(), x + 6, 211, Ui.Light);
        float volume = _ui.Fader(600 + c, x + 9, 160, 12, 48, s.ChannelVolume[c], "CHANNEL VOLUME (RIGHT CLICK: TYPE IT)");
        int percent = Util.Round(volume * 100f);
        _ui.Label(percent.ToString(), x + 8, 151, Ui.Light);
        if (_ui.Button(x + 1, 140, 13, "M", s.Muted[c], "MUTE"))
        {
            s.Muted[c] = !s.Muted[c];
            s.TouchMixer();
        }

        if (_ui.Button(x + 16, 140, 13, "F", s.Filtered[c], "THROUGH THE GLOBAL FILTER"))
        {
            s.Filtered[c] = !s.Filtered[c];
            s.TouchMixer();
        }

        float send1 = MiniSlider(610 + c, x + 1, 128, 28, "1", s.Send1[c], "HOW MUCH GOES TO GLOBAL EFFECT 1 (RIGHT CLICK: TYPE IT)");
        float send2 = MiniSlider(620 + c, x + 1, 117, 28, "2", s.Send2[c], "HOW MUCH GOES TO GLOBAL EFFECT 2 (RIGHT CLICK: TYPE IT)");
        if (volume != s.ChannelVolume[c] || send1 != s.Send1[c] || send2 != s.Send2[c])
        {
            s.ChannelVolume[c] = volume;
            s.Send1[c] = send1;
            s.Send2[c] = send2;
            s.TouchMixer();
        }
    }

    // A small horizontal slider 0..1 with a one-letter label.
    private float MiniSlider(int id, int x, int y, int w, string label, float value, string tip)
    {
        _ui.Label(label, x, y + 1, Ui.Soft);
        int tx = x + 6, track = w - 6;
        _ui.Press(id, tx, y, track, 8);
        if (_ui.Held(id) && _ui.Left)
        {
            value = Util.ClampF((_ui.X - tx) / (float)(track - 2), 0f, 1f);
        }

        if (_ui.Over(x, y, w, 8))
        {
            _ui.Tip = tip;
            value = Util.ClampF(value + (_ui.Wheel * 0.05f), 0f, 1f);
            if (_ui.RightHit)
            {
                _ui.StartEdit(id);
            }
        }

        _ui.Rect(tx, y + 1, track, 6, Ui.Back);
        _ui.Rect(tx, y + 1, (int)(value * track), 6, value > 0f ? Ui.Purple : Ui.Back);
        float typed;
        if (_ui.Typed(id, tx, y - 1, track, out typed))
        {
            value = Util.ClampF(typed, 0f, 1f);
        }
        return Util.Round(value * 100f) / 100f;
    }

    private void GlobalSection(SongDoc s)
    {
        _ui.Rect(0, 34, 256, 68, 26);
        _ui.Label("GLOBAL FILTER", 3, 92, Ui.Cyan);
        int mode = Choices(ShortFilterNames, 3, 81, 124, s.FilterMode, "WHAT THE GLOBAL FILTER LETS THROUGH (FOR CHANNELS WITH F ON)");
        float cutoff = _ui.Slider(3, 70, 124, "CUTOFF", s.Cutoff, 20f, 20000f, 0, true, "HERTZ");
        float resonance = _ui.Slider(3, 59, 124, "RESONANCE", s.Resonance, 0f, 1f, 2);
        float master = _ui.Slider(3, 41, 124, "MASTER", s.Master, 0f, 1f, 2, false, "THE VOLUME OF EVERYTHING");

        if (_ui.Button(131, 91, 30, "FX 1", _globalFx == 0, "GLOBAL EFFECT 1")) _globalFx = 0;
        if (_ui.Button(162, 91, 30, "FX 2", _globalFx == 1, "GLOBAL EFFECT 2")) _globalFx = 1;
        int at = _globalFx * 3;
        float v1 = s.Fx[at], v2 = s.Fx[at + 1], level = s.Fx[at + 2];
        int type = Choices(EffectNames, 131, 80, 124, s.FxType[_globalFx], "WHAT THE GLOBAL EFFECT DOES");
        if (type != s.FxType[_globalFx] && type != 3)
        {
            v1 = type == 0 ? 15f : type == 1 ? 300f : 0.6f;
            v2 = type == 0 ? 3f : type == 1 ? 0.4f : 0.5f;
            level = level == 0f ? 0.5f : level;
        }

        if (type != 3)
        {
            EffectValues(type, 131, 68, 124, ref v1, ref v2, ref level);
            _ui.Label("MIX IS THE LEVEL IT RETURNS AT", 131, 37, Ui.Soft);
        }

        bool changed = mode != s.FilterMode || cutoff != s.Cutoff || resonance != s.Resonance || master != s.Master
            || type != s.FxType[_globalFx] || v1 != s.Fx[at] || v2 != s.Fx[at + 1] || level != s.Fx[at + 2];
        if (changed)
        {
            s.FilterMode = mode;
            s.Cutoff = cutoff;
            s.Resonance = resonance;
            s.Master = master;
            s.FxType[_globalFx] = type;
            s.Fx[at] = v1;
            s.Fx[at + 1] = v2;
            s.Fx[at + 2] = level;
            s.TouchMixer();
        }
    }
}
