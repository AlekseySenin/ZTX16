using ZTX16;
using ZTX16.Authoring;
using ZTX16.Collections;

namespace ZTX16Graphics;

/// <summary>
/// The ZTX16 graphics editor. Toolbar (New, Open, Save, Save As, Import, Export); on the left the tilemap panel
/// (the whole 256×256 tilemap at its own zoom, where tiles and regions are picked, copied and pasted), the palette
/// with its menu, the tools and their settings, and the mode panel; on the right the work area: the selected tile
/// region, sprite or animation frame, centred and zoomed, for pixel editing.
/// </summary>
/// <remarks>
/// Mouse: left button paints with the primary colour, right button with the secondary one. Keys: B brush,
/// E eraser, F fill, I pipette, S select, Ctrl+C/X/V, Ctrl+Z/Y, Del clears, [ ] brush size, G grid, H/V flip,
/// R rotate, Esc cancels, Ctrl+S save, Ctrl+O open. Host keys: F1 help, F2 Console, F3 code editor, F4 this editor.
/// </remarks>
public sealed partial class Editor : ICartridge
{
    // Layers: 0 static background (panels, checkerboards), 1 pixels, 2 overlays and interface.
    private const int Back = 0, Pixels = 1, Ui = 2;
    private const string Font = "small";
    private static int Width => Graphics.ScreenWidth;      // the editor screen size of the settings (F8)
    private static int Height => Graphics.ScreenHeight;
    private const int CharWidth = 4;
    private const int LineHeight = 7;

    // Layout (lower-left origin).
    private static int Extra => Height - 256;              // a taller screen: the top-anchored parts move up, the big area grows
    private static int ToolbarY => 245 + Extra;
    private const int LeftWidth = 92;
    // The small panel (top left) and the big area (right), each with a zoom slider right of its vertical scrollbar.
    // The tilemap view and the work area take one each; the swap button (or Tab) exchanges them.
    private const int SmallX = 0, SmallWidth = 80, SmallHeight = 76, SmallZoomX = 86;
    private static int SmallY => 168 + Extra;
    private const int BigX = 93, BigY = 5;
    private static int BigHeight => 240 + Extra;
    private static int BigWidth => Width - 105;      // the big view takes the extra width of a wider screen
    private static int BigZoomX => Width - 6;
    private const int ZoomWidth = 6;
    private bool _swapped;                                 // the tilemap in the big area

    private int ViewX => _swapped ? BigX : SmallX;
    private int ViewY => _swapped ? BigY : SmallY;
    private int ViewWidth => _swapped ? BigWidth : SmallWidth;
    private int ViewHeight => _swapped ? BigHeight : SmallHeight;
    private int MapZoomX => _swapped ? BigZoomX : SmallZoomX;
    private int MainX => _swapped ? SmallX : BigX;
    private int MainY => _swapped ? SmallY : BigY;
    private int MainWidth => _swapped ? SmallWidth : BigWidth;
    private int MainHeight => _swapped ? SmallHeight : BigHeight;
    private int ZoomX => _swapped ? SmallZoomX : BigZoomX;
    private static int AreaY => 155 + Extra;                         // tile region size buttons
    private static int PaletteY => 129 + Extra;
    private static int ToolsY => 106 + Extra;
    private static int SettingsY => 79 + Extra;
    private static readonly int[] AreaSizes = { 1, 2, 4, 8, 16, 32 };
    private const int Bar = 5;

    // Tiles: 4×4 pixels, 64×64 of them in the 256×256 tilemap.
    private const int Tile = Graphics.TileSize;
    private const int TilesPerSide = Graphics.TilemapTiles;

    // Tools and actions (icon order).
    private const int ToolBrush = 0, ToolEraser = 1, ToolFill = 2, ToolPipette = 3, ToolSelect = 4, ToolTransform = 5;
    private const int ActionCopy = 6, ActionPaste = 7, ActionFlipX = 8, ActionFlipY = 9, ActionRotate = 10;
    private const int IconCount = 11;
    private const int IconSwap = 11;

    // Panels.
    private const int PanelNone = 0, PanelExplorer = 1, PanelPrompt = 2, PanelConfirm = 3, PanelPaletteMenu = 4, PanelColor = 5;

    private static readonly string[] ToolbarLabels = { "NEW", "OPEN", "SAVE", "SAVE AS", "IMPORT", "EXPORT" };
    private static readonly string[] ToolNames = { "BRUSH", "ERASER", "FILL", "PIPETTE", "SELECT", "TRANSFORM", "COPY", "PASTE", "FLIP H", "FLIP V", "ROTATE" };
    private static readonly string[] PaletteMenu = { "EDIT COLOR", "LOAD PALETTE", "SAVE PALETTE", "SAVE PALETTE AS", "TEMPLATES..." };

    private static readonly string[] IconArt =
    {
        ".....## ....### ...###. ..###.. .###... ##..... #......",   // brush
        "....... ..####. .#..##. #..###. ####.#. #..##.. ####...",   // eraser
        "..#.... .#.#... #...#.. #####.# .###..# ..#...# .......",   // fill
        ".....## ....### ...###. ..#.#.. .#.#... #.#.... ##.....",   // pipette
        "###.### #.....# ....... #.....# ....... #.....# ###.###",   // select
        "...#... ..###.. .#.#.#. ####### .#.#.#. ..###.. ...#...",   // transform
        "####... #..#... #..#### ####..# ...#..# ...#### .......",   // copy
        ".##.##. #.###.# #.....# #.###.# #.....# #.###.# #######",   // paste
        "...#... .#.#.#. ##.#.## ###.### ##.#.## .#.#.#. ...#...",   // flip horizontally
        "...#... .#####. ..###.. ####### ..###.. .#####. ...#...",   // flip vertically
        ".###... #...#.. #....#. #..#### #...###. .#...#. ..###..",  // rotate
        ".#..... ####### .#..... ....... .....#. ####### .....#.",   // swap the panels
    };

    private readonly Image _image = new();
    private readonly Theme _theme = new();
    private readonly int[] _toolbarX = new int[6];
    private readonly int[] _toolbarWidth = new int[6];
    private byte[][] _icons = new byte[IconCount][];
    private byte[][] _dimIcons = new byte[IconCount][];
    private bool _backgroundDirty = true;
    private int _backgroundSize;                           // the screen size the background was drawn for

    private string _path = "";
    private string _status = "";
    private int _statusTicks;
    private int _blink;

    // Tilemap view and the selected tile region (in tiles).
    private int _viewScrollX, _viewScrollY;
    private int _selTileX, _selTileY, _selTileWidth = 1, _selTileHeight = 1;
    private int _dragTileX = -1, _dragTileY;
    // MAP mode: a press inside the selected tile block drags the block (in whole tiles); a click without a drag
    // selects the one tile, as elsewhere.
    private bool _blockMove, _blockMoved;
    private int _blockGrabX, _blockGrabY, _blockPressX, _blockPressY;
    private bool _grid;

    // Main screen.
    private int _zoom = 9;
    private int _mainScrollX, _mainScrollY;

    // Tools.
    private int _tool = ToolBrush;
    private int _primary = 5, _secondary = 0;
    private int _brushSize = 1;
    private bool _fillGlobal;
    private bool _roundBrush;
    private int _hoverTicks;
    private int _hoverX = -1, _hoverY = -1;
    private bool _pasteTransparent = true;
    private bool _painting;
    private int _paintColor;
    private int _lastPaintX, _lastPaintY;

    // Pixel selection inside the region (tilemap coordinates) and the clipboard / floating paste.
    private bool _hasSelection;
    private int _selX, _selY, _selWidth, _selHeight;
    private int _selAnchorX = -1, _selAnchorY;
    private bool _deselecting;
    private byte[] _clip = new byte[0];
    private int _clipWidth, _clipHeight;
    private bool _pasting;

    // Scrollbar dragging: 0 none, 1 view horizontal, 2 view vertical, 3 main horizontal, 4 main vertical.
    private int _dragBar;

    // Panels.
    private int _panel;
    private string _promptText = "";
    private int _promptPurpose;          // 1 save image as, 2 save palette as
    private string _pendingPath = "";
    private int _menuIndex;
    private int _colorIndex;             // palette entry being edited
    private int _colorChannel;           // 0 R, 1 G, 2 B
    private string _explorerDir = "/";
    private string _explorerFilter = ".png";
    private readonly List<string> _entries = new();
    private int _explorerIndex, _explorerScroll;
    private long _lastClickTick = -100;
    private int _lastClickIndex = -1;
    private int _dialog;                 // 1 import pending, 2 export pending

    public void Initialize()
    {
        int x = 2;
        for (int i = 0; i < ToolbarLabels.Length; i++)
        {
            _toolbarX[i] = x;
            _toolbarWidth[i] = (ToolbarLabels[i].Length * CharWidth) + 5;
            x += _toolbarWidth[i] + 2;
        }

        _theme.Parse(Workspace.ReadText("/HelloWorld/palettes/default.pal") ?? DefaultPalette());
        BuildIcons();
        Status("Open a PNG tilemap (OPEN) or EDIT file.png in the Console");
    }

    // ---- tick ---------------------------------------------------------------------------------------------

    public void Tick()
    {
        string request = Apps.Request();
        if (request.Length > 0)
        {
            RequestOpen(request);
        }

        _blink++;
        if (_statusTicks > 0)
        {
            _statusTicks--;
        }

        PollDialog();
        AdvancePlayback();
        int mx = Input.MouseX, my = Input.MouseY;

        // Tooltips appear once the mouse rests on a control for a moment.
        if (mx == _hoverX && my == _hoverY && !Input.IsMouseButtonDown(MouseButton.Left))
        {
            _hoverTicks++;
        }
        else
        {
            _hoverTicks = 0;
            _hoverX = mx;
            _hoverY = my;
        }

        if (_panel == PanelNone)
        {
            Mouse(mx, my);
            Keys();
        }
        else
        {
            PanelInput(mx, my);
        }
    }

    private void Keys()
    {
        if (_creating)
        {
            NewFormKeys();
            return;
        }

        bool ctrl = Input.IsKeyDown(Key.LeftControl) || Input.IsKeyDown(Key.RightControl);
        bool shift = Input.IsKeyDown(Key.LeftShift) || Input.IsKeyDown(Key.RightShift);
        if (ctrl)
        {
            if (Input.WasKeyPressed(Key.Z))
            {
                Undo();
            }

            if (Input.WasKeyPressed(Key.Y))
            {
                Redo();
            }

            bool overTilemap = In(Input.MouseX, Input.MouseY, ViewX, ViewY, ViewWidth, ViewHeight);
            if (Input.WasKeyPressed(Key.C))
            {
                if (overTilemap)
                {
                    CopyTileBlock();
                }
                else
                {
                    Action(ActionCopy);
                }
            }

            if (Input.WasKeyPressed(Key.X))
            {
                Action(ActionCopy);
                ClearSelectionPixels();
            }

            if (Input.WasKeyPressed(Key.V))
            {
                if (overTilemap)
                {
                    StartTilePaste();
                }
                else
                {
                    Action(ActionPaste);
                }
            }

            if (Input.WasKeyPressed(Key.S))
            {
                if (shift)
                {
                    SaveAs();
                }
                else
                {
                    SaveAll();
                }
            }

            if (Input.WasKeyPressed(Key.O))
            {
                OpenExplorer(".png");
            }

            return;
        }

        if (Input.WasKeyPressed(Key.B)) _tool = ToolBrush;
        if (Input.WasKeyPressed(Key.E)) _tool = ToolEraser;
        if (Input.WasKeyPressed(Key.F)) _tool = ToolFill;
        if (Input.WasKeyPressed(Key.I)) _tool = ToolPipette;
        if (Input.WasKeyPressed(Key.S)) _tool = ToolSelect;
        if (Input.WasKeyPressed(Key.T)) _tool = ToolTransform;
        if (Input.WasKeyPressed(Key.G)) _grid = !_grid;
        if (Input.WasKeyPressed(Key.H)) Action(ActionFlipX);
        if (Input.WasKeyPressed(Key.V)) Action(ActionFlipY);
        if (Input.WasKeyPressed(Key.R)) Action(ActionRotate);
        if (Input.WasKeyPressed(Key.LeftBracket) && _brushSize > 1) _brushSize--;
        if (Input.WasKeyPressed(Key.RightBracket) && _brushSize < 8) _brushSize++;
        if (Input.WasKeyPressed(Key.Delete)) ClearSelectionPixels();
        if (Input.WasKeyPressed(Key.Escape))
        {
            if (_tilePasting)
            {
                _tilePasting = false;
            }
            else if (_pasting)
            {
                _pasting = false;
            }
            else if (_hasSelection)
            {
                _hasSelection = false;
            }
            else if (_hasRange && _mode == ModeAnim)
            {
                _hasRange = false;
            }
            else
            {
                Apps.Back();
            }
        }

        // Arrow keys move the tile block on the tilemap; Tab swaps the tilemap and the work area.
        if (Input.WasKeyTyped(Key.Left)) MoveBlock(-1, 0);
        if (Input.WasKeyTyped(Key.Right)) MoveBlock(1, 0);
        if (Input.WasKeyTyped(Key.Up)) MoveBlock(0, 1);
        if (Input.WasKeyTyped(Key.Down)) MoveBlock(0, -1);
        if (Input.WasKeyPressed(Key.Tab)) SwapPanels();
    }

    // ---- mouse --------------------------------------------------------------------------------------------

    private void Mouse(int mx, int my)
    {
        bool left = Input.IsMouseButtonDown(MouseButton.Left);
        bool right = Input.IsMouseButtonDown(MouseButton.Right);
        bool leftPressed = Input.WasMouseButtonPressed(MouseButton.Left);
        bool rightPressed = Input.WasMouseButtonPressed(MouseButton.Right);
        bool pressed = leftPressed || rightPressed;
        int wheel = Input.MouseWheel;

        if (!left && !right)
        {
            _painting = false;
            _dragBar = 0;
            if (_blockMove && !_blockMoved)
            {
                SetBlock(_blockPressX, _blockPressY, 1, 1);
            }

            _blockMove = false;
            _dragTileX = -1;
            _selAnchorX = -1;
            FinishRectDrag();
            XfDrop();
            EndTimelineDrags();
        }

        if (_dragBar != 0)
        {
            DragScrollbar(mx, my);
            return;
        }

        // A transform drag follows the mouse anywhere.
        if (_xf != XfNone)
        {
            XfMouse(mx, my);
            return;
        }

        if (TimelineDragging())
        {
            TimelineDrag(mx);
            return;
        }

        // Toolbar.
        if (leftPressed && my >= ToolbarY)
        {
            if (mx >= SwapButtonX && mx < SwapButtonX + SwapButtonWidth)
            {
                SwapPanels();
                return;
            }

            for (int i = 0; i < ToolbarLabels.Length; i++)
            {
                if (mx >= _toolbarX[i] && mx < _toolbarX[i] + _toolbarWidth[i])
                {
                    ToolbarButton(i);
                }
            }

            return;
        }

        // Scrollbars.
        if (leftPressed && StartScrollbar(mx, my))
        {
            return;
        }

        // Work area: the region, sprite or animation frame, painted with the tools; strokes continue outside it.
        bool stroke = _painting || _selAnchorX >= 0;
        if (SpriteView() && _swapTool && (In(mx, my, MainX, MainY, MainWidth, MainHeight) || _swapDragging))
        {
            SpriteMainMouse(mx, my, leftPressed, left, wheel);
            return;
        }

        if (In(mx, my, MainX, MainY, MainWidth, MainHeight) || stroke)
        {
            MainMouse(mx, my, left, right, leftPressed, rightPressed, wheel);
            return;
        }

        // Tilemap view.
        if (In(mx, my, ViewX, ViewY, ViewWidth, ViewHeight))
        {
            int tx = ViewPixelX(mx), ty = ViewPixelY(my);
            if (wheel != 0)
            {
                SetViewZoom(_viewZoom + wheel, mx, my);
            }

            if (_tilePasting)
            {
                if (leftPressed)
                {
                    PasteTiles(PasteTileX(tx), PasteTileY(ty));
                }
                else if (rightPressed)
                {
                    _tilePasting = false;
                }

                return;
            }

            if (AssetViewMouse(tx, ty, leftPressed, left))
            {
                return;
            }

            if (_pasting)
            {
                if (leftPressed)
                {
                    Stamp(tx, ty);
                }

                return;
            }

            if (_tool == ToolTransform && leftPressed && XfMapPress(mx, my, tx, ty))
            {
                return;
            }

            int bx, by, bw, bh;
            Block(out bx, out by, out bw, out bh);
            int tileX = tx / Tile, tileY = ty / Tile;
            if (leftPressed && _mode == ModeMap && !_creating && tileX >= bx && tileY >= by && tileX < bx + bw && tileY < by + bh)
            {
                _blockMove = true;
                _blockMoved = false;
                _blockGrabX = tileX - bx;
                _blockGrabY = tileY - by;
                _blockPressX = tileX;
                _blockPressY = tileY;
            }
            else if (left && _blockMove)
            {
                int nx = Clamp(tileX - _blockGrabX, 0, TilesPerSide - bw), ny = Clamp(tileY - _blockGrabY, 0, TilesPerSide - bh);
                if (nx != bx || ny != by)
                {
                    _blockMoved = true;
                    SetBlock(nx, ny, bw, bh);
                    Status("Area at tile " + nx.ToString() + ", " + ny.ToString());
                }
            }
            else if (leftPressed)
            {
                _dragTileX = tx / Tile;
                _dragTileY = ty / Tile;
                SetBlock(_dragTileX, _dragTileY, 1, 1);
            }
            else if (left && _dragTileX >= 0)
            {
                int x0 = Min(_dragTileX, tx / Tile), y0 = Min(_dragTileY, ty / Tile);
                SetBlock(x0, y0, Abs((tx / Tile) - _dragTileX) + 1, Abs((ty / Tile) - _dragTileY) + 1);
            }

            if (rightPressed)
            {
                // Right click on the tilemap picks the colour under the cursor as secondary.
                _secondary = _image.Get(tx, ty);
            }

            return;
        }

        // Mode panel at the bottom: modes, the asset, and the mode's own tools.
        if (In(mx, my, 0, 0, LeftWidth, ModePanelTop))
        {
            ModePanelMouse(mx, my, leftPressed, left, wheel);
            return;
        }

        // The new-file form replaces the palette while creating.
        if (_creating && In(mx, my, 0, PaletteY, LeftWidth, 26))
        {
            if (leftPressed)
            {
                NewFormMouse(mx, my);
            }

            return;
        }

        // Palette.
        if (pressed && In(mx, my, 0, PaletteY, LeftWidth, 26))
        {
            PaletteMouse(mx, my, leftPressed);
            return;
        }

        // Tools and settings.
        if (leftPressed && In(mx, my, 0, ToolsY, LeftWidth, 23))
        {
            int col = (mx - 2) / 11, row = (ToolsY + 22 - my) / 11;
            int index = (row * 8) + col;
            if (col >= 0 && col < 8 && index < IconCount)
            {
                if (index <= ToolTransform)
                {
                    _tool = index;
                    _pasting = false;
                }
                else
                {
                    Action(index);
                }
            }

            return;
        }

        // Region size buttons: N×N tiles at the current position.
        if (leftPressed && In(mx, my, 0, AreaY, LeftWidth, 8))
        {
            TileButtonClick(mx);
            int button = AreaButtonAt(mx);
            if (button >= 0)
            {
                int bx, by, bw, bh;
                Block(out bx, out by, out bw, out bh);
                SetBlock(bx, by, AreaSizes[button], AreaSizes[button]);
            }

            return;
        }

        if (leftPressed && In(mx, my, 0, SettingsY, LeftWidth, 27))
        {
            SettingsClick(mx, my);
        }
    }

    // Region size button under x (or -1): buttons 9 pixels wide, 10 apart; the tile COPY and PASTE follow.
    private static int AreaButtonAt(int mx)
    {
        int index = (mx - 2) / 10;
        return mx >= 2 && index < AreaSizes.Length && ((mx - 2) % 10) < 9 ? index : -1;
    }

    // The main screen's tools work on the canvas: the region's pixels, or the sprite composed of its tiles (see
    // Canvas.cs), so painting in the sprite and animation modes edits the tiles the sprite uses.
    private void MainMouse(int mx, int my, bool left, bool right, bool leftPressed, bool rightPressed, int wheel)
    {
        if (wheel != 0)
        {
            SetZoom(Clamp(_zoom + wheel, MinZoom, MaxZoom));
        }

        int px = _mainScrollX + FloorDiv(mx - WorkX(), _zoom), py = _mainScrollY + FloorDiv(my - WorkY(), _zoom);
        if (_tool == ToolTransform && !_pasting && leftPressed && XfWorkPress(mx, my, px, py))
        {
            return;
        }

        CanvasMouse(px, py, left, right, leftPressed, rightPressed);
    }

    // The tools at canvas pixel (px, py) of the work area.
    private void CanvasMouse(int px, int py, bool left, bool right, bool leftPressed, bool rightPressed)
    {
        BeginCanvas();
        int w = ContentWidth(), h = ContentHeight();
        if (_pasting)
        {
            if (leftPressed)
            {
                _image.Snapshot();
                CanvasWrite(_clip, _clipWidth, _clipHeight, px, py, _pasteTransparent);
                Status("Placed  (click again, Esc to stop)");
            }

            return;
        }

        bool inside = px >= 0 && py >= 0 && px < w && py < h;
        if (_tool == ToolPipette)
        {
            if (inside && leftPressed)
            {
                _primary = CanvasGet(px, py);
            }

            if (inside && rightPressed)
            {
                _secondary = CanvasGet(px, py);
            }

            return;
        }

        if (_tool == ToolFill)
        {
            if (inside && (leftPressed || rightPressed))
            {
                _image.Snapshot();
                CanvasFill(px, py, leftPressed ? _primary : _secondary, _fillGlobal);
            }

            return;
        }

        if (_tool == ToolSelect || _tool == ToolTransform)
        {
            if (leftPressed || rightPressed)
            {
                // A click deselects; with nothing selected it also anchors a new selection.
                _deselecting = _hasSelection;
                _hasSelection = false;
                _selAnchorX = leftPressed && inside ? px : -1;
                _selAnchorY = py;
            }
            else if (left && _selAnchorX >= 0)
            {
                int cx = Clamp(px, 0, w - 1), cy = Clamp(py, 0, h - 1);
                if (_deselecting && cx == _selAnchorX && cy == _selAnchorY)
                {
                    // The deselecting click starts a new selection only once it is dragged.
                    return;
                }

                _deselecting = false;
                _selX = Min(_selAnchorX, cx);
                _selY = Min(_selAnchorY, cy);
                _selWidth = Abs(cx - _selAnchorX) + 1;
                _selHeight = Abs(cy - _selAnchorY) + 1;
                _hasSelection = true;
            }

            return;
        }

        // Brush and eraser: strokes are drawn along the mouse path.
        if ((leftPressed || rightPressed) && inside)
        {
            _image.Snapshot();
            _painting = true;
            _paintColor = _tool == ToolEraser ? 0 : leftPressed ? _primary : _secondary;
            _lastPaintX = px;
            _lastPaintY = py;
            CanvasBrush(px, py, _paintColor);
        }
        else if (_painting && (left || right))
        {
            CanvasLine(_lastPaintX, _lastPaintY, px, py, _paintColor);
            _lastPaintX = px;
            _lastPaintY = py;
        }
    }

    private void PaletteMouse(int mx, int my, bool left)
    {
        if (my >= PaletteY + 18)
        {
            // Header: the menu button.
            if (mx >= LeftWidth - 30)
            {
                _panel = PanelPaletteMenu;
                _menuIndex = 0;
                _templateMenu = false;
            }

            return;
        }

        int col = (mx - 2) / 5, row = (PaletteY + 17 - my) / 8;
        int index = (row * 16) + col;
        if (col >= 0 && col < 16 && row >= 0 && row < 2)
        {
            if (left)
            {
                _primary = index;
            }
            else
            {
                _secondary = index;
            }
        }
    }

    // Settings panel rows (bottom edge y): title row (tool name, GRID), option row, slider row.
    private static int SettingsTitleY => SettingsY + 19;
    private static int SettingsOptionY => SettingsY + 10;
    private static int SettingsSliderY => SettingsY + 2;
    private const int SliderX = 22, SliderWidth = 58;

    private void SettingsClick(int mx, int my)
    {
        if (my >= SettingsTitleY && mx >= 68)
        {
            _grid = !_grid;
            return;
        }

        bool brush = (_tool == ToolBrush || _tool == ToolEraser) && !_pasting;
        if (my >= SettingsOptionY && my < SettingsOptionY + 8)
        {
            if (brush)
            {
                if (mx >= 2 && mx < 11) _roundBrush = false;          // square
                if (mx >= 12 && mx < 21) _roundBrush = true;          // circle
            }
            else if (_tool == ToolFill && !_pasting)
            {
                _fillGlobal = mx >= 34;                               // AREA | COLOR
            }
            else if (_tool == ToolSelect || _tool == ToolTransform || _pasting)
            {
                _pasteTransparent = mx < 46;                          // 0 CLEAR | SOLID
            }

            return;
        }

        if (brush && my >= SettingsSliderY && my < SettingsSliderY + 7 && mx >= SliderX - 2)
        {
            _dragBar = 6;
            DragScrollbar(mx, my);
        }
    }

    // ---- scrollbars ---------------------------------------------------------------------------------------

    private bool StartScrollbar(int mx, int my)
    {
        if (In(mx, my, ViewX, ViewY - Bar, ViewWidth, Bar)) _dragBar = 1;
        else if (In(mx, my, ViewX + ViewWidth, ViewY, Bar, ViewHeight)) _dragBar = 2;
        else if (MainScrollsX() && In(mx, my, MainX, MainY - Bar, MainWidth, Bar)) _dragBar = 3;
        else if (MainScrollsY() && In(mx, my, MainX + MainWidth, MainY, Bar, MainHeight)) _dragBar = 4;
        else if (In(mx, my, ZoomX, MainY, ZoomWidth, MainHeight)) _dragBar = 5;
        else if (In(mx, my, MapZoomX, ViewY, ZoomWidth, ViewHeight)) _dragBar = 7;
        else if (InSpeedRow(mx, my) && mx >= SpeedSliderX - 2 && mx < SpeedSliderX + SpeedSliderWidth + 2) _dragBar = 8;
        if (_dragBar != 0)
        {
            DragScrollbar(mx, my);
            return true;
        }

        return false;
    }

    // The thumb follows the mouse: position along the track → scroll offset.
    private void DragScrollbar(int mx, int my)
    {
        if (_dragBar == 1)
        {
            _viewScrollX = Clamp(((mx - ViewX) * ViewRangeX()) / ViewWidth, 0, ViewRangeX());
        }
        else if (_dragBar == 2)
        {
            _viewScrollY = Clamp(((my - ViewY) * ViewRangeY()) / ViewHeight, 0, ViewRangeY());
        }
        else if (_dragBar == 3)
        {
            _mainScrollX = Clamp(((mx - MainX) * MainRangeX()) / MainWidth, 0, MainRangeX());
            _backgroundDirty = true;
        }
        else if (_dragBar == 4)
        {
            _mainScrollY = Clamp(((my - MainY) * MainRangeY()) / MainHeight, 0, MainRangeY());
            _backgroundDirty = true;
        }
        else if (_dragBar == 5)
        {
            SetZoom(ZoomFromSlider(my));
        }
        else if (_dragBar == 6)
        {
            _brushSize = Clamp(1 + (((mx - SliderX) * 8) / SliderWidth), 1, 8);
        }
        else if (_dragBar == 8)
        {
            SetSpeedFromSlider(mx);
        }
        else if (_dragBar == 7)
        {
            SetViewZoom(ViewZoomFromSlider(my), ViewX + (ViewWidth / 2), ViewY + (ViewHeight / 2));
        }
    }

    // Zoom slider of the work area: bottom = 1, top = 32.
    private const int MinZoom = 1, MaxZoom = 32;

    private int ZoomFromSlider(int my) => Clamp(MinZoom + (((my - MainY) * MaxZoom) / MainHeight), MinZoom, MaxZoom);

    private int SliderFromZoom(int zoom) => MainY + (((zoom - MinZoom) * (MainHeight - 4)) / (MaxZoom - MinZoom));

    private void SetZoom(int zoom)
    {
        if (zoom == _zoom)
        {
            return;
        }

        _zoom = zoom;
        _mainScrollX = Clamp(_mainScrollX, 0, MainRangeX());
        _mainScrollY = Clamp(_mainScrollY, 0, MainRangeY());
        _backgroundDirty = true;
    }

    private int MainRangeX() => Max(0, ContentWidth() - (MainWidth / _zoom));

    private int MainRangeY() => Max(0, ContentHeight() - (MainHeight / _zoom));

    private bool MainScrollsX() => MainRangeX() > 0;

    private bool MainScrollsY() => MainRangeY() > 0;

    private void ClampMainScroll()
    {
        _mainScrollX = Clamp(_mainScrollX, 0, MainRangeX());
        _mainScrollY = Clamp(_mainScrollY, 0, MainRangeY());
    }

    // ---- region, tools, actions ----------------------------------------------------------------------------

    private void SelectTiles(int x, int y, int width, int height)
    {
        width = Clamp(width, 1, TilesPerSide);
        height = Clamp(height, 1, TilesPerSide);
        _selTileX = Clamp(x, 0, TilesPerSide - width);
        _selTileY = Clamp(y, 0, TilesPerSide - height);
        _selTileWidth = width;
        _selTileHeight = height;
        _hasSelection = false;

        if (_mode == ModeRegion && !_creating)
        {
            _assetModified = true;
        }

        // Fit the region into the work area. The work area of the sprite and animation modes shows the sprite
        // instead and keeps its zoom.
        if (!SpriteView())
        {
            FitRegion();
        }

        ShowTilesInView(_selTileX, _selTileY, width, height);
    }

    // The area actions work on: the pixel selection, or else the whole region.
    private void Target(out int x, out int y, out int width, out int height)
    {
        if (_hasSelection)
        {
            x = _selX;
            y = _selY;
            width = _selWidth;
            height = _selHeight;
        }
        else
        {
            x = 0;
            y = 0;
            width = ContentWidth();
            height = ContentHeight();
        }
    }

    private void Action(int action)
    {
        BeginCanvas();
        int x, y, width, height;
        Target(out x, out y, out width, out height);
        if (action == ActionCopy)
        {
            _clip = CanvasRead(x, y, width, height);
            _clipWidth = width;
            _clipHeight = height;
            Status("Copied " + width.ToString() + "x" + height.ToString());
            return;
        }

        if (action == ActionPaste)
        {
            if (_clipWidth == 0)
            {
                Status("Nothing to paste: copy first");
                return;
            }

            _pasting = true;
            _tilePasting = false;
            Status("Click to place  (H/V/R transform, Esc cancels)");
            return;
        }

        // Transforms: the floating paste while pasting, otherwise the selection; without either they do nothing.
        if (_pasting)
        {
            if (action == ActionFlipX) _clip = Image.FlipX(_clip, _clipWidth, _clipHeight);
            if (action == ActionFlipY) _clip = Image.FlipY(_clip, _clipWidth, _clipHeight);
            if (action == ActionRotate)
            {
                _clip = Image.Rotate(_clip, _clipWidth, _clipHeight);
                int t = _clipWidth;
                _clipWidth = _clipHeight;
                _clipHeight = t;
            }

            return;
        }

        if (!_hasSelection)
        {
            Status("Select an area first");
            return;
        }

        if (action == ActionRotate && width != height)
        {
            Status("Rotate needs a square area");
            return;
        }

        byte[] block = CanvasRead(x, y, width, height);
        block = action == ActionFlipX ? Image.FlipX(block, width, height)
            : action == ActionFlipY ? Image.FlipY(block, width, height)
            : Image.Rotate(block, width, height);
        _image.Snapshot();
        CanvasWrite(block, width, height, x, y, false);
    }

    // Places the floating paste with its lower-left corner at (x, y) of the tilemap.
    private void Stamp(int x, int y)
    {
        _image.Snapshot();
        _image.Write(_clip, _clipWidth, _clipHeight, x, y, _pasteTransparent);
        Status("Placed  (click again, Esc to stop)");
    }

    private void ClearSelectionPixels()
    {
        BeginCanvas();
        int x, y, width, height;
        Target(out x, out y, out width, out height);
        _image.Snapshot();
        CanvasClear(x, y, width, height, 0);
    }

    private void Undo()
    {
        if (!_image.Undo())
        {
            Status("Nothing to undo");
        }
    }

    private void Redo()
    {
        if (!_image.Redo())
        {
            Status("Nothing to redo");
        }
    }

    // ---- files ------------------------------------------------------------------------------------------

    private void ToolbarButton(int index)
    {
        if (index == 0) OpenNewMenu();
        if (index == 1) OpenExplorer(".png");
        if (index == 2) SaveAll();
        if (index == 3) SaveAs();
        if (index == 4) StartImport();
        if (index == 5) StartExport();
    }

    private void RequestOpen(string path)
    {
        string lower = Strings.ToLower(path);
        if (Strings.EndsWith(lower, ".pal"))
        {
            LoadPalette(path);
            return;
        }

        if (IsAssetFile(lower))
        {
            RequestAsset(path);
            return;
        }

        if (path == _path && _path.Length > 0)
        {
            SetMode(ModeMap);
            return;
        }

        if (_image.Modified)
        {
            _pendingPath = path;
            _confirmAsset = false;
            _panel = PanelConfirm;
            return;
        }

        OpenImage(path);
        SetMode(ModeMap);
    }

    private void OpenPending()
    {
        if (_confirmAsset)
        {
            OpenAsset(_pendingPath);
        }
        else
        {
            OpenImage(_pendingPath);
            SetMode(ModeMap);
        }
    }

    private void OpenImage(string path)
    {
        byte[]? pixels = Workspace.Exists(path) ? Images.LoadTilemap(path) : new byte[Image.Size * Image.Size];
        if (pixels is null)
        {
            Status("Cannot open: " + Images.Error());
            return;
        }

        _image.Load(pixels);
        _path = path;
        _explorerDir = Parent(path);
        Status((Workspace.Exists(path) ? "Opened " : "New ") + FileName(path));

        // Use the project's palette when the image belongs to a project.
        string project = ProjectOf(path);
        if (project.Length > 0 && Workspace.Exists(project + "/palettes/default.pal"))
        {
            LoadPalette(project + "/palettes/default.pal");
        }

        StartTiles();
    }

    // The first view of an image: tile 0 (the lower-left one) and its neighbours if anything is drawn there, else the
    // topmost drawn tiles (reading from the top left, as the picture is seen).
    private void StartTiles()
    {
        byte[] pixels = _image.Pixels;
        for (int y = 0; y < 4 * Tile; y++)
        {
            for (int x = 0; x < 4 * Tile; x++)
            {
                if (pixels[(y * Image.Size) + x] != 0)
                {
                    SelectTiles(0, 0, 4, 4);
                    return;
                }
            }
        }

        for (int ty = TilesPerSide - 1; ty >= 0; ty--)
        {
            for (int tx = 0; tx < TilesPerSide; tx++)
            {
                for (int i = 0; i < Tile * Tile; i++)
                {
                    if (pixels[((((ty * Tile) + (i / Tile)) * Image.Size) + (tx * Tile)) + (i % Tile)] != 0)
                    {
                        SelectTiles(tx, ty - 3, 4, 4);
                        return;
                    }
                }
            }
        }

        SelectTiles(0, 0, 4, 4);
    }

    private bool Save()
    {
        if (_path.Length == 0)
        {
            SaveAs();
            return false;
        }

        string error = Images.SaveTilemap(_path, _image.Pixels, _theme.Rgb8());
        if (error.Length > 0)
        {
            Status("Save failed: " + error);
            return false;
        }

        _image.Modified = false;
        Status("Saved " + FileName(_path));
        return true;
    }

    private void SaveAs()
    {
        _promptPurpose = 1;
        _promptText = _path.Length > 0 ? _path : Join(_explorerDir, "tiles.png");
        _panel = PanelPrompt;
    }

    private void StartImport()
    {
        if (Apps.OpenDialog("png"))
        {
            _dialog = 1;
            Status("Choose a PNG to import...");
        }
    }

    private void StartExport()
    {
        string name = _path.Length > 0 ? FileName(_path) : "tiles.png";
        if (Apps.SaveDialog(name, "png"))
        {
            _dialog = 2;
            Status("Choose where to export...");
        }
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

        int which = _dialog;
        _dialog = 0;
        if (state != 1)
        {
            Status("Cancelled");
            return;
        }

        if (which == 1)
        {
            byte[]? imported = Images.Import(_theme.Rgb8());
            if (imported is null)
            {
                Status("Import failed: " + Images.Error());
                return;
            }

            _clip = imported;
            _clipWidth = Images.ImportWidth();
            _clipHeight = Images.ImportHeight();
            _pasting = true;
            _tilePasting = false;
            Status("Imported " + Apps.DialogName() + " " + _clipWidth.ToString() + "x" + _clipHeight.ToString() + ": click to place");
        }
        else
        {
            string error = Images.Export(_image.Pixels, _theme.Rgb8());
            Status(error.Length > 0 ? "Export failed: " + error : "Exported " + Apps.DialogName());
        }
    }

    private void LoadPalette(string path)
    {
        string? text = Workspace.ReadText(path);
        if (text is null || !_theme.Parse(text))
        {
            Status("Not a palette: " + FileName(path));
            return;
        }

        _theme.Path = path;
        BuildIcons();
        _backgroundDirty = true;
        Status("Palette " + FileName(path));
    }

    private void SavePalette(string path)
    {
        string error = Workspace.WriteText(path, _theme.Format());
        if (error.Length > 0)
        {
            Status("Palette save failed: " + error);
            return;
        }

        _theme.Path = path;
        _theme.Modified = false;
        Status("Saved palette " + FileName(path));
    }

    // ---- panels -------------------------------------------------------------------------------------------

    private void PanelInput(int mx, int my)
    {
        if (_panel == PanelExplorer)
        {
            ExplorerInput(mx, my);
        }
        else if (_panel == PanelPrompt)
        {
            PromptInput();
        }
        else if (_panel == PanelNewMenu)
        {
            NewMenuInput(mx, my);
        }
        else if (_panel == PanelChooser)
        {
            ChooserInput(mx, my);
        }
        else if (_panel == PanelConfirm)
        {
            string typed = Strings.ToLower(Input.GetText());
            if (typed == "y" || Input.WasKeyPressed(Key.Enter))
            {
                _panel = PanelNone;
                if (_confirmAsset ? SaveAsset() : Save())
                {
                    OpenPending();
                }
            }
            else if (typed == "n")
            {
                _panel = PanelNone;
                OpenPending();
            }
            else if (Input.WasKeyPressed(Key.Escape))
            {
                _panel = PanelNone;
            }
        }
        else if (_panel == PanelPaletteMenu)
        {
            MenuInput(mx, my);
        }
        else if (_panel == PanelColor)
        {
            ColorInput(mx, my);
        }
    }

    private void MenuInput(int mx, int my)
    {
        if (Input.WasKeyTyped(Key.Up) && _menuIndex > 0) _menuIndex--;
        if (Input.WasKeyTyped(Key.Down) && _menuIndex < MenuItems().Length - 1) _menuIndex++;
        if (Input.WasKeyPressed(Key.Escape))
        {
            _panel = PanelNone;
            return;
        }

        int menuTop = PaletteY + 18;
        if (Input.WasMouseButtonPressed(MouseButton.Left))
        {
            int row = (menuTop - 1 - my) / LineHeight;
            if (mx >= 2 && mx < 88 && row >= 0 && row < MenuItems().Length)
            {
                _menuIndex = row;
                MenuChoose();
            }
            else
            {
                _panel = PanelNone;
            }

            return;
        }

        if (Input.WasKeyPressed(Key.Enter))
        {
            MenuChoose();
        }
    }

    private void MenuChoose()
    {
        _panel = PanelNone;
        if (_templateMenu)
        {
            _templateMenu = false;
            UseTemplate(_menuIndex);
        }
        else if (_menuIndex == 4)
        {
            // TEMPLATES...: the same menu now lists the ready palettes.
            _templateMenu = true;
            _menuIndex = 0;
            _panel = PanelPaletteMenu;
        }
        else if (_menuIndex == 0)
        {
            _colorIndex = _primary;
            _colorChannel = 0;
            _panel = PanelColor;
        }
        else if (_menuIndex == 1)
        {
            OpenExplorer(".pal");
        }
        else if (_menuIndex == 2)
        {
            if (_theme.Path.Length > 0)
            {
                SavePalette(_theme.Path);
            }
            else
            {
                PromptPaletteName();
            }
        }
        else
        {
            PromptPaletteName();
        }
    }

    private void PromptPaletteName()
    {
        _promptPurpose = 2;
        string project = ProjectOf(_path);
        _promptText = _theme.Path.Length > 0 ? _theme.Path : project.Length > 0 ? project + "/palettes/default.pal" : Join(_explorerDir, "palette.pal");
        _panel = PanelPrompt;
    }

    // Colour editor: R, G and B 0..7 for one palette entry, changed live.
    private void ColorInput(int mx, int my)
    {
        int r = _theme.R[_colorIndex], g = _theme.G[_colorIndex], b = _theme.B[_colorIndex];
        if (Input.WasKeyTyped(Key.Up) && _colorChannel > 0) _colorChannel--;
        if (Input.WasKeyTyped(Key.Down) && _colorChannel < 2) _colorChannel++;
        int delta = (Input.WasKeyTyped(Key.Right) ? 1 : 0) - (Input.WasKeyTyped(Key.Left) ? 1 : 0);

        if (Input.WasMouseButtonPressed(MouseButton.Left))
        {
            // Rows of the dialog: "R - n +" etc. at x 60.. ; "-" at 84..91, "+" at 100..107.
            int row = (150 - my) / 10;
            if (row >= 0 && row < 3)
            {
                _colorChannel = row;
                if (mx >= 84 && mx < 92) delta = -1;
                if (mx >= 100 && mx < 108) delta = 1;
            }
            else if (my < 100 || my > 170 || mx < 52 || mx > 204)
            {
                _panel = PanelNone;
            }
        }

        if (delta != 0)
        {
            if (_colorChannel == 0) r += delta;
            if (_colorChannel == 1) g += delta;
            if (_colorChannel == 2) b += delta;
            _theme.SetColor(_colorIndex, r, g, b);
            BuildIcons();
            _backgroundDirty = true;
        }

        if (Input.WasKeyPressed(Key.Escape) || Input.WasKeyPressed(Key.Enter))
        {
            _panel = PanelNone;
        }
    }

    private void PromptInput()
    {
        string typed = Input.GetText();
        if (typed.Length > 0)
        {
            _promptText += typed;
        }

        if (Input.WasKeyTyped(Key.Backspace) && _promptText.Length > 0)
        {
            _promptText = Strings.Sub(_promptText, 0, _promptText.Length - 1);
        }

        if (Input.WasKeyPressed(Key.Escape))
        {
            _panel = PanelNone;
            return;
        }

        if (!Input.WasKeyPressed(Key.Enter))
        {
            return;
        }

        string path = Strings.Trim(_promptText);
        if (path.Length == 0 || path[0] != '/')
        {
            path = Join(_explorerDir, path);
        }

        _panel = PanelNone;
        if (_promptPurpose == 1)
        {
            string previous = _path;
            _path = path;
            if (!Save())
            {
                _path = previous;
            }
        }
        else
        {
            SavePalette(path);
        }
    }

    private void OpenExplorer(string filter)
    {
        _explorerFilter = filter;
        _panel = PanelExplorer;
        LoadEntries();
    }

    private void LoadEntries()
    {
        _entries.Clear();
        if (_explorerDir != "/")
        {
            _entries.Add("../");
        }

        if (_pickFolder)
        {
            _entries.Add("./");                 // use this folder
        }

        string? listing = Workspace.List(_explorerDir);
        if (listing is null)
        {
            _explorerDir = "/";
            listing = Workspace.List("/");
        }

        if (listing is not null && listing.Length > 0)
        {
            List<string> all = Strings.Split(listing, '\n');
            for (int i = 0; i < all.Count; i++)
            {
                string entry = all[i];
                string lower = Strings.ToLower(entry);
                if ((Strings.EndsWith(entry, "/") && lower != "bin/" && lower != "obj/") || (!_pickFolder && Strings.EndsWith(lower, _explorerFilter)))
                {
                    _entries.Add(entry);
                }
            }
        }

        _explorerIndex = 0;
        _explorerScroll = 0;
    }

    private void ExplorerInput(int mx, int my)
    {
        if (Input.WasKeyTyped(Key.Up) && _explorerIndex > 0) _explorerIndex--;
        if (Input.WasKeyTyped(Key.Down) && _explorerIndex < _entries.Count - 1) _explorerIndex++;
        if (Input.WasKeyPressed(Key.Enter)) ExplorerActivate(_explorerIndex);
        if (Input.WasKeyTyped(Key.Backspace) && _explorerDir != "/")
        {
            _explorerDir = Parent(_explorerDir);
            LoadEntries();
        }

        if (Input.WasKeyPressed(Key.Escape))
        {
            _panel = PanelNone;
            _pickFolder = false;
            return;
        }

        int rows = ExplorerRows();
        _explorerScroll = Clamp(_explorerScroll - Input.MouseWheel, 0, Max(0, _entries.Count - rows));
        if (_explorerIndex < _explorerScroll) _explorerScroll = _explorerIndex;
        if (_explorerIndex >= _explorerScroll + rows) _explorerScroll = _explorerIndex - rows + 1;

        if (Input.WasMouseButtonPressed(MouseButton.Left))
        {
            int row = (ExplorerTop() - 1 - my) / LineHeight;
            int index = _explorerScroll + row;
            if (row >= 0 && row < rows && index < _entries.Count && mx >= 20 && mx < 236)
            {
                if (index == _lastClickIndex && Machine.TickCount - _lastClickTick < 25)
                {
                    ExplorerActivate(index);
                    _lastClickIndex = -1;
                    return;
                }

                _explorerIndex = index;
                _lastClickIndex = index;
                _lastClickTick = Machine.TickCount;
            }
        }
    }

    private void ExplorerActivate(int index)
    {
        if (index < 0 || index >= _entries.Count)
        {
            return;
        }

        string entry = _entries[index];
        if (entry == "./")
        {
            _newDir = _explorerDir;
            _pickFolder = false;
            _panel = PanelNone;
            return;
        }

        if (entry == "../")
        {
            _explorerDir = Parent(_explorerDir);
            LoadEntries();
        }
        else if (Strings.EndsWith(entry, "/"))
        {
            _explorerDir = Join(_explorerDir, Strings.Sub(entry, 0, entry.Length - 1));
            LoadEntries();
        }
        else
        {
            _panel = PanelNone;
            RequestOpen(Join(_explorerDir, entry));
        }
    }

    private static int ExplorerTopY => 226 + Extra;

    private int ExplorerTop() => ExplorerTopY;

    private int ExplorerRows() => (ExplorerTopY - 30) / LineHeight;

    // ---- render -------------------------------------------------------------------------------------------

    public void Render()
    {
        CheckWorkChange();
        int size = (Width * 1000) + Height;
        if (_backgroundDirty || size != _backgroundSize)      // the settings may have changed the screen size
        {
            DrawBackground();
            _backgroundDirty = false;
            _backgroundSize = size;
        }

        Graphics.Clear(Pixels);
        Graphics.Clear(Ui);
        DrawPixelsAreas();
        DrawOverlays();
        DrawAssetOverlays();
        DrawTransform();
        DrawToolbar();
        if (_creating)
        {
            DrawNewForm();
        }
        else
        {
            DrawPalette();
        }
        DrawTools();
        DrawSettings();
        DrawAreaRow();
        DrawZoomSlider();
        DrawViewZoomSlider();
        DrawModePanel();
        DrawScrollbars();
        if (_panel == PanelNewMenu) DrawNewMenu();
        if (_panel == PanelChooser) DrawChooser();
        DrawTooltip();
        if (_panel == PanelExplorer) DrawExplorer();
        if (_panel == PanelPrompt) DrawPrompt();
        if (_panel == PanelConfirm) DrawConfirm();
        if (_panel == PanelPaletteMenu) DrawMenu();
        if (_panel == PanelColor) DrawColorEditor();
    }

    // Panels and checkerboards (under transparent pixels); redrawn only when layout or palette change.
    private void DrawBackground()
    {
        Graphics.Clear(Back);
        Graphics.FillRect(Back, 0, 0, Width, Height, _theme.Panel);
        Checker(ViewX, ViewY, ViewWidth, ViewHeight, 4);

        int w = Min(MainWidth, ContentWidth() * _zoom), h = Min(MainHeight, ContentHeight() * _zoom);
        Graphics.FillRect(Back, MainX, MainY, MainWidth, MainHeight, _theme.Dark);
        Checker(WorkX(), WorkY(), w, h, Max(2, _zoom / 2));
    }

    private void Checker(int x, int y, int width, int height, int size)
    {
        Graphics.FillRect(Back, x, y, width, height, _theme.Dark);
        for (int cy = 0; cy < height; cy += size)
        {
            for (int cx = ((cy / size) % 2) * size; cx < width; cx += size * 2)
            {
                Graphics.FillRect(Back, x + cx, y + cy, Min(size, width - cx), Min(size, height - cy), _theme.Check);
            }
        }
    }

    private void DrawPixelsAreas()
    {
        byte[] pixels = _image.Pixels;
        DrawTilemap(pixels);
        if (SpriteView())
        {
            DrawSpritePreview(pixels);
            return;
        }

        int ox = _selTileX * Tile, oy = _selTileY * Tile;
        int w = Min(MainWidth / _zoom, (_selTileWidth * Tile) - _mainScrollX);
        int h = Min(MainHeight / _zoom, (_selTileHeight * Tile) - _mainScrollY);
        if (w > 0 && h > 0)
        {
            Graphics.DrawPixels(Pixels, WorkX(), WorkY(), pixels, Image.Size, ox + _mainScrollX, oy + _mainScrollY, w, h, _zoom, true);
        }
    }

    private void DrawOverlays()
    {
        DrawTilemapOverlays();
        DrawWorkOverlays();

        // Pixel selection in the work area.
        int wx = WorkX(), wy = WorkY();
        if (_hasSelection)
        {
            int sx = wx + ((_selX - _mainScrollX) * _zoom);
            int sy = wy + ((_selY - _mainScrollY) * _zoom);
            Outline(Ui, sx - 1, sy - 1, (_selWidth * _zoom) + 2, (_selHeight * _zoom) + 2, MainX, MainY, MainWidth, MainHeight, (_blink / 10) % 2 == 0 ? _theme.Accent : _theme.Dark);
        }

        // Floating paste and the brush outline following the mouse (snapped to the zoomed pixel grid).
        int mx = Input.MouseX, my = Input.MouseY;
        if (_panel != PanelNone || !In(mx, my, MainX, MainY, MainWidth, MainHeight) || (_swapTool && SpriteView()))
        {
            return;
        }

        if (_pasting)
        {
            int cx = wx + (FloorDiv(mx - wx, _zoom) * _zoom), cy = wy + (FloorDiv(my - wy, _zoom) * _zoom);
            PreviewPaste(cx, cy, _zoom, MainX, MainY, MainWidth, MainHeight);
        }
        else if (_tool == ToolBrush || _tool == ToolEraser)
        {
            int half = (_brushSize - 1) / 2;
            int cx = wx + ((FloorDiv(mx - wx, _zoom) - half) * _zoom), cy = wy + ((FloorDiv(my - wy, _zoom) - half) * _zoom);
            if (_roundBrush && _brushSize > 2)
            {
                BrushShapeOutline(cx, cy, _zoom, MainX, MainY, MainWidth, MainHeight, _theme.Light);
            }
            else
            {
                Outline(Ui, cx, cy, _brushSize * _zoom, _brushSize * _zoom, MainX, MainY, MainWidth, MainHeight, _theme.Light);
            }
        }
    }

    // The outline of the round brush: an edge wherever a brush cell borders a cell outside the circle.
    private void BrushShapeOutline(int x, int y, int scale, int clipX, int clipY, int clipWidth, int clipHeight, int color)
    {
        int size = _brushSize;
        for (int dy = 0; dy < size; dy++)
        {
            for (int dx = 0; dx < size; dx++)
            {
                if (!Image.InCircle(dx, dy, size))
                {
                    continue;
                }

                int px = x + (dx * scale), py = y + (dy * scale);
                if (dx == 0 || !Image.InCircle(dx - 1, dy, size)) VLine(Ui, px, py, scale, clipX, clipY, clipWidth, clipHeight, color);
                if (dx == size - 1 || !Image.InCircle(dx + 1, dy, size)) VLine(Ui, px + scale - 1, py, scale, clipX, clipY, clipWidth, clipHeight, color);
                if (dy == 0 || !Image.InCircle(dx, dy - 1, size)) HLine(Ui, px, py, scale, clipX, clipY, clipWidth, clipHeight, color);
                if (dy == size - 1 || !Image.InCircle(dx, dy + 1, size)) HLine(Ui, px, py + scale - 1, scale, clipX, clipY, clipWidth, clipHeight, color);
            }
        }
    }

    private void PreviewPaste(int x, int y, int scale, int clipX, int clipY, int clipWidth, int clipHeight)
    {
        int w = Min(_clipWidth, (clipX + clipWidth - x) / scale), h = Min(_clipHeight, (clipY + clipHeight - y) / scale);
        if (w > 0 && h > 0)
        {
            Graphics.DrawPixels(Ui, x, y, _clip, _clipWidth, 0, 0, w, h, scale, _pasteTransparent);
        }

        Outline(Ui, x - 1, y - 1, (_clipWidth * scale) + 2, (_clipHeight * scale) + 2, clipX, clipY, clipWidth, clipHeight, _theme.Accent);
    }

    private void DrawToolbar()
    {
        Graphics.FillRect(Ui, 0, ToolbarY, Width, 11, _theme.Mid);
        int mx = Input.MouseX, my = Input.MouseY;
        for (int i = 0; i < ToolbarLabels.Length; i++)
        {
            bool hover = my >= ToolbarY && mx >= _toolbarX[i] && mx < _toolbarX[i] + _toolbarWidth[i];
            Graphics.FillRect(Ui, _toolbarX[i], ToolbarY + 1, _toolbarWidth[i], 9, hover ? _theme.Accent : _theme.Panel);
            Text.Draw(Ui, ToolbarLabels[i], _toolbarX[i] + 3, ToolbarY + 2, hover ? _theme.Dark : _theme.Light, Font);
        }

        int x = _toolbarX[5] + _toolbarWidth[5] + 6;
        string text = _statusTicks > 0 ? _status : (_image.Modified ? "*" : "") + (_path.Length > 0 ? FileName(_path) : "untitled");
        int room = (SwapButtonX - x - 2) / CharWidth;
        if (text.Length > room)
        {
            text = Strings.Sub(text, 0, Max(0, room - 2)) + "..";
        }

        Text.Draw(Ui, text, x, ToolbarY + 2, _statusTicks > 0 ? _theme.Accent : _theme.Light, Font);
        DrawSwapButton();
    }

    private void DrawPalette()
    {
        int y = PaletteY;
        Graphics.FillRect(Ui, 0, y + 25, LeftWidth, 1, _theme.Mid);
        Text.Draw(Ui, "PALETTE", 2, y + 18, _theme.Light, Font);

        // Primary / secondary colours.
        Graphics.FillRect(Ui, 33, y + 18, 7, 6, _theme.Light);
        Graphics.FillRect(Ui, 34, y + 19, 5, 4, _primary);
        Graphics.FillRect(Ui, 42, y + 18, 7, 6, _theme.Mid);
        Graphics.FillRect(Ui, 43, y + 19, 5, 4, _secondary);
        Text.Draw(Ui, "MENU", LeftWidth - 19, y + 18, _theme.Accent, Font);

        for (int i = 0; i < Theme.Colors; i++)
        {
            int col = i % 16, row = i / 16;
            int sx = 2 + (col * 5), sy = y + 10 - (row * 8);
            if (i == 0)
            {
                Graphics.FillRect(Ui, sx, sy, 4, 7, _theme.Dark);
                Graphics.FillRect(Ui, sx + 1, sy + 1, 2, 5, _theme.Check);     // 0 = transparent
            }
            else
            {
                Graphics.FillRect(Ui, sx, sy, 4, 7, i);
            }

            if (i == _primary)
            {
                Graphics.FillRect(Ui, sx, sy + 7, 4, 1, _theme.Light);
            }

            if (i == _secondary)
            {
                Graphics.FillRect(Ui, sx, sy - 1, 4, 1, _theme.Mid);
            }
        }
    }

    private void DrawTools()
    {
        Graphics.FillRect(Ui, 0, ToolsY + 23, LeftWidth, 1, _theme.Mid);
        for (int i = 0; i < IconCount; i++)
        {
            int col = i % 8, row = i / 8;
            int x = 2 + (col * 11), y = ToolsY + 12 - (row * 11);
            bool active = i == _tool && !_pasting || (i == ActionPaste && _pasting);
            Graphics.FillRect(Ui, x, y, 10, 10, active ? _theme.Accent : _theme.Mid);
            bool off = i >= ActionFlipX && i <= ActionRotate && !_hasSelection && !_pasting;
            if (off)
            {
                Graphics.FillRect(Ui, x, y, 10, 10, _theme.Dark);
            }

            Graphics.DrawPixels(Ui, x + 1, y + 1, off ? _dimIcons[i] : _icons[i], 7, 0, 0, 7, 7, 1, true);
            if (active)
            {
                // Dark icon on the accent background.
                Graphics.DrawPixels(Ui, x + 1, y + 1, Recolored(i, _theme.Dark), 7, 0, 0, 7, 7, 1, true);
            }
        }
    }

    private void DrawSettings()
    {
        Graphics.FillRect(Ui, 0, SettingsY + 26, LeftWidth, 1, _theme.Mid);
        string name = _pasting ? "PASTE" : ToolNames[_tool];
        Text.Draw(Ui, name, 2, SettingsTitleY + 1, _theme.Accent, Font);
        Button(68, SettingsTitleY, 21, "GRID", _grid);

        bool brush = (_tool == ToolBrush || _tool == ToolEraser) && !_pasting;
        int y = SettingsOptionY;
        if (brush)
        {
            // Shape: square | circle.
            Button(2, y, 9, "", !_roundBrush);
            Graphics.FillRect(Ui, 4, y + 2, 5, 4, !_roundBrush ? _theme.Dark : _theme.Light);
            Button(12, y, 9, "", _roundBrush);
            int ink = _roundBrush ? _theme.Dark : _theme.Light;
            Graphics.FillRect(Ui, 15, y + 2, 3, 4, ink);
            Graphics.FillRect(Ui, 14, y + 3, 5, 2, ink);
            Text.Draw(Ui, _roundBrush ? "CIRCLE" : "SQUARE", 24, y + 1, _theme.Light, Font);

            // Size slider 1..8.
            int sy = SettingsSliderY;
            Text.Draw(Ui, "SIZE", 2, sy + 1, _theme.Light, Font);
            Graphics.FillRect(Ui, SliderX, sy + 3, SliderWidth, 1, _theme.Mid);
            int size = _brushSize;
            int thumb = SliderX + (((size - 1) * (SliderWidth - 3)) / 7);
            Graphics.FillRect(Ui, thumb, sy, 3, 7, _theme.Accent);
            Text.Draw(Ui, size.ToString(), SliderX + SliderWidth + 3, sy + 1, _theme.Light, Font);
        }
        else if (_tool == ToolFill && !_pasting)
        {
            Button(2, y, 31, "AREA", !_fillGlobal);
            Button(34, y, 27, "COLOR", _fillGlobal);
        }
        else if (_tool == ToolSelect || _tool == ToolTransform || _pasting)
        {
            Button(2, y, 43, "0 CLEAR", _pasteTransparent);
            Button(46, y, 27, "SOLID", !_pasteTransparent);
        }
    }

    // A small toggle button: the accent background when on.
    private void Button(int x, int y, int width, string label, bool on)
    {
        Graphics.FillRect(Ui, x, y, width, 8, on ? _theme.Accent : _theme.Mid);
        if (label.Length > 0)
        {
            Text.Draw(Ui, label, x + ((width - (label.Length * CharWidth)) / 2) + 1, y + 1, on ? _theme.Dark : _theme.Light, Font);
        }
    }

    // Region size buttons 1 2 4 8 16 32 (tiles per side), then the tile COPY and PASTE.
    private void DrawAreaRow()
    {
        int bx, by, bw, bh;
        Block(out bx, out by, out bw, out bh);
        for (int i = 0; i < AreaSizes.Length; i++)
        {
            int n = AreaSizes[i];
            Button(2 + (i * 10), AreaY, 9, n.ToString(), bw == n && bh == n);
        }

        DrawTileButtons();
    }

    // Vertical zoom slider right of the work area: bottom 1x, top 32x.
    private void DrawZoomSlider()
    {
        Graphics.FillRect(Ui, ZoomX, MainY, ZoomWidth, MainHeight, _theme.Dark);
        Graphics.FillRect(Ui, ZoomX + 2, MainY + 1, 2, MainHeight - 2, _theme.Mid);
        Graphics.FillRect(Ui, ZoomX, SliderFromZoom(_zoom), ZoomWidth, 4, _theme.Accent);
    }

    // ---- tooltips -----------------------------------------------------------------------------------------

    private const int TooltipDelay = 20;

    private void DrawTooltip()
    {
        if (_hoverTicks < TooltipDelay || _panel != PanelNone)
        {
            return;
        }

        int mx = Input.MouseX, my = Input.MouseY;
        string text = TooltipAt(mx, my);
        if (text.Length == 0)
        {
            return;
        }

        int width = (text.Length * CharWidth) + 5, height = 9;
        int x = Clamp(mx + 6, 0, Width - width), y = my - height - 4;
        if (y < 0)
        {
            y = my + 8;
        }

        Graphics.FillRect(Ui, x, y, width, height, _theme.Dark);
        Outline(Ui, x, y, width, height, 0, 0, Width, Height, _theme.Light);
        Text.Draw(Ui, text, x + 3, y + 2, _theme.Light, Font);
    }

    private static readonly string[] ToolKeys = { "B", "E", "F", "I", "S", "T", "CTRL+C", "CTRL+V", "H", "V", "R" };

    private string TooltipAt(int mx, int my)
    {
        string asset = AssetTooltip(mx, my);
        if (asset.Length > 0 || (_creating && In(mx, my, 0, PaletteY, LeftWidth, 26)))
        {
            return asset;
        }

        if (In(mx, my, ZoomX, MainY, ZoomWidth, MainHeight))
        {
            int zoom = _zoom;
            return "ZOOM " + zoom.ToString() + "X";
        }

        if (my >= ToolbarY && mx >= SwapButtonX && mx < SwapButtonX + SwapButtonWidth) return "SWAP TILEMAP AND WORK AREA (TAB)";

        if (In(mx, my, MapZoomX, ViewY, ZoomWidth, ViewHeight))
        {
            int zoom = _viewZoom;
            return "TILEMAP ZOOM " + zoom.ToString() + "X";
        }

        if (In(mx, my, TileCopyX, AreaY, TileButtonWidth, 8)) return "COPY TILES (CTRL+C ON THE TILEMAP)";
        if (In(mx, my, TilePasteX, AreaY, TileButtonWidth, 8)) return "PASTE TILES (CTRL+V ON THE TILEMAP)";

        if (In(mx, my, 0, ToolsY, LeftWidth, 23))
        {
            int col = (mx - 2) / 11, row = (ToolsY + 22 - my) / 11;
            int index = (row * 8) + col;
            if (mx >= 2 && col < 8 && index < IconCount && ((mx - 2) % 11) < 10)
            {
                return ToolNames[index] + " (" + ToolKeys[index] + ")";
            }

            return "";
        }

        if (In(mx, my, 0, AreaY, LeftWidth, 8))
        {
            int button = AreaButtonAt(mx);
            if (button >= 0)
            {
                int n = AreaSizes[button];
                return "REGION " + n.ToString() + "X" + n.ToString() + " TILES";
            }

            return "";
        }

        if (In(mx, my, 0, PaletteY, LeftWidth, 18))
        {
            int col = (mx - 2) / 5, row = (PaletteY + 17 - my) / 8;
            int index = (row * 16) + col;
            if (mx >= 2 && col < 16 && index < Theme.Colors)
            {
                return index == 0 ? "COLOR 0 (TRANSPARENT)" : "COLOR " + index.ToString();
            }

            return "";
        }

        if (In(mx, my, 0, SettingsY, LeftWidth, 27))
        {
            bool brush = (_tool == ToolBrush || _tool == ToolEraser) && !_pasting;
            if (my >= SettingsTitleY && mx >= 68) return "TILE GRID (G)";
            if (brush && my >= SettingsOptionY && my < SettingsOptionY + 8)
            {
                if (mx >= 2 && mx < 11) return "SQUARE BRUSH";
                if (mx >= 12 && mx < 21) return "ROUND BRUSH";
            }

            if (brush && my >= SettingsSliderY && my < SettingsSliderY + 7) return "BRUSH SIZE ([ ])";
        }

        return "";
    }

    private void DrawScrollbars()
    {
        Scrollbar(ViewX, ViewY - Bar, ViewWidth, Bar, _viewScrollX, ViewRangeX(), ViewVisibleWidth(), Image.Size, true);
        Scrollbar(ViewX + ViewWidth, ViewY, Bar, ViewHeight, _viewScrollY, ViewRangeY(), ViewVisibleHeight(), Image.Size, false);

        if (MainScrollsX())
        {
            Scrollbar(MainX, MainY - Bar, MainWidth, Bar, _mainScrollX, MainRangeX(), MainWidth / _zoom, ContentWidth(), true);
        }

        if (MainScrollsY())
        {
            Scrollbar(MainX + MainWidth, MainY, Bar, MainHeight, _mainScrollY, MainRangeY(), MainHeight / _zoom, ContentHeight(), false);
        }
    }

    private void Scrollbar(int x, int y, int width, int height, int value, int range, int visible, int total, bool horizontal)
    {
        Graphics.FillRect(Ui, x, y, width, height, _theme.Dark);
        int length = horizontal ? width : height;
        int thumb = Max(4, (length * visible) / Max(1, total));
        int position = range <= 0 ? 0 : ((length - thumb) * value) / range;
        if (horizontal)
        {
            Graphics.FillRect(Ui, x + position, y + 1, thumb, height - 2, _theme.Mid);
        }
        else
        {
            Graphics.FillRect(Ui, x + 1, y + position, width - 2, thumb, _theme.Mid);
        }
    }

    private void DrawExplorer()
    {
        Box(16, 20, Width - 32, ExplorerTopY + 12 - 20);
        Text.Draw(Ui, (_pickFolder ? "CHOOSE FOLDER  " : _explorerFilter == ".pal" ? "LOAD PALETTE  " : "OPEN  ") + _explorerDir, 20, ExplorerTopY + 3, _theme.Accent, Font);
        int rows = ExplorerRows();
        for (int r = 0; r < rows; r++)
        {
            int index = _explorerScroll + r;
            if (index >= _entries.Count)
            {
                break;
            }

            int y = ExplorerTopY - ((r + 1) * LineHeight);
            if (index == _explorerIndex)
            {
                Graphics.FillRect(Ui, 18, y, Width - 36, LineHeight, _theme.Mid);
            }

            string entry = _entries[index];
            if (entry == "./")
            {
                Text.Draw(Ui, "[ USE THIS FOLDER ]", 20, y + 1, _theme.Accent, Font);
                continue;
            }

            Text.Draw(Ui, (Strings.EndsWith(entry, "/") ? "[D] " : "    ") + entry, 20, y + 1, Strings.EndsWith(entry, "/") ? _theme.Accent : _theme.Light, Font);
        }

        Text.Draw(Ui, "Enter open  Backspace up  Esc close", 20, 22, _theme.Mid, Font);
    }

    private void DrawPrompt()
    {
        Box(16, 108, Width - 32, 34);
        Text.Draw(Ui, _promptPurpose == 1 ? "SAVE IMAGE AS (workspace path)" : "SAVE PALETTE AS (workspace path)", 20, 132, _theme.Accent, Font);
        Graphics.FillRect(Ui, 20, 118, Width - 40, 9, _theme.Dark);
        string shown = _promptText.Length > 52 ? Strings.Sub(_promptText, _promptText.Length - 52) : _promptText;
        Text.Draw(Ui, shown, 22, 119, _theme.Light, Font);
        if ((_blink / 24) % 2 == 0)
        {
            Graphics.FillRect(Ui, 22 + (shown.Length * CharWidth), 119, 1, 6, _theme.Accent);
        }

        Text.Draw(Ui, "Enter save   Esc cancel", 20, 110, _theme.Mid, Font);
    }

    private void DrawConfirm()
    {
        Box(40, 108, Width - 80, 30);
        Text.Draw(Ui, "Save this file?", 46, 128, _theme.Accent, Font);
        Text.Draw(Ui, _confirmAsset ? FileName(_assetPath) : _path.Length > 0 ? FileName(_path) : "untitled", 46, 120, _theme.Light, Font);
        Text.Draw(Ui, "Y yes  N no  Esc cancel", 46, 111, _theme.Light, Font);
    }

    private void DrawMenu()
    {
        int top = PaletteY + 18;
        Box(1, top - (MenuItems().Length * LineHeight) - 2, 88, (MenuItems().Length * LineHeight) + 3);
        for (int i = 0; i < MenuItems().Length; i++)
        {
            int y = top - ((i + 1) * LineHeight);
            if (i == _menuIndex)
            {
                Graphics.FillRect(Ui, 2, y, 86, LineHeight, _theme.Mid);
            }

            Text.Draw(Ui, MenuItems()[i], 4, y + 1, _theme.Light, Font);
        }
    }

    private void DrawColorEditor()
    {
        Box(52, 100, 152, 70);
        Text.Draw(Ui, "COLOR " + _colorIndex.ToString() + "   arrows / click  Esc", 56, 161, _theme.Accent, Font);
        Graphics.FillRect(Ui, 58, 106, 20, 44, _theme.Light);
        Graphics.FillRect(Ui, 59, 107, 18, 42, _colorIndex);
        string[] names = { "R", "G", "B" };
        int[] values = { _theme.R[_colorIndex], _theme.G[_colorIndex], _theme.B[_colorIndex] };
        for (int c = 0; c < 3; c++)
        {
            int y = 142 - (c * 10);
            if (c == _colorChannel)
            {
                Graphics.FillRect(Ui, 82, y - 1, 60, 8, _theme.Mid);
            }

            Text.Draw(Ui, names[c], 84 - 8, y, _theme.Light, Font);
            Text.Draw(Ui, "-", 86, y, _theme.Accent, Font);
            int value = values[c];
            Text.Draw(Ui, value.ToString(), 94, y, _theme.Light, Font);
            Text.Draw(Ui, "+", 102, y, _theme.Accent, Font);

            // A bar showing the value 0..7.
            Graphics.FillRect(Ui, 112, y + 1, 28, 4, _theme.Dark);
            Graphics.FillRect(Ui, 112, y + 1, values[c] * 4, 4, _theme.Light);
        }
    }

    private void Box(int x, int y, int width, int height)
    {
        Graphics.FillRect(Ui, x, y, width, height, _theme.Dark);
        Outline(Ui, x, y, width, height, 0, 0, Width, Height, _theme.Accent);
    }

    // A one-pixel rectangle outline clipped to a rectangle.
    private static void Outline(int layer, int x, int y, int width, int height, int clipX, int clipY, int clipWidth, int clipHeight, int color)
    {
        HLine(layer, x, y, width, clipX, clipY, clipWidth, clipHeight, color);
        HLine(layer, x, y + height - 1, width, clipX, clipY, clipWidth, clipHeight, color);
        VLine(layer, x, y, height, clipX, clipY, clipWidth, clipHeight, color);
        VLine(layer, x + width - 1, y, height, clipX, clipY, clipWidth, clipHeight, color);
    }

    private static void HLine(int layer, int x, int y, int width, int cx, int cy, int cw, int ch, int color)
    {
        if (y < cy || y >= cy + ch)
        {
            return;
        }

        int x0 = Max(x, cx), x1 = Min(x + width, cx + cw);
        if (x1 > x0)
        {
            Graphics.FillRect(layer, x0, y, x1 - x0, 1, color);
        }
    }

    private static void VLine(int layer, int x, int y, int height, int cx, int cy, int cw, int ch, int color)
    {
        if (x < cx || x >= cx + cw)
        {
            return;
        }

        int y0 = Max(y, cy), y1 = Min(y + height, cy + ch);
        if (y1 > y0)
        {
            Graphics.FillRect(layer, x, y0, 1, y1 - y0, color);
        }
    }

    // ---- icons --------------------------------------------------------------------------------------------

    private void BuildIcons()
    {
        _icons = new byte[IconArt.Length][];
        _dimIcons = new byte[IconArt.Length][];
        for (int i = 0; i < IconArt.Length; i++)
        {
            _icons[i] = Recolored(i, _theme.Light);
            _dimIcons[i] = Recolored(i, _theme.Mid);
        }
    }

    // An icon's 7×7 pixels in one colour (rows from the bottom).
    private static byte[] Recolored(int icon, int color)
    {
        byte[] pixels = new byte[49];
        List<string> rows = Strings.Split(IconArt[icon], ' ');
        for (int r = 0; r < 7 && r < rows.Count; r++)
        {
            string row = rows[r];
            for (int c = 0; c < 7 && c < row.Length; c++)
            {
                if (row[c] == '#')
                {
                    pixels[((6 - r) * 7) + c] = (byte)color;
                }
            }
        }

        return pixels;
    }

    // ---- helpers ------------------------------------------------------------------------------------------

    private void Status(string text)
    {
        _status = text;
        _statusTicks = 240;
    }

    private static string ProjectOf(string path)
    {
        if (path.Length == 0)
        {
            return "";
        }

        string dir = Parent(path);
        while (true)
        {
            if (Projects.IsProject(dir))
            {
                return dir;
            }

            if (dir == "/")
            {
                return "";
            }

            dir = Parent(dir);
        }
    }

    // ---- palette templates ----------------------------------------------------------------------------------

    private bool _templateMenu;     // the palette menu lists the templates

    private static readonly string[] TemplateNames = { "DEFAULT", "FOREST", "SUNSET", "ARCTIC", "PASTEL" };

    // The templates keep the default palette's roles at each index: 0 backdrop, 1 black, 2-4 greys from dark to light,
    // 5 white, 6 dark red, 7 red, 8 pink, 9 orange, 10 brown, 11 yellow, 12 pale yellow, 13 dark green, 14 green,
    // 15 lime, 16 teal, 17 cyan, 18 navy, 19 blue, 20 sky, 21 purple, 22 magenta, 23 lavender, 24 tan, 25 dark brown,
    // 26 slate, 27 steel, 28 ice, 29 sand, 30 umber, 31 near black. So a picture keeps its sense in any of them.
    private static readonly string[] Templates =
    {
        "",
        // FOREST: muted greens, rust, cream and water teal.
        "1 2 2,1 1 1,2 3 2,4 4 3,5 6 5,7 7 6,4 1 1,6 2 1,6 4 4,6 3 1,3 2 1,6 5 2,7 6 5,1 2 1,3 4 2,4 5 3,"
            + "2 3 3,3 5 5,1 2 3,2 4 5,4 6 6,3 2 3,5 3 4,6 5 6,5 4 3,2 1 1,2 2 3,3 4 4,6 7 7,6 5 3,2 2 1,0 1 1",
        // SUNSET: warm browns, coral, peach, ochre and teal.
        "2 1 1,1 0 0,2 2 1,4 3 3,6 5 4,7 7 6,4 1 1,6 2 2,7 4 4,7 4 2,4 2 1,7 6 2,7 5 4,2 3 1,4 5 2,5 6 3,"
            + "2 4 4,3 5 5,1 1 3,2 3 5,4 5 6,3 1 3,6 2 4,6 4 6,5 4 2,3 1 1,3 3 4,3 4 5,6 7 7,6 5 3,2 1 0,1 1 0",
        // ARCTIC: navy, steel and ice blues with a pink blush.
        "1 1 2,0 0 1,1 2 2,3 3 4,5 5 6,7 7 7,3 1 2,6 2 3,7 6 6,7 4 3,3 2 2,7 7 4,7 7 6,1 2 2,2 5 4,4 6 5,"
            + "1 3 4,4 6 7,1 1 3,2 3 4,5 6 7,2 1 4,5 3 5,5 5 7,5 4 4,2 1 1,2 2 3,3 4 5,6 7 7,6 6 5,1 1 1,1 1 2",
        // PASTEL: soft, light colours.
        "3 3 4,1 1 2,2 2 3,4 4 5,6 6 6,7 7 7,5 3 3,7 4 4,7 6 6,7 5 3,5 4 3,7 7 4,7 7 6,3 5 3,4 6 4,6 7 5,"
            + "3 5 5,5 7 7,3 3 5,4 5 7,6 7 7,5 4 6,7 4 6,6 5 7,6 5 4,4 3 2,4 4 5,4 5 6,6 7 7,7 6 5,3 2 2,2 2 2",
    };

    private string[] MenuItems() => _templateMenu ? TemplateNames : PaletteMenu;

    // Puts a template's colours into the palette being edited (SAVE PALETTE keeps them).
    private void UseTemplate(int index)
    {
        string text = index == 0 ? DefaultPalette() : Strings.Replace(Templates[index], ",", "\n");
        string path = _theme.Path;
        if (!_theme.Parse(text))
        {
            return;
        }

        _theme.Path = path;
        _theme.Modified = true;
        BuildIcons();
        _backgroundDirty = true;
        Status("Palette template " + TemplateNames[index] + ": SAVE PALETTE keeps it");
    }

    private static string DefaultPalette()
    {
        // The ZTX16 default palette (as in new projects), in case the workspace has none.
        return "0 0 1\n0 0 0\n2 2 2\n4 4 4\n6 6 6\n7 7 7\n4 0 0\n7 0 0\n7 4 4\n7 3 0\n4 2 0\n7 7 0\n7 7 4\n0 3 0\n0 6 0\n4 7 2\n"
            + "0 3 3\n0 7 7\n0 0 4\n0 2 7\n3 5 7\n3 0 4\n6 0 6\n7 4 7\n5 4 3\n3 2 1\n1 2 3\n2 4 5\n5 6 7\n6 5 2\n2 1 0\n1 1 1\n";
    }

    private static bool In(int x, int y, int rx, int ry, int rw, int rh) => x >= rx && y >= ry && x < rx + rw && y < ry + rh;

    private static string Parent(string path)
    {
        int slash = Strings.LastIndexOf(path, '/');
        return slash <= 0 ? "/" : Strings.Sub(path, 0, slash);
    }

    private static string Join(string directory, string name) => directory == "/" ? "/" + name : directory + "/" + name;

    private static string FileName(string path) => Strings.Sub(path, Strings.LastIndexOf(path, '/') + 1);

    private static int Clamp(int v, int min, int max) => v < min ? min : v > max ? max : v;

    private static int Min(int a, int b) => a < b ? a : b;

    private static int Max(int a, int b) => a > b ? a : b;

    private static int Abs(int v) => v < 0 ? -v : v;

    private static int FloorDiv(int a, int b) => a >= 0 ? a / b : -(((-a) + b - 1) / b);
}
