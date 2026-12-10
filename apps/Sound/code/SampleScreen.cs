using ZTX16;
using ZTX16.Authoring;
using ZTX16.Collections;

namespace ZTX16Sound;

/// <summary>
/// The SAMPLE screen: edits samples. The sample comes from the project, from the microphone or from the ready-made set;
/// IMPORT puts another sample into it. A drag over the wave selects a part; the tools work on the part (or on the whole
/// sample): SLICE keeps the part as a new sample, CROP keeps only the part, DELETE removes it, REVERSE, NORMALIZE, FADE
/// IN/OUT and PITCH change it. The keyboard plays what is on the screen (C4 = as recorded).
/// </summary>
public sealed partial class App
{
    private const int SampleY = 120, SampleHeight = 86;
    private const int ToolStep = (W - 4) / 7;     // the 7 tool buttons share the width

    private static readonly string[] ToolNames = { "SLICE", "CROP", "DELETE", "REVERSE", "NORMAL", "FADE IN", "FADE OUT" };

    private readonly Wave _edit = new();
    private string _editName = "";           // the project sample being edited, or "" for a new one
    // The sample's history for Ctrl+Z / Ctrl+Y and the UNDO button: the data and the name, as they were.
    private readonly List<byte[]> _sampleUndo = new();
    private readonly List<string> _sampleUndoName = new();
    private readonly List<byte[]> _sampleRedo = new();
    private readonly List<string> _sampleRedoName = new();
    private int _selA = -1, _selB = -1;      // the selected frames
    private int _pitchShift;
    private Patch? _samplePatch;

    private bool _micOn;
    private float _micLevel;
    private int _micFrames;

    private void SampleScreen()
    {
        _ui.Rect(0, 34, W, 186, 13);
        if (_ui.Button(1, 222, 8, "<", false, "PREVIOUS SAMPLE OF THE PROJECT")) StepSample(-1);
        _ui.Rect(10, 222, 76, 9, Ui.Dark);
        _ui.Label(_editName.Length > 0 ? _editName : _edit.Data.Length > 0 ? "(NEW)" : "(NONE)", 12, 223, Ui.Accent, 73);
        if (_ui.Over(10, 222, 76, 9))
        {
            _ui.Tip = "CLICK: THE PROJECT'S SAMPLES";
            if (_ui.LeftHit) OpenChooser(KindSample);
        }

        if (_ui.Button(87, 222, 8, ">", false, "NEXT SAMPLE OF THE PROJECT")) StepSample(1);
        if (_ui.Icon(98, 222, 18, _micOn ? 2 : 3, _micOn, _micOn ? "STOP RECORDING" : "RECORD FROM THE MICROPHONE"))
        {
            if (_micOn) StopMic();
            else StartMic();
        }

        if (_ui.Button(118, 222, 36, "READY", false, "A READY-MADE SAMPLE: DRUMS, INSTRUMENTS, SOUND EFFECTS")) OpenChooser(KindReady);
        if (_ui.Button(156, 222, 36, "IMPORT", false, "PUT ANOTHER SAMPLE IN AT THE START OF THE SELECTION (OR AT THE END)")) OpenChooser(KindInsert);

        // Level meter while recording.
        _ui.Rect(196, 223, W - 198, 7, Ui.Back);
        _ui.Rect(196, 223, (int)(Util.ClampF(_micLevel, 0f, 1f) * (W - 198)), 7, _micLevel > 0.9f ? 7 : Ui.Green);

        SampleWave();
        SampleTools();
        Piano(1, 1, W - 4, 30);
    }

    private void SampleWave()
    {
        _ui.Rect(2, SampleY, WaveWidth + 2, SampleHeight, Ui.Back);
        int frames = _edit.Data.Length;
        if (_micOn)
        {
            int tenths = _micFrames / 4410, whole = tenths / 10, part = tenths % 10;
            _ui.Label("RECORDING " + whole.ToString() + "." + part.ToString() + " S", (W / 2) - 38, SampleY + 40, 7);
            return;
        }

        if (frames == 0)
        {
            _ui.Label("CHOOSE A SAMPLE, RECORD ONE OR TAKE A READY ONE", (W / 2) - 94, SampleY + 40, Ui.Soft);
            return;
        }

        if (_selA >= 0 && _selB > _selA)
        {
            int x0 = Column(_selA, frames), x1 = Util.Max(x0 + 1, Column(_selB, frames));
            _ui.Rect(3 + x0, SampleY, x1 - x0, SampleHeight, 26);
        }

        Peaks(_edit);
        for (int c = 0; c < WaveWidth; c++)
        {
            int lo = _peakLow[c] * (SampleHeight - 1) / 255, hi = _peakHigh[c] * (SampleHeight - 1) / 255;
            _ui.Rect(3 + c, SampleY + lo, 1, hi - lo + 1, Ui.Cyan);
        }

        int length100 = frames / 441, seconds = length100 / 100, hundredths = length100 % 100;
        string text = seconds.ToString() + "." + Util.Two(hundredths) + " S";
        if (_selA >= 0 && _selB > _selA)
        {
            int part100 = (_selB - _selA) / 441, ps = part100 / 100, ph = part100 % 100;
            text = text + ", SELECTED " + ps.ToString() + "." + Util.Two(ph) + " S";
        }

        _ui.Label(text, 4, SampleY - 9, Ui.Light);
        if (_ui.Over(2, SampleY, WaveWidth + 2, SampleHeight))
        {
            _ui.Tip = "DRAG: SELECT A PART, RIGHT CLICK: SELECT NOTHING";
            if (_ui.RightHit)
            {
                _selA = -1;
                _selB = -1;
            }
        }

        if (_ui.Press(951, 2, SampleY, WaveWidth + 2, SampleHeight))
        {
            _selA = FrameAt(_ui.X - 3, frames);
            _selB = _selA;
            _selAnchor = _selA;
        }

        if (_ui.Held(951) && _ui.Left)
        {
            int at = FrameAt(_ui.X - 3, frames);
            _selA = Util.Min(_selAnchor, at);
            _selB = Util.Max(_selAnchor, at);
        }
    }

    private int _selAnchor;

    private void SampleTools()
    {
        bool has = _edit.Data.Length > 0 && !_micOn;
        for (int i = 0; i < ToolNames.Length; i++)
        {
            if (_ui.Button(2 + (i * ToolStep), 98, ToolStep - 1, ToolNames[i], false, ToolTip(i)) && has)
            {
                Tool7(i);
            }
        }

        _ui.Label("PITCH", 2, 85, Ui.Light);
        int shift = _pitchShift;
        _pitchShift = _ui.Stepper(28, 84, 50, shift.ToString() + " ST", shift, -24, 24, "SEMITONES UP OR DOWN");
        if (_ui.Button(80, 84, 36, "APPLY", false, "CHANGE THE PITCH OF THE PART (ITS LENGTH CHANGES TOO)") && has && _pitchShift != 0)
        {
            Edit(Sounds.Pitch, _pitchShift);
        }

        if (_ui.Button(2, 70, 40, "SAVE", true, "WRITE IT INTO THE PROJECT'S SAMPLE (OR AS A NEW ONE)") && has) SaveSample();
        if (_ui.Button(44, 70, 40, "SAVE AS", false, "KEEP IT AS A NEW SAMPLE, WITH A SOUND THAT PLAYS IT") && has)
        {
            AskName(6, NameSample, _library.FreeName(6, _editName.Length > 0 ? _editName : "sample"));
        }

        if (_ui.Button(86, 70, 40, "UNDO", false, "BACK TO BEFORE THE LAST CHANGE (CTRL+Z)")) SampleUndo(false);
        if (_ui.Button(128, 70, 40, "REDO", false, "DO AGAIN WHAT UNDO TOOK BACK (CTRL+Y)")) SampleUndo(true);

        _ui.Label("THE KEYBOARD PLAYS IT: C4 AS RECORDED", 2, 48, Ui.Soft);
    }

    // Remembers the sample as it is now, before a change.
    private void PushSample()
    {
        _sampleUndo.Add(_edit.Data);
        _sampleUndoName.Add(_editName);
        if (_sampleUndo.Count > 30)
        {
            _sampleUndo.RemoveAt(0);
            _sampleUndoName.RemoveAt(0);
        }

        _sampleRedo.Clear();
        _sampleRedoName.Clear();
    }

    private void ClearSampleHistory()
    {
        _sampleUndo.Clear();
        _sampleUndoName.Clear();
        _sampleRedo.Clear();
        _sampleRedoName.Clear();
    }

    // Undo (or redo): goes back to the sample as it was before the last change.
    private void SampleUndo(bool redo)
    {
        List<byte[]> from = redo ? _sampleRedo : _sampleUndo, to = redo ? _sampleUndo : _sampleRedo;
        List<string> fromName = redo ? _sampleRedoName : _sampleUndoName, toName = redo ? _sampleUndoName : _sampleRedoName;
        if (from.Count == 0)
        {
            Status(redo ? "Nothing to redo" : "Nothing to undo");
            return;
        }

        to.Add(_edit.Data);
        toName.Add(_editName);
        int last = from.Count - 1;
        byte[] data = from[last];
        string name = fromName[last];
        from.RemoveAt(last);
        fromName.RemoveAt(last);
        _selA = -1;
        _selB = -1;
        SetEdit(data, name);
        Status(redo ? "Redone" : "Undone");
    }

    private static string ToolTip(int tool) => tool == 0 ? "CUT THE SELECTED PART OUT AS A NEW SAMPLE AND OPEN IT (THE ORIGINAL STAYS AS IT IS)"
        : tool == 1 ? "KEEP ONLY THE SELECTED PART" : tool == 2 ? "REMOVE THE SELECTED PART"
        : tool == 3 ? "PLAY THE PART BACKWARDS" : tool == 4 ? "MAKE THE PART AS LOUD AS IT CAN BE"
        : tool == 5 ? "THE PART STARTS SILENT AND GROWS" : "THE PART FADES TO SILENCE";

    private void Tool7(int tool)
    {
        if (tool == 0)
        {
            // SLICE: the selected part becomes a new sample of the project, which opens here. Ctrl+Z goes back.
            if (_selB <= _selA)
            {
                Status("SLICE: first drag over the wave to select a part");
                return;
            }

            byte[] part = Sounds.Process(_edit.Data, Sounds.Crop, _selA, _selB, 0f);
            string name = _library.FreeName(6, (_editName.Length > 0 ? _editName : "sample") + "_s");
            string from = _editName.Length > 0 ? _editName : "the sample";
            AddWave(name, false, part, false);
            PushSample();
            _selA = -1;
            _selB = -1;
            SetEdit(part, name);
            Status("New sample " + name + " (cut from " + from + ", which stays as it was)");
            return;
        }

        int op = tool == 1 ? Sounds.Crop : tool == 2 ? Sounds.Delete : tool == 3 ? Sounds.Reverse : tool == 4 ? Sounds.Normalize : tool == 5 ? Sounds.FadeIn : Sounds.FadeOut;
        Edit(op, 0f);
    }

    // Applies an edit to the selected part (or the whole sample).
    private void Edit(int op, float value)
    {
        int from = _selB > _selA ? _selA : 0, to = _selB > _selA ? _selB : 0;
        byte[] result = Sounds.Process(_edit.Data, op, from, to, value);
        if (result.Length == 0)
        {
            Status("Nothing would be left");
            return;
        }

        PushSample();
        SetEdit(result, _editName);
        if (op == Sounds.Crop || op == Sounds.Delete || op == Sounds.Pitch)
        {
            _selA = -1;
            _selB = -1;
        }
    }

    private void SetEdit(byte[] data, string name)
    {
        _edit.Data = data;
        _edit.Loaded = true;
        _edit.Touch();
        _editName = name;
        _samplePatch = null;
        if (data.Length > 0)
        {
            // A sound that plays what is on the screen, kept out of the project.
            _samplePatch = new Patch();
            _samplePatch.Source = Patch.Sample;
            _samplePatch.Direct = _edit;
            _samplePatch.Volume = 0.8f;
            _samplePatch.Env[3] = 0.1f;
        }
    }

    // Opens a project sample for editing.
    private void EditSample(string name)
    {
        Wave? w = _library.FindWave(false, name);
        if (w == null)
        {
            return;
        }

        ClearSampleHistory();
        _selA = -1;
        _selB = -1;
        SetEdit(w.Data, name);
    }

    private void StepSample(int delta)
    {
        var names = new List<string>();
        int at = -1;
        for (int i = 0; i < _library.Waves.Count; i++)
        {
            if (!_library.Waves[i].Table)
            {
                if (_library.Waves[i].Name == _editName) at = names.Count;
                names.Add(_library.Waves[i].Name);
            }
        }

        if (names.Count == 0)
        {
            Status("The project has no samples yet");
            return;
        }

        EditSample(names[(at + delta + names.Count) % names.Count]);
    }

    // IMPORT: another sample goes in at the start of the selection, or at the end.
    private void InsertSample(byte[] other)
    {
        int at = _selA >= 0 ? _selA : _edit.Data.Length;
        byte[] data = new byte[_edit.Data.Length + other.Length];
        byte[] head = at > 0 ? Sounds.Process(_edit.Data, Sounds.Crop, 0, at, 0f) : new byte[0];
        byte[] tail = at < _edit.Data.Length ? Sounds.Process(_edit.Data, Sounds.Crop, at, _edit.Data.Length, 0f) : new byte[0];
        Copy(head, data, 0);
        Copy(other, data, head.Length);
        Copy(tail, data, head.Length + other.Length);
        PushSample();
        SetEdit(data, _editName);
    }

    private static void Copy(byte[] from, byte[] to, int at)
    {
        for (int i = 0; i < from.Length; i++)
        {
            to[at + i] = from[i];
        }
    }

    // SAVE: into the project's sample; a new one asks for a name.
    private void SaveSample()
    {
        Wave? w = _editName.Length > 0 ? _library.FindWave(false, _editName) : null;
        if (w == null)
        {
            AskName(6, NameSample, _library.FreeName(6, "sample"));
            return;
        }

        w.Data = _edit.Data;
        w.Touch();
        Status("Saved into " + _editName + " (Ctrl+S writes it)");
    }

    // SAVE AS (and the microphone's recordings): a new sample of the project, with a sound that plays it.
    private void SaveTake(string name)
    {
        AddWave(name, false, _edit.Data, false);
        _editName = name;
        Status("Saved the sample " + name + " (Ctrl+S writes it)");
    }

    // ---- microphone ---------------------------------------------------------------------------------------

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
    }

    private void StopMic()
    {
        _micOn = false;
        _micLevel = 0f;
        byte[]? pcm = Sounds.MicStop();
        if (pcm == null)
        {
            Status("Nothing was recorded");
            return;
        }

        PushSample();
        _selA = -1;
        _selB = -1;
        SetEdit(pcm, "");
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
        if (_micFrames >= 44100 * 60 || _tab != TabSample)
        {
            StopMic();
        }
    }
}
