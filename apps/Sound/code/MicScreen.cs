using ZTX16;
using ZTX16.Authoring;

namespace ZTX16Sound;

/// <summary>
/// The MIC screen: records a sample from the microphone. While there is a recording the keyboard plays it; SAVE keeps
/// it as a sample of the project, with a new sound that plays it.
/// </summary>
public sealed partial class App
{
    private bool _micOn;
    private float _micLevel;
    private int _micFrames;
    private readonly Wave _micWave = new();
    private Patch? _micPatch;

    private void MicScreen()
    {
        _ui.Rect(0, 34, 256, 186, 13);
        if (_ui.Icon(4, 210, 24, _micOn ? 2 : 3, _micOn, _micOn ? "STOP RECORDING" : "RECORD FROM THE MICROPHONE"))
        {
            if (_micOn) StopMic();
            else StartMic();
        }

        int seconds10 = (_micOn ? _micFrames : _micWave.Data.Length) / 4410;
        _ui.Label(_micOn ? "RECORDING" : _micWave.Data.Length > 0 ? "RECORDED" : "PRESS RECORD", 34, 211, _micOn ? 7 : Ui.Light);
        int whole = seconds10 / 10, tenth = seconds10 % 10;
        _ui.Label(whole.ToString() + "." + tenth.ToString() + " S", 110, 211, Ui.Light);

        // Level meter.
        _ui.Rect(4, 196, 248, 8, Ui.Back);
        int level = (int)(Util.ClampF(_micLevel, 0f, 1f) * 248f);
        _ui.Rect(4, 196, level, 8, _micLevel > 0.9f ? 7 : Ui.Green);

        // The recording.
        _ui.Rect(2, 100, 252, 90, Ui.Back);
        if (_micWave.Data.Length > 0 && !_micOn)
        {
            Peaks(_micWave);
            for (int c = 0; c < 250; c++)
            {
                int lo = _peakLow[c] * 89 / 255, hi = _peakHigh[c] * 89 / 255;
                _ui.Rect(3 + c, 100 + lo, 1, hi - lo + 1, Ui.Cyan);
            }

            _ui.Label("PLAY IT ON THE KEYBOARD (C4 PLAYS IT AS RECORDED)", 4, 88, Ui.Soft);
            if (_ui.Button(4, 72, 60, "SAVE", true, "KEEP IT AS A SAMPLE, WITH A SOUND THAT PLAYS IT"))
            {
                AskName(6, NameSample, _library.FreeName(6, "mic"));
            }

            if (_ui.Button(68, 72, 60, "DISCARD", false))
            {
                _micWave.Data = new byte[0];
                _micWave.Touch();
                _micPatch = null;
            }
        }
        else if (!_micOn)
        {
            _ui.Label("RECORD A SOUND, THEN PLAY IT OR SAVE IT", 40, 140, Ui.Soft);
        }

        Piano(1, 1, 252, 30);
    }

    private void StartMic()
    {
        StopPlaying();
        if (!Sounds.MicStart())
        {
            Status("No microphone found");
            return;
        }

        _micOn = true;
        _micFrames = 0;
        _micPatch = null;
    }

    private void StopMic()
    {
        _micOn = false;
        _micLevel = 0f;
        byte[]? pcm = Sounds.MicStop();
        _micWave.Data = pcm ?? new byte[0];
        _micWave.Loaded = true;
        _micWave.Touch();
        if (pcm == null)
        {
            Status("Nothing was recorded");
            return;
        }

        // A sound that plays the recording, kept out of the project until it is saved.
        _micPatch = new Patch();
        _micPatch.Source = Patch.Sample;
        _micPatch.Direct = _micWave;
        _micPatch.Volume = 0.8f;
        _micPatch.Env[3] = 0.1f;
    }

    // Each tick while recording: take in what the microphone heard.
    private void UpdateMic()
    {
        if (!_micOn)
        {
            return;
        }

        _micLevel = Sounds.MicLevel();
        _micFrames = Sounds.MicLength();
        if (_micFrames >= 44100 * 60 || _tab != TabMic)
        {
            StopMic();
        }
    }

    // SAVE: the recording becomes a sample of the project, with a sound that plays it.
    private void SaveTake(string name)
    {
        byte[] data = _micWave.Data;
        _micWave.Data = new byte[0];
        _micPatch = null;
        AddWave(name, false, data);
        Status("Saved the sample " + name + " (Ctrl+S writes it)");
    }
}
