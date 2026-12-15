using ZTX16;
using ZTX16.Authoring;
using ZTX16.Collections;

namespace ZTX16Project;

/// <summary>
/// The ZTX16 project settings app (F8): the settings of the current project (the one the Console went into or created
/// last; &lt; &gt; switch to another project of the workspace): name, game ID, version, screen size, ticks per second
/// and the folder of every kind of file. Changes wait for APPLY, which writes them into the project's
/// ztx16.project.json (a renamed folder is moved on disk); CANCEL drops them.
/// </summary>
public sealed class App : ICartridge
{
    private const int Layer = 0;
    private const string Font = "small";
    private const int CharWidth = 4;
    private const int TopBar = 11;

    // Colours of the default palette.
    private const int Back = 31, Bar = 26, Ink = 4, Dim = 3, Title = 15, Accent = 11, Hover = 19, Box = 27, Note = 17, Field = 1, Error = 7;

    private static readonly string[] Screens =
    {
        "256x224", "256x256", "320x240", "384x216", "384x256", "384x288", "448x280", "480x320", "512x256", "512x288", "512x320", "512x384",
    };

    private static readonly string[] Rates = { "15", "24", "30", "50", "60", "90", "120" };

    // Settings: the config keys and, for the text fields, their labels. Index 0..2 text fields, 3 screen, 4 tps,
    // 5.. one folder per category.
    private const int KeyName = 0, KeyGameId = 1, KeyVersion = 2, KeyScreen = 3, KeyTps = 4, FirstFolder = 5;
    private readonly List<string> _keys = new();
    private readonly List<string> _values = new();
    private readonly List<string> _saved = new();

    // Action ids of clickable areas: kind * 100 + index.
    private const int ActField = 1, ActScreen = 2, ActTps = 3, ActApply = 4, ActCancel = 5, ActPrev = 6, ActNext = 7;

    private string _project = "";
    private readonly List<string> _projects = new();
    private int _focus = -1;                   // the text field being typed into
    private int _activations = -1;
    private string _status = "";
    private bool _statusError;
    private int _blink;

    private readonly List<int> _hitX = new();
    private readonly List<int> _hitY = new();
    private readonly List<int> _hitW = new();
    private readonly List<int> _hitH = new();
    private readonly List<int> _hitId = new();

    private static int W => Graphics.ScreenWidth;

    private static int H => Graphics.ScreenHeight;

    public void Initialize()
    {
        _keys.Add("name");
        _keys.Add("gameId");
        _keys.Add("version");
        _keys.Add("screen");
        _keys.Add("tps");
        List<string> categories = Strings.Split(Projects.Categories(), '\n');
        for (int i = 0; i < categories.Count; i++)
        {
            if (categories[i].Length > 0)
            {
                _keys.Add("dir:" + categories[i]);
            }
        }
    }

    // ---- loading ------------------------------------------------------------------------------------------

    private void LoadProject(string project)
    {
        _project = Projects.IsProject(project) ? project : "";
        _values.Clear();
        _saved.Clear();
        for (int i = 0; i < _keys.Count; i++)
        {
            string value = _project.Length > 0 ? Projects.Get(_project, _keys[i]) : "";
            _values.Add(value);
            _saved.Add(value);
        }

        _focus = -1;
    }

    private void FindProjects()
    {
        _projects.Clear();
        Scan("/", 0);
    }

    // Projects anywhere in the workspace (three folders deep), except the tools' own sources in /tools.
    private void Scan(string directory, int depth)
    {
        List<string> entries = Strings.Split(Workspace.List(directory) ?? "", '\n');
        for (int i = 0; i < entries.Count; i++)
        {
            string entry = entries[i];
            if (!Strings.EndsWith(entry, "/"))
            {
                continue;
            }

            string name = Strings.Sub(entry, 0, entry.Length - 1);
            string path = directory == "/" ? "/" + name : directory + "/" + name;
            if (path == "/tools" || name == "bin" || name == "obj")
            {
                continue;
            }

            if (Projects.IsProject(path))
            {
                _projects.Add(path);
            }
            else if (depth < 2)
            {
                Scan(path, depth + 1);
            }
        }
    }

    private bool Pending()
    {
        for (int i = 0; i < _values.Count; i++)
        {
            if (_values[i] != _saved[i])
            {
                return true;
            }
        }

        return false;
    }

    // ---- input --------------------------------------------------------------------------------------------

    public void Tick()
    {
        _blink++;
        int activations = Apps.Activations();
        if (activations != _activations)
        {
            // Coming back: the current project may be another one now, and its files may have changed.
            _activations = activations;
            FindProjects();
            LoadProject(Apps.Project());
            _status = "";
        }

        if (_focus >= 0)
        {
            TypeIntoField();
        }
        else if (Input.WasKeyPressed(Key.Escape))
        {
            Apps.Back();
        }

        if (!Input.WasMouseButtonPressed(MouseButton.Left))
        {
            return;
        }

        int mx = Input.MouseX, my = Input.MouseY;
        for (int i = 0; i < _hitId.Count; i++)
        {
            if (mx >= _hitX[i] && mx < _hitX[i] + _hitW[i] && my >= _hitY[i] && my < _hitY[i] + _hitH[i])
            {
                Act(_hitId[i] / 100, _hitId[i] % 100);
                return;
            }
        }

        _focus = -1;                           // a click elsewhere leaves the field
    }

    private void TypeIntoField()
    {
        string typed = Input.GetText();
        string value = _values[_focus];
        for (int i = 0; i < typed.Length; i++)
        {
            char c = typed[i];
            if (c >= ' ' && c <= '~' && value.Length < 40)
            {
                value = value + Strings.Sub(typed, i, 1);
            }
        }

        if (Input.WasKeyTyped(Key.Backspace) && value.Length > 0)
        {
            value = Strings.Sub(value, 0, value.Length - 1);
        }

        _values[_focus] = value;
        if (Input.WasKeyPressed(Key.Enter) || Input.WasKeyPressed(Key.KeypadEnter) || Input.WasKeyPressed(Key.Escape))
        {
            _focus = -1;
        }
        else if (Input.WasKeyPressed(Key.Tab))
        {
            _focus = NextField(_focus);
        }
    }

    private int NextField(int field)
    {
        int next = field == KeyVersion ? FirstFolder : field + 1;
        return next >= _keys.Count ? KeyName : next;
    }

    private void Act(int kind, int index)
    {
        if (kind == ActField)
        {
            _focus = index;
            return;
        }

        _focus = -1;
        if (kind == ActScreen)
        {
            _values[KeyScreen] = Screens[index];
        }
        else if (kind == ActTps)
        {
            _values[KeyTps] = Rates[index];
        }
        else if (kind == ActApply)
        {
            Apply();
        }
        else if (kind == ActCancel)
        {
            LoadProject(_project);
            Say("Changes dropped.", false);
        }
        else if ((kind == ActPrev || kind == ActNext) && _projects.Count > 0)
        {
            int at = _projects.IndexOf(_project);
            at = kind == ActPrev ? (at <= 0 ? _projects.Count - 1 : at - 1) : (at + 1) % _projects.Count;
            Apps.SetProject(_projects[at]);
            LoadProject(_projects[at]);
            Say("", false);
        }
    }

    private void Apply()
    {
        if (_project.Length == 0 || !Pending())
        {
            Say("Nothing to apply.", false);
            return;
        }

        for (int i = 0; i < _keys.Count; i++)
        {
            if (_values[i] == _saved[i])
            {
                continue;
            }

            string error = Projects.Set(_project, _keys[i], _values[i]);
            if (error.Length > 0)
            {
                Say(Label(i) + ": " + error, true);
                return;
            }

            _saved[i] = _values[i];
        }

        Say("Saved into " + _project + "/ztx16.project.json.", false);
    }

    private void Say(string text, bool error)
    {
        _status = text;
        _statusError = error;
    }

    private string Label(int key)
    {
        if (key == KeyName) return "NAME";
        if (key == KeyGameId) return "GAME ID";
        if (key == KeyVersion) return "VERSION";
        if (key == KeyScreen) return "SCREEN";
        if (key == KeyTps) return "TPS";
        return Strings.ToUpper(Strings.Sub(_keys[key], 4));
    }

    // ---- render -------------------------------------------------------------------------------------------

    public void Render()
    {
        _hitX.Clear();
        _hitY.Clear();
        _hitW.Clear();
        _hitH.Clear();
        _hitId.Clear();
        Graphics.Clear(Layer);
        Graphics.FillRect(Layer, 0, 0, W, H, Back);
        Graphics.FillRect(Layer, 0, H - TopBar, W, TopBar, Bar);
        Text.Draw(Layer, "ZTX16 PROJECT SETTINGS", 3, H - TopBar + 2, Title, Font);
        bool pending = _project.Length > 0 && Pending();
        string state = pending ? "CHANGED: APPLY OR CANCEL" : "";
        Text.Draw(Layer, state, W - (state.Length * CharWidth) - 4, H - TopBar + 2, Accent, Font);

        int top = H - TopBar - 14;
        Heading("PROJECT", 6, top);
        SmallButton(40, top - 1, "<", ActPrev * 100);
        SmallButton(50, top - 1, ">", ActNext * 100);
        if (_project.Length == 0)
        {
            Text.Draw(Layer, "No current project.", 64, top, Error, Font);
            Text.Draw(Layer, "In the Console: CD to a folder, then STARTPROJECT \"My Game\" (or CD into a project).", 6, top - 14, Ink, Font);
            Text.Draw(Layer, "< > choose one of the workspace's projects.", 6, top - 25, Ink, Font);
            Text.Draw(Layer, _status, 6, 5, _statusError ? Error : Note, Font);
            return;
        }

        Text.Draw(Layer, _project, 64, top, Accent, Font);

        // Name, game ID, version.
        int y = top - 16;
        TextField(6, y, "NAME", KeyName, 96);
        TextField(128, y, "GAME ID", KeyGameId, 120);
        TextField(284, y, "VERSION", KeyVersion, 44);

        // Screen size and ticks per second.
        int sizes = y - 16;
        Heading("SCREEN SIZE", 6, sizes);
        for (int i = 0; i < Screens.Length; i++)
        {
            Radio(10 + ((i % 4) * 56), sizes - 12 - ((i / 4) * 11), Screens[i], Screens[i] == _values[KeyScreen], (ActScreen * 100) + i);
        }

        bool standard = false;
        for (int i = 0; i < Screens.Length; i++)
        {
            standard = standard || Screens[i] == _values[KeyScreen];
        }

        if (!standard)
        {
            Text.Draw(Layer, "now " + _values[KeyScreen], 10, sizes - 45, Dim, Font);
        }

        int rates = 250;
        Heading("TICKS PER SECOND", rates, sizes);
        for (int i = 0; i < Rates.Length; i++)
        {
            Radio(rates + 4 + ((i % 3) * 32), sizes - 12 - ((i / 3) * 11), Rates[i], Rates[i] == _values[KeyTps], (ActTps * 100) + i);
        }

        // Folders.
        int folders = sizes - 52;
        Heading("FOLDERS (TYPE A NEW NAME TO MOVE ONE)", 6, folders);
        int count = _keys.Count - FirstFolder;
        int perColumn = (count + 1) / 2;
        for (int i = 0; i < count; i++)
        {
            int column = i / perColumn, row = i % perColumn;
            int x = 6 + (column * ((W - 12) / 2));
            TextField(x, folders - 13 - (row * 11), Strings.ToLower(Label(FirstFolder + i)), FirstFolder + i, 100, 48);
        }

        Button(W - 98, 3, "APPLY", ActApply * 100, pending);
        Button(W - 50, 3, "CANCEL", ActCancel * 100, pending);
        Text.Draw(Layer, _status, 6, 5, _statusError ? Error : Note, Font);
    }

    private static void Heading(string text, int x, int y)
    {
        Text.Draw(Layer, text, x, y, Title, Font);
    }

    // A label and a one-line text field; the label takes labelWidth pixels (0: its own length).
    private void TextField(int x, int y, string label, int key, int width, int labelWidth = 0)
    {
        Text.Draw(Layer, label, x, y + 1, Dim, Font);
        int fx = x + (labelWidth > 0 ? labelWidth : (label.Length * CharWidth) + 4);
        bool focused = _focus == key;
        bool changed = _values[key] != _saved[key];
        Graphics.FillRect(Layer, fx, y, width, 9, focused ? Field : Over(fx, y, width, 9) ? Hover : Box);
        string text = _values[key];
        int room = (width - 4) / CharWidth;
        if (text.Length > room)
        {
            text = Strings.Sub(text, text.Length - room, room);
        }

        Text.Draw(Layer, text, fx + 2, y + 1, changed ? Accent : Ink, Font);
        if (focused && (_blink / 20) % 2 == 0)
        {
            Graphics.FillRect(Layer, fx + 2 + (text.Length * CharWidth), y + 1, 1, 7, Accent);
        }

        Hit(fx, y, width, 9, (ActField * 100) + key);
    }

    private void Radio(int x, int y, string label, bool on, int id)
    {
        int width = 9 + (label.Length * CharWidth);
        Graphics.FillRect(Layer, x, y + 1, 7, 7, Over(x, y, width, 9) ? Hover : Box);
        if (on)
        {
            Graphics.FillRect(Layer, x + 2, y + 3, 3, 3, Accent);
        }

        Text.Draw(Layer, label, x + 10, y + 1, on ? Accent : Ink, Font);
        Hit(x, y, width + 2, 9, id);
    }

    private void SmallButton(int x, int y, string label, int id)
    {
        int width = (label.Length * CharWidth) + 4;
        Graphics.FillRect(Layer, x, y, width, 9, Over(x, y, width, 9) ? Hover : Box);
        Text.Draw(Layer, label, x + 2, y + 1, Ink, Font);
        Hit(x, y, width, 9, id);
    }

    private void Button(int x, int y, string label, int id, bool enabled)
    {
        Graphics.FillRect(Layer, x, y, 44, 13, enabled && Over(x, y, 44, 13) ? Hover : Box);
        Text.Draw(Layer, label, x + ((44 - (label.Length * CharWidth)) / 2), y + 3, enabled ? Title : Dim, Font);
        Hit(x, y, 44, 13, id);
    }

    private void Hit(int x, int y, int w, int h, int id)
    {
        _hitX.Add(x);
        _hitY.Add(y);
        _hitW.Add(w);
        _hitH.Add(h);
        _hitId.Add(id);
    }

    private static bool Over(int x, int y, int w, int h)
    {
        int mx = Input.MouseX, my = Input.MouseY;
        return mx >= x && mx < x + w && my >= y && my < y + h;
    }
}
