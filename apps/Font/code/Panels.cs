using ZTX16;
using ZTX16.Authoring;
using ZTX16.Collections;

namespace ZTX16Font;

public sealed partial class App
{
    private const int ToolBrush = 0, ToolEraser = 1, ToolFill = 2, ToolPick = 3, ToolSelect = 4;
    private const int CanvasId = 100, ListId = 200, MapScrollId = 300;

    private int _tool = ToolBrush;
    private int _ink = Ui.Light;
    private int _paper = Ui.Back;    // the background the font is shown on
    private int _lastX, _lastY;
    private int _selX, _selY, _selW, _selH;         // selection in glyph pixels (width 0: none)
    private int _anchorX, _anchorY;
    private byte[] _clip = new byte[0];
    private int _clipW, _clipH;

    private int GlyphW() => _gw * 4;

    private int GlyphH() => _gh * 4;

    private int Zoom() => Util.Clamp(Util.Min(CanvasW / GlyphW(), CanvasH / GlyphH()), 1, 16);

    private int RowH() => Util.Clamp(GlyphH() + 3, 12, 36);

    // ---- the glyph canvas ---------------------------------------------------------------------------------------

    private void CanvasPanel()
    {
        _ui.Rect(CanvasX - 1, CanvasY - 1, CanvasW + 2, CanvasH + 2, Ui.Dark);
        int tile = _tiles[_slot];
        if (tile < 0)
        {
            _ui.Label("THIS SLOT HAS NO GLYPH", CanvasX + 14, CanvasY + 60, Ui.Soft);
            if (_ui.Button(CanvasX + 18, CanvasY + 40, 80, "GIVE IT A PLACE", false, "THE NEXT EMPTY PLACE ON THE TILEMAP (OR RIGHT CLICK THE TILEMAP)"))
            {
                GiveFreePlace();
            }

            return;
        }

        int pw = GlyphW(), ph = GlyphH(), z = Zoom();
        int cx = CanvasX + ((CanvasW - (pw * z)) / 2), cy = CanvasY + ((CanvasH - (ph * z)) / 2);
        int x0 = (tile % 64) * 4, y0 = (tile / 64) * 4;
        _ui.Rect(cx, cy, pw * z, ph * z, _paper);
        Graphics.DrawPixels(Ui.Layer, cx, cy, _mono, 256, x0, y0, pw, ph, z, true);
        if (z >= 4)
        {
            for (int i = 1; i < pw; i++)
            {
                _ui.Rect(cx + (i * z), cy, 1, ph * z, i % 4 == 0 ? Ui.Mid : Ui.Panel);
            }

            for (int i = 1; i < ph; i++)
            {
                _ui.Rect(cx, cy + (i * z), pw * z, 1, i % 4 == 0 ? Ui.Mid : Ui.Panel);
            }
        }

        // The advance: where the next character starts.
        int ax = cx + (_adv[_slot] * z);
        if (ax >= CanvasX && ax < CanvasX + CanvasW)
        {
            _ui.Rect(ax, CanvasY, 1, CanvasH, Ui.Green);
        }

        if (_selW > 0)
        {
            _ui.Frame(cx + (_selX * z), cy + (_selY * z), _selW * z, _selH * z, Ui.Accent);
        }

        CanvasMouse(cx, cy, z, pw, ph);
        if (_ui.Inside(CanvasX, CanvasY, CanvasW, CanvasH) && _ui.Tip.Length == 0)
        {
            _ui.Tip = CanvasTip();
        }
    }

    private string CanvasTip()
    {
        string shared = SharedCount() > 0 ? "  SHARED WITH OTHER SLOTS!" : "";
        if (_tool == ToolBrush) return "BRUSH: LEFT DRAWS, RIGHT ERASES. GREEN LINE: THE ADVANCE" + shared;
        if (_tool == ToolEraser) return "ERASER: CLEARS PIXELS" + shared;
        if (_tool == ToolFill) return "FILL: LEFT FILLS WITH INK, RIGHT WITH NOTHING" + shared;
        if (_tool == ToolPick) return "PICK: CLICK A PIXEL TO TAKE ITS COLOUR AS INK";
        return "SELECT: DRAG A RECTANGLE. RIGHT CLICK OR ESC: NONE. COPY, FLIP AND DELETE USE IT";
    }

    private int SharedCount()
    {
        int count = 0;
        for (int s = 0; s < Slots; s++)
        {
            if (s != _slot && _tiles[s] == _tiles[_slot])
            {
                count++;
            }
        }

        return count;
    }

    private void CanvasMouse(int cx, int cy, int z, int pw, int ph)
    {
        bool over = _ui.Over(cx, cy, pw * z, ph * z);
        int gx = Util.Clamp(Floor(_ui.X - cx, z), 0, pw - 1), gy = Util.Clamp(Floor(_ui.Y - cy, z), 0, ph - 1);
        if (over && (_ui.LeftHit || _ui.RightHit))
        {
            _ui.Hold(CanvasId);
            _lastX = gx;
            _lastY = gy;
            _anchorX = gx;
            _anchorY = gy;
            if (_tool == ToolPick)
            {
                int v = Px(gx, gy);
                if (v != 0)
                {
                    _ink = v;
                    RebuildMono();
                }

                _tool = ToolBrush;
                return;
            }

            if (_tool == ToolSelect)
            {
                if (_ui.RightHit)
                {
                    _selW = 0;
                    return;
                }

                _selX = gx;
                _selY = gy;
                _selW = 1;
                _selH = 1;
                return;
            }

            PushUndo();
            int value = _ui.RightHit || _tool == ToolEraser ? 0 : _ink;
            if (_tool == ToolFill)
            {
                Fill(gx, gy, value);
                return;
            }

            SetPx(gx, gy, value);
            return;
        }

        if (!_ui.Held(CanvasId))
        {
            return;
        }

        if (_tool == ToolSelect && _ui.Left)
        {
            _selX = Util.Min(_anchorX, gx);
            _selY = Util.Min(_anchorY, gy);
            _selW = Util.Max(_anchorX, gx) - _selX + 1;
            _selH = Util.Max(_anchorY, gy) - _selY + 1;
            return;
        }

        if (_tool == ToolBrush || _tool == ToolEraser)
        {
            int value = _ui.Right || _tool == ToolEraser ? 0 : _ink;
            StrokeTo(gx, gy, value);
        }
    }

    // A line from the last brush point, so that fast strokes have no gaps.
    private void StrokeTo(int gx, int gy, int value)
    {
        int dx = gx - _lastX, dy = gy - _lastY;
        int steps = Util.Max(dx < 0 ? -dx : dx, dy < 0 ? -dy : dy);
        for (int i = 1; i <= steps; i++)
        {
            SetPx(_lastX + (dx * i / steps), _lastY + (dy * i / steps), value);
        }

        SetPx(gx, gy, value);
        _lastX = gx;
        _lastY = gy;
    }

    private static int Floor(int a, int b) => a >= 0 ? a / b : -(((-a) + b - 1) / b);

    private int Index(int gx, int gy)
    {
        int tile = _tiles[_slot];
        return ((((tile / 64) * 4) + gy) * 256) + ((tile % 64) * 4) + gx;
    }

    private int Px(int gx, int gy) => _pixels[Index(gx, gy)];

    private void SetPx(int gx, int gy, int value)
    {
        if (gx < 0 || gy < 0 || gx >= GlyphW() || gy >= GlyphH() || _tiles[_slot] < 0)
        {
            return;
        }

        int i = Index(gx, gy);
        _pixels[i] = (byte)value;
        _mono[i] = value != 0 ? (byte)_ink : (byte)0;
        _dirty = true;
    }

    private void Fill(int gx, int gy, int value)
    {
        int target = Px(gx, gy);
        if (target == value)
        {
            return;
        }

        int pw = GlyphW(), ph = GlyphH();
        int[] stack = new int[(pw * ph * 4) + 4];
        int top = 0;
        stack[top++] = (gy * pw) + gx;
        while (top > 0)
        {
            int at = stack[--top], x = at % pw, y = at / pw;
            if (Px(x, y) != target)
            {
                continue;
            }

            SetPx(x, y, value);
            if (x > 0) stack[top++] = at - 1;
            if (x < pw - 1) stack[top++] = at + 1;
            if (y > 0) stack[top++] = at - pw;
            if (y < ph - 1) stack[top++] = at + pw;
        }
    }

    // The area the actions work on: the selection, or the whole glyph.
    private void Area(out int x, out int y, out int w, out int h)
    {
        if (_selW > 0)
        {
            x = _selX;
            y = _selY;
            w = _selW;
            h = _selH;
            return;
        }

        x = 0;
        y = 0;
        w = GlyphW();
        h = GlyphH();
    }

    private void Flip(bool horizontal)
    {
        if (_tiles[_slot] < 0) return;
        int x, y, w, h;
        Area(out x, out y, out w, out h);
        PushUndo();
        if (horizontal)
        {
            for (int j = 0; j < h; j++)
            {
                for (int i = 0; i < w / 2; i++)
                {
                    int a = Px(x + i, y + j);
                    SetPx(x + i, y + j, Px(x + w - 1 - i, y + j));
                    SetPx(x + w - 1 - i, y + j, a);
                }
            }
        }
        else
        {
            for (int j = 0; j < h / 2; j++)
            {
                for (int i = 0; i < w; i++)
                {
                    int a = Px(x + i, y + j);
                    SetPx(x + i, y + j, Px(x + i, y + h - 1 - j));
                    SetPx(x + i, y + h - 1 - j, a);
                }
            }
        }
    }

    private void ClearArea()
    {
        if (_tiles[_slot] < 0) return;
        int x, y, w, h;
        Area(out x, out y, out w, out h);
        PushUndo();
        for (int j = 0; j < h; j++)
        {
            for (int i = 0; i < w; i++)
            {
                SetPx(x + i, y + j, 0);
            }
        }
    }

    private void CopyGlyph()
    {
        if (_tiles[_slot] < 0) return;
        int x, y, w, h;
        Area(out x, out y, out w, out h);
        _clip = new byte[w * h];
        _clipW = w;
        _clipH = h;
        for (int j = 0; j < h; j++)
        {
            for (int i = 0; i < w; i++)
            {
                _clip[(j * w) + i] = (byte)Px(x + i, y + j);
            }
        }

        Status("Copied " + w.ToString() + "x" + h.ToString() + " pixels");
    }

    private void PasteGlyph()
    {
        if (_tiles[_slot] < 0 || _clipW == 0) return;
        int x = _selW > 0 ? _selX : 0, y = _selW > 0 ? _selY : 0;
        PushUndo();
        for (int j = 0; j < _clipH; j++)
        {
            for (int i = 0; i < _clipW; i++)
            {
                SetPx(x + i, y + j, _clip[(j * _clipW) + i]);
            }
        }

        Status("Pasted");
    }

    // The first glyph-sized place on the tilemap that no slot uses and that has no pixels, from the top left.
    private void GiveFreePlace()
    {
        for (int band = 0; band + _gh <= 64; band += _gh)
        {
            int row = 64 - band - _gh;
            for (int col = 0; col + _gw <= 64; col += _gw)
            {
                if (PlaceFree(col, row))
                {
                    PushUndo();
                    _tiles[_slot] = (row * 64) + col;
                    _dirty = true;
                    ShowOnMap();
                    return;
                }
            }
        }

        Status("The tilemap has no empty place left for a glyph");
    }

    private bool PlaceFree(int col, int row)
    {
        for (int s = 0; s < Slots; s++)
        {
            int t = _tiles[s];
            if (t >= 0)
            {
                int c = t % 64, r = t / 64;
                if (c < col + _gw && col < c + _gw && r < row + _gh && row < r + _gh)
                {
                    return false;
                }
            }
        }

        for (int y = row * 4; y < (row + _gh) * 4; y++)
        {
            for (int x = col * 4; x < (col + _gw) * 4; x++)
            {
                if (_pixels[(y * 256) + x] != 0)
                {
                    return false;
                }
            }
        }

        return true;
    }

    // ---- properties and tools ----------------------------------------------------------------------------------

    private void PropsRow()
    {
        int adv = _adv[_slot];
        _ui.Label("ADV", CanvasX, PropsY + 1, Ui.Soft);
        int next = _ui.Stepper(CanvasX + 13, PropsY, 32, adv.ToString(), adv, 0, 255, "ADVANCE: PIXELS FROM THIS CHARACTER TO THE NEXT (THE GREEN LINE)");
        if (next != adv)
        {
            PushUndo();
            _adv[_slot] = next;
            _dirty = true;
        }

        int fx = CanvasX + 48, fw = 30;
        if (_slot < FirstCustom)
        {
            _ui.Rect(fx, PropsY, fw, 9, Ui.Dark);
            _ui.Label(SlotName(_slot), fx + 3, PropsY + 1, Ui.Soft, fw - 2);
            if (_ui.Over(fx, PropsY, fw, 9))
            {
                _ui.Tip = "SLOTS 0-127 ARE ASCII: THEIR CHARACTER IS FIXED";
            }
        }
        else
        {
            int point = _uni[_slot - FirstCustom];
            bool over = _ui.Over(fx, PropsY, fw, 9);
            _ui.Rect(fx, PropsY, fw, 9, _assigning ? Ui.Back : over ? Ui.Mid : Ui.Dark);
            if (_assigning)
            {
                _ui.Frame(fx, PropsY, fw, 9, Ui.Accent);
                _ui.Label((_blink / 15) % 2 == 0 ? "TYPE" : "", fx + 3, PropsY + 1, Ui.Accent);
            }
            else
            {
                _ui.Label(point != 0 ? Util.CodeName(point) : "CHAR", fx + 2, PropsY + 1, point != 0 ? Ui.Light : Ui.Accent);
            }

            if (over)
            {
                _ui.Tip = "THE UNICODE CHARACTER THIS SLOT DRAWS: CLICK, THEN TYPE IT. RIGHT CLICK: UNMAP";
                if (_ui.LeftHit)
                {
                    _assigning = true;
                    _typing = false;
                }
                else if (_ui.RightHit && point != 0)
                {
                    PushUndo();
                    _uni[_slot - FirstCustom] = 0;
                    _dirty = true;
                }
            }
        }

        KeyField(CanvasX + 79, 22);

        // The ink (the colour every glyph on the screen is shown in, and the brush's) and the paper behind them.
        int sx = CanvasX + 103;
        _ui.Rect(sx, PropsY, 7, 9, _ink);
        _ui.Frame(sx, PropsY, 7, 9, Ui.Light);
        if (_ui.Over(sx, PropsY, 7, 9))
        {
            _ui.Tip = "INK: THE COLOUR OF THE FONT ON THE SCREEN. CLICK NEXT, RIGHT CLICK PREVIOUS";
            int ink = _ink;
            if (_ui.LeftHit) ink = ink >= 31 ? 1 : ink + 1;
            if (_ui.RightHit) ink = ink <= 1 ? 31 : ink - 1;
            if (ink != _ink)
            {
                _ink = ink;
                RebuildMono();
            }
        }

        int bx = sx + 8;
        _ui.Rect(bx, PropsY, 7, 9, _paper);
        _ui.Frame(bx, PropsY, 7, 9, Ui.Mid);
        if (_ui.Over(bx, PropsY, 7, 9))
        {
            _ui.Tip = "PAPER: THE BACKGROUND OF THE FONT ON THE SCREEN. CLICK NEXT, RIGHT CLICK PREVIOUS";
            if (_ui.LeftHit) _paper = _paper >= 31 ? 0 : _paper + 1;
            if (_ui.RightHit) _paper = _paper <= 0 ? 31 : _paper - 1;
        }
    }

    // 7x7 pictures of the tools, top row first ('#' drawn), as in the graphics editor.
    private static readonly string[] IconArt =
    {
        ".....## ....### ...###. ..###.. .###... ##..... #......",   // brush
        "....... ..####. .#..##. #..###. ####.#. #..##.. ####...",   // eraser
        "..#.... .#.#... #...#.. #####.# .###..# ..#...# .......",   // fill
        ".....## ....### ...###. ..#.#.. .#.#... #.#.... ##.....",   // pipette
        "###.### #.....# ....... #.....# ....... #.....# ###.###",   // select
        "...#... .#.#.#. ##.#.## ###.### ##.#.## .#.#.#. ...#...",   // flip horizontally
        "...#... .#####. ..###.. ####### ..###.. .#####. ...#...",   // flip vertically
        "####... #..#... #..#### ####..# ...#..# ...#### .......",   // copy
        ".##.##. #.###.# #.....# #.###.# #.....# #.###.# #######",   // paste
    };

    private byte[][] _iconLight = new byte[0][];
    private byte[][] _iconDark = new byte[0][];

    private void BuildIcons()
    {
        _iconLight = new byte[IconArt.Length][];
        _iconDark = new byte[IconArt.Length][];
        for (int i = 0; i < IconArt.Length; i++)
        {
            _iconLight[i] = IconPixels(i, Ui.Light);
            _iconDark[i] = IconPixels(i, Ui.Back);
        }
    }

    // An icon's 7x7 pixels in one colour (rows from the bottom).
    private static byte[] IconPixels(int icon, int color)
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

    // A tool button with a picture.
    private bool IconButton(int x, int y, int icon, bool on, string tip)
    {
        bool over = _ui.Over(x, y, 12, 9);
        if (over)
        {
            _ui.Tip = tip;
        }

        _ui.Rect(x, y, 12, 9, on ? Ui.Accent : over ? Ui.Soft : Ui.Mid);
        Graphics.DrawPixels(Ui.Layer, x + 3, y + 1, on || over ? _iconDark[icon] : _iconLight[icon], 7, 0, 0, 7, 7, 1, true);
        return over && _ui.LeftHit;
    }

    private void ToolsRow()
    {
        if (_iconLight.Length == 0)
        {
            BuildIcons();
        }

        int x = CanvasX, y = ToolsY;
        if (IconButton(x, y, 0, _tool == ToolBrush, "BRUSH: LEFT DRAWS, RIGHT ERASES (B)")) _tool = ToolBrush;
        if (IconButton(x + 13, y, 1, _tool == ToolEraser, "ERASER (E)")) _tool = ToolEraser;
        if (IconButton(x + 26, y, 2, _tool == ToolFill, "FILL (F)")) _tool = ToolFill;
        if (IconButton(x + 39, y, 3, _tool == ToolPick, "PIPETTE: PICK THE INK FROM THE GLYPH (I)")) _tool = ToolPick;
        if (IconButton(x + 52, y, 4, _tool == ToolSelect, "SELECT A RECTANGLE (S)")) _tool = ToolSelect;
        if (IconButton(x + 65, y, 5, false, "FLIP THE SELECTION OR THE GLYPH LEFT-RIGHT (H)")) Flip(true);
        if (IconButton(x + 78, y, 6, false, "FLIP THE SELECTION OR THE GLYPH UP-DOWN (V)")) Flip(false);
        if (IconButton(x + 91, y, 7, false, "COPY THE SELECTION OR THE GLYPH (CTRL+C)")) CopyGlyph();
        if (IconButton(x + 104, y, 8, false, "PASTE AT THE SELECTION OR THE GLYPH'S CORNER (CTRL+V)")) PasteGlyph();
    }

    // ---- choosing a glyph for a slot ----------------------------------------------------------------------------

    // The glyph index of a tile: glyph cells counted from the top-left corner of the tilemap, left to right, then
    // down (-1 when the glyph is not on a cell, i.e. placed with Shift on any tile).
    private int GlyphIndex(int tile)
    {
        int col = tile % 64, row = tile / 64;
        if (tile < 0 || col % _gw != 0 || (64 - row) % _gh != 0)
        {
            return -1;
        }

        return ((((64 - row) / _gh) - 1) * (64 / _gw)) + (col / _gw);
    }

    // The tile of a glyph index (-1 when it is outside the tilemap).
    private int GlyphTile(int index)
    {
        int perRow = 64 / _gw, row = 64 - (((index / perRow) + 1) * _gh);
        return index < 0 || row < 0 ? -1 : (row * 64) + ((index % perRow) * _gw);
    }

    private string GlyphLabel(int tile)
    {
        int index = GlyphIndex(tile);
        return tile < 0 ? "NO GLYPH" : index >= 0 ? "G" + index.ToString() : "T" + tile.ToString();
    }

    // The bar above the list: the selected slot's glyph and the CHOOSE GLYPH button.
    private void ListHead()
    {
        int y = ListHeadY;
        if (_ui.Button(ListX, y, 58, "CHOOSE GLYPH", _choosing, "GIVE THIS SLOT ANY GLYPH (ALSO A SHARED ONE): TYPE ITS NUMBER OR CLICK THE TILEMAP"))
        {
            _choosing = !_choosing;
            _chooseText = "";
            _assigning = false;
            _typing = false;
        }

        if (_choosing)
        {
            _ui.Rect(ListX + 60, y, ListW - 54, 9, Ui.Back);
            _ui.Frame(ListX + 60, y, ListW - 54, 9, Ui.Accent);
            _ui.Label("G" + _chooseText + ((_blink / 15) % 2 == 0 ? "_" : ""), ListX + 63, y + 1, Ui.Accent);
            return;
        }

        int shared = SharedCount(), tile = _tiles[_slot];
        string text = GlyphLabel(tile);
        if (shared > 0 && tile >= 0)
        {
            text = text + " +" + shared.ToString();
        }

        _ui.Label(text, ListX + 62, y + 1, tile < 0 ? Ui.Mid : Ui.Light, ListW - 56);
        if (_ui.Over(ListX + 60, y, ListW - 54, 9))
        {
            _ui.Tip = shared > 0 ? "THE SLOT'S GLYPH NUMBER; " + shared.ToString() + " OTHER SLOTS USE THE SAME GLYPH" : "THE SLOT'S GLYPH NUMBER (CELLS FROM THE TOP LEFT OF THE TILEMAP)";
        }
    }

    private void ChooseKeys(string typed)
    {
        for (int i = 0; i < typed.Length; i++)
        {
            if (typed[i] >= '0' && typed[i] <= '9' && _chooseText.Length < 4)
            {
                _chooseText = _chooseText + Strings.Sub(typed, i, 1);
            }
        }

        if (Input.WasKeyTyped(Key.Backspace) && _chooseText.Length > 0)
        {
            _chooseText = Strings.Sub(_chooseText, 0, _chooseText.Length - 1);
        }

        if (Input.WasKeyPressed(Key.Escape))
        {
            _choosing = false;
            return;
        }

        int index;
        if ((Input.WasKeyPressed(Key.Enter) || Input.WasKeyPressed(Key.KeypadEnter)) && Strings.TryParseInt(_chooseText, out index))
        {
            int tile = GlyphTile(index);
            if (tile < 0)
            {
                Status("There is no glyph " + index.ToString() + " on the tilemap");
                return;
            }

            UseGlyph(tile);
        }
    }

    // Gives the selected slot the glyph at a tile.
    private void UseGlyph(int tile)
    {
        PushUndo();
        _tiles[_slot] = tile;
        _dirty = true;
        _selW = 0;
        _choosing = false;
        int shared = SharedCount();
        string label = GlyphLabel(tile);
        Status(shared > 0 ? "Glyph " + label + " is now used by this slot and " + shared.ToString() + " more" : "This slot now uses glyph " + label);
    }

    // ---- the glyph list -----------------------------------------------------------------------------------------

    private string SlotName(int slot)
    {
        if (slot == 9) return "TAB";
        if (slot == 32) return "SPACE";
        if (slot > 32 && slot < 127) return Strings.Sub(Ascii, slot - 32, 1);
        if (slot >= FirstCustom)
        {
            int point = _uni[slot - FirstCustom];
            return point != 0 ? Util.CodeName(point) : "UNMAPPED";
        }

        return "";
    }

    private void ListPanel()
    {
        ListHead();
        _ui.Rect(ListX - 1, ListY - 1, ListW + 8, ListH + 2, Ui.Dark);
        int rowH = RowH(), visible = ListH / rowH;
        if (_ui.Inside(ListX, ListY, ListW + 6, ListH) && _ui.Wheel != 0)
        {
            _listScroll -= _ui.Wheel * 3;
        }

        _listScroll = _ui.VScroll(ListId, ListX + ListW + 1, ListY, ListH, _listScroll, visible, _entries.Length);
        int top = ListY + ListH;
        int pw = Util.Min(GlyphW(), 24), ph = Util.Min(GlyphH(), rowH - 2);
        for (int k = 0; k < visible && _listScroll + k < _entries.Length; k++)
        {
            int slot = _entries[_listScroll + k], y = top - ((k + 1) * rowH);
            bool selected = slot == _slot, over = _ui.Over(ListX, y, ListW, rowH);
            if (selected || over)
            {
                _ui.Rect(ListX, y, ListW, rowH, selected ? Ui.Mid : Ui.Panel);
            }

            int tile = _tiles[slot];
            if (tile >= 0)
            {
                _ui.Rect(ListX + 2, y + 1, pw, ph, _paper);
                Graphics.DrawPixels(Ui.Layer, ListX + 2, y + 1, _mono, 256, (tile % 64) * 4, (tile / 64) * 4, pw, ph, 1, true);
            }

            int ty = y + ((rowH - 7) / 2);
            _ui.Label(slot.ToString(), ListX + 28, ty, Ui.Soft);
            string name = SlotName(slot);
            bool unmapped = slot >= FirstCustom && _uni[slot - FirstCustom] == 0;
            _ui.Label(name, ListX + 44, ty, selected ? Ui.Accent : unmapped ? Ui.Mid : Ui.Light);
            _ui.Label(GlyphLabel(tile), ListX + 80, ty, tile < 0 ? Ui.Mid : Ui.Soft);

            if (over)
            {
                _ui.Tip = "SLOT " + slot.ToString() + ": CLICK TO EDIT ITS GLYPH. UP/DOWN MOVE THROUGH THE LIST";
                if (_ui.LeftHit)
                {
                    SelectSlot(slot);
                }
            }
        }
    }

    // ---- the tilemap ----------------------------------------------------------------------------------------

    private int MapBottom() => 256 - MapH - _mapScroll;

    // Scrolls the tilemap so that the selected glyph is visible.
    private void ShowOnMap()
    {
        int tile = _tiles[_slot];
        if (tile < 0) return;
        int y0 = (tile / 64) * 4, y1 = y0 + GlyphH();
        int bottom = MapBottom();
        if (y0 < bottom) _mapScroll = 256 - MapH - y0;
        else if (y1 > bottom + MapH) _mapScroll = 256 - y1;
        _mapScroll = Util.Clamp(_mapScroll, 0, 256 - MapH);
    }

    private void MapPanel()
    {
        if (_ui.Inside(MapX, MapY, MapW, MapH) && _ui.Wheel != 0)
        {
            _mapScroll -= _ui.Wheel * 8;
        }

        _mapScroll = _ui.VScroll(MapScrollId, MapX + MapW + 1, MapY, MapH, _mapScroll, MapH, 256);
        int bottom = MapBottom();
        _ui.Rect(MapX, MapY, MapW, MapH, _paper);
        Graphics.DrawPixels(Ui.Layer, MapX, MapY, _mono, 256, 0, bottom, MapW, MapH, 1, true);

        // The selected glyph's place.
        int tile = _tiles[_slot];
        if (tile >= 0)
        {
            FrameOnMap((tile % 64) * 4, ((tile / 64) * 4) - bottom, GlyphW(), GlyphH(), Ui.Accent);
        }

        if (!_ui.Over(MapX, MapY, MapW, MapH))
        {
            return;
        }

        int px = _ui.X - MapX, py = _ui.Y - MapY + bottom;
        int col, row;
        Snap(px, py, _ui.Shift, out col, out row);
        FrameOnMap(col * 4, (row * 4) - bottom, GlyphW(), GlyphH(), Ui.Light);
        int owner = OwnerAt(px, py), slotNow = _slot;
        if (_choosing)
        {
            int index = GlyphIndex((row * 64) + col);
            _ui.Tip = "CLICK: GIVE SLOT " + slotNow.ToString() + " THIS GLYPH" + (index >= 0 ? " (G" + index.ToString() + ")" : "") + ". SHIFT: ANY TILE";
            if (_ui.LeftHit)
            {
                UseGlyph((row * 64) + col);
            }

            return;
        }

        string here = owner >= 0 ? "SLOT " + owner.ToString() + " (" + SlotName(owner) + ", " + GlyphLabel(_tiles[owner]) + "). " : "";
        _ui.Tip = here + "CLICK: EDIT IT. RIGHT CLICK: PUT SLOT " + slotNow.ToString() + "'S GLYPH HERE (SHIFT: ANY TILE)";
        if (_ui.LeftHit)
        {
            if (owner >= 0) SelectSlot(owner);
            else Status("No glyph uses this place");
        }
        else if (_ui.RightHit)
        {
            PushUndo();
            _tiles[_slot] = (row * 64) + col;
            _dirty = true;
            _selW = 0;
        }
    }

    private void FrameOnMap(int x, int y, int w, int h, int color)
    {
        // Clipped to the panel.
        int x0 = Util.Max(x, 0), y0 = Util.Max(y, 0), x1 = Util.Min(x + w, MapW), y1 = Util.Min(y + h, MapH);
        if (x1 <= x0 || y1 <= y0) return;
        if (y >= 0) _ui.Rect(MapX + x0, MapY + y, x1 - x0, 1, color);
        if (y + h <= MapH) _ui.Rect(MapX + x0, MapY + y + h - 1, x1 - x0, 1, color);
        if (x >= 0) _ui.Rect(MapX + x, MapY + y0, 1, y1 - y0, color);
        if (x + w <= MapW) _ui.Rect(MapX + x + w - 1, MapY + y0, 1, y1 - y0, color);
    }

    // The glyph cell under a tilemap pixel: glyph-sized cells counted from the top-left corner (Shift: any tile).
    private void Snap(int px, int py, bool free, out int col, out int row)
    {
        col = px / 4;
        row = py / 4;
        if (!free)
        {
            col = (col / _gw) * _gw;
            int band = (63 - row) / _gh;
            row = 64 - ((band + 1) * _gh);
        }

        col = Util.Clamp(col, 0, 64 - _gw);
        row = Util.Clamp(row, 0, 64 - _gh);
    }

    // The slot whose glyph covers a tilemap pixel (the selected one first), or -1.
    private int OwnerAt(int px, int py)
    {
        if (Covers(_slot, px, py)) return _slot;
        for (int i = 0; i < _entries.Length; i++)
        {
            if (Covers(_entries[i], px, py))
            {
                return _entries[i];
            }
        }

        return -1;
    }

    private bool Covers(int slot, int px, int py)
    {
        int t = _tiles[slot];
        if (t < 0) return false;
        int x = (t % 64) * 4, y = (t / 64) * 4;
        return px >= x && py >= y && px < x + GlyphW() && py < y + GlyphH();
    }

    // ---- the preview ----------------------------------------------------------------------------------------

    private void PreviewPanel()
    {
        bool over = _ui.Over(PreviewX, PreviewY, PreviewW, PreviewH);
        _ui.Rect(PreviewX, PreviewY, PreviewW, PreviewH, _paper);
        _ui.Frame(PreviewX, PreviewY, PreviewW, PreviewH, _typing ? Ui.Accent : over ? Ui.Mid : Ui.Dark);
        if (_ui.Button(PreviewX + PreviewW - 15, PreviewY + PreviewH - 10, 14, _previewScale == 1 ? "X1" : "X2", false, "PREVIEW SIZE"))
        {
            _previewScale = 3 - _previewScale;
        }
        else if (over && _ui.LeftHit)
        {
            _typing = true;
            _assigning = false;
        }
        else if (_ui.LeftHit && _typing)
        {
            _typing = false;
        }

        if (over && _ui.Tip.Length == 0)
        {
            _ui.Tip = "TEXT PREVIEW WITH THIS FONT: CLICK AND TYPE. UNMAPPED CHARACTERS: RED UNDERLINE";
        }

        // The alternative layout is on: what is typed comes from the font's keyboard layout.
        if (Input.IsAlternativeLayout())
        {
            _ui.Rect(PreviewX + PreviewW - 15, PreviewY + PreviewH - 20, 14, 9, Ui.Accent);
            _ui.Label("ALT", PreviewX + PreviewW - 14, PreviewY + PreviewH - 19, Ui.Back);
            if (_ui.Over(PreviewX + PreviewW - 15, PreviewY + PreviewH - 20, 14, 9))
            {
                _ui.Tip = "THE ALTERNATIVE KEYBOARD LAYOUT IS ON (LEFT ALT+SHIFT SWITCHES IT)";
            }
        }

        // A click in the text puts the caret there; the wheel scrolls; the view follows the caret after keys.
        if (over && _ui.LeftHit && _typing && _ui.X < PreviewX + PreviewW - 16)
        {
            int lineH = Util.Max(1, _line) * _previewScale;
            int clickLine = _sampleTop + ((PreviewY + PreviewH - 2 - _ui.Y) / lineH);
            _caret = LayOutSample(false, _ui.X - (PreviewX + 3), clickLine);
        }

        LayOutSample(false, -1, -1);
        int rows = SampleRows();
        if (over && _ui.Wheel != 0)
        {
            _sampleTop -= _ui.Wheel;
            _followCaret = false;
        }

        if (_followCaret)
        {
            if (_caretLine < _sampleTop) _sampleTop = _caretLine;
            if (_caretLine >= _sampleTop + rows) _sampleTop = _caretLine - rows + 1;
            _followCaret = false;
        }

        _sampleTop = Util.Clamp(_sampleTop, 0, Util.Max(0, _sampleLines - rows));
        int missing = LayOutSample(true, -1, -1);
        // How many characters the font does not map, under the size button.
        if (missing > 0)
        {
            string text = missing.ToString();
            _ui.Label(text, PreviewX + PreviewW - 8 - (text.Length * 4), PreviewY + 3, 7);
            if (_ui.Over(PreviewX + PreviewW - 18, PreviewY, 18, 12))
            {
                _ui.Tip = text + " CHARACTERS OF THE TEXT ARE NOT IN THIS FONT: THEY SHOW AS ? (UNDERLINED RED)";
            }
        }
    }

    // Lays the sample out the way the text renderer does (advances, line height, wrapping at the panel's width).
    // With draw, it draws the lines from _sampleTop down in one colour, and the caret while typing. It always finds
    // the caret's line (_caretLine, _caretX) and the number of lines (_sampleLines); with a click line (>= 0) it
    // returns the text index the click puts the caret at, else the number of characters the font does not map.
    private int LayOutSample(bool draw, int clickX, int clickLine)
    {
        int s = _previewScale, left = PreviewX + 3, width = PreviewW - 22;
        int top = PreviewY + PreviewH - 2, pw = GlyphW(), ph = GlyphH(), lineH = Util.Max(1, _line) * s;
        int penX = 0, line = 0, missing = 0, hit = -1, lineEnd = -1;
        bool wrapped = false;
        _caretLine = 0;
        _caretX = 0;
        for (int i = 0; i < _sample.Length; i++)
        {
            int previous = i > 0 ? _sample[i - 1] : 10;
            int start = i;
            int point = NextPoint(_sample, ref i);
            if (point == 10)
            {
                if (start == _caret)
                {
                    _caretLine = line;
                    _caretX = penX;
                }

                if (line == clickLine && hit < 0)
                {
                    hit = start;
                }

                line++;
                penX = 0;
                wrapped = false;
                continue;
            }

            int slot = SlotOf(point);
            bool unmapped = slot < 0;
            if (unmapped)
            {
                slot = MissingSlot;
                missing++;
            }

            // Wrapping as the renderer's word wrap does: a word that does not fit starts a new line, spaces at the
            // start of a wrapped line are dropped, a word longer than the line is split.
            bool space = point == 32 || point == 9;
            if (!space && (previous == 32 || previous == 9 || previous == 10) && penX > 0 && (penX + WordWidth(start)) * s > width)
            {
                line++;
                penX = 0;
                wrapped = true;
            }

            int adv = _adv[slot];
            bool dropped = space && penX == 0 && wrapped;
            if (!dropped && penX > 0 && (penX + adv) * s > width)
            {
                line++;
                penX = 0;
                wrapped = true;
                dropped = space;
            }

            if (start == _caret)
            {
                _caretLine = line;
                _caretX = penX;
            }

            if (line == clickLine)
            {
                if (hit < 0 && clickX < (penX * s) + ((dropped ? 0 : adv) * s / 2))
                {
                    hit = start;
                }

                lineEnd = i + 1;
            }

            if (dropped)
            {
                continue;
            }

            int y = top - ((line - _sampleTop + 1) * lineH);
            if (draw && line >= _sampleTop && y >= PreviewY + 1)
            {
                int tile = _tiles[slot];
                if (tile >= 0)
                {
                    Graphics.DrawPixels(Ui.Layer, left + (penX * s), y, _mono, 256, (tile % 64) * 4, (tile / 64) * 4, pw, Util.Min(ph, top - y), s, true);
                }

                if (unmapped)
                {
                    _ui.Rect(left + (penX * s), y - 1, Util.Max(1, adv * s), 1, 7);
                }
            }

            penX += adv;
            if (penX > 0)
            {
                wrapped = false;
            }
        }

        if (_caret >= _sample.Length)
        {
            _caretLine = line;
            _caretX = penX;
        }

        _sampleLines = line + 1;
        if (draw && _typing && (_blink / 15) % 2 == 0 && _caretLine >= _sampleTop)
        {
            int y = top - ((_caretLine - _sampleTop + 1) * lineH);
            if (y >= PreviewY + 1)
            {
                _ui.Rect(left + (_caretX * s), y, 1, Util.Max(4, Util.Min(_line, ph) * s), Ui.Accent);
            }
        }

        if (clickLine >= 0)
        {
            if (hit >= 0) return hit;
            if (clickLine < line && lineEnd >= 0) return lineEnd;
            return _sample.Length;
        }

        return missing;
    }

    // How many text lines the preview shows.
    private int SampleRows() => Util.Max(1, (PreviewH - 3) / (Util.Max(1, _line) * _previewScale));

    // The code point at i; a surrogate pair moves i onto its second half.
    private static int NextPoint(string text, ref int i)
    {
        int point = text[i];
        if (point >= 0xD800 && point <= 0xDBFF && i + 1 < text.Length)
        {
            int low = text[i + 1];
            if (low >= 0xDC00 && low <= 0xDFFF)
            {
                i++;
                return 0x10000 + ((point - 0xD800) * 1024) + (low - 0xDC00);
            }
        }

        return point;
    }

    // The advance width of the word starting at i (up to a space, tab or new line).
    private int WordWidth(int i)
    {
        int width = 0;
        while (i < _sample.Length)
        {
            int point = NextPoint(_sample, ref i);
            if (point == 32 || point == 9 || point == 10)
            {
                break;
            }

            int slot = SlotOf(point);
            width += _adv[slot < 0 ? MissingSlot : slot];
            i++;
        }

        return width;
    }

    private void PreviewKeys(string typed)
    {
        _caret = Util.Clamp(_caret, 0, _sample.Length);
        int before = _caret, length = _sample.Length;
        for (int i = 0; i < typed.Length; i++)
        {
            if (typed[i] >= ' ' && _sample.Length < MaxSample)
            {
                InsertSample(Strings.Sub(typed, i, 1));
            }
        }

        if (Input.WasKeyPressed(Key.Enter) || Input.WasKeyPressed(Key.KeypadEnter))
        {
            char newline = (char)10;
            string text = newline.ToString();
            InsertSample(text);
        }

        if (Input.WasKeyTyped(Key.Backspace) && _caret > 0)
        {
            int from = PreviousPoint(_caret);
            _sample = Strings.Sub(_sample, 0, from) + Strings.Sub(_sample, _caret);
            _caret = from;
        }

        if (Input.WasKeyTyped(Key.Delete) && _caret < _sample.Length)
        {
            int to = NextPointIndex(_caret);
            _sample = Strings.Sub(_sample, 0, _caret) + Strings.Sub(_sample, to);
        }

        if (Input.WasKeyTyped(Key.Left) && _caret > 0) _caret = PreviousPoint(_caret);
        if (Input.WasKeyTyped(Key.Right) && _caret < _sample.Length) _caret = NextPointIndex(_caret);
        if (Input.WasKeyTyped(Key.Home))
        {
            while (_caret > 0 && _sample[_caret - 1] != 10) _caret--;
        }

        if (Input.WasKeyTyped(Key.End))
        {
            while (_caret < _sample.Length && _sample[_caret] != 10) _caret++;
        }

        if (Input.WasKeyPressed(Key.Escape))
        {
            _typing = false;
        }

        if (_caret != before || _sample.Length != length)
        {
            _followCaret = true;
        }
    }

    private void InsertSample(string text)
    {
        _sample = Strings.Sub(_sample, 0, _caret) + text + Strings.Sub(_sample, _caret);
        _caret += text.Length;
    }

    // The index of the code point before i (a surrogate pair counts as one).
    private int PreviousPoint(int i)
    {
        int at = i - 1;
        if (at > 0 && _sample[at] >= 0xDC00 && _sample[at] <= 0xDFFF && _sample[at - 1] >= 0xD800 && _sample[at - 1] <= 0xDBFF)
        {
            at--;
        }

        return at;
    }

    // The index after the code point at i.
    private int NextPointIndex(int i)
    {
        int at = i;
        NextPoint(_sample, ref at);
        return at + 1;
    }

    // ---- the Unicode character of a custom slot ----------------------------------------------------------------

    private void AssignKeys(string typed)
    {
        if (Input.WasKeyPressed(Key.Escape))
        {
            _assigning = false;
            return;
        }

        if (Input.WasKeyPressed(Key.Delete) || Input.WasKeyPressed(Key.Backspace))
        {
            PushUndo();
            _uni[_slot - FirstCustom] = 0;
            _dirty = true;
            _assigning = false;
            return;
        }

        if (typed.Length == 0)
        {
            return;
        }

        int point = typed[0];
        if (point >= 0xD800 && point <= 0xDBFF && typed.Length > 1)
        {
            point = 0x10000 + ((point - 0xD800) * 1024) + (typed[1] - 0xDC00);
        }

        _assigning = false;
        if (point < FirstCustom)
        {
            Status("ASCII characters keep their own slots 0-127; a custom slot takes any other character");
            return;
        }

        PushUndo();
        int other = SlotOf(point);
        if (other >= FirstCustom && other != _slot)
        {
            _uni[other - FirstCustom] = 0;
            Status(Util.CodeName(point) + " moved here from slot " + other.ToString());
        }
        else
        {
            int slotNow = _slot;
            Status("Slot " + slotNow.ToString() + " draws " + Util.CodeName(point));
        }

        _uni[_slot - FirstCustom] = point;
        _dirty = true;
    }
}
