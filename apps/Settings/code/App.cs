using ZTX16;
using ZTX16.Authoring;
using ZTX16.Collections;

namespace ZTX16Settings;

/// <summary>
/// The ZTX16 system settings app (F9): one screen size for the editors and new projects (standard aspect ratios), which app
/// is on which function key (F1 … F9), the project the code editor opens at start, and the text font of the code
/// editor and help (standard or big). Changes wait for APPLY, which saves them into the workspace file "/.settings"
/// and applies them at once (a new screen size resizes every system app); CANCEL drops them.
/// </summary>
public sealed class App : ICartridge
{
    private const int Layer = 0;
    private const string Font = "small";
    private const int CharWidth = 4;
    private const int TopBar = 11;

    // Colours of the default palette.
    private const int Back = 31, Bar = 26, Ink = 4, Dim = 3, Title = 15, Accent = 11, Hover = 19, Box = 27, Note = 17;

    private static readonly string[] Sizes = { "384x288", "512x384", "384x256", "480x320", "448x280", "512x320", "512x288", "512x256" };
    private static readonly string[] Ratios = { "4:3", "4:3", "3:2", "3:2", "16:10", "16:10", "16:9", "2:1" };
    private static readonly string[] DefaultOrder = { "help", "console", "code", "graphics", "sound", "font", "level", "project", "settings", "ai" };
    private static readonly string[] AppNames = { "help", "console", "code", "graphics", "sound", "font", "level", "project", "settings", "ai" };
    private static readonly string[] AppLabels = { "HELP", "CONSOLE", "CODE EDITOR", "GRAPHICS", "SOUND", "FONT EDITOR", "LEVEL EDITOR", "PROJECT SETTINGS", "SYSTEM SETTINGS", "AI (CLAUDE CODE)" };

    // Action ids of clickable areas: kind * 100 + index.
    private const int ScreenSize = 1, Apply = 2, MoveUp = 3, MoveDown = 4, PickProject = 5, PickFont = 6, Page = 7, Cancel = 8, PickTps = 9;
    private const int ProjectsPerPage = 8;

    private string _screen = "384x256";
    private string _saved = "";          // the settings as in the file, to tell pending changes
    private readonly List<string> _order = new();
    private string _defaultProject = "/PlatformerDemo";
    private bool _bigFont;
    private string _tps = "60";
    private static readonly string[] Rates = { "30", "50", "60", "75", "90", "120", "144" };
    private readonly List<string> _projects = new();
    private int _projectPage;
    private int _activations = -1;
    private string _status = "";

    // Clickable areas of the last frame.
    private readonly List<int> _hitX = new();
    private readonly List<int> _hitY = new();
    private readonly List<int> _hitW = new();
    private readonly List<int> _hitH = new();
    private readonly List<int> _hitId = new();

    private static int W => Graphics.ScreenWidth;

    private static int H => Graphics.ScreenHeight;

    public void Initialize()
    {
        Load();
    }

    // Reads the settings file and the workspace's projects.
    private void Load()
    {
        _screen = SettingsFile.Get("screen", "384x256");
        _defaultProject = SettingsFile.Get("defaultProject", "/PlatformerDemo");
        _bigFont = SettingsFile.Get("bigFont", "0") == "1";
        _tps = SettingsFile.Get("tps", "60");
        _order.Clear();
        List<string> order = Strings.Split(SettingsFile.Get("order", ""), ',');
        // The saved order (known apps only, once each), then the apps it does not name yet (new ones) in the default order.
        for (int i = 0; i < order.Count; i++)
        {
            string app = Strings.Trim(order[i]);
            if (Known(app) && !_order.Contains(app))
            {
                _order.Add(app);
            }
        }

        for (int i = 0; i < DefaultOrder.Length; i++)
        {
            if (!_order.Contains(DefaultOrder[i]))
            {
                _order.Add(DefaultOrder[i]);
            }
        }

        _projects.Clear();
        ScanProjects("/", 0);
        _saved = Snapshot();
    }

    private static bool Known(string app)
    {
        for (int i = 0; i < DefaultOrder.Length; i++)
        {
            if (DefaultOrder[i] == app)
            {
                return true;
            }
        }

        return false;
    }

    // Projects anywhere in the workspace (three folders deep), except the tools' own sources in /tools.
    private void ScanProjects(string directory, int depth)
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
                ScanProjects(path, depth + 1);
            }
        }
    }

    // The settings being edited, as one string (equal to _saved when nothing is pending).
    private string Snapshot()
    {
        return _screen + ";" + OrderText() + ";" + _defaultProject + ";" + (_bigFont ? "1" : "0") + ";" + _tps;
    }

    private bool Pending => Snapshot() != _saved;

    public void Tick()
    {
        // Coming back to the app: the file or the projects may have changed meanwhile.
        int activations = Apps.Activations();
        if (activations != _activations)
        {
            _activations = activations;
            Load();
        }

        if (Input.WasKeyPressed(Key.Escape))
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
    }

    private void Act(int kind, int index)
    {
        if (kind == ScreenSize)
        {
            _screen = Sizes[index];
            _status = "";
        }
        else if (kind == Apply)
        {
            if (!Pending)
            {
                _status = "Nothing to apply.";
                return;
            }

            SettingsFile.Set("screen", _screen);
            SettingsFile.Set("order", OrderText());
            SettingsFile.Set("defaultProject", _defaultProject);
            SettingsFile.Set("bigFont", _bigFont ? "1" : "0");
            SettingsFile.Set("tps", _tps);
            Apps.ApplySettings();
            _saved = Snapshot();
            _status = "Applied: the screen is " + _screen + ".";
        }
        else if (kind == Cancel)
        {
            int page = _projectPage;
            Load();
            _projectPage = page;
            _status = "Changes dropped.";
        }
        else if (kind == MoveUp || kind == MoveDown)
        {
            int other = kind == MoveUp ? index - 1 : index + 1;
            if (other < 0 || other >= _order.Count)
            {
                return;
            }

            string app = _order[index];
            _order[index] = _order[other];
            _order[other] = app;
            _status = Label(app) + " goes to F" + Number(other + 1) + ".";
        }
        else if (kind == PickProject)
        {
            _defaultProject = _projects[index];
            _status = "";
        }
        else if (kind == PickFont)
        {
            _bigFont = index == 1;
            _status = "";
        }
        else if (kind == PickTps)
        {
            _tps = Rates[index];
            _status = "";
        }
        else if (kind == Page)
        {
            int pages = (_projects.Count + ProjectsPerPage - 1) / ProjectsPerPage;
            _projectPage = index == 0 ? _projectPage - 1 : _projectPage + 1;
            _projectPage = _projectPage < 0 ? 0 : _projectPage >= pages ? pages - 1 : _projectPage;
        }
    }

    private string OrderText()
    {
        string text = "";
        for (int i = 0; i < _order.Count; i++)
        {
            text = text + (i > 0 ? "," : "") + _order[i];
        }

        return text;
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
        Text.Draw(Layer, "ZTX16 SYSTEM SETTINGS", 3, H - TopBar + 2, Title, Font);
        bool pending = Pending;
        string state = pending ? "CHANGED: APPLY OR CANCEL" : "";
        Text.Draw(Layer, state, W - (state.Length * CharWidth) - 4, H - TopBar + 2, Accent, Font);

        int top = H - TopBar - 14;

        // The screen size: two rows of four, by aspect ratio.
        Heading("SCREEN SIZE (EDITORS AND NEW PROJECTS)", 6, top);
        for (int i = 0; i < Sizes.Length; i++)
        {
            Radio(10 + ((i / 2) * 76), top - 12 - ((i % 2) * 11), Ratios[i] + "  " + Sizes[i], Sizes[i] == _screen, (ScreenSize * 100) + i);
        }

        // Function keys.
        int keysTop = top - 42;
        Heading("FUNCTION KEYS", 6, keysTop);
        for (int i = 0; i < _order.Count; i++)
        {
            int y = keysTop - 12 - (i * 10);
            Text.Draw(Layer, "F" + Number(i + 1), 10, y + 1, Accent, Font);
            Text.Draw(Layer, Label(_order[i]), 26, y + 1, Ink, Font);
            if (i > 0)
            {
                SmallButton(95, y, "UP", (MoveUp * 100) + i);
            }

            if (i < _order.Count - 1)
            {
                SmallButton(113, y, "DOWN", (MoveDown * 100) + i);
            }
        }

        // Default project.
        int px = 150;
        Heading("PROJECT OPENED AT START", px, keysTop);
        int first = _projectPage * ProjectsPerPage;
        for (int r = 0; r < ProjectsPerPage && first + r < _projects.Count; r++)
        {
            string path = _projects[first + r];
            Radio(px + 4, keysTop - 12 - (r * 10), Strings.Sub(path, 1), path == _defaultProject, (PickProject * 100) + first + r);
        }

        if (_projects.Count == 0)
        {
            Text.Draw(Layer, "(no projects in the workspace)", px + 4, keysTop - 11, Dim, Font);
        }

        if (_projects.Count > ProjectsPerPage)
        {
            int y = keysTop - 12 - (ProjectsPerPage * 10);
            SmallButton(px + 4, y, "<", Page * 100);
            SmallButton(px + 18, y, ">", (Page * 100) + 1);
        }

        // Text font.
        int fontTop = keysTop - 120;
        Heading("TEXT FONT OF THE CODE EDITOR AND HELP", 6, fontTop);
        int x = Radio(10, fontTop - 12, "STANDARD", !_bigFont, PickFont * 100) + 6;
        Radio(x, fontTop - 12, "BIG", _bigFont, (PickFont * 100) + 1);

        // Ticks per second of the tools.
        int tpsTop = fontTop - 28;
        Heading("TICKS PER SECOND OF THE TOOLS (A PROJECT SETS ITS OWN IN F8)", 6, tpsTop);
        x = 10;
        for (int i = 0; i < Rates.Length; i++)
        {
            x = Radio(x, tpsTop - 12, Rates[i], Rates[i] == _tps, (PickTps * 100) + i) + 8;
        }

        // Apply and cancel.
        Button(W - 98, 3, "APPLY", Apply * 100, pending);
        Button(W - 50, 3, "CANCEL", Cancel * 100, pending);

        Text.Draw(Layer, _status, 6, 5, Note, Font);
    }

    // A 44x13 button; dim while there is nothing to apply or cancel.
    private void Button(int x, int y, string label, int id, bool enabled)
    {
        bool hover = enabled && Over(x, y, 44, 13);
        Graphics.FillRect(Layer, x, y, 44, 13, hover ? Hover : Box);
        Text.Draw(Layer, label, x + ((44 - (label.Length * CharWidth)) / 2), y + 3, enabled ? Title : Dim, Font);
        Hit(x, y, 44, 13, id);
    }

    private static void Heading(string text, int x, int y)
    {
        Text.Draw(Layer, text, x, y, Title, Font);
    }

    // A radio button with its label; returns the x after it.
    private int Radio(int x, int y, string label, bool on, int id)
    {
        int width = 9 + (label.Length * CharWidth);
        bool hover = Over(x, y, width, 9);
        Graphics.FillRect(Layer, x, y + 1, 7, 7, hover ? Hover : Box);
        if (on)
        {
            Graphics.FillRect(Layer, x + 2, y + 3, 3, 3, Accent);
        }

        Text.Draw(Layer, label, x + 10, y + 1, on ? Accent : Ink, Font);
        Hit(x, y, width + 2, 9, id);
        return x + width + 2;
    }

    private void SmallButton(int x, int y, string label, int id)
    {
        int width = (label.Length * CharWidth) + 4;
        Graphics.FillRect(Layer, x, y, width, 9, Over(x, y, width, 9) ? Hover : Box);
        Text.Draw(Layer, label, x + 2, y + 1, Ink, Font);
        Hit(x, y, width, 9, id);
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

    private static string Label(string app)
    {
        for (int i = 0; i < AppNames.Length; i++)
        {
            if (AppNames[i] == app)
            {
                return AppLabels[i];
            }
        }

        return Strings.ToUpper(app);
    }

    private static string Number(int n)
    {
        int value = n;
        string text = value.ToString();
        return text;
    }
}
