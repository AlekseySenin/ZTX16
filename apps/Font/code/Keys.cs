using ZTX16;
using ZTX16.Authoring;
using ZTX16.Collections;

namespace ZTX16Font;

/// <summary>
/// The alternative keyboard layout that goes with the font: <c>layouts/&lt;font name&gt;.layout</c> in the project.
/// It is a separate resource of the input system; the editor only offers a menu to choose, for a character, the key
/// (and level: plain, Shift, Right Alt, Right Alt + Shift) that types it. Left Alt + Shift switches it on and off.
/// </summary>
public sealed partial class App
{
    private const int WindowKeys = 4;
    private const int KeyValues = 128, Levels = 4;
    private const int KeyW = 22, KeyH = 20;

    private static readonly string[] LevelNames = { "PLAIN", "SHIFT", "R.ALT", "R.ALT+SHIFT" };
    private static readonly string[] LevelPrefixes = { "", "S+", "A+", "AS+" };

    // The typing keys in keyboard rows, with their US labels.
    private static readonly string[] RowLabels = { "`1234567890-=", "QWERTYUIOP[]\\", "ASDFGHJKL;'", "ZXCVBNM,./" };
    private static readonly int[][] RowKeys =
    {
        new int[] { (int)Key.Grave, (int)Key.Digit1, (int)Key.Digit2, (int)Key.Digit3, (int)Key.Digit4, (int)Key.Digit5, (int)Key.Digit6, (int)Key.Digit7, (int)Key.Digit8, (int)Key.Digit9, (int)Key.Digit0, (int)Key.Minus, (int)Key.Equals },
        new int[] { (int)Key.Q, (int)Key.W, (int)Key.E, (int)Key.R, (int)Key.T, (int)Key.Y, (int)Key.U, (int)Key.I, (int)Key.O, (int)Key.P, (int)Key.LeftBracket, (int)Key.RightBracket, (int)Key.Backslash },
        new int[] { (int)Key.A, (int)Key.S, (int)Key.D, (int)Key.F, (int)Key.G, (int)Key.H, (int)Key.J, (int)Key.K, (int)Key.L, (int)Key.Semicolon, (int)Key.Apostrophe },
        new int[] { (int)Key.Z, (int)Key.X, (int)Key.C, (int)Key.V, (int)Key.B, (int)Key.N, (int)Key.M, (int)Key.Comma, (int)Key.Period, (int)Key.Slash },
    };

    private readonly int[] _layout = new int[KeyValues * Levels];     // code point per key value and level (0: none)
    private int _keyLevel;

    private string LayoutPath() => _project + "/layouts/" + Util.Stem(_fontPath) + ".layout";

    // ---- data -------------------------------------------------------------------------------------------------

    private void ClearLayout()
    {
        for (int i = 0; i < _layout.Length; i++)
        {
            _layout[i] = 0;
        }
    }

    private void LoadLayout()
    {
        ClearLayout();
        string path = LayoutPath();
        if (!Workspace.Exists(path))
        {
            Layouts.Use("");
            return;
        }

        int[]? data = Layouts.Load(path);
        if (data == null)
        {
            Status("Cannot read " + Util.FileName(path) + ": " + Layouts.Error());
            return;
        }

        for (int i = 0; i + 4 < data.Length; i += 5)
        {
            int key = data[i];
            if (key >= 0 && key < KeyValues)
            {
                for (int level = 0; level < Levels; level++)
                {
                    _layout[(key * Levels) + level] = data[i + 1 + level];
                }
            }
        }

        Layouts.Use(path);
    }

    private bool LayoutEmpty()
    {
        for (int i = 0; i < _layout.Length; i++)
        {
            if (_layout[i] != 0)
            {
                return false;
            }
        }

        return true;
    }

    // Writes the layout (only when it has keys, or a file already exists) and makes it the editors' layout.
    private string SaveLayout()
    {
        string path = LayoutPath();
        if (LayoutEmpty() && !Workspace.Exists(path))
        {
            Layouts.Use("");
            return "";
        }

        var flat = new List<int>();
        for (int key = 0; key < KeyValues; key++)
        {
            int at = key * Levels;
            if (_layout[at] != 0 || _layout[at + 1] != 0 || _layout[at + 2] != 0 || _layout[at + 3] != 0)
            {
                flat.Add(key);
                for (int level = 0; level < Levels; level++)
                {
                    flat.Add(_layout[at + level]);
                }
            }
        }

        Workspace.CreateDirectory(_project + "/layouts");
        string error = Layouts.Save(path, flat.ToArray());
        if (error.Length == 0)
        {
            Layouts.Use(path);
        }

        return error;
    }

    // Undo snapshots: the font data followed by the layout.
    private int[] Snapshot()
    {
        int[] font = FontData();
        int[] data = new int[font.Length + _layout.Length];
        for (int i = 0; i < font.Length; i++)
        {
            data[i] = font[i];
        }

        for (int i = 0; i < _layout.Length; i++)
        {
            data[font.Length + i] = _layout[i];
        }

        return data;
    }

    private void UseSnapshot(int[] data)
    {
        UseFontData(data);
        int start = 3 + Slots + Slots + Custom;
        for (int i = 0; i < _layout.Length; i++)
        {
            _layout[i] = data[start + i];
        }
    }

    // ---- the selected slot's character and its keys ------------------------------------------------------------

    /// <summary>The character the selected slot draws (0: none).</summary>
    private int SlotChar() => _slot < FirstCustom ? _slot : _uni[_slot - FirstCustom];

    /// <summary>Where a character is in the layout: key value * 4 + level, or -1.</summary>
    private int KeyOf(int point)
    {
        if (point == 0) return -1;
        for (int i = 0; i < _layout.Length; i++)
        {
            if (_layout[i] == point)
            {
                return i;
            }
        }

        return -1;
    }

    private string KeyLabel(int key)
    {
        for (int r = 0; r < RowKeys.Length; r++)
        {
            for (int k = 0; k < RowKeys[r].Length; k++)
            {
                if (RowKeys[r][k] == key)
                {
                    return Strings.Sub(RowLabels[r], k, 1);
                }
            }
        }

        return "?";
    }

    private void KeyField(int x, int w)
    {
        int point = SlotChar(), at = KeyOf(point);
        bool over = _ui.Over(x, PropsY, w, 9);
        _ui.Rect(x, PropsY, w, 9, over ? Ui.Mid : Ui.Dark);
        string text = at >= 0 ? LevelPrefixes[at % Levels] + KeyLabel(at / Levels) : "KEY";
        _ui.Label(text, x + 2, PropsY + 1, at >= 0 ? Ui.Light : point != 0 ? Ui.Accent : Ui.Mid, w - 2);
        if (!over)
        {
            return;
        }

        _ui.Tip = "THE KEY THAT TYPES THIS CHARACTER WITH THE ALTERNATIVE LAYOUT (LEFT ALT+SHIFT): CLICK TO CHOOSE";
        if (_ui.LeftHit)
        {
            if (point == 0)
            {
                Status("Give the slot a character first");
                return;
            }

            _keyLevel = at >= 0 ? at % Levels : 0;
            _window = WindowKeys;
        }
    }

    // Puts the selected slot's character on a key and level (and takes it off any other).
    private void PutOnKey(int key, int level)
    {
        int point = SlotChar();
        if (point == 0) return;
        PushUndo();
        for (int i = 0; i < _layout.Length; i++)
        {
            if (_layout[i] == point)
            {
                _layout[i] = 0;
            }
        }

        _layout[(key * Levels) + level] = point;
        _dirty = true;
        Status(Util.CodeName(point) + " is typed by " + LevelPrefixes[level] + KeyLabel(key) + " with the alternative layout");
    }

    // ---- the keyboard window --------------------------------------------------------------------------------

    private void KeysWindow()
    {
        int w = (13 * (KeyW + 2)) + 28, h = 150, x = (W - w) / 2, y = 48;
        _ui.Rect(x, y, w, h, Ui.Dark);
        _ui.Frame(x, y, w, h, Ui.Accent);
        int point = SlotChar();
        _ui.Label("WHICH KEY TYPES " + Util.CodeName(point) + "?  CLICK A KEY (OR PRESS IT). RIGHT CLICK: CLEAR", x + 6, y + h - 11, Ui.Accent, w - 12);

        // The level tabs.
        int tx = x + 6;
        for (int level = 0; level < Levels; level++)
        {
            int tw = (LevelNames[level].Length * 4) + 8;
            if (_ui.Button(tx, y + h - 24, tw, LevelNames[level], _keyLevel == level, "THE KEYS PLAIN, WITH SHIFT, WITH RIGHT ALT, WITH RIGHT ALT AND SHIFT"))
            {
                _keyLevel = level;
            }

            tx += tw + 2;
        }

        // The keyboard: each key shows what it types on the chosen level.
        int top = y + h - 30;
        for (int r = 0; r < RowKeys.Length; r++)
        {
            int ky = top - ((r + 1) * (KeyH + 2)), kx = x + 6 + (r * 6);
            for (int k = 0; k < RowKeys[r].Length; k++)
            {
                DrawKey(RowKeys[r][k], Strings.Sub(RowLabels[r], k, 1), kx + (k * (KeyW + 2)), ky, point);
            }
        }

        if (_ui.Button(x + 6, y + 6, 70, "CLEAR THE CHAR", false, "TAKE THIS CHARACTER OFF EVERY KEY"))
        {
            int at = KeyOf(point);
            if (at >= 0)
            {
                PushUndo();
                _layout[at] = 0;
                _dirty = true;
            }
        }

        if (_ui.Button(x + w - 46, y + 6, 40, "DONE", true))
        {
            _window = WindowNone;
        }

        if (_ui.Tip.Length > 0)
        {
            _ui.Rect(0, 0, W, StatusH, Ui.Dark);
            _ui.Label(_ui.Tip, 3, 2, Ui.Light, W - 4);
        }
    }

    private void DrawKey(int key, string label, int x, int y, int point)
    {
        int here = _layout[(key * Levels) + _keyLevel];
        bool mine = point != 0 && here == point, over = _ui.Inside(x, y, KeyW, KeyH);
        _ui.Rect(x, y, KeyW, KeyH, mine ? Ui.Accent : over ? Ui.Mid : Ui.Panel);
        _ui.Label(label, x + 2, y + KeyH - 8, mine ? Ui.Back : Ui.Soft);
        if (here != 0)
        {
            DrawChar(here, x + KeyW - 11, y + 2, mine);
        }

        if (!over)
        {
            return;
        }

        _ui.Tip = here != 0 ? LevelPrefixes[_keyLevel] + label + " TYPES " + Util.CodeName(here) : LevelPrefixes[_keyLevel] + label + " TYPES NOTHING NEW";
        if (_ui.LeftHit)
        {
            PutOnKey(key, _keyLevel);
        }
        else if (_ui.RightHit && here != 0)
        {
            PushUndo();
            _layout[(key * Levels) + _keyLevel] = 0;
            _dirty = true;
        }
    }

    // A character drawn with the font being edited (ASCII the font has no glyph for: with the UI font).
    private void DrawChar(int point, int x, int y, bool dark)
    {
        int slot = SlotOf(point);
        if (slot >= 0 && _tiles[slot] >= 0)
        {
            int tile = _tiles[slot];
            Graphics.DrawPixels(Ui.Layer, x, y, _mono, 256, (tile % 64) * 4, (tile / 64) * 4, Util.Min(GlyphW(), 10), Util.Min(GlyphH(), 12), 1, true);
            return;
        }

        _ui.Label(point >= 32 && point < 127 ? Strings.Sub(Ascii, point - 32, 1) : "?", x + 1, y + 2, dark ? Ui.Back : 7);
    }

    // Pressing a typing key in the window puts the character there; held Shift and Right Alt choose the level.
    private void KeysWindowKeys()
    {
        if (Input.WasKeyPressed(Key.Escape) || Input.WasKeyPressed(Key.Enter))
        {
            _window = WindowNone;
            return;
        }

        bool shift = Input.IsKeyDown(Key.LeftShift) || Input.IsKeyDown(Key.RightShift), alt = Input.IsKeyDown(Key.RightAlt);
        for (int r = 0; r < RowKeys.Length; r++)
        {
            for (int k = 0; k < RowKeys[r].Length; k++)
            {
                int key = RowKeys[r][k];
                if (Input.WasKeyPressed((Key)key))
                {
                    int level = shift || alt ? (shift ? 1 : 0) + (alt ? 2 : 0) : _keyLevel;
                    _keyLevel = level;
                    PutOnKey(key, level);
                }
            }
        }
    }
}
