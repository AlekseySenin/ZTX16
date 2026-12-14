using ZTX16;
using ZTX16.Collections;

namespace ZTX16Level;

public sealed partial class App
{
    private const int VisualRowH = 22, VisualRows = 8;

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
        if ((purpose == NameActor || purpose == NameGroup) && a == null)
        {
            return;
        }

        _namePurpose = purpose;
        _name = purpose == NameLayer ? Current().Name : purpose == NameActor && a != null ? a.Id : purpose == NameGroup ? "" : purpose == NameSaveAs ? Util.Stem(_levelPath) : "";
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
        else if (_namePurpose == NameGroup)
        {
            ActorData? a = Selected();
            if (a != null && _name != a.Group)
            {
                PushUndo();
                a.Group = _name;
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

    // ---- drawing the windows -----------------------------------------------------------------------------------------

    private void WindowFrame()
    {
        if (_window == WindowOpen || _window == WindowTilemap)
        {
            ListWindow();
            return;
        }

        if (_window == WindowVisual)
        {
            VisualWindow();
            return;
        }

        if (_window == WindowGroup)
        {
            GroupWindow();
            return;
        }

        int w = 190, x = (W - w) / 2, y = 100, h = 50;
        _ui.Rect(x, y, w, h, Ui.Dark);
        _ui.Frame(x, y, w, h, Ui.Accent);
        if (_window == WindowName)
        {
            string title = _namePurpose == NameNew ? "NEW LEVEL" : _namePurpose == NameSaveAs ? "SAVE THE LEVEL AS" : _namePurpose == NameLayer ? "LAYER NAME" : _namePurpose == NameGroup ? "NEW GROUP" : "ACTOR ID";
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
                    RebuildObjects();
                }

                return;
            }
        }

        if (_ui.Button(x + w - 46, y + 4, 40, "CANCEL", false)) _window = WindowNone;
    }

    // ---- the visual of an actor (a click on its picture) ----------------------------------------------------------------

    // What the actor can show: none, the tile regions of the layer's tilemap and the sprites on that tilemap.
    private void OpenVisualChooser()
    {
        if (Selected() == null)
        {
            return;
        }

        _visualChoices.Clear();
        var none = new ObjectEntry();
        none.Name = "(NONE)";
        _visualChoices.Add(none);
        string tilemap = Current().Tilemap;
        for (int i = 0; i < _objects.Count; i++)
        {
            ObjectEntry o = _objects[i];
            if (o.Visual == 2)
            {
                _visualChoices.Add(o);
            }
            else
            {
                SpriteImage? image = SpriteOf(o.Sprite);
                if (image != null && image.Tilemap == tilemap)
                {
                    _visualChoices.Add(o);
                }
            }
        }

        _choiceScroll = 0;
        _window = WindowVisual;
    }

    private void VisualWindow()
    {
        ActorData? a = Selected();
        if (a == null)
        {
            _window = WindowNone;
            return;
        }

        int w = 220, h = (VisualRows * VisualRowH) + 26, x = (W - w) / 2, y = 40;
        _ui.Rect(x, y, w, h, Ui.Dark);
        _ui.Frame(x, y, w, h, Ui.Accent);
        string tilemap = Current().Tilemap.Length > 0 ? Strings.ToUpper(Current().Tilemap) : "NO TILEMAP";
        _ui.Label("WHAT " + Strings.ToUpper(a.Id) + " SHOWS (" + tilemap + ")", x + 6, y + h - 10, Ui.Accent, w - 12);
        int top = y + h - 14;
        if (_ui.Inside(x, y, w, h))
        {
            _choiceScroll = Util.Clamp(_choiceScroll - _ui.Wheel, 0, Util.Max(0, _visualChoices.Count - VisualRows));
        }

        for (int k = 0; k < VisualRows && _choiceScroll + k < _visualChoices.Count; k++)
        {
            int index = _choiceScroll + k;
            ObjectEntry o = _visualChoices[index];
            int ry = top - ((k + 1) * VisualRowH);
            bool over = _ui.Inside(x + 4, ry, w - 8, VisualRowH);
            bool current = index == 0 ? a.Visual == 0 : SameVisual(a, o);
            _ui.Rect(x + 4, ry + 1, w - 8, VisualRowH - 2, over ? Ui.Mid : Ui.Panel);
            _ui.Rect(x + 6, ry + 2, 18, 18, Ui.Back);
            if (index > 0)
            {
                ObjectPicture(o, x + 6, ry + 2, 18, 18);
            }

            _ui.Label(o.Name, x + 28, ry + 12, current ? Ui.Accent : Ui.Light, w - 36);
            if (index > 0)
            {
                _ui.Label((o.Visual == 2 ? "TILE REGION " : "SPRITE ") + Util.Str(o.W) + "X" + Util.Str(o.H) + " PX", x + 28, ry + 3, Ui.Soft);
            }

            if (over && _ui.LeftHit)
            {
                _window = WindowNone;
                if (!current)
                {
                    PushUndo();
                    SetVisual(a, index == 0 ? null : o);
                }

                return;
            }
        }

        if (_visualChoices.Count == 1)
        {
            _ui.Label("NO TILE REGIONS OR SPRITES ON THIS TILEMAP:", x + 8, top - VisualRowH - 12, Ui.Soft);
            _ui.Label("MAKE THEM IN THE GRAPHICS EDITOR (F4)", x + 8, top - VisualRowH - 22, Ui.Soft);
        }

        if (_ui.Button(x + w - 46, y + 4, 40, "CANCEL", false)) _window = WindowNone;
    }

    private static bool SameVisual(ActorData a, ObjectEntry o)
    {
        if (a.Visual != o.Visual)
        {
            return false;
        }

        return o.Visual == 3 ? a.Sprite == o.Sprite : a.V0 == o.V0 && a.V1 == o.V1 && a.V2 == o.V2 && a.V3 == o.V3;
    }

    // Gives an actor another visual (null: none); its collider is kept.
    private static void SetVisual(ActorData a, ObjectEntry? o)
    {
        if (o == null)
        {
            a.Visual = 0;
            a.V0 = 0;
            a.V1 = 0;
            a.V2 = 0;
            a.V3 = 0;
            a.Sprite = "";
            return;
        }

        a.Visual = o.Visual;
        a.V0 = o.V0;
        a.V1 = o.V1;
        a.V2 = o.V2;
        a.V3 = o.V3;
        a.Sprite = o.Sprite;
    }

    // ---- the group of an actor ---------------------------------------------------------------------------------------

    // The groups used in the level, sorted; game code finds a group's actors with Level.FindGroup.
    private List<string> Groups()
    {
        var result = new List<string>();
        for (int l = 0; l < _layers.Count; l++)
        {
            List<ActorData> actors = _layers[l].Actors;
            for (int i = 0; i < actors.Count; i++)
            {
                string g = actors[i].Group;
                if (g.Length > 0 && !result.Contains(g))
                {
                    int at = 0;
                    while (at < result.Count && Util.Compare(result[at], g) < 0)
                    {
                        at++;
                    }

                    result.Insert(at, g);
                }
            }
        }

        return result;
    }

    private void OpenGroupChooser()
    {
        if (Selected() == null)
        {
            return;
        }

        _choices.Clear();
        _choices.Add("");
        List<string> groups = Groups();
        for (int i = 0; i < groups.Count; i++)
        {
            _choices.Add(groups[i]);
        }

        _choices.Add("+");
        _choiceScroll = 0;
        _window = WindowGroup;
    }

    private void GroupWindow()
    {
        ActorData? a = Selected();
        if (a == null)
        {
            _window = WindowNone;
            return;
        }

        int w = 160, rows = 12, rowH = 10, h = (rows * rowH) + 26, x = 60, y = 60;
        _ui.Rect(x, y, w, h, Ui.Dark);
        _ui.Frame(x, y, w, h, Ui.Accent);
        _ui.Label("GROUP OF " + Strings.ToUpper(a.Id), x + 6, y + h - 10, Ui.Accent, w - 12);
        int top = y + h - 14;
        if (_ui.Inside(x, y, w, h))
        {
            _choiceScroll = Util.Clamp(_choiceScroll - _ui.Wheel, 0, Util.Max(0, _choices.Count - rows));
        }

        for (int k = 0; k < rows && _choiceScroll + k < _choices.Count; k++)
        {
            int index = _choiceScroll + k;
            string choice = _choices[index];
            bool add = index == _choices.Count - 1;
            int ry = top - ((k + 1) * rowH);
            bool over = _ui.Inside(x + 4, ry, w - 8, rowH);
            if (over)
            {
                _ui.Rect(x + 4, ry, w - 8, rowH, Ui.Mid);
            }

            string text = add ? "+ NEW GROUP" : choice.Length > 0 ? choice : "(NO GROUP)";
            _ui.Label(text, x + 7, ry + 2, add ? Ui.Accent : choice == a.Group ? Ui.Accent : Ui.Light, w - 14);
            if (over)
            {
                _ui.Tip = add ? "A NEW GROUP FOR THIS ACTOR" : "GAME CODE GETS THE ACTORS OF A GROUP WITH LEVEL.FINDGROUP";
            }

            if (over && _ui.LeftHit)
            {
                _window = WindowNone;
                if (add)
                {
                    StartName(NameGroup);
                }
                else if (choice != a.Group)
                {
                    PushUndo();
                    a.Group = choice;
                }

                return;
            }
        }

        if (_ui.Button(x + w - 46, y + 4, 40, "CANCEL", false)) _window = WindowNone;
        if (_ui.Tip.Length > 0)
        {
            _ui.Rect(0, 0, W, StatusH, Ui.Dark);
            _ui.Label(_ui.Tip, 3, 2, Ui.Light, W - 4);
        }
    }
}
