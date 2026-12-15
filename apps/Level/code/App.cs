using ZTX16;
using ZTX16.Authoring;
using ZTX16.Collections;

namespace ZTX16Level;

/// <summary>
/// The ZTX16 level editor (F7). A level is a list of logical layers; each layer has a tilemap, a size in screens of
/// the project screen size and actors (an ID, a transform, at most one visual: a tile region or a sprite, and an optional collider).
/// Left: the LAYERS / OBJECTS tabs above a movable divider, and the actors of the selected layer below it. Right: the
/// tool bar and the layer view (all visible layers, drawn as the game would), with scroll bars.
/// </summary>
public sealed partial class App : ICartridge
{
    private static int W => Graphics.ScreenWidth;      // screen width: the editor screen size of the settings (F8)
    private static int Extra => Graphics.ScreenHeight - 256;    // a taller screen: the top rows move up, the view and panels grow
    private static int ToolbarY => 245 + Extra;
    private const int StatusH = 11;
    private const int LeftW = 128, ScrollX = 122;
    private const int ViewX = 130, ViewY = 16;
    private static int ViewH => 217 + Extra;
    private static int ViewW => W - 136;      // the view takes the extra width of a wider screen

    private static int ToolRowY => 234 + Extra;
    private const int HScrollY = 11;
    private static int VScrollX => W - 5;
    private static int TabsY => 234 + Extra;
    private const int WindowNone = 0, WindowName = 1, WindowOpen = 2, WindowConfirm = 3, WindowTilemap = 4, WindowVisual = 5, WindowGroup = 6;
    private const int NameNew = 0, NameSaveAs = 1, NameLayer = 2, NameActor = 3, NameGroup = 4;
    private const int PendingNew = 1, PendingOpen = 2, PendingPath = 3;
    private const int ToolMove = 0, ToolPlace = 1, ToolCollider = 2, ToolRotate = 3, ToolScale = 4;
    private const int TabLayers = 0, TabObjects = 1;
    private const int MaxUndo = 40;
    private const int Margin = 48;          // how far the view may scroll past the layer's edges

    private static readonly string[] ToolNames = { "NEW", "OPEN", "SAVE", "SAVE AS" };
    private static readonly string[] ToolTips =
    {
        "A NEW LEVEL IN THIS PROJECT (CTRL+N)",
        "OPEN A LEVEL OF A PROJECT (CTRL+O)",
        "SAVE THE LEVEL (CTRL+S)",
        "SAVE THE LEVEL UNDER A NEW NAME",
    };

    private readonly Ui _ui = new();

    // The level.
    private string _project = "", _levelPath = "";
    private int _screenW = 384, _screenH = 256;     // the project's screen: a layer is sized in these screens, as in the game

    // Reads the project's screen size (the "screen" of its ztx16.project.json).
    private void ReadScreen()
    {
        string size = Projects.Screen(_project);
        int x = Strings.IndexOf(size, 'x');
        int w = 0, h = 0;
        if (x > 0 && Strings.TryParseInt(Strings.Sub(size, 0, x), out w) && Strings.TryParseInt(Strings.Sub(size, x + 1), out h))
        {
            if (w >= 64 && h >= 64)
            {
                _screenW = w;
                _screenH = h;
            }
        }
    }
    private readonly List<LayerData> _layers = new();
    private bool _dirty;

    // Selection, tools and view.
    private int _layer;
    private int _actor = -1;
    private int _tool = ToolMove;
    private int _tab = TabLayers;
    private int _brush = -1;                 // index into _objects, -1 none
    private int _divider = 150 + ((Graphics.ScreenHeight - 256) / 2);
    private int _layerScroll, _objectScroll, _actorScroll;
    private int _camX = -8, _camY = -8;
    private int _zoom = 100;                 // percent: 50, 100, 200
    private int _grid = 8;                   // snap in pixels (1: none)
    private bool _showColliders = true, _onlyLayer;

    // Mouse in the view.
    private int _drag;                       // 0 none, 1 moving an actor, 2 a collider rectangle, 3 panning, 4 divider, 5 rotating, 6 scaling
    private int _dragX, _dragY, _grabX, _grabY;
    private float _startAngle, _startDistance, _startDX, _startDY;
    private int _startRotation, _startScaleX, _startScaleY;

    // Caches and lists.
    private readonly Dictionary<string, byte[]> _tilemapPixels = new();
    private readonly HashSet<string> _missingTilemaps = new();
    private readonly Dictionary<string, SpriteImage> _sprites = new();
    private readonly HashSet<string> _missingSprites = new();
    private readonly List<ObjectEntry> _objects = new();
    private readonly List<ObjectEntry> _visualChoices = new();
    private int _activations = -1;

    // Undo.
    private readonly List<int[]> _undoData = new();
    private readonly List<string> _undoText = new();
    private readonly List<int[]> _redoData = new();
    private readonly List<string> _redoText = new();
    private int _changeId, _changeTick, _tick;

    // Status and windows.
    private string _status = "";
    private int _statusTicks;
    private int _blink;
    private int _window;
    private int _namePurpose;
    private string _name = "";
    private int _pending;
    private string _pendingPath = "";
    private readonly List<string> _choices = new();
    private int _choiceScroll;

    public void Initialize()
    {
        Graphics.UsePalette("default");
        string project = FirstProject();
        if (project.Length == 0)
        {
            Status("No project: make one in the Console (F2) with NEW name");
            return;
        }

        _project = project;
        ReadScreen();
        List<string> levels = FilesOf(project, "levels", ".level");
        if (levels.Count > 0)
        {
            Load(levels[0]);
        }
        else
        {
            Status("No levels in " + Util.FileName(project) + " yet: NEW makes one");
        }
    }

    public void Tick()
    {
        string request = Apps.Request();
        if (request.Length > 0)
        {
            Ask(PendingPath, request);
        }

        // Back from another app (for example the Graphics editor): tilemaps, regions and sprites may have changed.
        int activations = Apps.Activations();
        if (activations != _activations)
        {
            if (_activations >= 0 && _levelPath.Length > 0)
            {
                ClearCaches();
                RebuildObjects();
            }

            _activations = activations;
        }

        _tick++;
        _blink++;
        if (_statusTicks > 0)
        {
            _statusTicks--;
        }

        string typed = Input.GetText();
        if (_window == WindowName)
        {
            NameKeys(typed);
        }
        else if (_window == WindowNone)
        {
            if (!_ui.Editing)
            {
                Keys();
            }
        }
        else if (Input.WasKeyPressed(Key.Escape))
        {
            _window = WindowNone;
        }
    }

    public void Render()
    {
        _ui.Begin();
        bool modal = _window != WindowNone;
        _ui.Blocked = modal;
        _ui.Rect(0, 0, W, Graphics.ScreenHeight, Ui.Panel);
        if (_levelPath.Length > 0)
        {
            ViewPanel();                     // first: what it draws past its edges is covered by the rest
            ToolRow();
            LeftPanels();
        }
        else
        {
            _ui.Label("NO LEVEL OPEN", 166, 140 + (Extra / 2), Ui.Soft);
            _ui.Label("NEW MAKES ONE, OPEN CHOOSES ONE", 130, 128, Ui.Soft);
        }

        Toolbar();
        StatusBar();
        _ui.Blocked = false;
        if (modal)
        {
            WindowFrame();
        }
    }

    private LayerData Current() => _layers[_layer];

    private ActorData? Selected() => _actor >= 0 && _actor < Current().Actors.Count ? Current().Actors[_actor] : null;

    // ---- keys -----------------------------------------------------------------------------------------------

    private void Keys()
    {
        bool ctrl = Input.IsKeyDown(Key.LeftControl) || Input.IsKeyDown(Key.RightControl);
        bool shift = Input.IsKeyDown(Key.LeftShift) || Input.IsKeyDown(Key.RightShift);
        if (ctrl)
        {
            if (Input.WasKeyPressed(Key.S)) Save();
            if (Input.WasKeyPressed(Key.N)) Ask(PendingNew, "");
            if (Input.WasKeyPressed(Key.O)) Ask(PendingOpen, "");
            if (_levelPath.Length == 0) return;
            if (Input.WasKeyTyped(Key.Z)) Undo(false);
            if (Input.WasKeyTyped(Key.Y)) Undo(true);
            if (Input.WasKeyPressed(Key.D)) Duplicate();
            if (Input.WasKeyTyped(Key.Up)) MoveActorInOrder(1);
            if (Input.WasKeyTyped(Key.Down)) MoveActorInOrder(-1);
            return;
        }

        if (Input.WasKeyPressed(Key.Escape))
        {
            if (_drag != 0) _drag = 0;
            else if (_actor >= 0) _actor = -1;
            else Apps.Back();
        }

        if (_levelPath.Length == 0) return;
        if (Input.WasKeyPressed(Key.V)) _tool = ToolMove;
        if (Input.WasKeyPressed(Key.R)) _tool = ToolRotate;
        if (Input.WasKeyPressed(Key.S)) _tool = ToolScale;
        if (Input.WasKeyPressed(Key.P)) _tool = ToolPlace;
        if (Input.WasKeyPressed(Key.C)) _tool = ToolCollider;
        if (Input.WasKeyPressed(Key.G)) CycleGrid();
        if (Input.WasKeyPressed(Key.Delete)) DeleteActor();
        if (Input.WasKeyPressed(Key.Home)) Home();
        int step = shift ? Util.Max(8, _grid) : 1;
        if (Input.WasKeyTyped(Key.Left)) Nudge(-step, 0);
        if (Input.WasKeyTyped(Key.Right)) Nudge(step, 0);
        if (Input.WasKeyTyped(Key.Up)) Nudge(0, step);
        if (Input.WasKeyTyped(Key.Down)) Nudge(0, -step);
        if (Input.WasKeyPressed(Key.PageUp)) SelectLayer(_layer + 1);
        if (Input.WasKeyPressed(Key.PageDown)) SelectLayer(_layer - 1);
    }

    private void CycleGrid()
    {
        _grid = _grid == 1 ? 4 : _grid == 4 ? 8 : _grid == 8 ? 16 : 1;
    }

    // ---- toolbar, tool row and status ---------------------------------------------------------------------------

    private void Toolbar()
    {
        _ui.Rect(0, ToolbarY, W, 11, Ui.Blue);
        int x = 1;
        for (int i = 0; i < ToolNames.Length; i++)
        {
            int w = (ToolNames[i].Length * 4) + 4;
            if (_ui.Button(x, ToolbarY + 1, w, ToolNames[i], false, ToolTips[i]))
            {
                Command(i);
            }

            x += w + 2;
        }

        string name = _levelPath.Length > 0 ? (_dirty ? "*" : "") + Util.Stem(_levelPath) : "";
        _ui.Label(name, x + 4, ToolbarY + 2, Ui.Light, 80);
        if (_levelPath.Length > 0)
        {
            string where = Util.FileName(_project) + "  LAYER " + Util.Str(_layer + 1) + "/" + Util.Str(_layers.Count) + " " + Strings.ToUpper(Current().Name);
            _ui.Label(where, 200, ToolbarY + 2, Ui.Back, 180);
        }
    }

    private void Command(int i)
    {
        if (i == 0) Ask(PendingNew, "");
        else if (i == 1) Ask(PendingOpen, "");
        else if (i == 2) Save();
        else StartName(NameSaveAs);
    }

    private void ToolRow()
    {
        _ui.Rect(ViewX, ToolRowY, W - ViewX, 11, Ui.Dark);
        int x = ViewX + 1, y = ToolRowY + 1;
        if (_ui.Button(x, y, 20, "MOVE", _tool == ToolMove, "MOVE (V): CLICK AN ACTOR OF THIS LAYER TO SELECT IT, DRAG TO MOVE IT. RIGHT DRAG MOVES THE VIEW")) _tool = ToolMove;
        x += 21;
        if (_ui.Button(x, y, 16, "ROT", _tool == ToolRotate, "ROTATE (R): DRAG AROUND THE SELECTED ACTOR'S PIVOT (THE CROSS). SHIFT: STEPS OF 15 DEGREES")) _tool = ToolRotate;
        x += 17;
        if (_ui.Button(x, y, 24, "SCALE", _tool == ToolScale, "SCALE (S): DRAG AWAY FROM OR TOWARDS THE PIVOT (THE CROSS). SHIFT: WIDTH AND HEIGHT APART")) _tool = ToolScale;
        x += 25;
        if (_ui.Button(x, y, 24, "PLACE", _tool == ToolPlace, "PLACE (P): CLICK TO PUT THE OBJECT CHOSEN IN OBJECTS ON THIS LAYER")) _tool = ToolPlace;
        x += 25;
        if (_ui.Button(x, y, 36, "COLLIDER", _tool == ToolCollider, "COLLIDER (C): DRAG A RECTANGLE: THE SELECTED ACTOR'S COLLIDER")) _tool = ToolCollider;
        x += 40;
        string zoom = Util.Str(_zoom) + "%";
        if (_ui.Button(x, y, 20, zoom, false, "ZOOM 50/100/200%. CTRL+WHEEL IN THE VIEW ALSO ZOOMS")) SetZoom(_zoom == 50 ? 100 : _zoom == 100 ? 200 : 50);
        x += 21;
        string grid = _grid == 1 ? "SNAP -" : "SNAP " + Util.Str(_grid);
        if (_ui.Button(x, y, 30, grid, _grid > 1, "SNAP (G): MOVED AND PLACED ACTORS LAND ON A GRID OF 4, 8 OR 16 PIXELS")) CycleGrid();
        x += 31;
        if (_ui.Button(x, y, 20, "COLL", _showColliders, "SHOW THE COLLIDERS OF THIS LAYER")) _showColliders = !_showColliders;
        x += 21;
        if (_ui.Button(x, y, 20, "ONLY", _onlyLayer, "SHOW ONLY THIS LAYER (OTHERWISE ALL VISIBLE LAYERS)")) _onlyLayer = !_onlyLayer;
        x += 21;
        if (_ui.Button(x, y, 20, "HOME", false, "BACK TO THE LAYER'S LOWER LEFT CORNER (HOME)")) Home();
    }

    private void StatusBar()
    {
        _ui.Rect(0, 0, W, StatusH, Ui.Dark);
        string text = _ui.Tip.Length > 0 ? _ui.Tip : _statusTicks > 0 ? _status : Hint();
        _ui.Label(text, 3, 2, _ui.Tip.Length > 0 ? Ui.Light : _statusTicks > 0 ? Ui.Accent : Ui.Soft, W - 4);
    }

    private string Hint()
    {
        if (_levelPath.Length == 0) return _status;
        if (_tool == ToolPlace) return _brush == -1 ? "PLACE: CHOOSE AN OBJECT IN THE OBJECTS TAB FIRST" : "PLACE: CLICK IN THE VIEW. V: MOVE TOOL";
        if (_tool == ToolCollider) return "COLLIDER: DRAG A RECTANGLE FOR THE SELECTED ACTOR. V: MOVE TOOL";
        if (_tool == ToolRotate) return "ROTATE: DRAG AROUND THE CROSS (THE PIVOT). SHIFT: 15 DEGREE STEPS. V: MOVE TOOL";
        if (_tool == ToolScale) return "SCALE: DRAG FROM THE CROSS (THE PIVOT). SHIFT: WIDTH AND HEIGHT APART. V: MOVE TOOL";
        return "V R S P C: TOOLS  ARROWS: NUDGE  DEL: DELETE  CTRL+D: COPY  CTRL+Z Y  PGUP PGDN: LAYER  G: SNAP";
    }

    private void Status(string text)
    {
        _status = text;
        _statusTicks = 240;
    }
}
