using ZTX16;
using ZTX16.Authoring;
using ZTX16.Collections;

namespace ZTX16Graphics;

/// <summary>
/// The asset side of the graphics editor: the NEW menu and form, the edit modes (tilemap, tile region, sprite,
/// animation) with their file chooser, the four-corner rectangle tool on the tilemap, tile replacement and the
/// animation timeline.
/// </summary>
public sealed partial class Editor
{
    private const int ModeMap = 0, ModeRegion = 1, ModeSprite = 2, ModeAnim = 3;
    private const int PanelNewMenu = 6, PanelChooser = 7;
    private static readonly string[] ModeLabels = { "MAP", "RGN", "SPR", "ANIM", "ALL" };
    private const int KindAll = 4;                         // the ALL tab: every asset on the current tilemap
    private const int TabStep = 18, TabWidth = 17;
    private static readonly string[] ModeNames = { "TILEMAP", "TILE REGION", "SPRITE", "ANIMATION" };
    private static readonly string[] ModeExtensions = { ".png", ".region", ".sprite", ".anim" };
    private static readonly string[] ModeFolders = { "tilemaps", "regions", "sprites", "animations" };
    private static readonly string[] DefaultNames = { "tiles", "region", "sprite", "anim" };

    // Bottom panel layout (lower-left origin): mode tabs, the asset's name, the mode's tools.
    private const int ModePanelTop = 78;
    private const int ModeRowY = 69, AssetRowY = 60, ModeToolsY = 49;
    private const int TimelineX = 2, TimelineY = 47, TimelineHeight = 11, CellWidth = 4, TimelineCells = 22;
    private const int TimelineBarY = 43, TransportY = 32, AnimToolsY = 22, FrameInfoY = 13;

    // New-file form rows (in place of the palette).
    private const int FormNameY = 147, FormPathY = 138, FormButtonsY = 129;

    private static readonly string[] TransportIcons =
    {
        "..#. .#.. #... .#.. ..#.",     // previous frame
        "#### #### #### ####",          // stop / reset
        "#... ##.. ###. ##.. #...",     // play
        "##.## ##.## ##.## ##.## ##.##", // pause
        "#..# ##.# #### ##.# #..#",     // to the end
        ".#.. ..#. ...# ..#. .#..",     // next frame
    };

    private static readonly string[] TransportNames = { "PREVIOUS FRAME", "STOP / RESET", "PLAY / PAUSE", "TO THE END", "NEXT FRAME", "LOOP" };

    private int _mode;
    private string _assetPath = "";
    private bool _assetModified;
    private bool _confirmAsset;

    // Rectangle tool (tiles): four corners on the tilemap; dragging a corner or a new rectangle.
    private bool _rectTool;
    private int _rectX, _rectY, _rectWidth = 1, _rectHeight = 1;
    private bool _rectDragging;
    private int _rectAnchorX, _rectAnchorY;

    // Sprite (also the animation's base sprite) and tile replacement.
    private int _sprWidth = 1, _sprHeight = 1;
    private int[] _sprTiles = new int[1];
    private bool _swapTool;
    private int _swapX, _swapY, _swapW, _swapH;          // selected sprite tiles (width 0 = none)
    private int _swapAnchorX, _swapAnchorY;
    private bool _swapDragging;

    // Animation: keyframes at tick positions, each with the full tile state of the sprite.
    private readonly List<int> _keyPos = new();
    private readonly List<int[]> _keyTiles = new();
    private int _frame;
    private int _timelineScroll = -4;
    private int _animTail = 1;
    private bool _playing;
    private bool _loop = true;
    private bool _scrubbing;

    // New-file form.
    private bool _creating;
    private int _newKind;
    private string _newName = "";
    private string _newDir = "";
    private bool _newCopy;
    private bool _pickFolder;

    // Chooser of existing files for a mode.
    private int _chooserKind;
    private string _chooserDir = "";
    private readonly List<string> _chooser = new();
    private int _chooserScroll;

    private bool SpriteView() => (_mode == ModeSprite || _mode == ModeAnim) && !_creating;

    private int ContentWidth() => SpriteView() ? _sprWidth * Tile : _selTileWidth * Tile;

    private int ContentHeight() => SpriteView() ? _sprHeight * Tile : _selTileHeight * Tile;

    private static bool IsAssetFile(string lower) =>
        Strings.EndsWith(lower, ".region") || Strings.EndsWith(lower, ".sprite") || Strings.EndsWith(lower, ".anim");

    // The tilemap resource name of the image being edited: its file name without ".png".
    private string TilemapName()
    {
        if (_path.Length == 0)
        {
            return "tiles";
        }

        string name = FileName(_path);
        return Strings.EndsWith(Strings.ToLower(name), ".png") ? Strings.Sub(name, 0, name.Length - 4) : name;
    }

    // The project folder for files of a kind, or the folder of the current image outside projects.
    private string KindFolder(int kind)
    {
        string project = ProjectOf(_path.Length > 0 ? _path : _assetPath);
        if (project.Length > 0)
        {
            return project + "/" + ModeFolders[kind];
        }

        return _path.Length > 0 ? Parent(_path) : _explorerDir;
    }

    private void SetMode(int mode)
    {
        _mode = mode;
        _hasSelection = false;
        _pasting = false;
        _rectTool = false;
        _swapTool = false;
        _swapW = 0;
        _playing = false;
        if (SpriteView())
        {
            FitSprite();
        }
        else
        {
            SelectTiles(_selTileX, _selTileY, _selTileWidth, _selTileHeight);
            if (mode == ModeRegion)
            {
                _assetModified = false;
            }
        }
    }

    private void FitSprite()
    {
        _zoom = Clamp(Min(MainWidth / (_sprWidth * Tile), MainHeight / (_sprHeight * Tile)), MinZoom, MaxZoom);
        _mainScrollX = 0;
        _mainScrollY = 0;
        _backgroundDirty = true;
    }

    // ---- NEW menu and form -------------------------------------------------------------------------------

    private void OpenNewMenu()
    {
        _menuIndex = 0;
        _panel = PanelNewMenu;
    }

    private static int NewMenuTop => ToolbarY - 1;

    private void NewMenuInput(int mx, int my)
    {
        if (Input.WasKeyTyped(Key.Up) && _menuIndex > 0) _menuIndex--;
        if (Input.WasKeyTyped(Key.Down) && _menuIndex < ModeNames.Length - 1) _menuIndex++;
        if (Input.WasKeyPressed(Key.Escape))
        {
            _panel = PanelNone;
            return;
        }

        if (Input.WasKeyPressed(Key.Enter))
        {
            _panel = PanelNone;
            StartNew(_menuIndex);
            return;
        }

        if (Input.WasMouseButtonPressed(MouseButton.Left))
        {
            int row = (NewMenuTop - 1 - my) / LineHeight;
            _panel = PanelNone;
            if (mx >= 2 && mx < 70 && row >= 0 && row < ModeNames.Length)
            {
                StartNew(row);
            }
        }
    }

    private void DrawNewMenu()
    {
        int count = ModeNames.Length;
        Box(1, NewMenuTop - (count * LineHeight) - 2, 70, (count * LineHeight) + 3);
        for (int i = 0; i < count; i++)
        {
            int y = NewMenuTop - ((i + 1) * LineHeight);
            if (i == _menuIndex)
            {
                Graphics.FillRect(Ui, 2, y, 68, LineHeight, _theme.Mid);
            }

            Text.Draw(Ui, "NEW " + ModeNames[i], 4, y + 1, _theme.Light, Font);
        }
    }

    private void StartNew(int kind)
    {
        if (kind != ModeMap && _path.Length == 0)
        {
            Status("Save the tilemap first: new files refer to it by name");
            return;
        }

        _creating = true;
        _newKind = kind;
        _newName = DefaultNames[kind];
        _newDir = KindFolder(kind);
        _newCopy = false;
        _pasting = false;
        _playing = false;
        _swapTool = false;
        _rectTool = kind != ModeMap;
        _rectX = _selTileX;
        _rectY = _selTileY;
        _rectWidth = _selTileWidth;
        _rectHeight = _selTileHeight;
        if (kind != ModeMap)
        {
            SelectTiles(_rectX, _rectY, _rectWidth, _rectHeight);
        }

        Status(kind == ModeMap ? "New tilemap: name, folder, EMPTY or COPY, OK" : "New " + Strings.ToLower(ModeNames[kind]) + ": drag on the tilemap, name, OK");
    }

    private void CancelNew()
    {
        _creating = false;
        _rectTool = false;
        Status("Cancelled");
    }

    private void NewFormKeys()
    {
        string typed = Input.GetText();
        for (int i = 0; i < typed.Length; i++)
        {
            char c = typed[i];
            bool ok = (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '_' || c == '-';
            if (ok && _newName.Length < 24)
            {
                _newName += Strings.Sub(typed, i, 1);
            }
        }

        if (Input.WasKeyTyped(Key.Backspace) && _newName.Length > 0)
        {
            _newName = Strings.Sub(_newName, 0, _newName.Length - 1);
        }

        if (Input.WasKeyPressed(Key.Escape))
        {
            CancelNew();
        }
        else if (Input.WasKeyPressed(Key.Enter))
        {
            ConfirmNew();
        }
    }

    private void NewFormMouse(int mx, int my)
    {
        if (my >= FormPathY && my < FormPathY + 8)
        {
            // Folder chooser.
            _pickFolder = true;
            _explorerDir = Workspace.Exists(_newDir) ? _newDir : KindFolder(_newKind);
            if (!Workspace.Exists(_explorerDir))
            {
                _explorerDir = Parent(_explorerDir);
            }

            _panel = PanelExplorer;
            LoadEntries();
            return;
        }

        if (my >= FormButtonsY && my < FormButtonsY + 8)
        {
            if (_newKind == ModeMap)
            {
                if (mx >= 2 && mx < 29) _newCopy = !_newCopy;
                if (mx >= 31 && mx < 51) ConfirmNew();
                if (mx >= 53 && mx < 89) CancelNew();
            }
            else
            {
                if (mx >= 2 && mx < 42) ConfirmNew();
                if (mx >= 46 && mx < 89) CancelNew();
            }
        }
    }

    private void DrawNewForm()
    {
        Graphics.FillRect(Ui, 0, PaletteY + 25, LeftWidth, 1, _theme.Mid);
        Text.Draw(Ui, "NAME", 2, FormNameY + 1, _theme.Light, Font);
        Graphics.FillRect(Ui, 20, FormNameY, 70, 8, _theme.Dark);
        string name = _newName;
        Text.Draw(Ui, name, 22, FormNameY + 1, _theme.Light, Font);
        if ((_blink / 24) % 2 == 0)
        {
            Graphics.FillRect(Ui, 22 + (name.Length * CharWidth), FormNameY + 1, 1, 6, _theme.Accent);
        }

        Text.Draw(Ui, "PATH", 2, FormPathY + 1, _theme.Light, Font);
        Graphics.FillRect(Ui, 20, FormPathY, 70, 8, _theme.Mid);
        string dir = _newDir;
        if (dir.Length > 16)
        {
            dir = ".." + Strings.Sub(dir, dir.Length - 15);
        }

        Text.Draw(Ui, dir, 22, FormPathY + 1, _theme.Light, Font);

        if (_newKind == ModeMap)
        {
            Button(2, FormButtonsY, 27, _newCopy ? "COPY" : "EMPTY", false);
            Button(31, FormButtonsY, 20, "OK", true);
            Button(53, FormButtonsY, 36, "CANCEL", false);
        }
        else
        {
            Button(2, FormButtonsY, 40, "OK", true);
            Button(46, FormButtonsY, 43, "CANCEL", false);
        }
    }

    private void ConfirmNew()
    {
        string name = Strings.Trim(_newName);
        if (name.Length == 0)
        {
            Status("Type a name");
            return;
        }

        string path = Join(_newDir, name + ModeExtensions[_newKind]);
        if (Workspace.Exists(path))
        {
            Status("Already exists: " + FileName(path));
            return;
        }

        if (!Workspace.Exists(_newDir))
        {
            string error = Workspace.CreateDirectory(_newDir);
            if (error.Length > 0)
            {
                Status("Cannot create the folder: " + error);
                return;
            }
        }

        if (_newKind == ModeMap)
        {
            if (!_newCopy && _image.Modified)
            {
                Status("Save the current tilemap first (or choose COPY)");
                return;
            }

            if (!_newCopy)
            {
                _image.Load(new byte[Image.Size * Image.Size]);
            }

            string previous = _path;
            _path = path;
            if (!Save())
            {
                _path = previous;
                return;
            }

            _explorerDir = Parent(path);
            _creating = false;
            SetMode(ModeMap);
            Status("Created " + FileName(path));
            return;
        }

        _creating = false;
        _rectTool = false;
        _assetPath = path;
        if (_newKind == ModeRegion)
        {
            _mode = ModeRegion;
            SelectTiles(_rectX, _rectY, _rectWidth, _rectHeight);
        }
        else
        {
            SpriteFromRect();
            if (_newKind == ModeAnim)
            {
                _keyPos.Clear();
                ResetTimeline();
                _keyTiles.Clear();
                _keyPos.Add(0);
                _keyTiles.Add(CopyTiles(_sprTiles));
                _frame = 0;
                _timelineScroll = -4;
                _animTail = 1;
            }

            SetMode(_newKind);
        }

        if (SaveAsset())
        {
            Status("Created " + FileName(path));
        }
    }

    // The sprite becomes the tiles of the rectangle (bottom row first).
    private void SpriteFromRect()
    {
        _sprWidth = _rectWidth;
        _sprHeight = _rectHeight;
        _sprTiles = new int[_rectWidth * _rectHeight];
        for (int row = 0; row < _rectHeight; row++)
        {
            for (int col = 0; col < _rectWidth; col++)
            {
                _sprTiles[(row * _rectWidth) + col] = ((_rectY + row) * TilesPerSide) + _rectX + col;
            }
        }
    }

    private static int[] CopyTiles(int[] tiles)
    {
        int[] copy = new int[tiles.Length];
        for (int i = 0; i < tiles.Length; i++)
        {
            copy[i] = tiles[i];
        }

        return copy;
    }

    // ---- open and save -----------------------------------------------------------------------------------

    private void RequestAsset(string path)
    {
        if (_assetModified && path != _assetPath && _assetPath.Length > 0)
        {
            _pendingPath = path;
            _confirmAsset = true;
            _panel = PanelConfirm;
            return;
        }

        OpenAsset(path);
    }

    private void OpenAsset(string path)
    {
        int[]? data = Assets.Load(path);
        if (data is null)
        {
            Status("Cannot open: " + Assets.Error());
            return;
        }

        string tilemap = Assets.Tilemap();
        if (!UseTilemap(tilemap, path))
        {
            return;
        }

        string lower = Strings.ToLower(path);
        _creating = false;
        _assetPath = path;
        if (Strings.EndsWith(lower, ".region"))
        {
            _mode = ModeRegion;
            SelectTiles(data[0], data[1], data[2], data[3]);
            SetMode(ModeRegion);
        }
        else
        {
            _sprWidth = data[0];
            _sprHeight = data[1];
            _sprTiles = new int[_sprWidth * _sprHeight];
            for (int i = 0; i < _sprTiles.Length; i++)
            {
                _sprTiles[i] = data[2 + i];
            }

            if (Strings.EndsWith(lower, ".anim"))
            {
                LoadKeyframes(data, 2 + _sprTiles.Length);
                SetMode(ModeAnim);
            }
            else
            {
                SetMode(ModeSprite);
            }
        }

        _assetModified = false;
        Status("Opened " + FileName(path));
    }

    // Opens the tilemap an asset refers to, if it is not the one being edited.
    private bool UseTilemap(string name, string assetPath)
    {
        if (name.Length == 0 || (_path.Length > 0 && TilemapName() == name))
        {
            return true;
        }

        string project = ProjectOf(assetPath);
        string candidate = project.Length > 0 ? project + "/tilemaps/" + name + ".png" : Join(Parent(assetPath), name + ".png");
        if (!Workspace.Exists(candidate))
        {
            Status("Tilemap " + name + " not found: showing " + TilemapName());
            return true;
        }

        if (_image.Modified)
        {
            Status("Save " + FileName(_path) + " first: this file uses " + name);
            return false;
        }

        OpenImage(candidate);
        return true;
    }

    private void LoadKeyframes(int[] data, int start)
    {
        _keyPos.Clear();
        ResetTimeline();
        _keyTiles.Clear();
        int count = data[start];
        int p = start + 1;
        int position = 0;
        int[] state = CopyTiles(_sprTiles);
        for (int f = 0; f < count; f++)
        {
            int duration = data[p];
            int swaps = data[p + 1];
            p += 2;
            state = CopyTiles(state);
            for (int s = 0; s < swaps; s++)
            {
                int index = data[p];
                if (index >= 0 && index < state.Length)
                {
                    state[index] = data[p + 1];
                }

                p += 2;
            }

            _keyPos.Add(position);
            _keyTiles.Add(state);
            position += duration;
            _animTail = duration;
        }

        _frame = 0;
        _timelineScroll = -4;
    }

    // Ctrl+S and the SAVE button: the tilemap if changed, and the asset of the current mode.
    private bool SaveAll()
    {
        if (_mode != ModeMap && _assetPath.Length > 0)
        {
            return SaveAsset();
        }

        return Save();
    }

    private bool SaveAsset()
    {
        if (_image.Modified && !Save())
        {
            return false;
        }

        string error = "";
        string tilemap = TilemapName();
        string lower = Strings.ToLower(_assetPath);
        if (Strings.EndsWith(lower, ".region"))
        {
            error = Assets.SaveRegion(_assetPath, tilemap, _selTileX, _selTileY, _selTileWidth, _selTileHeight);
        }
        else if (Strings.EndsWith(lower, ".sprite"))
        {
            error = Assets.SaveSprite(_assetPath, tilemap, _sprWidth, _sprTiles);
        }
        else if (Strings.EndsWith(lower, ".anim"))
        {
            error = Assets.SaveAnimation(_assetPath, tilemap, _sprWidth, _sprTiles, AnimationData());
        }

        if (error.Length > 0)
        {
            Status("Save failed: " + error);
            return false;
        }

        _assetModified = false;
        Status("Saved " + FileName(_assetPath));
        return true;
    }

    // Frames for Assets.SaveAnimation: count, then per keyframe its duration and the full tile state.
    private int[] AnimationData()
    {
        int count = _keyPos.Count;
        int tiles = _sprTiles.Length;
        int[] data = new int[1 + (count * (2 + (tiles * 2)))];
        data[0] = count;
        int p = 1;
        for (int k = 0; k < count; k++)
        {
            data[p] = k < count - 1 ? _keyPos[k + 1] - _keyPos[k] : _animTail;
            data[p + 1] = tiles;
            p += 2;
            int[] state = _keyTiles[k];
            for (int i = 0; i < tiles; i++)
            {
                data[p] = i;
                data[p + 1] = state[i];
                p += 2;
            }
        }

        return data;
    }

    // ---- chooser of existing files -----------------------------------------------------------------------

    private void OpenChooser(int kind)
    {
        _chooserKind = kind;
        _chooserDir = KindFolder(kind);
        _chooser.Clear();
        _chooser.Add("+ NEW");
        string? listing = Workspace.List(_chooserDir);
        if (listing is not null && listing.Length > 0)
        {
            List<string> all = Strings.Split(listing, '\n');
            for (int i = 0; i < all.Count; i++)
            {
                string entry = all[i];
                if (Strings.EndsWith(Strings.ToLower(entry), ModeExtensions[kind]))
                {
                    _chooser.Add(entry);
                }
            }
        }

        _chooser.Add("OTHER FOLDER...");
        _chooserScroll = 0;
        _panel = PanelChooser;
    }

    // The ALL tab: the tile regions, sprites and animations of the project that use the current tilemap.
    private void OpenAllChooser()
    {
        if (_path.Length == 0)
        {
            Status("Open a tilemap first: ALL lists what uses it");
            return;
        }

        string tilemap = TilemapName();
        string project = ProjectOf(_path);
        _chooserKind = KindAll;
        _chooserDir = project.Length > 0 ? project : Parent(_path);
        _chooser.Clear();
        for (int kind = ModeRegion; kind <= ModeAnim; kind++)
        {
            string folder = KindFolder(kind);
            string? listing = Workspace.List(folder);
            if (listing is null || listing.Length == 0)
            {
                continue;
            }

            List<string> all = Strings.Split(listing, '\n');
            for (int i = 0; i < all.Count; i++)
            {
                string entry = all[i];
                if (!Strings.EndsWith(Strings.ToLower(entry), ModeExtensions[kind]))
                {
                    continue;
                }

                int[]? data = Assets.Load(Join(folder, entry));
                if (data is not null && Assets.Tilemap() == tilemap)
                {
                    _chooser.Add(Join(folder, entry));
                }
            }
        }

        if (_chooser.Count == 0)
        {
            Status("Nothing uses " + tilemap + " yet: RGN, SPR and ANIM make new ones");
            return;
        }

        _chooserScroll = 0;
        _panel = PanelChooser;
    }

    // "RGN ground" for ".../regions/ground.region".
    private static string AllLabel(string path)
    {
        string name = FileName(path);
        string lower = Strings.ToLower(name);
        int dot = Strings.LastIndexOf(name, '.');
        string stem = dot > 0 ? Strings.Sub(name, 0, dot) : name;
        string kind = Strings.EndsWith(lower, ".region") ? "RGN " : Strings.EndsWith(lower, ".sprite") ? "SPR " : "ANIM ";
        return kind + stem;
    }

    private static int ChooserTop => 232 + Extra;

    private int ChooserRows() => (ChooserTop - ModePanelTop - 4) / LineHeight;

    private void ChooserInput(int mx, int my)
    {
        if (Input.WasKeyPressed(Key.Escape))
        {
            _panel = PanelNone;
            return;
        }

        int rows = ChooserRows();
        _chooserScroll = Clamp(_chooserScroll - Input.MouseWheel, 0, Max(0, _chooser.Count - rows));
        if (!Input.WasMouseButtonPressed(MouseButton.Left))
        {
            return;
        }

        int row = (ChooserTop - 1 - my) / LineHeight;
        int index = _chooserScroll + row;
        if (mx < 0 || mx >= LeftWidth || my >= ChooserTop || my <= ModePanelTop || index >= _chooser.Count)
        {
            _panel = PanelNone;
            return;
        }

        _panel = PanelNone;
        if (_chooserKind == KindAll)
        {
            RequestOpen(_chooser[index]);
        }
        else if (index == 0)
        {
            StartNew(_chooserKind);
        }
        else if (index == _chooser.Count - 1)
        {
            _explorerDir = Workspace.Exists(_chooserDir) ? _chooserDir : (_path.Length > 0 ? Parent(_path) : "/");
            OpenExplorer(ModeExtensions[_chooserKind]);
        }
        else
        {
            RequestOpen(Join(_chooserDir, _chooser[index]));
        }
    }

    private void DrawChooser()
    {
        Box(0, ModePanelTop + 1, LeftWidth, ToolbarY - ModePanelTop - 2);
        Text.Draw(Ui, _chooserKind == KindAll ? "ALL ON " + Strings.ToUpper(TilemapName()) : ModeNames[_chooserKind], 3, ChooserTop + 4, _theme.Accent, Font);
        int rows = ChooserRows();
        for (int r = 0; r < rows; r++)
        {
            int index = _chooserScroll + r;
            if (index >= _chooser.Count)
            {
                break;
            }

            int y = ChooserTop - ((r + 1) * LineHeight);
            string entry = _chooser[index];
            bool special = _chooserKind != KindAll && (index == 0 || index == _chooser.Count - 1);
            if (_chooserKind == KindAll)
            {
                entry = AllLabel(entry);
            }

            if (In(Input.MouseX, Input.MouseY, 1, y, LeftWidth - 2, LineHeight))
            {
                Graphics.FillRect(Ui, 1, y, LeftWidth - 2, LineHeight, _theme.Mid);
            }

            if (entry.Length > 21)
            {
                entry = Strings.Sub(entry, 0, 20) + "~";
            }

            Text.Draw(Ui, entry, 3, y + 1, special ? _theme.Accent : _theme.Light, Font);
        }
    }

    // ---- the mode panel ----------------------------------------------------------------------------------

    private void ModePanelMouse(int mx, int my, bool leftPressed, bool left, int wheel)
    {
        if (_mode == ModeAnim && In(mx, my, TimelineX, TimelineY, TimelineCells * CellWidth, TimelineHeight))
        {
            TimelinePress(mx, leftPressed, wheel);
            return;
        }

        if (InSpeedRow(mx, my) && wheel != 0)
        {
            bool shift = Input.IsKeyDown(Key.LeftShift) || Input.IsKeyDown(Key.RightShift);
            _speed = Clamp(_speed + (wheel * (shift ? 10 : 1)), 1, 1000);
            return;
        }

        if (!leftPressed)
        {
            return;
        }

        if (my >= ModeRowY && my < ModeRowY + 8)
        {
            int tab = (mx - 2) / TabStep;
            if (mx >= 2 && tab <= KindAll)
            {
                if (_creating)
                {
                    Status("Finish or cancel the new file first");
                    return;
                }

                if (tab == KindAll) OpenAllChooser();
                else OpenChooser(tab);
            }

            return;
        }

        bool toolsRow = my >= ModeToolsY && my < ModeToolsY + 8;
        if (_mode == ModeRegion && toolsRow)
        {
            if (mx >= 2 && mx < 31) _rectTool = !_rectTool;
            if (mx >= 60 && mx < 89) SaveAsset();
            if (_rectTool) RectFromSelection();
        }
        else if (_mode == ModeSprite && toolsRow)
        {
            if (mx >= 2 && mx < 31)
            {
                _rectTool = !_rectTool;
                _swapTool = false;
                if (_rectTool) RectFromSelection();
            }

            if (mx >= 33 && mx < 58)
            {
                _swapTool = !_swapTool;
                _rectTool = false;
                _swapW = 0;
                if (_swapTool) Status("Click a tile of the sprite, then a tile on the tilemap");
            }

            if (mx >= 60 && mx < 89) SaveAsset();
        }
        else if (_mode == ModeAnim)
        {
            AnimPanelClick(mx, my);
        }
    }

    private void AnimPanelClick(int mx, int my)
    {
        if (my >= TimelineBarY && my < TimelineBarY + 3)
        {
            int min = TimelineMin(), max = TimelineMax();
            _timelineScroll = min + (((mx - TimelineX) * (max - min)) / (TimelineCells * CellWidth)) - (TimelineCells / 2);
            return;
        }

        if (my >= TransportY && my < TransportY + 9)
        {
            int button = (mx - 2) / 15;
            if (mx < 2 || button > 5 || ((mx - 2) % 15) >= 13)
            {
                return;
            }

            if (button == 0) StepFrame(-1);
            if (button == 1)
            {
                _playing = false;
                _frame = 0;
            }

            if (button == 2) TogglePlay();
            if (button == 3)
            {
                _playing = false;
                _frame = LastKey();
            }

            if (button == 4) StepFrame(1);
            if (button == 5) _loop = !_loop;
            FollowFrame();
            return;
        }

        if (my >= AnimToolsY && my < AnimToolsY + 8)
        {
            if (mx >= 2 && mx < 21)
            {
                _swapTool = !_swapTool;
                _swapW = 0;
                if (_swapTool) Status("Click a tile of the sprite, then a tile on the tilemap");
            }

            if (mx >= 22 && mx < 39)
            {
                _selTool = !_selTool;
                if (_selTool) Status("Drag over frames, then drag the white handle");
            }

            if (mx >= 40 && mx < 57) DeleteKeyframe();
            if (mx >= 60 && mx < 89) SaveAsset();
        }
    }

    private void DrawModePanel()
    {
        Graphics.FillRect(Ui, 0, ModePanelTop, LeftWidth, 1, _theme.Mid);
        Graphics.FillRect(Ui, LeftWidth - 1, 0, 1, ToolbarY, _theme.Mid);
        for (int i = 0; i <= KindAll; i++)
        {
            bool on = i == KindAll ? _panel == PanelChooser && _chooserKind == KindAll : _mode == i;
            Button(2 + (i * TabStep), ModeRowY, TabWidth, ModeLabels[i], on);
        }

        string name = _mode == ModeMap ? (_path.Length > 0 ? FileName(_path) : "untitled") : FileName(_assetPath);
        bool modified = _mode == ModeMap ? _image.Modified : _assetModified;
        if (modified)
        {
            name = "*" + name;
        }

        if (name.Length > 22)
        {
            name = Strings.Sub(name, 0, 21) + "~";
        }

        Text.Draw(Ui, name, 2, AssetRowY + 1, _theme.Light, Font);

        if (_mode == ModeMap)
        {
            Text.Draw(Ui, "paint with the tools", 2, ModeToolsY + 1, _theme.Mid, Font);
            Text.Draw(Ui, "above", 2, ModeToolsY - 7, _theme.Mid, Font);
        }
        else if (_mode == ModeRegion)
        {
            Button(2, ModeToolsY, 29, "SELECT", _rectTool);
            Button(60, ModeToolsY, 29, "SAVE", false);
            int w = _selTileWidth, h = _selTileHeight, x = _selTileX, y = _selTileY;
            Text.Draw(Ui, x.ToString() + "," + y.ToString() + "  " + w.ToString() + "x" + h.ToString() + " TILES", 2, ModeToolsY - 9, _theme.Mid, Font);
        }
        else if (_mode == ModeSprite)
        {
            Button(2, ModeToolsY, 29, "SELECT", _rectTool);
            Button(33, ModeToolsY, 25, "SWAP", _swapTool);
            Button(60, ModeToolsY, 29, "SAVE", false);
            int w = _sprWidth, h = _sprHeight;
            Text.Draw(Ui, w.ToString() + "x" + h.ToString() + " TILES", 2, ModeToolsY - 9, _theme.Mid, Font);
        }
        else
        {
            DrawTimeline();
            DrawTransport();
            Button(2, AnimToolsY, 19, "SWAP", _swapTool);
            Button(22, AnimToolsY, 17, "SEL", _selTool);
            Button(40, AnimToolsY, 17, "DEL", false);
            Button(60, AnimToolsY, 29, "SAVE", false);
            int frame = _frame, end = LastKey() + _animTail - 1, keys = _keyPos.Count;
            string key = KeyAt(_frame) >= 0 ? "  KEY" : "";
            Text.Draw(Ui, "F " + frame.ToString() + "/" + end.ToString() + key, 2, FrameInfoY + 1, _theme.Light, Font);
            Text.Draw(Ui, "K" + keys.ToString(), 76, FrameInfoY + 1, _theme.Mid, Font);
            DrawSpeed();
        }
    }

    // ---- rectangle tool (four corners) --------------------------------------------------------------------

    private void RectFromSelection()
    {
        _rectX = _selTileX;
        _rectY = _selTileY;
        _rectWidth = _selTileWidth;
        _rectHeight = _selTileHeight;
        if (_mode == ModeSprite)
        {
            // The sprite's own tiles when they form a rectangle of the tilemap, else the current region.
            int first = _sprTiles[0];
            _rectX = first % TilesPerSide;
            _rectY = first / TilesPerSide;
            _rectWidth = _sprWidth;
            _rectHeight = _sprHeight;
            if (_rectX + _rectWidth > TilesPerSide || _rectY + _rectHeight > TilesPerSide)
            {
                _rectX = _selTileX;
                _rectY = _selTileY;
            }
        }

        Status("Drag a corner, or drag a new rectangle on the tilemap");
    }

    // Tilemap view clicks of the asset tools. True if handled.
    private bool AssetViewMouse(int tx, int ty, bool leftPressed, bool left)
    {
        if (_rectTool)
        {
            if (leftPressed)
            {
                int corner = CornerAt(tx, ty);
                if (corner >= 0)
                {
                    // The opposite corner stays.
                    _rectAnchorX = corner % 2 == 0 ? _rectX + _rectWidth - 1 : _rectX;
                    _rectAnchorY = corner < 2 ? _rectY + _rectHeight - 1 : _rectY;
                }
                else
                {
                    _rectAnchorX = tx / Tile;
                    _rectAnchorY = ty / Tile;
                }

                _rectDragging = true;
            }

            if (left && _rectDragging)
            {
                int cx = Clamp(tx / Tile, 0, TilesPerSide - 1), cy = Clamp(ty / Tile, 0, TilesPerSide - 1);
                _rectX = Min(cx, _rectAnchorX);
                _rectY = Min(cy, _rectAnchorY);
                _rectWidth = Abs(cx - _rectAnchorX) + 1;
                _rectHeight = Abs(cy - _rectAnchorY) + 1;
            }

            return true;
        }

        if (_swapTool && SpriteView())
        {
            if (leftPressed)
            {
                if (_swapW == 0)
                {
                    Status("First click (or drag over) tiles of the sprite in the main screen");
                }
                else
                {
                    ApplySwap(tx / Tile, ty / Tile);
                }
            }

            return true;
        }

        return false;
    }

    // Corner of the rectangle near tilemap pixel (tx, ty): 0 lower-left, 1 lower-right, 2 upper-left, 3 upper-right.
    private int CornerAt(int tx, int ty)
    {
        for (int corner = 0; corner < 4; corner++)
        {
            int cx = corner % 2 == 0 ? _rectX * Tile : ((_rectX + _rectWidth) * Tile) - 1;
            int cy = corner < 2 ? _rectY * Tile : ((_rectY + _rectHeight) * Tile) - 1;
            int near = 2 / _viewZoom;       // two screen pixels at 1×, the pixel itself from 3×
            if (Abs(tx - cx) <= near && Abs(ty - cy) <= near)
            {
                return corner;
            }
        }

        return -1;
    }

    private void FinishRectDrag()
    {
        if (!_rectDragging)
        {
            return;
        }

        _rectDragging = false;
        if (_creating || _mode == ModeRegion)
        {
            SelectTiles(_rectX, _rectY, _rectWidth, _rectHeight);
        }
        else if (_mode == ModeSprite)
        {
            SpriteFromRect();
            FitSprite();
            _swapW = 0;
            _assetModified = true;
        }
    }

    // ---- sprite preview and tile replacement --------------------------------------------------------------

    private int[] ShownTiles() => _mode == ModeAnim ? CurrentTiles() : _sprTiles;

    private void DrawSpritePreview(byte[] pixels)
    {
        DrawComposed(pixels, WorkX(), WorkY(), _zoom, _mainScrollX, _mainScrollY, MainWidth / _zoom, MainHeight / _zoom);
    }

    // The shown sprite, its content pixel (scrollX, scrollY) at (x, y), zoomed, limited to visibleWidth × visibleHeight
    // content pixels.
    private void DrawComposed(byte[] pixels, int x, int y, int zoom, int scrollX, int scrollY, int visibleWidth, int visibleHeight)
    {
        int[] tiles = ShownTiles();
        for (int i = 0; i < tiles.Length; i++)
        {
            int id = tiles[i];
            int left = ((i % _sprWidth) * Tile) - scrollX, bottom = ((i / _sprWidth) * Tile) - scrollY;
            int x0 = Max(0, -left), y0 = Max(0, -bottom);
            int x1 = Min(Tile, visibleWidth - left), y1 = Min(Tile, visibleHeight - bottom);
            if (x1 > x0 && y1 > y0)
            {
                Graphics.DrawPixels(Pixels, x + ((left + x0) * zoom), y + ((bottom + y0) * zoom), pixels, Image.Size,
                    ((id % TilesPerSide) * Tile) + x0, ((id / TilesPerSide) * Tile) + y0, x1 - x0, y1 - y0, zoom, true);
            }
        }
    }

    // SWAP in the main screen: click or drag to select a block of sprite tiles.
    private void SpriteMainMouse(int mx, int my, bool leftPressed, bool left, int wheel)
    {
        if (wheel != 0)
        {
            SetZoom(Clamp(_zoom + wheel, MinZoom, MaxZoom));
        }

        int cx = _mainScrollX + FloorDiv(mx - WorkX(), _zoom), cy = _mainScrollY + FloorDiv(my - WorkY(), _zoom);
        int col = Clamp(FloorDiv(cx, Tile), 0, _sprWidth - 1), row = Clamp(FloorDiv(cy, Tile), 0, _sprHeight - 1);
        if (leftPressed)
        {
            if (cx < 0 || cy < 0 || cx >= _sprWidth * Tile || cy >= _sprHeight * Tile)
            {
                return;
            }

            _swapAnchorX = col;
            _swapAnchorY = row;
            _swapDragging = true;
        }

        if (!left || !_swapDragging)
        {
            _swapDragging = false;
            return;
        }

        _swapX = Min(col, _swapAnchorX);
        _swapY = Min(row, _swapAnchorY);
        _swapW = Abs(col - _swapAnchorX) + 1;
        _swapH = Abs(row - _swapAnchorY) + 1;
        Status("Now click a tile on the tilemap: the block starts there");
    }

    // Replaces the selected sprite tiles with the tilemap block whose lower-left tile is (tileX, tileY).
    private void ApplySwap(int tileX, int tileY)
    {
        int[] tiles = _sprTiles;
        if (_mode == ModeAnim)
        {
            int key = KeyAt(_frame);
            if (key < 0)
            {
                key = AddKeyframe(_frame, CopyTiles(CurrentTiles()));
            }

            tiles = _keyTiles[key];
        }

        for (int j = 0; j < _swapH; j++)
        {
            for (int i = 0; i < _swapW; i++)
            {
                int x = Min(tileX + i, TilesPerSide - 1), y = Min(tileY + j, TilesPerSide - 1);
                tiles[((_swapY + j) * _sprWidth) + _swapX + i] = (y * TilesPerSide) + x;
            }
        }

        _assetModified = true;
    }

    private void DrawAssetOverlays()
    {
        if (_rectTool)
        {
            int x = ViewScreenX(_rectX * Tile), y = ViewScreenY(_rectY * Tile);
            int w = _rectWidth * Tile * _viewZoom, h = _rectHeight * Tile * _viewZoom;
            Outline(Ui, x, y, w, h, ViewX, ViewY, ViewWidth, ViewHeight, _theme.Accent);
            Handle(x, y);
            Handle(x + w - 1, y);
            Handle(x, y + h - 1);
            Handle(x + w - 1, y + h - 1);
        }

        if (!SpriteView() || !_swapTool || _swapW == 0)
        {
            return;
        }

        // The selected sprite tiles in the main screen.
        bool blink = (_blink / 10) % 2 == 0;
        int sx = WorkX() + (((_swapX * Tile) - _mainScrollX) * _zoom), sy = WorkY() + (((_swapY * Tile) - _mainScrollY) * _zoom);
        Outline(Ui, sx, sy, _swapW * Tile * _zoom, _swapH * Tile * _zoom, MainX, MainY, MainWidth, MainHeight, blink ? _theme.Accent : _theme.Light);

        // On the tilemap: the tiles they show now, and the block a click would put there.
        int[] tiles = ShownTiles();
        for (int j = 0; j < _swapH; j++)
        {
            for (int i = 0; i < _swapW; i++)
            {
                int id = tiles[((_swapY + j) * _sprWidth) + _swapX + i];
                Outline(Ui, ViewScreenX((id % TilesPerSide) * Tile) - 1, ViewScreenY((id / TilesPerSide) * Tile) - 1,
                    (Tile * _viewZoom) + 2, (Tile * _viewZoom) + 2, ViewX, ViewY, ViewWidth, ViewHeight, blink ? _theme.Accent : _theme.Dark);
            }
        }

        int mx = Input.MouseX, my = Input.MouseY;
        if (_panel == PanelNone && In(mx, my, ViewX, ViewY, ViewWidth, ViewHeight))
        {
            int tx = ViewPixelX(mx) / Tile, ty = ViewPixelY(my) / Tile;
            Outline(Ui, ViewScreenX(tx * Tile), ViewScreenY(ty * Tile), _swapW * Tile * _viewZoom, _swapH * Tile * _viewZoom,
                ViewX, ViewY, ViewWidth, ViewHeight, _theme.Light);
        }
    }

    // A corner point of the rectangle tool: 3×3 pixels.
    private void Handle(int x, int y)
    {
        for (int dy = -1; dy <= 1; dy++)
        {
            HLine(Ui, x - 1, y + dy, 3, ViewX, ViewY, ViewWidth, ViewHeight, _theme.Light);
        }
    }

    // ---- animation ---------------------------------------------------------------------------------------

    private int KeyAt(int frame)
    {
        for (int k = 0; k < _keyPos.Count; k++)
        {
            if (_keyPos[k] == frame)
            {
                return k;
            }
        }

        return -1;
    }

    private int LastKey() => _keyPos.Count > 0 ? _keyPos[_keyPos.Count - 1] : 0;

    // The tile state at the current frame: the last keyframe at or before it, or the base sprite.
    private int[] CurrentTiles()
    {
        int[] tiles = _sprTiles;
        for (int k = 0; k < _keyPos.Count; k++)
        {
            if (_keyPos[k] <= _frame)
            {
                tiles = _keyTiles[k];
            }
        }

        return tiles;
    }

    // Inserts a keyframe in order; a keyframe before frame 0 becomes frame 0 and the others shift.
    private int AddKeyframe(int frame, int[] tiles)
    {
        int index = 0;
        while (index < _keyPos.Count && _keyPos[index] < frame)
        {
            index++;
        }

        _keyPos.Insert(index, frame);
        _keyTiles.Insert(index, tiles);
        NormalizeKeys();
        return KeyAt(_frame);
    }

    private void NormalizeKeys()
    {
        if (_keyPos.Count == 0 || _keyPos[0] == 0)
        {
            return;
        }

        int shift = -_keyPos[0];
        for (int k = 0; k < _keyPos.Count; k++)
        {
            _keyPos[k] = _keyPos[k] + shift;
        }

        _frame += shift;
        _timelineScroll += shift;
    }

    private void DeleteKeyframe()
    {
        int key = KeyAt(_frame);
        if (key < 0)
        {
            Status("No keyframe at this frame");
            return;
        }

        if (_keyPos.Count == 1)
        {
            Status("An animation keeps at least one keyframe");
            return;
        }

        _keyPos.RemoveAt(key);
        _keyTiles.RemoveAt(key);
        NormalizeKeys();
        _assetModified = true;
    }

    private void StepFrame(int delta)
    {
        _playing = false;
        _frame += delta;
    }

    private void TogglePlay()
    {
        _playing = !_playing;
        _speedAccumulator = 0;
        if (_playing && (_frame < 0 || _frame > LastKey() + _animTail - 1))
        {
            _frame = 0;
        }
    }

    // Playback between the first and the last keyframe (one tick per frame).
    private void AdvancePlayback()
    {
        if (!_playing || _mode != ModeAnim)
        {
            return;
        }

        int end = LastKey() + _animTail - 1;
        int steps = PlaybackSteps();
        for (int i = 0; i < steps && _playing; i++)
        {
            _frame++;
            if (_frame > end)
            {
                if (_loop)
                {
                    _frame = 0;
                }
                else
                {
                    _frame = end;
                    _playing = false;
                }
            }
        }

        FollowFrame();
    }

    private void FollowFrame()
    {
        if (_frame < _timelineScroll) _timelineScroll = _frame;
        if (_frame >= _timelineScroll + TimelineCells) _timelineScroll = _frame - TimelineCells + 1;
    }

    private int TimelineMin() => Min(-16, _timelineScroll);

    private int TimelineMax() => Max(Max(LastKey() + 32, 64), _timelineScroll + TimelineCells);

    private void DrawTimeline()
    {
        Graphics.FillRect(Ui, TimelineX, TimelineY, TimelineCells * CellWidth, TimelineHeight, _theme.Dark);
        int end = LastKey() + _animTail - 1;
        for (int c = 0; c < TimelineCells; c++)
        {
            int f = _timelineScroll + c;
            int x = TimelineX + (c * CellWidth);
            if (f >= 0 && f <= end)
            {
                Graphics.FillRect(Ui, x, TimelineY + 1, CellWidth, 1, _theme.Mid);      // the played range
            }

            if (f == 0)
            {
                Graphics.FillRect(Ui, x, TimelineY, 1, TimelineHeight, _theme.Mid);
            }
            else if (f % 10 == 0)
            {
                Graphics.FillRect(Ui, x, TimelineY + TimelineHeight - 3, 1, 3, _theme.Mid);
            }
            else if (f % 5 == 0)
            {
                Graphics.FillRect(Ui, x, TimelineY + TimelineHeight - 2, 1, 2, _theme.Mid);
            }

            if (KeyAt(f) >= 0)
            {
                Graphics.FillRect(Ui, x + 1, TimelineY + 3, 2, 5, _theme.Accent);
                Graphics.FillRect(Ui, x, TimelineY + 4, 4, 3, _theme.Accent);
            }

            if (f == _frame)
            {
                Outline(Ui, x, TimelineY, CellWidth, TimelineHeight, TimelineX, TimelineY, TimelineCells * CellWidth, TimelineHeight, _theme.Light);
            }
        }

        // Scrollbar under the timeline.
        int min = TimelineMin(), max = TimelineMax();
        int length = TimelineCells * CellWidth;
        Graphics.FillRect(Ui, TimelineX, TimelineBarY, length, 3, _theme.Dark);
        int thumb = Max(4, (length * TimelineCells) / Max(1, max - min));
        int position = Clamp(((_timelineScroll - min) * (length - thumb)) / Max(1, max - min - TimelineCells), 0, length - thumb);
        Graphics.FillRect(Ui, TimelineX + position, TimelineBarY, thumb, 3, _theme.Mid);
        DrawRange();
    }

    private void DrawTransport()
    {
        for (int i = 0; i < 6; i++)
        {
            int x = 2 + (i * 15);
            bool on = (i == 2 && _playing) || (i == 5 && _loop);
            Graphics.FillRect(Ui, x, TransportY, 13, 9, on ? _theme.Accent : _theme.Mid);
            int ink = on ? _theme.Dark : _theme.Light;
            if (i == 5)
            {
                Text.Draw(Ui, "LP", x + 3, TransportY + 2, ink, Font);
            }
            else
            {
                string icon = TransportIcons[i == 2 && _playing ? 3 : i >= 3 ? i + 1 : i];   // the pause icon sits at 3
                DrawIcon(icon, x + 4, TransportY + 2, ink);
            }
        }
    }

    // A small icon from rows separated by spaces, top row first ('#' set).
    private static void DrawIcon(string rows, int x, int y, int color)
    {
        int row = 0, col = 0;
        int count = 1;
        for (int i = 0; i < rows.Length; i++)
        {
            if (rows[i] == ' ')
            {
                count++;
            }
        }

        for (int i = 0; i < rows.Length; i++)
        {
            char c = rows[i];
            if (c == ' ')
            {
                row++;
                col = 0;
                continue;
            }

            if (c == '#')
            {
                Graphics.FillRect(Ui, x + col, y + (count - 1 - row), 1, 1, color);
            }

            col++;
        }
    }

    // ---- tooltips ----------------------------------------------------------------------------------------

    private string AssetTooltip(int mx, int my)
    {
        if (_creating && In(mx, my, 0, PaletteY, LeftWidth, 26))
        {
            if (my >= FormNameY) return "FILE NAME (TYPE)";
            if (my >= FormPathY) return "FOLDER (CLICK TO CHOOSE)";
            if (_newKind == ModeMap && mx < 29) return _newCopy ? "COPY OF THE CURRENT TILEMAP" : "EMPTY TILEMAP";
            return "";
        }

        if (!In(mx, my, 0, 0, LeftWidth, ModePanelTop))
        {
            return "";
        }

        if (my >= ModeRowY && my < ModeRowY + 8)
        {
            int tab = (mx - 2) / TabStep;
            if (mx >= 2 && tab == KindAll) return "ALL REGIONS, SPRITES AND ANIMATIONS ON THIS TILEMAP";
            return mx >= 2 && tab < KindAll ? ModeNames[tab] + ": CHOOSE OR CREATE" : "";
        }

        bool toolsRow = my >= ModeToolsY && my < ModeToolsY + 8;
        if ((_mode == ModeRegion || _mode == ModeSprite) && toolsRow)
        {
            if (mx >= 2 && mx < 31) return "SELECT TILES (4 CORNERS)";
            if (_mode == ModeSprite && mx >= 33 && mx < 58) return "REPLACE A SPRITE TILE";
            if (mx >= 60 && mx < 89) return "SAVE (CTRL+S)";
        }

        if (_mode == ModeAnim)
        {
            if (In(mx, my, TimelineX, TimelineY, TimelineCells * CellWidth, TimelineHeight))
            {
                int frame = _timelineScroll + ((mx - TimelineX) / CellWidth);
                return "FRAME " + frame.ToString() + (KeyAt(frame) > 0 ? " (KEY: DRAG TO MOVE IT)" : KeyAt(frame) == 0 ? " (KEY)" : "");
            }

            if (InSpeedRow(mx, my)) return "PLAYBACK SPEED 1..1000% (WHEEL: 1, SHIFT: 10)";

            if (my >= TransportY && my < TransportY + 9)
            {
                int button = (mx - 2) / 15;
                return mx >= 2 && button < 6 ? TransportNames[button] : "";
            }

            if (my >= AnimToolsY && my < AnimToolsY + 8)
            {
                if (mx >= 2 && mx < 21) return "REPLACE A TILE (NEW KEYFRAME)";
                if (mx >= 22 && mx < 39) return "SELECT FRAMES, STRETCH BY THE HANDLE";
                if (mx >= 40 && mx < 57) return "DELETE THIS KEYFRAME";
                if (mx >= 60 && mx < 89) return "SAVE (CTRL+S)";
            }
        }

        return "";
    }
}
