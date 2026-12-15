using ZTX16;
using ZTX16.Authoring;
using ZTX16.Collections;

namespace ZTX16Sound;

/// <summary>
/// The ZTX16 sound editor (F5). Screens: SONG (loops on eight channel lanes, the mixer's song), LOOP (piano roll),
/// SEQ (step sequencer with kits), SOUND (everything about one sound: source, ADSRs, LFOs, levels, filter, effects),
/// MIXER (channel strips, global filter and effects) and SAMPLE (record, make and edit samples). The computer keyboard
/// is a piano on every screen: Z..M and S..J from C of the octave, Q..P and 2..0 one octave higher; on SEQ (and when
/// a kit records into the song) its white keys play the tracks. The toolbar's OCT buttons or Up and Down change the
/// octave, Space plays.
/// </summary>
public sealed partial class App : ICartridge
{
    private static int W => Graphics.ScreenWidth;      // screen width: the editor screen size of the settings (F8)
    private const int ToolbarY = 245, TabsY = 233;      // the screens use y 0..231
    private const int TabSong = 0, TabLoop = 1, TabSeq = 2, TabSound = 3, TabMixer = 4, TabSample = 5;
    private const int WindowNone = 0, WindowNew = 1, WindowOpen = 2, WindowName = 3, WindowConfirm = 4;
    private const int AskDelete = 1, AskProject = 2, AskSong = 3;
    private const int NameNew = 0, NameCopy = 1, NameRename = 2, NameSample = 3;
    private const int KindSound = 3, KindLoop = 4, KindSong = 5, KindProject = 6, KindPresetSound = 7, KindPresetLoop = 8;
    private const int KindKit = 9, KindPattern = 10, KindSample = 11, KindReady = 12, KindInsert = 13;

    private static readonly string[] Tabs = { "SONG", "LOOP", "SEQ", "SOUND", "MIXER", "SAMPLE" };
    private static readonly string[] Tools = { "NEW", "OPEN", "SAVE", "SAVE AS", "IMPORT", "EXPORT" };
    private static readonly string[] Kinds =
    {
        "", "", "", "SOUND", "LOOP", "SONG", "PROJECT", "PRESET SOUND", "PRESET LOOP", "KIT", "PATTERN", "SAMPLE", "READY SAMPLE", "SAMPLE TO IMPORT",
    };

    // Piano keys from C: white and black in order.
    private static readonly Key[] LowKeys =
    {
        Key.Z, Key.S, Key.X, Key.D, Key.C, Key.V, Key.G, Key.B, Key.H, Key.N, Key.J, Key.M,
    };

    private static readonly Key[] HighKeys =
    {
        Key.Q, Key.Digit2, Key.W, Key.Digit3, Key.E, Key.R, Key.Digit5, Key.T, Key.Digit6, Key.Y, Key.Digit7, Key.U,
        Key.I, Key.Digit9, Key.O, Key.Digit0, Key.P,
    };

    private readonly Library _library = new();
    private readonly Ui _ui = new();
    private Engine _engine = null!;
    private int _tab = TabSound;
    private int _octave = 4;
    private string _patch = "", _pattern = "";
    private readonly int[] _keyNotes = new int[29];
    private int _mouseNote = -1;
    private string _kit = "";           // the kit the keyboard plays into the song
    private bool _overwrite;

    private string _status = "";
    private int _statusTicks;
    private int _blink;
    private int _dialog;                // 1 import, 2 export
    private string _exportPath = "";

    // Windows.
    private int _window;
    private int _nameKind, _namePurpose;
    private string _name = "";
    private int _ask;
    private string _askText = "", _pending = "";
    private readonly List<string> _choices = new();
    private int _choiceKind;            // as Kinds
    private int _choiceScroll;

    public void Initialize()
    {
        _engine = new Engine(_library);
        for (int i = 0; i < _keyNotes.Length; i++)
        {
            _keyNotes[i] = -1;
        }

        Graphics.UsePalette("default");
        string project = FirstProject();
        if (project.Length > 0)
        {
            OpenProject(project);
        }
        else
        {
            Status("No project: make one in the Console (F2) with NEW name");
        }
    }

    public void Tick()
    {
        string request = Apps.Request();
        if (request.Length > 0)
        {
            OpenRequest(request);
        }

        _blink++;
        if (_statusTicks > 0)
        {
            _statusTicks--;
        }

        PollDialog();
        Keys();
        _engine.Update();
        if (_engine.Wrapped && _recording)
        {
            _overwrite = true;           // the next note of a repeated stretch replaces the last take
        }

        UpdateMic();
    }

    public void Render()
    {
        _ui.Lift = Graphics.ScreenHeight - 256;            // a taller screen: the layout stays at the top, the piano grows
        _ui.Begin();
        bool modal = _window != WindowNone;
        _ui.Blocked = modal;
        _ui.Rect(0, -_ui.Lift, W, Graphics.ScreenHeight, Ui.Panel);
        Toolbar();
        TabRow();
        if (_library.Project.Length > 0)
        {
            if (_tab == TabSong) SongScreen();
            else if (_tab == TabLoop) LoopScreen();
            else if (_tab == TabSound) SoundScreen();
            else if (_tab == TabSeq) SeqScreen();
            else if (_tab == TabMixer) MixerScreen();
            else SampleScreen();
        }

        MousePianoRelease();
        if (!_ui.Left && _dragLength > 0)
        {
            _dragLength = 0;
        }

        _ui.Blocked = false;
        if (modal)
        {
            WindowFrame();
        }
        else
        {
            Tooltip();
        }
    }

    // ---- piano --------------------------------------------------------------------------------------------

    private Patch? PianoPatch()
    {
        // Recording into a song channel plays the chosen sound; the loop and song screens otherwise play the loop's
        // sound; the other screens the selected sound.
        if (_tab == TabSample && _samplePatch != null)
        {
            return _samplePatch;
        }

        if (_tab == TabSong && _armed >= 0)
        {
            return _library.FindPatch(_patch);
        }

        Pattern? p = _library.FindPattern(_pattern);
        Patch? patch = (_tab == TabLoop || _tab == TabSong) && p != null ? _library.FindPatch(p.Patch) : null;
        return patch ?? _library.FindPatch(_patch);
    }

    private void Keys()
    {
        bool ctrl = Input.IsKeyDown(Key.LeftControl) || Input.IsKeyDown(Key.RightControl);
        bool quiet = _window != WindowNone || ctrl || _ui.Editing;
        for (int i = 0; i < _keyNotes.Length; i++)
        {
            Key key = i < 12 ? LowKeys[i] : HighKeys[i - 12];
            if (_keyNotes[i] >= 0 && !Input.IsKeyDown(key))
            {
                int released = _keyNotes[i];
                _keyNotes[i] = -1;
                NoteOff(released);
            }

            if (!quiet && Input.WasKeyPressed(key))
            {
                int note = Util.Clamp(((_octave + 1) * 12) + i, 0, 127);
                _keyNotes[i] = note;
                NoteOn(note);
            }
        }

        if (_tab == TabSeq)
        {
            DigitTracks(quiet);
        }

        if (_window != WindowNone)
        {
            WindowKeys();
            return;
        }

        if (_ui.Editing)
        {
            return;
        }

        if (ctrl)
        {
            if (Input.WasKeyPressed(Key.S)) SaveAll();
            if (Input.WasKeyPressed(Key.O)) Tool(1);
            // The SAMPLE screen has its own history (the sample's data); the others undo notes and clips.
            if (Input.WasKeyPressed(Key.Z))
            {
                if (_tab == TabSample) SampleUndo(false);
                else Undo();
            }

            if (Input.WasKeyPressed(Key.Y))
            {
                if (_tab == TabSample) SampleUndo(true);
                else Redo();
            }

            return;
        }

        if (Input.WasKeyPressed(Key.Up)) SetOctave(_octave + 1);
        if (Input.WasKeyPressed(Key.Down)) SetOctave(_octave - 1);
        if (Input.WasKeyPressed(Key.Space)) PlayPause();
        if (Input.WasKeyPressed(Key.Escape))
        {
            if (_engine.Mode != Engine.Stopped) StopPlaying();
            else Apps.Back();
        }

        if (Input.WasKeyPressed(Key.Delete)) DeleteSelected();
    }

    private void SetOctave(int octave)
    {
        _octave = Util.Clamp(octave, 0, 8);
        int o = _octave;
        Status("Octave " + o.ToString());
    }

    private void NoteOn(int note)
    {
        if (KitKey(note))
        {
            return;
        }

        Patch? p = PianoPatch();
        if (p == null)
        {
            Status("No sound to play: make one on the SOUND screen");
            return;
        }

        if (!_engine.PianoOn(p, note, _tab == TabSong ? _armed : -1))
        {
            Status("This sound has no sample or wavetable yet");
        }

        RecordOn(note);
    }

    private void NoteOff(int note)
    {
        List<KitTrack>? tracks = KeyTracks();
        if (tracks != null)
        {
            int index = TrackOfNote(note);
            if (index >= 0 && index < tracks.Count)
            {
                _engine.PianoOff(tracks[index].Pitch);
            }

            return;
        }

        _engine.PianoOff(note);
        RecordOff(note);
    }

    private void MouseNote(int note)
    {
        if (note == _mouseNote)
        {
            return;
        }

        if (_mouseNote >= 0)
        {
            NoteOff(_mouseNote);
        }

        _mouseNote = note;
        if (note >= 0)
        {
            NoteOn(note);
        }
    }

    private void MousePianoRelease()
    {
        if (_mouseNote >= 0 && !_ui.Left)
        {
            MouseNote(-1);
        }
    }

    // A piano on the screen from the current octave: three octaves (21 white keys) if it is wide, else two (14).
    private void Piano(int x, int y, int w, int h)
    {
        y -= _ui.Lift;                                      // down to the bottom of a taller screen
        h += _ui.Lift;
        int keys = w >= 300 ? 36 : 24, keyWidth = w / (keys / 12 * 7), first = (_octave + 1) * 12;
        int white = 0, hit = -1;
        for (int i = 0; i < keys; i++)
        {
            if (!Util.IsBlack(i))
            {
                int kx = x + (white * keyWidth), note = first + i;
                _ui.Rect(kx, y, keyWidth - 1, h, _engine.PianoHolds(note) ? Ui.Accent : Ui.Light);
                if (_ui.Inside(kx, y, keyWidth, h))
                {
                    hit = note;
                }

                if (i % 12 == 0)
                {
                    int octave = _octave + (i / 12);
                    _ui.Label("C" + octave.ToString(), kx + 2, y + 1, Ui.Mid);
                }

                white++;
            }
        }

        white = 0;
        for (int i = 0; i < keys; i++)
        {
            if (Util.IsBlack(i))
            {
                int kx = x + (white * keyWidth) - (keyWidth / 3), note = first + i, bw = (keyWidth * 2) / 3, by = y + (h * 2 / 5);
                _ui.Rect(kx, by, bw, y + h - by, _engine.PianoHolds(note) ? Ui.Accent : Ui.Back);
                if (_ui.Inside(kx, by, bw, y + h - by))
                {
                    hit = note;
                }
            }
            else
            {
                white++;
            }
        }

        if (_ui.Press(77, x, y, w, h) || _ui.Held(77))
        {
            if (hit >= 0 && hit <= 127)
            {
                MouseNote(hit);
            }
        }
    }

    // ---- toolbar, tabs ------------------------------------------------------------------------------------

    private void Toolbar()
    {
        _ui.Rect(0, ToolbarY, W, 11, Ui.Blue);
        int x = 1;
        for (int i = 0; i < Tools.Length; i++)
        {
            int w = (Tools[i].Length * 4) + 4;
            if (_ui.Button(x, ToolbarY + 1, w, Tools[i], false))
            {
                Tool(i);
            }

            x += w + 2;
        }

        // Keyboard octave: down, the octave, up.
        int octave = _octave;
        if (_ui.Button(x, ToolbarY + 1, 9, "-", false, "KEYBOARD AN OCTAVE DOWN (DOWN ARROW)")) SetOctave(_octave - 1);
        _ui.Rect(x + 10, ToolbarY + 1, 20, 9, Ui.Dark);
        _ui.Label("OCT" + octave.ToString(), x + 11, ToolbarY + 2, Ui.Light);
        if (_ui.Button(x + 31, ToolbarY + 1, 9, "+", false, "KEYBOARD AN OCTAVE UP (UP ARROW)")) SetOctave(_octave + 1);
        x += 43;

        string text = _statusTicks > 0 ? _status : (_library.Dirty ? "*" : "") + Util.FileName(_library.Project);
        _ui.Label(text, x + 1, ToolbarY + 2, Ui.Light, W - 1 - x);
        if (_statusTicks > 0 && text.Length * 4 > W - 2 - x && _ui.Over(x, ToolbarY, W - x, 11))
        {
            _ui.Tip = text;
        }
    }

    private void TabRow()
    {
        for (int i = 0; i < Tabs.Length; i++)
        {
            int x = (i * W) / Tabs.Length, w = (((i + 1) * W) / Tabs.Length) - x - 1;
            bool over = _ui.Over(x, TabsY, w, 11);
            _ui.Rect(x, TabsY, w, 11, i == _tab ? 11 : over ? 29 : 24);
            _ui.Label(Tabs[i], x + 3, TabsY + 2, Ui.Back);
            if (over && _ui.LeftHit)
            {
                SetTab(i);
            }
        }
    }

    private void SetTab(int tab)
    {
        if (_engine.Mode != Engine.Stopped && (tab == TabLoop || tab == TabSong || tab == TabSeq) && tab != _tab)
        {
            StopPlaying();
        }

        _tab = tab;
        _ui.EditId = 0;
    }

    private void Tooltip()
    {
        string text = _ui.Tip;
        if (text.Length == 0)
        {
            return;
        }

        int w = Util.Min(W - 4, (text.Length * 4) + 5), x = Util.Clamp(_ui.X + 6, 0, W - 1 - w), y = _ui.Y - 14;
        if (y < 0)
        {
            y = _ui.Y + 8;
        }

        _ui.Rect(x, y, w, 10, Ui.Back);
        _ui.Frame(x, y, w, 10, Ui.Mid);
        _ui.Label(text, x + 3, y + 2, Ui.Light, w - 4);
    }

    private void Status(string text)
    {
        _status = text;
        _statusTicks = 240;
    }

    // What the toolbar works on, as in Kinds.
    private int CurrentKind() => _tab == TabSong || _tab == TabMixer ? KindSong : _tab == TabLoop || _tab == TabSeq ? KindLoop : KindSound;

    private string CurrentName()
    {
        int kind = CurrentKind();
        return kind == KindSong ? _library.Song.Name : kind == KindLoop ? _pattern : _patch;
    }

    private void Tool(int index)
    {
        if (_library.Project.Length == 0 && index != 1)
        {
            Status("Open a project first");
            return;
        }

        if (index == 0) _window = WindowNew;
        if (index == 1) OpenChooser(CurrentKind());
        if (index == 2) SaveAll();
        if (index == 3 && CurrentName().Length > 0) AskName(CurrentKind(), NameCopy, CurrentName());
        if (index == 4)
        {
            _dialog = Apps.OpenDialog("wav;wavetable;instrument;sequence;song") ? 1 : 0;
        }

        if (index == 5)
        {
            Export();
        }
    }

    private void SaveAll()
    {
        string error = _library.Save();
        Status(error.Length > 0 ? "Not saved: " + error : "Saved");
    }

    private void Export()
    {
        int kind = CurrentKind();
        string name = CurrentName();
        Patch? p = kind == KindSound ? _library.FindPatch(name) : null;
        _exportPath = kind == KindSong ? _library.Path("songs", name, ".song")
            : kind == KindLoop ? _library.Path("sequences", name, ".sequence")
            : p != null && p.Source == Patch.Sample && p.Resource.Length > 0 ? _library.Path("samples", p.Resource, ".wav")
            : _library.Path("instruments", name, ".instrument");
        if (name.Length == 0)
        {
            Status("Nothing to export");
            return;
        }

        string error = _library.Save();
        if (error.Length > 0)
        {
            Status("Not saved: " + error);
            return;
        }

        string file = Util.FileName(_exportPath);
        string extension = Strings.Sub(file, Strings.LastIndexOf(file, '.') + 1);
        _dialog = Apps.SaveDialog(file, extension) ? 2 : 0;
    }

    private void PollDialog()
    {
        if (_dialog == 0)
        {
            return;
        }

        int state = Apps.DialogState();
        if (state == 0)
        {
            return;
        }

        int dialog = _dialog;
        _dialog = 0;
        if (state != 1)
        {
            return;
        }

        if (dialog == 2)
        {
            string failed = Sounds.Export(_exportPath);
            Status(failed.Length > 0 ? "Export failed: " + failed : "Exported " + Apps.DialogName());
            return;
        }

        string path = Sounds.Import(_library.Project);
        if (path.Length == 0)
        {
            Status("Import failed: " + Sounds.Error());
            return;
        }

        Imported(path);
        Status("Imported " + Util.FileName(path));
    }

    private void Imported(string path)
    {
        string name = Util.Stem(path), lower = Strings.ToLower(path);
        if (Strings.EndsWith(lower, ".instrument"))
        {
            _library.LoadPatch(name);
            _patch = name;
            SetTab(TabSound);
        }
        else if (Strings.EndsWith(lower, ".sequence"))
        {
            _library.LoadPattern(name);
            _pattern = name;
            SetTab(TabLoop);
        }
        else if (Strings.EndsWith(lower, ".song"))
        {
            _library.Songs.Add(name);
            OpenSong(name);
        }
        else
        {
            AddWave(name, Strings.EndsWith(lower, ".wavetable"), null, true);
        }
    }

    // A new sample or wavetable: the selected sound plays it if it is of that kind, or else a new sound does. With
    // open, the SOUND screen shows it.
    private void AddWave(string name, bool table, byte[]? data, bool open)
    {
        var w = new Wave();
        w.Name = name;
        w.Table = table;
        if (data != null)
        {
            w.Data = data;
            w.Loaded = true;
            w.Touch();
        }

        _library.Waves.Add(w);
        int source = table ? Patch.Table : Patch.Sample;
        Patch? p = _library.FindPatch(_patch);
        if (_tab != TabSound || !open || p == null || p.Source != source)
        {
            p = new Patch();
            p.Name = _library.Taken(KindSound, name) ? _library.FreeName(KindSound, name) : name;
            p.Source = source;
            _library.Patches.Add(p);
            _patch = p.Name;
        }

        p.Resource = name;
        p.Touch();
        if (open)
        {
            SetTab(TabSound);
            _page = PageMain;
        }
    }

    // ---- projects -----------------------------------------------------------------------------------------

    private static string FirstProject()
    {
        string chosen = Apps.Project();     // the current project: the one opened at start (F9) or the Console went into
        if (Projects.IsProject(chosen))
        {
            return chosen;
        }

        if (Projects.IsProject("/HelloWorld"))
        {
            return "/HelloWorld";
        }

        List<string> all = ProjectList();
        return all.Count > 0 ? all[0] : "";
    }

    private static List<string> ProjectList()
    {
        var result = new List<string>();
        List<string> lines = Strings.Split(Workspace.List("/") ?? "", '\n');
        for (int i = 0; i < lines.Count; i++)
        {
            if (Strings.EndsWith(lines[i], "/"))
            {
                string path = "/" + Strings.Sub(lines[i], 0, lines[i].Length - 1);
                if (Projects.IsProject(path))
                {
                    result.Add(path);
                }
            }
        }

        return result;
    }

    private void OpenProject(string project)
    {
        _engine.Reset();
        string error = _library.Open(project);
        bool seeded = false;
        if (error.Length == 0 && _library.Patches.Count == 0 && _library.Patterns.Count == 0 && _library.Waves.Count == 0 && _library.Songs.Count == 0)
        {
            // A new project starts with the ready instruments and sound effects, written at once so games can use them.
            Presets.Seed(_library);
            error = _library.Save();
            seeded = error.Length == 0;
        }

        _patch = _library.Patches.Count > 0 ? _library.Patches[0].Name : "";
        _pattern = _library.Patterns.Count > 0 ? _library.Patterns[0].Name : "";
        ResetSong();
        _note = null;
        Status(error.Length > 0 ? error : seeded ? "New project: added 10 instruments and 10 sound effects" : "Opened " + Util.FileName(project));
    }

    // EDIT file in the Console.
    private void OpenRequest(string path)
    {
        string project = Util.Parent(path);
        while (project != "/" && !Projects.IsProject(project))
        {
            project = Util.Parent(project);
        }

        if (project == "/")
        {
            Status("The file is not in a project");
            return;
        }

        if (project != _library.Project)
        {
            if (_library.Dirty)
            {
                _pending = project;
                Ask(AskProject, "Save " + Util.FileName(_library.Project) + " first?");
                return;
            }

            OpenProject(project);
        }

        string name = Util.Stem(path), lower = Strings.ToLower(path);
        if (Strings.EndsWith(lower, ".instrument") && _library.FindPatch(name) != null)
        {
            _patch = name;
            SetTab(TabSound);
        }
        else if (Strings.EndsWith(lower, ".sequence") && _library.FindPattern(name) != null)
        {
            _pattern = name;
            SetTab(TabLoop);
        }
        else if (Strings.EndsWith(lower, ".song"))
        {
            AskOpenSong(name);
        }
    }

    private void AskOpenSong(string name)
    {
        if (_library.Song.Dirty && name != _library.Song.Name)
        {
            _pending = name;
            Ask(AskSong, "Save " + _library.Song.Name + " first?");
            return;
        }

        OpenSong(name);
    }

    private void OpenSong(string name)
    {
        StopPlaying();
        if (name != _library.Song.Name || !_library.Song.Dirty)
        {
            string error = _library.LoadSong(name);
            if (error.Length > 0)
            {
                Status(error);
            }
        }

        ResetSong();
        SetTab(TabSong);
    }

    // ---- windows ------------------------------------------------------------------------------------------

    private void AskName(int kind, int purpose, string name)
    {
        _window = WindowName;
        _nameKind = kind;
        _namePurpose = purpose;
        _name = purpose == NameCopy ? name + "2" : name;
        Input.GetText();
    }

    private void NewItem(int kind)
    {
        if (kind == KindPresetSound || kind == KindPresetLoop)
        {
            OpenChooser(kind);
            return;
        }

        if (kind == KindLoop && _tab == TabSeq)
        {
            kind = KindPattern;
        }

        string stem = kind == KindSound ? "sound" : kind == KindLoop ? "loop" : kind == KindPattern ? "beat" : "song";
        AskName(kind, NameNew, _library.FreeName(kind, stem));
    }

    private void Ask(int what, string text)
    {
        _window = WindowConfirm;
        _ask = what;
        _askText = text;
    }

    private void OpenChooser(int kind)
    {
        _window = WindowOpen;
        _choiceKind = kind;
        _choiceScroll = 0;
        _choices.Clear();
        if (kind == KindProject)
        {
            List<string> projects = ProjectList();
            for (int i = 0; i < projects.Count; i++) _choices.Add(projects[i]);
        }
        else if (kind == KindSong)
        {
            for (int i = 0; i < _library.Songs.Count; i++) _choices.Add(_library.Songs[i]);
        }
        else if (kind == KindLoop)
        {
            for (int i = 0; i < _library.Patterns.Count; i++) _choices.Add(_library.Patterns[i].Name);
        }
        else if (kind == KindSound)
        {
            for (int i = 0; i < _library.Patches.Count; i++) _choices.Add(_library.Patches[i].Name);
        }
        else if (kind == KindPresetSound)
        {
            for (int i = 0; i < Presets.SoundCount; i++) _choices.Add(Presets.SoundName(i));
        }
        else if (kind == KindPresetLoop)
        {
            for (int i = 0; i < Presets.LoopCount; i++) _choices.Add(Presets.LoopName(i));
        }
        else if (kind == KindKit)
        {
            for (int i = 0; i < Presets.Kits.Length; i++) _choices.Add(Presets.Kits[i]);
            for (int i = 0; i < _library.Kits.Count; i++) _choices.Add(_library.Kits[i].Name);
        }
        else if (kind == KindReady)
        {
            for (int i = 0; i < Presets.Samples.Length; i++) _choices.Add(Presets.Samples[i]);
        }
        else
        {
            // KindSample and KindInsert: the project's samples; KindInsert also the ready-made ones.
            for (int i = 0; i < _library.Waves.Count; i++)
            {
                if (!_library.Waves[i].Table) _choices.Add(_library.Waves[i].Name);
            }

            for (int i = 0; kind == KindInsert && i < Presets.Samples.Length; i++) _choices.Add("READY " + Presets.Samples[i]);
        }

        if (kind == KindSong || kind == KindLoop || kind == KindSound)
        {
            _choices.Add("OTHER PROJECT...");
        }
    }

    private void Choose(string choice, int index)
    {
        _window = WindowNone;
        if (choice == "OTHER PROJECT...")
        {
            OpenChooser(KindProject);
        }
        else if (_choiceKind == KindProject)
        {
            if (_library.Dirty)
            {
                _pending = choice;
                Ask(AskProject, "Save " + Util.FileName(_library.Project) + " first?");
            }
            else
            {
                OpenProject(choice);
            }
        }
        else if (_choiceKind == KindSong)
        {
            AskOpenSong(choice);
        }
        else if (_choiceKind == KindPresetSound)
        {
            Patch p = Presets.AddSound(_library, index);
            _patch = p.Name;
            SetTab(TabSound);
            Status("Added the sound " + p.Name);
        }
        else if (_choiceKind == KindKit)
        {
            if (_tab == TabSong)
            {
                _kit = choice;
                _category = 2;
                Status("Kit " + choice + ": the white keys play its tracks into the chosen channel");
            }
            else
            {
                UseKit(choice);
            }
        }
        else if (_choiceKind == KindSample)
        {
            EditSample(choice);
        }
        else if (_choiceKind == KindReady)
        {
            byte[]? pcm = Sounds.MakeSample(choice);
            PushSample();
            SetEdit(pcm ?? new byte[0], "");
            Status("A ready " + choice + ": SAVE AS keeps it");
        }
        else if (_choiceKind == KindInsert)
        {
            byte[]? other = Strings.StartsWith(choice, "READY ") ? Sounds.MakeSample(Strings.Sub(choice, 6))
                : _library.FindWave(false, choice) != null ? _library.FindWave(false, choice)!.Data : null;
            if (other != null && other.Length > 0)
            {
                InsertSample(other);
            }
        }
        else if (_choiceKind == KindPresetLoop)
        {
            Pattern p = Presets.AddLoop(_library, index);
            Select(KindLoop, p.Name);
            _patch = p.Patch;
            SetTab(TabLoop);
            Status("Added the loop " + p.Name + " with its sound " + p.Patch);
        }
        else
        {
            Select(_choiceKind, choice);
        }
    }

    private void Select(int kind, string name)
    {
        if (kind == KindLoop)
        {
            if (_engine.Mode == Engine.PlayLoop && name != _pattern) StopPlaying();
            _pattern = name;
            _note = null;
        }
        else if (kind == KindSound)
        {
            _patch = name;
        }
    }

    private void WindowKeys()
    {
        if (Input.WasKeyPressed(Key.Escape))
        {
            _window = WindowNone;
            return;
        }

        if (_window != WindowName)
        {
            return;
        }

        string text = Input.GetText();
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            bool ok = (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '_' || c == '-';
            if (ok && _name.Length < 20)
            {
                _name = _name + Strings.Sub(text, i, 1);
            }
        }

        if (Input.WasKeyTyped(Key.Backspace) && _name.Length > 0)
        {
            _name = Strings.Sub(_name, 0, _name.Length - 1);
        }

        if (Input.WasKeyPressed(Key.Enter))
        {
            NameDone();
        }
    }

    private void NameDone()
    {
        if (_name.Length == 0)
        {
            return;
        }

        if (_nameKind == KindKit)
        {
            if (_library.Taken(KindKit, _name))
            {
                Status(_name + " already exists");
                return;
            }

            _window = WindowNone;
            SaveKit(_name);
            return;
        }

        if (_namePurpose == NameSample)
        {
            if (_library.Taken(6, _name))
            {
                Status(_name + " already exists");
                return;
            }

            _window = WindowNone;
            SaveTake(_name);
            return;
        }

        string old = CurrentName();
        if (_namePurpose == NameRename && _name == old)
        {
            _window = WindowNone;
            return;
        }

        if (_library.Taken(_nameKind == KindPattern ? KindLoop : _nameKind, _name))
        {
            Status(_name + " already exists");
            return;
        }

        _window = WindowNone;
        if (_namePurpose == NameNew) Create(_nameKind, _name);
        else if (_namePurpose == NameCopy) SaveCopy(_nameKind, old, _name);
        else Rename(_nameKind, old, _name);
    }

    private void WindowFrame()
    {
        if (_window == WindowNew)
        {
            NewWindow();
            return;
        }

        if (_window == WindowOpen)
        {
            OpenWindow();
            return;
        }

        if (_window == WindowDrop)
        {
            DropWindow();
            return;
        }

        int w = 160, x = (W - w) / 2, y = 100, h = 50;
        _ui.Rect(x, y, w, h, Ui.Dark);
        _ui.Frame(x, y, w, h, Ui.Accent);
        if (_window == WindowName)
        {
            string action = _namePurpose == NameNew ? "NEW " + Kinds[_nameKind] : _namePurpose == NameCopy ? "SAVE AS: " + Kinds[_nameKind]
                : _namePurpose == NameSample ? "SAVE THE RECORDING AS A SAMPLE" : "RENAME " + Kinds[_nameKind];
            _ui.Label(action, x + 6, y + h - 12, Ui.Accent);
            _ui.Rect(x + 6, y + 22, w - 12, 11, Ui.Back);
            _ui.Label(_name + ((_blink / 20) % 2 == 0 ? "_" : ""), x + 9, y + 24, Ui.Light);
            if (_ui.Button(x + 6, y + 6, 40, "OK", true)) NameDone();
            if (_ui.Button(x + w - 46, y + 6, 40, "CANCEL", false)) _window = WindowNone;
            return;
        }

        _ui.Label(_askText, x + 6, y + h - 14, Ui.Light, w - 12);
        bool delete = _ask == AskDelete;
        if (_ui.Button(x + 6, y + 8, 44, delete ? "DELETE" : "SAVE", true)) Answer(true);
        if (!delete && _ui.Button(x + 56, y + 8, 44, "DISCARD", false)) Answer(false);
        if (_ui.Button(x + w - 50, y + 8, 44, "CANCEL", false)) _window = WindowNone;
    }

    private void Answer(bool yes)
    {
        _window = WindowNone;
        if (_ask == AskDelete)
        {
            Delete();
            return;
        }

        if (yes)
        {
            string error = _library.Save();
            if (error.Length > 0)
            {
                Status("Not saved: " + error);
                return;
            }
        }

        if (_ask == AskProject)
        {
            OpenProject(_pending);
        }
        else
        {
            _library.Song.Dirty = false;
            _library.Song.Name = "";
            OpenSong(_pending);
        }
    }

    private static readonly int[] NewKinds = { KindSong, KindLoop, KindPattern, KindSound, KindPresetLoop, KindPresetSound };

    private void NewWindow()
    {
        int x = 1, w = 60, rows = NewKinds.Length, y = ToolbarY - 1 - (rows * 10);
        _ui.Rect(x, y - 1, w, (rows * 10) + 2, Ui.Dark);
        _ui.Frame(x, y - 1, w, (rows * 10) + 2, Ui.Accent);
        for (int i = 0; i < rows; i++)
        {
            int kind = NewKinds[i];
            if (_ui.Button(x + 2, ToolbarY - 11 - (i * 10), w - 4, Kinds[kind], false))
            {
                NewItem(kind);
                return;
            }
        }

        if (_ui.LeftHit && !_ui.Inside(x, y - 1, w, (rows * 10) + 2))
        {
            _window = WindowNone;
        }
    }

    private void OpenWindow()
    {
        int w = 140, x = (W - w) / 2, y = 40, rows = 16, h = (rows * 10) + 16;
        _ui.Rect(x, y, w, h, Ui.Dark);
        _ui.Frame(x, y, w, h, Ui.Accent);
        bool presets = _choiceKind == KindPresetSound || _choiceKind == KindPresetLoop;
        _ui.Label(presets ? "ADD A " + Kinds[_choiceKind] : "OPEN " + Kinds[_choiceKind], x + 6, y + h - 11, Ui.Accent);
        if (_ui.Wheel != 0)
        {
            _choiceScroll -= _ui.Wheel;
        }

        _choiceScroll = _ui.VScroll(901, x + w - 7, y + 3, h - 16, _choiceScroll, rows, _choices.Count);
        for (int i = 0; i < rows && i + _choiceScroll < _choices.Count; i++)
        {
            if (_ui.Button(x + 4, y + h - 24 - (i * 10), w - 13, _choices[i + _choiceScroll], false))
            {
                Choose(_choices[i + _choiceScroll], i + _choiceScroll);
                return;
            }
        }

        if (_ui.LeftHit && !_ui.Inside(x, y, w, h))
        {
            _window = WindowNone;
        }
    }

    // ---- items --------------------------------------------------------------------------------------------

    private void Create(int kind, string name)
    {
        if (kind == KindPattern)
        {
            NewPattern(name);
            return;
        }

        if (kind == KindSong)
        {
            if (_library.Song.Dirty)
            {
                SaveAll();
            }

            StopPlaying();
            _library.Song = new SongDoc();
            _library.Song.Name = name;
            _library.Song.Touch();
            ResetSong();
            SetTab(TabSong);
        }
        else if (kind == KindLoop)
        {
            var p = new Pattern();
            p.Name = name;
            p.Patch = _patch;
            p.Bpm = _library.Song.Bpm;
            p.TicksPerBeat = _library.Song.TicksPerBeat;
            p.Beats = _library.Song.Beats;
            p.Length = p.BarTicks;
            p.Color = 11 + ((_library.Patterns.Count * 3) % 13);
            p.Touch();
            _library.Patterns.Add(p);
            SetTab(TabLoop);
            Select(KindLoop, name);
        }
        else
        {
            var p = new Patch();
            p.Name = name;
            p.Touch();
            _library.Patches.Add(p);
            _patch = name;
            SetTab(TabSound);
        }
    }

    private void SaveCopy(int kind, string old, string name)
    {
        string error = _library.Save();
        Patch? patch = _library.FindPatch(old);
        Pattern? pattern = _library.FindPattern(old);
        if (error.Length == 0 && kind == KindSong)
        {
            error = _library.SaveSong(name);
            if (error.Length == 0) _library.Song.Name = name;
        }
        else if (error.Length == 0 && kind == KindLoop && pattern != null)
        {
            error = _library.SavePattern(pattern, name);
            if (error.Length == 0) error = _library.LoadPattern(name);
            if (error.Length == 0) Select(KindLoop, name);
        }
        else if (error.Length == 0 && kind == KindSound && patch != null)
        {
            error = _library.SavePatch(patch, name);
            if (error.Length == 0) error = _library.LoadPatch(name);
            if (error.Length == 0) _patch = name;
        }

        Status(error.Length > 0 ? "Not saved: " + error : "Saved as " + name);
    }

    // Renames a resource and everything that names it (in this project's open data; other songs are not changed).
    private void Rename(int kind, string old, string name)
    {
        string folder = kind == KindSong ? "songs" : kind == KindLoop ? "sequences" : "instruments";
        string extension = kind == KindSong ? ".song" : kind == KindLoop ? ".sequence" : ".instrument";
        string from = _library.Path(folder, old, extension);
        string error = Workspace.Exists(from) ? Workspace.Move(from, _library.Path(folder, name, extension)) : "";
        if (error.Length > 0)
        {
            Status("Not renamed: " + error);
            return;
        }

        if (kind == KindSong)
        {
            _library.Song.Name = name;
            for (int i = 0; i < _library.Songs.Count; i++)
            {
                if (_library.Songs[i] == old) _library.Songs[i] = name;
            }
        }
        else if (kind == KindLoop)
        {
            _library.FindPattern(old)!.Name = name;
            for (int l = 0; l < 8; l++)
            {
                List<Clip> lane = _library.Song.Lanes[l];
                for (int i = 0; i < lane.Count; i++)
                {
                    if (lane[i].Name == old)
                    {
                        lane[i].Name = name;
                        _library.Song.Touch();
                    }
                }
            }

            _pattern = name;
        }
        else
        {
            _library.FindPatch(old)!.Name = name;
            for (int i = 0; i < _library.Patterns.Count; i++)
            {
                if (_library.Patterns[i].Patch == old)
                {
                    _library.Patterns[i].Patch = name;
                    _library.Patterns[i].Touch();
                }
            }

            _patch = name;
        }

        Status("Renamed to " + name + " (Ctrl+S saves)");
    }

    private void AskDeleteCurrent()
    {
        string name = CurrentName();
        if (name.Length == 0)
        {
            return;
        }

        string users = CurrentKind() == KindSound ? PatchUsers(name) : "";
        if (users.Length > 0)
        {
            Status("Not deleted: the loop " + users + " uses it");
            return;
        }

        Ask(AskDelete, "Delete " + name + "?");
    }

    private string PatchUsers(string name)
    {
        for (int i = 0; i < _library.Patterns.Count; i++)
        {
            if (_library.Patterns[i].Patch == name)
            {
                return _library.Patterns[i].Name;
            }
        }

        return "";
    }

    private void Delete()
    {
        int kind = CurrentKind();
        string name = CurrentName();
        StopPlaying();
        if (kind == KindSong)
        {
            return;
        }

        string folder = kind == KindLoop ? "sequences" : "instruments", extension = kind == KindLoop ? ".sequence" : ".instrument";
        string path = _library.Path(folder, name, extension);
        string error = Workspace.Exists(path) ? Workspace.Delete(path, false) : "";
        if (error.Length > 0)
        {
            Status("Not deleted: " + error);
            return;
        }

        if (kind == KindLoop)
        {
            for (int l = 0; l < 8; l++)
            {
                List<Clip> lane = _library.Song.Lanes[l];
                for (int i = lane.Count - 1; i >= 0; i--)
                {
                    if (lane[i].Name == name)
                    {
                        lane.RemoveAt(i);
                        _library.Song.Touch();
                    }
                }
            }

            for (int i = _library.Patterns.Count - 1; i >= 0; i--)
            {
                if (_library.Patterns[i].Name == name) _library.Patterns.RemoveAt(i);
            }

            _pattern = _library.Patterns.Count > 0 ? _library.Patterns[0].Name : "";
            _note = null;
        }
        else
        {
            for (int i = _library.Patches.Count - 1; i >= 0; i--)
            {
                if (_library.Patches[i].Name == name) _library.Patches.RemoveAt(i);
            }

            _patch = _library.Patches.Count > 0 ? _library.Patches[0].Name : "";
        }

        ClearUndo();
        Status("Deleted " + name);
    }

    // The row every editing screen starts with: previous, name, next, NEW, RENAME, DELETE.
    private void ItemRow(int y, int kind, int x, int w)
    {
        if (_ui.Button(x, y, 8, "<", false, "PREVIOUS")) Step(kind, -1);
        string name = CurrentName();
        _dropKind = kind;
        if (kind == KindSound) DropField(DropSound, x + 9, y, w - 18, name, Ui.Accent, "CLICK: CHOOSE A SOUND OR ADD A TEMPLATE");
        else DropField(DropItem, x + 9, y, w - 18, name, Ui.Accent, "CLICK: CHOOSE");

        if (_ui.Button(x + w - 8, y, 8, ">", false, "NEXT")) Step(kind, 1);
        if (_ui.Button(x + w + 2, y, 16, "NEW", false)) NewItem(kind);
        if (_ui.Button(x + w + 20, y, 16, "REN", false, "RENAME") && name.Length > 0) AskName(kind, NameRename, name);
        if (_ui.Button(x + w + 38, y, 16, "DEL", false, "DELETE")) AskDeleteCurrent();
    }

    private void Step(int kind, int delta)
    {
        OpenChooser(kind);
        _window = WindowNone;
        int count = _choices.Count - 1, at = 0;
        if (count < 1)
        {
            return;
        }

        for (int i = 0; i < count; i++)
        {
            if (_choices[i] == CurrentName()) at = i;
        }

        Select(kind, _choices[(at + delta + count) % count]);
    }

    // ---- playing ------------------------------------------------------------------------------------------

    private void PlayPause()
    {
        if (_engine.Mode != Engine.Stopped)
        {
            _engine.Pause();
            return;
        }

        if (_tab == TabSong || _tab == TabMixer)
        {
            _engine.StartSong(_engine.LoopOn ? _engine.LoopStart : _songCursor);
            if (_recording && _armed >= 0)
            {
                _take.Clear();
                Status("Recording on channel " + _armed.ToString() + ": play the piano");
            }

            return;
        }

        Pattern? p = _library.FindPattern(_pattern);
        if ((_tab == TabLoop || _tab == TabSeq) && p != null)
        {
            _engine.StartLoop(p, _loopCursor < p.Length ? _loopCursor : 0);
        }
    }

    private void StopPlaying()
    {
        FinishRecording();
        _engine.Stop();
    }

    // The transport every playing screen shows: play/pause, stop and back to the start, record.
    private void Transport(int x, int y, bool recording, string recordTip)
    {
        bool playing = _engine.Playing && (_tab == TabLoop || _tab == TabSeq ? _engine.Mode == Engine.PlayLoop : _engine.Mode == Engine.PlaySong);
        if (_ui.Icon(x, y, 13, playing ? 1 : 0, playing, "PLAY / PAUSE (SPACE)")) PlayPause();
        if (_ui.Icon(x + 14, y, 13, 2, false, "STOP AND BACK TO THE START MARK (ESC)")) StopPlaying();
        if (_ui.Icon(x + 28, y, 13, 3, recording, recordTip)) ToggleRecord();
        if (_ui.Icon(x + 42, y, 13, 4, false, "RESET: STOP, REMOVE THE START MARK, BACK TO THE BEGINNING")) ResetPosition();
    }

    // RESET: playing stops, the start mark goes back to the beginning, and the view too.
    private void ResetPosition()
    {
        StopPlaying();
        _songCursor = 0;
        _loopCursor = 0;
        _songBar = 0;
        _rollTick = 0;
        _seqBar = 0;
        Status("Back to the beginning");
    }
}
