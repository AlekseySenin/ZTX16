using ZTX16;
using ZTX16.Authoring;
using ZTX16.Collections;

namespace ZTX16Font;

public sealed partial class App
{
    // ---- projects and fonts ---------------------------------------------------------------------------------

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

    private static List<string> FontsOf(string project)
    {
        var result = new List<string>();
        List<string> lines = Strings.Split(Workspace.List(project + "/fonts") ?? "", '\n');
        for (int i = 0; i < lines.Count; i++)
        {
            if (Strings.EndsWith(Strings.ToLower(lines[i]), ".font"))
            {
                result.Add(project + "/fonts/" + lines[i]);
            }
        }

        return result;
    }

    private static string ProjectOf(string path)
    {
        string project = Util.Parent(path);
        while (project != "/" && !Projects.IsProject(project))
        {
            project = Util.Parent(project);
        }

        return project == "/" ? "" : project;
    }

    private string TilemapPath() => _project + "/tilemaps/" + _tilemap + ".png";

    private void Load(string path)
    {
        int[]? data = Fonts.Load(path);
        if (data == null)
        {
            Status("Cannot open " + Util.FileName(path) + ": " + Fonts.Error());
            return;
        }

        string project = ProjectOf(path);
        if (project.Length == 0)
        {
            Status("The font is not in a project");
            return;
        }

        _project = project;
        _fontPath = path;
        _tilemap = Fonts.Tilemap();
        UseFontData(data);
        for (int i = 0; i < _pixels.Length; i++)
        {
            _pixels[i] = 0;
        }

        string note = "";
        string tilemapPath = TilemapPath();
        if (Workspace.Exists(tilemapPath))
        {
            byte[]? pixels = Images.LoadTilemap(tilemapPath);
            if (pixels != null)
            {
                for (int i = 0; i < _pixels.Length; i++)
                {
                    _pixels[i] = pixels[i];
                }
            }
            else
            {
                note = " (cannot read its tilemap: " + Images.Error() + ")";
            }
        }
        else
        {
            note = " (its tilemap " + _tilemap + ".png is new: SAVE writes it)";
        }

        RebuildMono();
        ClearHistory();
        _dirty = false;
        _typing = false;
        _assigning = false;
        _selW = 0;
        _listScroll = 0;
        _mapScroll = 0;
        SelectSlot(_tiles[65] >= 0 ? 65 : FirstGlyph());
        Status("Opened " + Util.FileName(path) + note);
    }

    private int FirstGlyph()
    {
        for (int i = 0; i < _entries.Length; i++)
        {
            if (_tiles[_entries[i]] >= 0)
            {
                return _entries[i];
            }
        }

        return 65;
    }

    private void Save()
    {
        if (_fontPath.Length == 0)
        {
            Status("No font open: NEW makes one");
            return;
        }

        string error = Fonts.Save(_fontPath, _tilemap, FontData());
        if (error.Length > 0)
        {
            Status("Not saved: " + error);
            return;
        }

        Workspace.CreateDirectory(_project + "/tilemaps");
        error = Images.SaveTilemap(TilemapPath(), _pixels, Palette());
        if (error.Length > 0)
        {
            Status("The font is saved, its tilemap not: " + error);
            return;
        }

        _dirty = false;
        Status("Saved " + Util.FileName(_fontPath) + " and tilemaps/" + _tilemap + ".png");
    }

    // A new font named name: its own tilemap with the built-in 8x8 glyphs for ASCII 32..126, laid out from the
    // top-left corner of the sheet, 32 to a row.
    private void Create(string name)
    {
        string path = _project + "/fonts/" + name + ".font";
        if (Workspace.Exists(path))
        {
            Status("fonts/" + name + ".font already exists");
            return;
        }

        if (Workspace.Exists(_project + "/tilemaps/" + name + ".png"))
        {
            Status("tilemaps/" + name + ".png already exists: choose another name");
            return;
        }

        Blank();
        int[] rows = Fonts.SystemGlyphs();
        for (int i = 0; i < 95; i++)
        {
            int col = (i % 32) * 2, row = 62 - ((i / 32) * 2);
            _tiles[32 + i] = (row * 64) + col;
            for (int r = 0; r < 8; r++)
            {
                int bits = rows[(i * 8) + r], y = (row * 4) + 7 - r;
                for (int b = 0; b < 8; b++)
                {
                    if ((bits & (1 << b)) != 0)
                    {
                        _pixels[(y * 256) + (col * 4) + b] = (byte)Ui.Light;
                    }
                }
            }
        }

        Workspace.CreateDirectory(_project + "/fonts");
        _fontPath = path;
        _tilemap = name;
        RebuildMono();
        ClearHistory();
        _selW = 0;
        _listScroll = 0;
        _mapScroll = 0;
        SelectSlot(65);
        Save();
        if (!_dirty)
        {
            Status("New font " + name + ": ASCII from the built-in 8x8 font. Slots 128-255 are yours to map");
        }
    }

    private void SaveAs(string name)
    {
        string path = _project + "/fonts/" + name + ".font";
        if (Workspace.Exists(path))
        {
            Status("fonts/" + name + ".font already exists");
            return;
        }

        _fontPath = path;
        Save();
    }

    // The project's palette as 32 x RGB (8-bit), for writing the tilemap PNG.
    private byte[] Palette()
    {
        int[] rgb = new int[96];
        for (int i = 0; i < 96; i++)
        {
            rgb[i] = StandardPalette[i];
        }

        string? text = Workspace.ReadText(_project + "/palettes/default.pal");
        if (text != null)
        {
            List<string> lines = Strings.Split(text, '\n');
            int entry = 0;
            for (int i = 0; i < lines.Count && entry < 32; i++)
            {
                string line = lines[i];
                int hash = Strings.IndexOf(line, '#');
                if (hash >= 0)
                {
                    line = Strings.Sub(line, 0, hash);
                }

                List<string> words = Strings.Words(line);
                int r, g, b;
                if (words.Count >= 3 && Strings.TryParseInt(words[0], out r) && Strings.TryParseInt(words[1], out g) && Strings.TryParseInt(words[2], out b))
                {
                    rgb[entry * 3] = r;
                    rgb[(entry * 3) + 1] = g;
                    rgb[(entry * 3) + 2] = b;
                    entry++;
                }
            }
        }

        byte[] result = new byte[96];
        for (int i = 0; i < 96; i++)
        {
            result[i] = (byte)(Util.Clamp(rgb[i], 0, 7) * 255 / 7);
        }

        return result;
    }

    // ---- import and export ------------------------------------------------------------------------------------

    private void Import()
    {
        if (_fontPath.Length == 0) return;
        _dialog = Apps.OpenDialog("png") ? 1 : 0;
    }

    private void Export()
    {
        if (_fontPath.Length == 0) return;
        _dialog = Apps.SaveDialog(_tilemap + ".png", "png") ? 2 : 0;
    }

    private void PollDialog()
    {
        if (_dialog == 0)
        {
            return;
        }

        int state = Apps.DialogState();
        if (state == 2)
        {
            _dialog = 0;
            return;
        }

        if (state != 1)
        {
            return;
        }

        if (_dialog == 1)
        {
            byte[]? image = Images.Import(Palette());
            if (image == null)
            {
                Status("Import failed: " + Images.Error());
            }
            else
            {
                int w = Images.ImportWidth(), h = Images.ImportHeight();
                PushUndo();
                for (int y = 0; y < h && y < 256; y++)
                {
                    int ty = 256 - h + y;      // the image's top row goes to the tilemap's top row
                    if (ty < 0) continue;
                    for (int x = 0; x < w && x < 256; x++)
                    {
                        _pixels[(ty * 256) + x] = image[(y * w) + x];
                    }
                }

                RebuildMono();
                _dirty = true;
                Status("Imported " + Apps.DialogName() + " onto the tilemap");
            }
        }
        else
        {
            string error = Images.Export(_pixels, Palette());
            Status(error.Length > 0 ? "Export failed: " + error : "Exported " + Apps.DialogName());
        }

        _dialog = 0;
    }

    // ---- windows ----------------------------------------------------------------------------------------------

    // NEW, OPEN and an EDIT request first ask about unsaved changes.
    private void Ask(int what, string path)
    {
        _pending = what;
        _pendingPath = path;
        if (_dirty)
        {
            _window = WindowConfirm;
            return;
        }

        Proceed();
    }

    private void Proceed()
    {
        _window = WindowNone;
        if (_pending == PendingNew)
        {
            if (_project.Length == 0)
            {
                Status("No project: make one in the Console (F2) with NEW name");
                return;
            }

            StartName(NameNew);
        }
        else if (_pending == PendingOpen)
        {
            OpenChooser();
        }
        else if (_pending == PendingPath)
        {
            if (Strings.EndsWith(Strings.ToLower(_pendingPath), ".font"))
            {
                Load(_pendingPath);
            }
            else
            {
                Status("The font editor opens .font files");
            }
        }

        _pending = 0;
    }

    private void StartName(int purpose)
    {
        if (_project.Length == 0 || (purpose == NameSaveAs && _fontPath.Length == 0))
        {
            Status(_project.Length == 0 ? "No project: make one in the Console (F2) with NEW name" : "No font open");
            return;
        }

        _namePurpose = purpose;
        _name = "";
        _window = WindowName;
    }

    private void NameKeys(string typed)
    {
        for (int i = 0; i < typed.Length; i++)
        {
            char c = typed[i];
            bool ok = (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '_' || c == '-';
            if (c >= 'A' && c <= 'Z')
            {
                ok = true;
            }

            if (ok && _name.Length < 24)
            {
                _name = _name + Strings.ToLower(Strings.Sub(typed, i, 1));
            }
        }

        if (Input.WasKeyTyped(Key.Backspace) && _name.Length > 0)
        {
            _name = Strings.Sub(_name, 0, _name.Length - 1);
        }

        if (Input.WasKeyPressed(Key.Escape))
        {
            _window = WindowNone;
        }
        else if (Input.WasKeyPressed(Key.Enter) || Input.WasKeyPressed(Key.KeypadEnter))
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

        _window = WindowNone;
        if (_namePurpose == NameNew)
        {
            Create(_name);
        }
        else
        {
            SaveAs(_name);
        }
    }

    private void OpenChooser()
    {
        _choices.Clear();
        List<string> projects = ProjectList();
        for (int p = 0; p < projects.Count; p++)
        {
            List<string> fonts = FontsOf(projects[p]);
            for (int i = 0; i < fonts.Count; i++)
            {
                _choices.Add(fonts[i]);
            }
        }

        if (_choices.Count == 0)
        {
            Status("No fonts in any project yet: NEW makes one");
            return;
        }

        _choiceScroll = 0;
        _window = WindowOpen;
    }

    private void WindowFrame()
    {
        if (_window == WindowOpen)
        {
            OpenWindow();
            return;
        }

        int w = 180, x = (W - w) / 2, y = 100, h = 50;
        _ui.Rect(x, y, w, h, Ui.Dark);
        _ui.Frame(x, y, w, h, Ui.Accent);
        if (_window == WindowName)
        {
            _ui.Label(_namePurpose == NameNew ? "NEW FONT: NAME" : "SAVE THE FONT AS", x + 6, y + h - 12, Ui.Accent);
            _ui.Rect(x + 6, y + 22, w - 12, 11, Ui.Back);
            _ui.Label(_name + ((_blink / 20) % 2 == 0 ? "_" : ""), x + 9, y + 24, Ui.Light);
            if (_ui.Button(x + 6, y + 6, 40, "OK", true)) NameDone();
            if (_ui.Button(x + w - 46, y + 6, 40, "CANCEL", false)) _window = WindowNone;
            return;
        }

        _ui.Label("THE FONT HAS UNSAVED CHANGES", x + 6, y + h - 14, Ui.Light, w - 12);
        if (_ui.Button(x + 6, y + 8, 44, "SAVE", true))
        {
            Save();
            if (!_dirty) Proceed();
            else _window = WindowNone;
        }

        if (_ui.Button(x + 56, y + 8, 44, "DISCARD", false))
        {
            _dirty = false;
            Proceed();
        }

        if (_ui.Button(x + w - 50, y + 8, 44, "CANCEL", false)) _window = WindowNone;
    }

    private void OpenWindow()
    {
        int w = 220, rows = 14, rowH = 10, h = (rows * rowH) + 26, x = (W - w) / 2, y = 50;
        _ui.Rect(x, y, w, h, Ui.Dark);
        _ui.Frame(x, y, w, h, Ui.Accent);
        _ui.Label("OPEN A FONT", x + 6, y + h - 10, Ui.Accent);
        int top = y + h - 14;
        if (_ui.Inside(x, y, w, h))
        {
            _choiceScroll = Util.Clamp(_choiceScroll - _ui.Wheel, 0, Util.Max(0, _choices.Count - rows));
        }

        for (int k = 0; k < rows && _choiceScroll + k < _choices.Count; k++)
        {
            string path = _choices[_choiceScroll + k];
            int ry = top - ((k + 1) * rowH);
            bool over = _ui.Inside(x + 4, ry, w - 8, rowH);
            if (over)
            {
                _ui.Rect(x + 4, ry, w - 8, rowH, Ui.Mid);
            }

            _ui.Label(Strings.Sub(path, 1), x + 7, ry + 2, path == _fontPath ? Ui.Accent : Ui.Light, w - 14);
            if (over && _ui.LeftHit)
            {
                _window = WindowNone;
                Load(path);
                return;
            }
        }

        if (_ui.Button(x + w - 46, y + 4, 40, "CANCEL", false)) _window = WindowNone;
    }
}
