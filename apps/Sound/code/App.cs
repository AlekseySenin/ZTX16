using ZTX16;
using ZTX16.Authoring;
using ZTX16.Collections;

namespace ZTX16Sound;

/// <summary>
/// The ZTX16 sound editor (F5). Screens: SONG (loops and presets on lanes), LOOP (piano roll), SOUND (instruments with
/// samples and wavetables), EFFECTS, FILTERS and LFO (presets). The computer keyboard is a piano on every screen:
/// Z..M and S..J from C of the octave, Q..P and 2..0 one octave higher. Up and Down change the octave, Space plays.
/// </summary>
public sealed partial class App : ICartridge
{
    private const int ToolbarY = 245, TabsY = 233, Top = 232;      // the screens use y 0..231
    private const int TabSong = 0, TabLoop = 1, TabSound = 2, TabEffects = 3, TabFilters = 4, TabLfo = 5;
    private const int WindowNone = 0, WindowNew = 1, WindowOpen = 2, WindowName = 3, WindowConfirm = 4;
    private const int AskDelete = 1, AskProject = 2, AskSong = 3;
    private const int NameNew = 0, NameCopy = 1, NameRename = 2;

    private static readonly string[] Tabs = { "SONG", "LOOP", "SOUND", "EFFECTS", "FILTERS", "LFO" };
    private static readonly string[] Tools = { "NEW", "OPEN", "SAVE", "SAVE AS", "IMPORT", "EXPORT" };
    private static readonly string[] Kinds = { "EFFECT", "FILTER", "LFO", "SOUND", "LOOP", "SONG" };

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
    private readonly string[] _preset = { "", "", "" };
    private readonly int[] _keyNotes = new int[29];
    private int _mouseNote = -1;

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
    private int _choiceKind;            // 0..5 as Kinds, 6 projects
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
        UpdateTest();
    }

    public void Render()
    {
        _ui.Begin();
        bool modal = _window != WindowNone;
        _ui.Blocked = modal;
        _ui.Rect(0, 0, 256, 256, Ui.Panel);
        Toolbar();
        TabRow();
        if (_library.Project.Length > 0)
        {
            if (_tab == TabSong) SongScreen();
            else if (_tab == TabLoop) LoopScreen();
            else if (_tab == TabSound) SoundScreen();
            else if (_tab == TabEffects) EffectScreen();
            else if (_tab == TabFilters) FilterScreen();
            else LfoScreen();
        }

        MousePianoRelease();
        if (!_ui.Left && _dragLength > 0)
        {
            ReleaseClip();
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
        // The loop and song screens play the loop's sound; the others the selected sound.
        Pattern? p = _library.FindPattern(_pattern);
        Patch? patch = (_tab == TabLoop || _tab == TabSong) && p != null ? _library.FindPatch(p.Patch) : null;
        return patch ?? _library.FindPatch(_patch);
    }

    private void Keys()
    {
        bool ctrl = Input.IsKeyDown(Key.LeftControl) || Input.IsKeyDown(Key.RightControl);
        bool quiet = _window != WindowNone || ctrl;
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

        if (_window != WindowNone)
        {
            WindowKeys();
            return;
        }

        if (ctrl)
        {
            if (Input.WasKeyPressed(Key.S)) SaveAll();
            if (Input.WasKeyPressed(Key.O)) Tool(1);
            if (Input.WasKeyPressed(Key.Z)) Undo();
            if (Input.WasKeyPressed(Key.Y)) Redo();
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
        Patch? p = PianoPatch();
        if (p == null)
        {
            Status("No sound to play: make one on the SOUND screen");
            return;
        }

        if (!_engine.PianoOn(p, note))
        {
            Status("This sound has no sample or wavetable yet");
        }

        RecordOn(note);
    }

    private void NoteOff(int note)
    {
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

    // A piano on the screen: two octaves from the current one, 14 white keys.
    private void Piano(int x, int y, int w, int h)
    {
        int keyWidth = w / 14, first = (_octave + 1) * 12;
        int white = 0, hit = -1;
        for (int i = 0; i < 24; i++)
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
        for (int i = 0; i < 24; i++)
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
        _ui.Rect(0, ToolbarY, 256, 11, Ui.Blue);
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

        string text = _statusTicks > 0 ? _status : (_library.Dirty ? "*" : "") + Util.FileName(_library.Project);
        _ui.Label(text, x + 2, ToolbarY + 2, Ui.Light, 254 - x);
        if (_statusTicks > 0 && text.Length * 4 > 254 - x && _ui.Over(x, ToolbarY, 256 - x, 11))
        {
            _ui.Tip = text;
        }
    }

    private void TabRow()
    {
        for (int i = 0; i < Tabs.Length; i++)
        {
            int x = i * 43, w = i == 5 ? 41 : 42;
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
        if (_engine.Mode != Engine.Stopped && (tab == TabLoop || tab == TabSong) && tab != _tab)
        {
            StopPlaying();
        }

        _tab = tab;
        StopTest();
    }

    private void Tooltip()
    {
        string text = _ui.Tip;
        if (text.Length == 0)
        {
            return;
        }

        int w = Util.Min(252, (text.Length * 4) + 5), x = Util.Clamp(_ui.X + 6, 0, 255 - w), y = _ui.Y - 14;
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
    private int CurrentKind() => _tab == TabSong ? 5 : _tab == TabLoop ? 4 : _tab == TabSound ? 3 : _tab - TabEffects;

    private string CurrentName()
    {
        int kind = CurrentKind();
        return kind == 5 ? _library.Song.Name : kind == 4 ? _pattern : kind == 3 ? _patch : _preset[kind];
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
        Patch? p = kind == 3 ? _library.FindPatch(name) : null;
        _exportPath = kind == 5 ? _library.Path("songs", name, ".song")
            : kind == 4 ? _library.Path("sequences", name, ".sequence")
            : p != null && p.Source == 1 && p.Resource.Length > 0 ? _library.Path("samples", p.Resource, ".wav")
            : kind == 3 ? _library.Path("instruments", name, ".instrument") : "";
        if (_exportPath.Length == 0 || name.Length == 0)
        {
            Status("Presets are saved with the project: nothing to export");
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
            // A sample or wavetable: the selected sound plays it if it is of that kind, or else a new sound does.
            var w = new Wave();
            w.Name = name;
            w.Table = Strings.EndsWith(lower, ".wavetable");
            _library.Waves.Add(w);
            int source = w.Table ? 2 : 1;
            Patch? p = _library.FindPatch(_patch);
            if (_tab != TabSound || p == null || p.Source != source)
            {
                p = new Patch();
                p.Name = _library.Taken(3, name) ? _library.FreeName(3, name) : name;
                p.Source = source;
                _library.Patches.Add(p);
                _patch = p.Name;
            }

            p.Resource = name;
            p.Touch();
            SetTab(TabSound);
        }
    }

    // ---- projects -----------------------------------------------------------------------------------------

    private static string FirstProject()
    {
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
        _patch = _library.Patches.Count > 0 ? _library.Patches[0].Name : "";
        _pattern = _library.Patterns.Count > 0 ? _library.Patterns[0].Name : "";
        for (int k = 0; k < 3; k++)
        {
            _preset[k] = FirstPreset(k);
        }

        ResetSong();
        _note = null;
        Status(error.Length > 0 ? error : "Opened " + Util.FileName(project));
    }

    private string FirstPreset(int kind)
    {
        for (int i = 0; i < _library.Presets.Count; i++)
        {
            if (_library.Presets[i].Kind == kind)
            {
                return _library.Presets[i].Name;
            }
        }

        return "";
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
        string stem = kind == 0 ? "fx" : kind == 1 ? "filter" : kind == 2 ? "lfo" : kind == 3 ? "sound" : kind == 4 ? "loop" : "song";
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
        if (kind == 6)
        {
            List<string> projects = ProjectList();
            for (int i = 0; i < projects.Count; i++) _choices.Add(projects[i]);
        }
        else if (kind == 5)
        {
            for (int i = 0; i < _library.Songs.Count; i++) _choices.Add(_library.Songs[i]);
        }
        else if (kind == 4)
        {
            for (int i = 0; i < _library.Patterns.Count; i++) _choices.Add(_library.Patterns[i].Name);
        }
        else if (kind == 3)
        {
            for (int i = 0; i < _library.Patches.Count; i++) _choices.Add(_library.Patches[i].Name);
        }
        else
        {
            for (int i = 0; i < _library.Presets.Count; i++)
            {
                if (_library.Presets[i].Kind == kind) _choices.Add(_library.Presets[i].Name);
            }
        }

        if (kind != 6)
        {
            _choices.Add("OTHER PROJECT...");
        }
    }

    private void Choose(string choice)
    {
        _window = WindowNone;
        if (choice == "OTHER PROJECT...")
        {
            OpenChooser(6);
        }
        else if (_choiceKind == 6)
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
        else if (_choiceKind == 5)
        {
            AskOpenSong(choice);
        }
        else
        {
            Select(_choiceKind, choice);
        }
    }

    private void Select(int kind, string name)
    {
        if (kind == 4)
        {
            if (_engine.Mode == Engine.PlayLoop && name != _pattern) StopPlaying();
            _pattern = name;
            _note = null;
        }
        else if (kind == 3) _patch = name;
        else if (kind < 3) _preset[kind] = name;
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

        string old = CurrentName();
        if (_namePurpose == NameRename && _name == old)
        {
            _window = WindowNone;
            return;
        }

        if (_library.Taken(_nameKind, _name))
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

        int x = 48, y = 100, w = 160, h = 50;
        _ui.Rect(x, y, w, h, Ui.Dark);
        _ui.Frame(x, y, w, h, Ui.Accent);
        if (_window == WindowName)
        {
            string action = _namePurpose == NameNew ? "NEW " : _namePurpose == NameCopy ? "SAVE AS: " : "RENAME ";
            _ui.Label(action + Kinds[_nameKind], x + 6, y + h - 12, Ui.Accent);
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

    private void NewWindow()
    {
        int x = 1, w = 54, y = ToolbarY - 1 - (Kinds.Length * 10);
        _ui.Rect(x, y - 1, w, (Kinds.Length * 10) + 2, Ui.Dark);
        _ui.Frame(x, y - 1, w, (Kinds.Length * 10) + 2, Ui.Accent);
        for (int i = 0; i < Kinds.Length; i++)
        {
            // Song first.
            int kind = Kinds.Length - 1 - i;
            if (_ui.Button(x + 2, ToolbarY - 11 - (i * 10), w - 4, Kinds[kind], false))
            {
                NewItem(kind);
                return;
            }
        }

        if (_ui.LeftHit && !_ui.Inside(x, y - 1, w, (Kinds.Length * 10) + 2))
        {
            _window = WindowNone;
        }
    }

    private void OpenWindow()
    {
        int x = 58, w = 140, y = 40, rows = 16, h = (rows * 10) + 16;
        _ui.Rect(x, y, w, h, Ui.Dark);
        _ui.Frame(x, y, w, h, Ui.Accent);
        _ui.Label(_choiceKind == 6 ? "OPEN PROJECT" : "OPEN " + Kinds[_choiceKind], x + 6, y + h - 11, Ui.Accent);
        if (_ui.Wheel != 0)
        {
            _choiceScroll -= _ui.Wheel;
        }

        _choiceScroll = _ui.VScroll(901, x + w - 7, y + 3, h - 16, _choiceScroll, rows, _choices.Count);
        for (int i = 0; i < rows && i + _choiceScroll < _choices.Count; i++)
        {
            if (_ui.Button(x + 4, y + h - 24 - (i * 10), w - 13, _choices[i + _choiceScroll], false))
            {
                Choose(_choices[i + _choiceScroll]);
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
        if (kind == 5)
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
        else if (kind == 4)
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
            Select(4, name);
        }
        else if (kind == 3)
        {
            var p = new Patch();
            p.Name = name;
            p.Touch();
            _library.Patches.Add(p);
            _patch = name;
            SetTab(TabSound);
        }
        else
        {
            var p = new Preset();
            p.Kind = kind;
            p.Name = name;
            p.V[1] = kind == Preset.Effect ? 15f : kind == Preset.Filter ? 2000f : 5f;
            p.V[2] = kind == Preset.Effect ? 3f : kind == Preset.Filter ? 0.2f : 0f;
            p.V[3] = kind == Preset.Effect ? 0.4f : 0f;
            _library.Presets.Add(p);
            _library.PresetsDirty = true;
            _preset[kind] = name;
            SetTab(TabEffects + kind);
        }
    }

    private void SaveCopy(int kind, string old, string name)
    {
        string error = _library.Save();
        Patch? patch = _library.FindPatch(old);
        Pattern? pattern = _library.FindPattern(old);
        if (error.Length == 0 && kind == 5)
        {
            error = _library.SaveSong(name);
            if (error.Length == 0) _library.Song.Name = name;
        }
        else if (error.Length == 0 && kind == 4 && pattern != null)
        {
            error = _library.SavePattern(pattern, name);
            if (error.Length == 0) error = _library.LoadPattern(name);
            if (error.Length == 0) Select(4, name);
        }
        else if (error.Length == 0 && kind == 3 && patch != null)
        {
            error = _library.SavePatch(patch, name);
            if (error.Length == 0) error = _library.LoadPatch(name);
            if (error.Length == 0) _patch = name;
        }
        else if (error.Length == 0 && kind < 3)
        {
            Preset? from = _library.FindPreset(kind, old);
            if (from != null)
            {
                var p = new Preset();
                p.Kind = kind;
                p.Name = name;
                for (int i = 0; i < 12; i++)
                {
                    p.V[i] = from.V[i];
                }

                _library.Presets.Add(p);
                _library.PresetsDirty = true;
                _preset[kind] = name;
            }
        }

        Status(error.Length > 0 ? "Not saved: " + error : "Saved as " + name);
    }

    // Renames a resource and everything that names it (in this project's open data; other songs are not changed).
    private void Rename(int kind, string old, string name)
    {
        if (kind >= 3)
        {
            string folder = kind == 5 ? "songs" : kind == 4 ? "sequences" : "instruments";
            string extension = kind == 5 ? ".song" : kind == 4 ? ".sequence" : ".instrument";
            string from = _library.Path(folder, old, extension);
            string error = Workspace.Exists(from) ? Workspace.Move(from, _library.Path(folder, name, extension)) : "";
            if (error.Length > 0)
            {
                Status("Not renamed: " + error);
                return;
            }
        }

        if (kind == 5)
        {
            _library.Song.Name = name;
            for (int i = 0; i < _library.Songs.Count; i++)
            {
                if (_library.Songs[i] == old) _library.Songs[i] = name;
            }
        }
        else if (kind == 4)
        {
            _library.FindPattern(old)!.Name = name;
            RenameClips(0, 7, old, name);
            _pattern = name;
        }
        else if (kind == 3)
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
        else
        {
            _library.FindPreset(kind, old)!.Name = name;
            _library.PresetsDirty = true;
            int first = kind == Preset.Effect ? 8 : kind == Preset.Filter ? 10 : 12;
            RenameClips(first, first + 1, old, name);
            _preset[kind] = name;
        }

        Status("Renamed to " + name + " (Ctrl+S saves)");
    }

    private void RenameClips(int firstLane, int lastLane, string old, string name)
    {
        for (int l = firstLane; l <= lastLane; l++)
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
    }

    private void AskDeleteCurrent()
    {
        string name = CurrentName();
        if (name.Length == 0)
        {
            return;
        }

        string users = CurrentKind() == 3 ? PatchUsers(name) : "";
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
        string folder = kind == 4 ? "sequences" : "instruments", extension = kind == 4 ? ".sequence" : ".instrument";
        if (kind == 3 || kind == 4)
        {
            string path = _library.Path(folder, name, extension);
            string error = Workspace.Exists(path) ? Workspace.Delete(path, false) : "";
            if (error.Length > 0)
            {
                Status("Not deleted: " + error);
                return;
            }
        }

        if (kind == 4)
        {
            RemoveClips(0, 7, name);
            for (int i = _library.Patterns.Count - 1; i >= 0; i--)
            {
                if (_library.Patterns[i].Name == name) _library.Patterns.RemoveAt(i);
            }

            _pattern = _library.Patterns.Count > 0 ? _library.Patterns[0].Name : "";
            _note = null;
        }
        else if (kind == 3)
        {
            for (int i = _library.Patches.Count - 1; i >= 0; i--)
            {
                if (_library.Patches[i].Name == name) _library.Patches.RemoveAt(i);
            }

            _patch = _library.Patches.Count > 0 ? _library.Patches[0].Name : "";
        }
        else if (kind < 3)
        {
            int first = kind == Preset.Effect ? 8 : kind == Preset.Filter ? 10 : 12;
            RemoveClips(first, first + 1, name);
            for (int i = _library.Presets.Count - 1; i >= 0; i--)
            {
                if (_library.Presets[i].Kind == kind && _library.Presets[i].Name == name) _library.Presets.RemoveAt(i);
            }

            _library.PresetsDirty = true;
            _preset[kind] = FirstPreset(kind);
        }

        ClearUndo();
        Status("Deleted " + name);
    }

    private void RemoveClips(int firstLane, int lastLane, string name)
    {
        for (int l = firstLane; l <= lastLane; l++)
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
    }

    // The row every editing screen starts with: previous, name, next, NEW, RENAME, DELETE.
    private void ItemRow(int y, int kind, int x, int w)
    {
        if (_ui.Button(x, y, 8, "<", false, "PREVIOUS")) Step(kind, -1);
        string name = CurrentName();
        _ui.Rect(x + 9, y, w - 18, 9, Ui.Dark);
        _ui.Label(name.Length > 0 ? name : "(none)", x + 11, y + 1, Ui.Accent, w - 20);
        if (_ui.Over(x + 9, y, w - 18, 9))
        {
            _ui.Tip = "CLICK: LIST";
            if (_ui.LeftHit) OpenChooser(kind);
        }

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

        StopTest();
        if (_tab == TabSong)
        {
            _engine.StartSong(_songCursor);
            return;
        }

        Pattern? p = _library.FindPattern(_pattern);
        if (_tab == TabLoop && p != null)
        {
            _engine.StartLoop(p, 0f);
        }
    }

    private void StopPlaying()
    {
        FinishRecording();
        _engine.Stop();
    }
}
