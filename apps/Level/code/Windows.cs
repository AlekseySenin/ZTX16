using ZTX16;
using ZTX16.Collections;

namespace ZTX16Level;

public sealed partial class App
{
    private const int PickX = 64, PickY = 30, PickW = 256, PickH = 196, PickId = 920, PickScrollId = 921;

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
            }
            else
            {
                StartName(NameNew);
            }
        }
        else if (_pending == PendingOpen)
        {
            OpenChooser();
        }
        else if (_pending == PendingPath)
        {
            if (Strings.EndsWith(Strings.ToLower(_pendingPath), ".level"))
            {
                Load(_pendingPath);
            }
            else
            {
                Status("The level editor opens .level files");
            }
        }

        _pending = 0;
    }

    // ---- the name window ---------------------------------------------------------------------------------------------

    private void StartName(int purpose)
    {
        if (_project.Length == 0 || (purpose != NameNew && _levelPath.Length == 0))
        {
            Status(_project.Length == 0 ? "No project: make one in the Console (F2) with NEW name" : "No level open");
            return;
        }

        ActorData? a = Selected();
        if (purpose == NameActor && a == null)
        {
            return;
        }

        _namePurpose = purpose;
        _name = purpose == NameLayer ? Current().Name : purpose == NameActor && a != null ? a.Id : purpose == NameSaveAs ? Util.Stem(_levelPath) : "";
        _window = WindowName;
    }

    private void NameKeys(string typed)
    {
        for (int i = 0; i < typed.Length; i++)
        {
            char c = typed[i];
            bool ok = (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '_' || c == '-';
            if (ok && _name.Length < 24)
            {
                string one = Strings.Sub(typed, i, 1);
                _name = _name + (_namePurpose == NameNew || _namePurpose == NameSaveAs ? Strings.ToLower(one) : one);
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

        if (_namePurpose == NameLayer)
        {
            if (_name != Current().Name && LayerNameExists(_name))
            {
                Status("There is already a layer " + _name);
                return;
            }

            if (_name != Current().Name)
            {
                PushUndo();
                Current().Name = _name;
            }
        }
        else if (_namePurpose == NameActor)
        {
            ActorData? a = Selected();
            if (a == null)
            {
                _window = WindowNone;
                return;
            }

            if (_name != a.Id && IdExists(_name))
            {
                Status("Another actor of the level is already " + _name);
                return;
            }

            if (_name != a.Id)
            {
                PushUndo();
                a.Id = _name;
            }
        }
        else if (_namePurpose == NameNew)
        {
            _window = WindowNone;
            Create(_name);
            return;
        }
        else
        {
            _window = WindowNone;
            SaveAs(_name);
            return;
        }

        _window = WindowNone;
    }

    // ---- choosers ----------------------------------------------------------------------------------------------------

    private void OpenChooser()
    {
        _choices.Clear();
        List<string> projects = ProjectList();
        for (int p = 0; p < projects.Count; p++)
        {
            List<string> levels = FilesOf(projects[p], "levels", ".level");
            for (int i = 0; i < levels.Count; i++)
            {
                _choices.Add(levels[i]);
            }
        }

        if (_choices.Count == 0)
        {
            Status("No levels in any project yet: NEW makes one");
            return;
        }

        _choiceScroll = 0;
        _window = WindowOpen;
    }

    private void OpenTilemapChooser()
    {
        _choices.Clear();
        _choices.Add("");
        List<string> maps = FilesOf(_project, "tilemaps", ".png");
        for (int i = 0; i < maps.Count; i++)
        {
            _choices.Add(Util.Stem(maps[i]));
        }

        _choiceScroll = 0;
        _window = WindowTilemap;
    }

    private void OpenPicker()
    {
        if (TilemapPixels(Current().Tilemap) == null)
        {
            Status("This layer's tilemap cannot be read");
            return;
        }

        _pickX0 = -1;
        _pickScroll = 0;
        _window = WindowPicker;
    }

    // ---- drawing the windows -----------------------------------------------------------------------------------------

    private void WindowFrame()
    {
        if (_window == WindowOpen || _window == WindowTilemap)
        {
            ListWindow();
            return;
        }

        if (_window == WindowPicker)
        {
            PickerWindow();
            return;
        }

        int w = 190, x = (W - w) / 2, y = 100, h = 50;
        _ui.Rect(x, y, w, h, Ui.Dark);
        _ui.Frame(x, y, w, h, Ui.Accent);
        if (_window == WindowName)
        {
            string title = _namePurpose == NameNew ? "NEW LEVEL" : _namePurpose == NameSaveAs ? "SAVE THE LEVEL AS" : _namePurpose == NameLayer ? "LAYER NAME" : "ACTOR ID";
            _ui.Label(title, x + 6, y + h - 11, Ui.Accent, w - 12);
            _ui.Label("NAME", x + 6, y + 23, Ui.Soft);
            _ui.Rect(x + 26, y + 21, w - 32, 11, Ui.Back);
            _ui.Label(_name + ((_blink / 20) % 2 == 0 ? "_" : ""), x + 29, y + 23, Ui.Light);
            if (_ui.Button(x + 6, y + 6, 40, "OK", true)) NameDone();
            if (_ui.Button(x + w - 46, y + 6, 40, "CANCEL", false)) _window = WindowNone;
            return;
        }

        _ui.Label("THE LEVEL HAS UNSAVED CHANGES", x + 6, y + h - 14, Ui.Light, w - 12);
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

    // OPEN (levels of every project) and the tilemap of a layer.
    private void ListWindow()
    {
        bool open = _window == WindowOpen;
        int w = 220, rows = 14, rowH = 10, h = (rows * rowH) + 26, x = (W - w) / 2, y = 50;
        _ui.Rect(x, y, w, h, Ui.Dark);
        _ui.Frame(x, y, w, h, Ui.Accent);
        _ui.Label(open ? "OPEN A LEVEL" : "THE TILEMAP OF LAYER " + Strings.ToUpper(Current().Name), x + 6, y + h - 10, Ui.Accent, w - 12);
        int top = y + h - 14;
        if (_ui.Inside(x, y, w, h))
        {
            _choiceScroll = Util.Clamp(_choiceScroll - _ui.Wheel, 0, Util.Max(0, _choices.Count - rows));
        }

        for (int k = 0; k < rows && _choiceScroll + k < _choices.Count; k++)
        {
            string choice = _choices[_choiceScroll + k];
            int ry = top - ((k + 1) * rowH);
            bool over = _ui.Inside(x + 4, ry, w - 8, rowH);
            if (over)
            {
                _ui.Rect(x + 4, ry, w - 8, rowH, Ui.Mid);
            }

            string text = open ? Strings.Sub(choice, 1) : choice.Length > 0 ? choice : "(NONE: SPRITES ONLY)";
            bool current = open ? choice == _levelPath : choice == Current().Tilemap;
            _ui.Label(text, x + 7, ry + 2, current ? Ui.Accent : Ui.Light, w - 14);
            if (over && _ui.LeftHit)
            {
                _window = WindowNone;
                if (open)
                {
                    Load(choice);
                }
                else if (choice != Current().Tilemap)
                {
                    PushUndo();
                    Current().Tilemap = choice;
                    _brush = -1;
                    _areaW = 0;
                    RebuildObjects();
                }

                return;
            }
        }

        if (_ui.Button(x + w - 46, y + 4, 40, "CANCEL", false)) _window = WindowNone;
    }

    // A rectangle of the layer's tilemap, dragged out tile by tile: the TILEMAP AREA object.
    private void PickerWindow()
    {
        byte[]? map = TilemapPixels(Current().Tilemap);
        if (map == null)
        {
            _window = WindowNone;
            return;
        }

        _ui.Rect(PickX - 4, PickY - 16, PickW + 16, PickH + 30, Ui.Dark);
        _ui.Frame(PickX - 4, PickY - 16, PickW + 16, PickH + 30, Ui.Accent);
        _ui.Label("DRAG A RECTANGLE OF " + Strings.ToUpper(Current().Tilemap), PickX, PickY + PickH + 3, Ui.Accent);

        // The tilemap, scrolled: _pickScroll pixels from the top.
        int bottom = 256 - PickH - _pickScroll;
        _ui.Rect(PickX, PickY, PickW, PickH, Ui.Back);
        Graphics.DrawPixels(Ui.Layer, PickX, PickY, map, 256, 0, bottom, PickW, PickH, 1, true);
        if (_ui.Inside(PickX, PickY, PickW, PickH) && _ui.Wheel != 0)
        {
            _pickScroll -= _ui.Wheel * 16;
        }

        _pickScroll = _ui.VScroll(PickScrollId, PickX + PickW + 2, PickY, PickH, _pickScroll, PickH, 256);

        // Tile under the mouse (tilemap tile coordinates, row 0 at the bottom).
        int tx = Util.Clamp((_ui.X - PickX) / 4, 0, 63), ty = Util.Clamp((_ui.Y - PickY + bottom) / 4, 0, 63);
        if (_ui.Press(PickId, PickX, PickY, PickW, PickH))
        {
            _pickX0 = tx;
            _pickY0 = ty;
        }

        if (_ui.Held(PickId))
        {
            _pickX1 = tx;
            _pickY1 = ty;
        }

        if (_pickX0 >= 0)
        {
            int x0 = Util.Min(_pickX0, _pickX1), y0 = Util.Min(_pickY0, _pickY1);
            int x1 = Util.Max(_pickX0, _pickX1), y1 = Util.Max(_pickY0, _pickY1);
            int fy = PickY + (y0 * 4) - bottom, fh = (y1 - y0 + 1) * 4;
            int cy0 = Util.Max(fy, PickY), cy1 = Util.Min(fy + fh, PickY + PickH);
            if (cy1 > cy0)
            {
                _ui.Frame(PickX + (x0 * 4), cy0, (x1 - x0 + 1) * 4, cy1 - cy0, Ui.Accent);
            }

            string size = Util.Str((x1 - x0 + 1) * 4) + "X" + Util.Str((y1 - y0 + 1) * 4) + " PX";
            _ui.Label(size, PickX + 2, PickY - 12, Ui.Light);
        }

        if (_ui.Inside(PickX, PickY, PickW, PickH))
        {
            _ui.Tip = "TILE " + Util.Str(tx) + ", " + Util.Str(ty) + ": DRAG OVER THE TILES TO PLACE";
        }

        if (_ui.Button(PickX + PickW - 90, PickY - 13, 40, "OK", _pickX0 >= 0))
        {
            if (_pickX0 >= 0)
            {
                _areaX = Util.Min(_pickX0, _pickX1);
                _areaY = Util.Min(_pickY0, _pickY1);
                _areaW = Util.Max(_pickX0, _pickX1) - _areaX + 1;
                _areaH = Util.Max(_pickY0, _pickY1) - _areaY + 1;
                _brush = -2;
                _tool = ToolPlace;
            }

            _window = WindowNone;
        }

        if (_ui.Button(PickX + PickW - 44, PickY - 13, 40, "CANCEL", false)) _window = WindowNone;
        if (_ui.Tip.Length > 0)
        {
            _ui.Rect(0, 0, W, StatusH, Ui.Dark);
            _ui.Label(_ui.Tip, 3, 2, Ui.Light, W - 4);
        }
    }
}
