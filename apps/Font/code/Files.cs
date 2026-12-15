using ZTX16;
using ZTX16.Authoring;
using ZTX16.Collections;

namespace ZTX16Font;

public sealed partial class App
{
    // ---- projects and fonts ---------------------------------------------------------------------------------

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

        LoadLayout();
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

        error = SaveLayout();
        if (error.Length > 0)
        {
            Status("The font is saved, its keyboard layout not: " + error);
            return;
        }

        _dirty = false;
        Status("Saved " + Util.FileName(_fontPath) + " and tilemaps/" + _tilemap + ".png");
    }

    // A new font named name with glyphs of gw x gh tiles and its own tilemap. ASCII 32..126 go into glyph cells
    // counted from the top-left corner of the sheet (glyph index = cell number). Without a sheet the cells get the
    // built-in 8x8 glyphs (cut to the cell, or in its top-left corner); with one, the sheet is the tilemap.
    private void Create(string name, int gw, int gh, byte[]? sheet, int sheetW, int sheetH)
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
        _gw = gw;
        _gh = gh;
        _line = (gh * 4) + 1;
        int perRow = 64 / gw, placed = 0;
        int[] rows = Fonts.SystemGlyphs();
        for (int i = 0; i < Slots; i++)
        {
            _adv[i] = gw * 4;
        }

        if (sheet != null)
        {
            // The sheet's most common colour is its background: it becomes 0, so that it is not part of the glyphs.
            int[] counts = new int[32];
            for (int i = 0; i < sheet.Length; i++)
            {
                counts[sheet[i] & 31]++;
            }

            int background = 0;
            for (int c = 1; c < 32; c++)
            {
                if (counts[c] > counts[background])
                {
                    background = c;
                }
            }

            for (int i = 0; i < sheet.Length; i++)
            {
                if (sheet[i] == background)
                {
                    sheet[i] = 0;
                }
            }

            for (int y = 0; y < sheetH && y < 256; y++)
            {
                int ty = 256 - sheetH + y;      // the sheet's top row goes to the tilemap's top row
                if (ty < 0) continue;
                for (int x = 0; x < sheetW && x < 256; x++)
                {
                    _pixels[(ty * 256) + x] = sheet[(y * sheetW) + x];
                }
            }
        }

        for (int i = 0; i < 95; i++)
        {
            int col = (i % perRow) * gw, row = 64 - (((i / perRow) + 1) * gh);
            if (row < 0)
            {
                break;
            }

            _tiles[32 + i] = (row * 64) + col;
            placed++;
            if (sheet != null)
            {
                continue;
            }

            int cellTop = ((row + gh) * 4) - 1;
            for (int r = 0; r < 8 && r < gh * 4; r++)
            {
                int bits = rows[(i * 8) + r];
                for (int b = 0; b < 8 && b < gw * 4; b++)
                {
                    if ((bits & (1 << b)) != 0)
                    {
                        _pixels[((cellTop - r) * 256) + (col * 4) + b] = (byte)Ui.Light;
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
            string from = sheet != null ? "from " + Apps.DialogName() : "from the built-in 8x8 font";
            string note = placed < 95 ? ". Only " + placed.ToString() + " ASCII glyphs fit the tilemap" : "";
            Status("New font " + name + " (" + SizeText(gw, gh) + "): ASCII " + from + note);
        }
    }

    // The font under a new name, with the glyph size chosen in the window.
    private void SaveAs(string name)
    {
        string path = _project + "/fonts/" + name + ".font";
        if (Workspace.Exists(path))
        {
            Status("fonts/" + name + ".font already exists");
            return;
        }

        if ((_newGw != _gw || _newGh != _gh) && !Resize(_newGw, _newGh))
        {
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

    // A new font from a PNG glyph sheet: first the file, then its name and glyph size.
    private void Import()
    {
        if (_project.Length == 0)
        {
            Status("No project: make one in the Console (F2) with NEW name");
            return;
        }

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
                _sheet = image;
                _sheetW = Images.ImportWidth();
                _sheetH = Images.ImportHeight();
                _dialog = 0;
                if (_dirty)
                {
                    _pending = PendingImport;
                    _window = WindowConfirm;
                }
                else
                {
                    StartName(NameImport);
                }

                return;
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
        else if (_pending == PendingImport)
        {
            StartName(NameImport);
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
        if (purpose == NameImport)
        {
            _name = Strings.ToLower(Util.Stem(Apps.DialogName()));
        }

        _newGw = purpose == NameSaveAs ? _gw : 2;
        _newGh = purpose == NameSaveAs ? _gh : 2;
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
            Create(_name, _newGw, _newGh, null, 0, 0);
        }
        else if (_namePurpose == NameImport)
        {
            Create(_name, _newGw, _newGh, _sheet, _sheetW, _sheetH);
            _sheet = null;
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

        if (_window == WindowKeys)
        {
            KeysWindow();
            return;
        }

        int w = 180, x = (W - w) / 2, y = 100, h = 50;
        if (_window == WindowName)
        {
            // Name and glyph size: the size is chosen only here, when a font is made.
            h = 64;
            _ui.Rect(x, y, w, h, Ui.Dark);
            _ui.Frame(x, y, w, h, Ui.Accent);
            string title = _namePurpose == NameNew ? "NEW FONT" : _namePurpose == NameImport ? "NEW FONT FROM " + Strings.ToUpper(Apps.DialogName()) : "SAVE THE FONT AS";
            _ui.Label(title, x + 6, y + h - 11, Ui.Accent, w - 12);
            _ui.Label("NAME", x + 6, y + 39, Ui.Soft);
            _ui.Rect(x + 26, y + 37, w - 32, 11, Ui.Back);
            _ui.Label(_name + ((_blink / 20) % 2 == 0 ? "_" : ""), x + 29, y + 39, Ui.Light);
            int gwNow = _newGw, ghNow = _newGh;
            _ui.Label("GLYPH", x + 6, y + 23, Ui.Soft);
            _newGw = _ui.Stepper(x + 30, y + 22, 26, gwNow.ToString(), gwNow, 1, 8, "GLYPH WIDTH IN TILES (4 PIXELS EACH)");
            _ui.Label("X", x + 59, y + 23, Ui.Soft);
            _newGh = _ui.Stepper(x + 66, y + 22, 26, ghNow.ToString(), ghNow, 1, 8, "GLYPH HEIGHT IN TILES (4 PIXELS EACH)");
            _ui.Label("TILES = " + SizeText(_newGw, _newGh) + " PIXELS", x + 96, y + 23, Ui.Light);
            if (_ui.Button(x + 6, y + 6, 40, "OK", true)) NameDone();
            if (_ui.Button(x + w - 46, y + 6, 40, "CANCEL", false))
            {
                _window = WindowNone;
                _sheet = null;
            }

            if (_ui.Tip.Length > 0)
            {
                _ui.Rect(0, 0, W, StatusH, Ui.Dark);
                _ui.Label(_ui.Tip, 3, 2, Ui.Light, W - 4);
            }

            return;
        }

        _ui.Rect(x, y, w, h, Ui.Dark);
        _ui.Frame(x, y, w, h, Ui.Accent);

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
