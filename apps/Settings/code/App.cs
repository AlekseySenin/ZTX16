using ZTX16;
using ZTX16.Authoring;
using ZTX16.Collections;

namespace ZTX16Settings;

/// <summary>
/// The ZTX16 settings app (F8): the editors' screen size, the screen size of new projects, which app is on which
/// function key (F1 … F8), the project the code editor opens at start, and the text font of the code editor and
/// help (standard or big). Every change is saved at once into the workspace file "/.settings".
/// </summary>
public sealed class App : ICartridge
{
    private const int Layer = 0;
    private const string Font = "small";
    private const int CharWidth = 4;
    private const int TopBar = 11;

    // Colours of the default palette.
    private const int Back = 31, Bar = 26, Ink = 4, Dim = 3, Title = 15, Accent = 11, Hover = 19, Box = 27, Note = 17;

    private static readonly string[] EditorSizes = { "384x256", "416x256", "448x256", "480x256", "512x256" };
    private static readonly string[] ProjectSizes = { "256x224", "256x256", "320x240", "384x256", "480x256", "512x256", "512x384" };
    private static readonly string[] DefaultOrder = { "help", "console", "code", "graphics", "sound", "font", "level", "settings" };
    private static readonly string[] AppNames = { "help", "console", "code", "graphics", "sound", "font", "level", "settings" };
    private static readonly string[] AppLabels = { "HELP", "CONSOLE", "CODE EDITOR", "GRAPHICS", "SOUND", "FONT EDITOR", "LEVEL EDITOR", "SETTINGS" };

    // Action ids of clickable areas: kind * 100 + index.
    private const int EditorSize = 1, ProjectSize = 2, MoveUp = 3, MoveDown = 4, PickProject = 5, PickFont = 6, Page = 7;
    private const int ProjectsPerPage = 8;

    private string _editorSize = "384x256";
    private string _projectSize = "384x256";
    private readonly List<string> _order = new();
    private string _defaultProject = "/PlatformerDemo";
    private bool _bigFont;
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
        _editorSize = SettingsFile.Get("editorScreen", "384x256");
        _projectSize = SettingsFile.Get("projectScreen", "384x256");
        _defaultProject = SettingsFile.Get("defaultProject", "/PlatformerDemo");
        _bigFont = SettingsFile.Get("bigFont", "0") == "1";
        _order.Clear();
        List<string> order = Strings.Split(SettingsFile.Get("order", ""), ',');
        if (order.Count == DefaultOrder.Length)
        {
            for (int i = 0; i < order.Count; i++)
            {
                _order.Add(Strings.Trim(order[i]));
            }
        }
        else
        {
            for (int i = 0; i < DefaultOrder.Length; i++)
            {
                _order.Add(DefaultOrder[i]);
            }
        }

        _projects.Clear();
        List<string> entries = Strings.Split(Workspace.List("/") ?? "", '\n');
        for (int i = 0; i < entries.Count; i++)
        {
            string entry = entries[i];
            if (Strings.EndsWith(entry, "/"))
            {
                string path = "/" + Strings.Sub(entry, 0, entry.Length - 1);
                if (Projects.IsProject(path))
                {
                    _projects.Add(path);
                }
            }
        }
    }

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
        if (kind == EditorSize)
        {
            _editorSize = EditorSizes[index];
            SettingsFile.Set("editorScreen", _editorSize);
            _status = "Editor screen " + _editorSize + ": restart ZTX16 to use it.";
        }
        else if (kind == ProjectSize)
        {
            _projectSize = ProjectSizes[index];
            SettingsFile.Set("projectScreen", _projectSize);
            _status = "New projects get a " + _projectSize + " screen.";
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
            SaveOrder();
            _status = Label(app) + " is now on F" + Number(other + 1) + ".";
        }
        else if (kind == PickProject)
        {
            _defaultProject = _projects[index];
            SettingsFile.Set("defaultProject", _defaultProject);
            _status = "The code editor opens " + _defaultProject + " at start.";
        }
        else if (kind == PickFont)
        {
            _bigFont = index == 1;
            SettingsFile.Set("bigFont", _bigFont ? "1" : "0");
            _status = _bigFont ? "Big text in the code editor and help." : "Standard text in the code editor and help.";
        }
        else if (kind == Page)
        {
            int pages = (_projects.Count + ProjectsPerPage - 1) / ProjectsPerPage;
            _projectPage = index == 0 ? _projectPage - 1 : _projectPage + 1;
            _projectPage = _projectPage < 0 ? 0 : _projectPage >= pages ? pages - 1 : _projectPage;
        }
    }

    private void SaveOrder()
    {
        string text = "";
        for (int i = 0; i < _order.Count; i++)
        {
            text = text + (i > 0 ? "," : "") + _order[i];
        }

        SettingsFile.Set("order", text);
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
        Text.Draw(Layer, "ZTX16 SETTINGS", 3, H - TopBar + 2, Title, Font);
        Text.Draw(Layer, "saved at once", W - (13 * CharWidth) - 4, H - TopBar + 2, Dim, Font);

        int top = H - TopBar - 14;

        // Screen sizes.
        Heading("EDITOR SCREEN (CONSOLE AND EDITORS, FROM THE NEXT START)", 6, top);
        int x = 10;
        for (int i = 0; i < EditorSizes.Length; i++)
        {
            x = Radio(x, top - 12, EditorSizes[i], EditorSizes[i] == _editorSize, (EditorSize * 100) + i) + 6;
        }

        Heading("SCREEN OF NEW PROJECTS", 6, top - 30);
        x = 10;
        for (int i = 0; i < ProjectSizes.Length; i++)
        {
            x = Radio(x, top - 42, ProjectSizes[i], ProjectSizes[i] == _projectSize, (ProjectSize * 100) + i) + 6;
        }

        // Function keys.
        int keysTop = top - 62;
        Heading("FUNCTION KEYS", 6, keysTop);
        for (int i = 0; i < _order.Count; i++)
        {
            int y = keysTop - 12 - (i * 10);
            Text.Draw(Layer, "F" + Number(i + 1), 10, y + 1, Accent, Font);
            Text.Draw(Layer, Label(_order[i]), 24, y + 1, Ink, Font);
            if (i > 0)
            {
                SmallButton(82, y, "UP", (MoveUp * 100) + i);
            }

            if (i < _order.Count - 1)
            {
                SmallButton(100, y, "DOWN", (MoveDown * 100) + i);
            }
        }

        // Default project.
        int px = 140;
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
        int fontTop = keysTop - 100;
        Heading("TEXT FONT OF THE CODE EDITOR AND HELP", 6, fontTop);
        x = Radio(10, fontTop - 12, "STANDARD", !_bigFont, PickFont * 100) + 6;
        Radio(x, fontTop - 12, "BIG", _bigFont, (PickFont * 100) + 1);

        Text.Draw(Layer, _status, 6, 4, Note, Font);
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
