using ZTX16;
using ZTX16.Authoring;
using ZTX16.Collections;

namespace ZTX16Font;

/// <summary>
/// The ZTX16 font editor (F6). A font has 256 glyph slots: 0..127 are ASCII, 128..255 are custom slots, each of
/// which the font maps to one Unicode character of its own choosing. Every glyph is a region of the font's tilemap
/// (all glyphs share one size in tiles); the editor draws on that region. Left: the glyph canvas, its properties,
/// the drawing tools and the list of slots. Right: the tilemap (where glyphs live) and a text preview rendered
/// with the font being edited.
/// </summary>
public sealed partial class App : ICartridge
{
    private static int W => Graphics.ScreenWidth;      // screen width: the editor screen size of the settings (F8)
    private static int Extra => Graphics.ScreenHeight - 256;    // a taller screen: the top rows move up, the lists grow
    private static int ToolbarY => 245 + Extra;
    private const int StatusH = 11;
    private const int CanvasX = 2, CanvasW = 115, CanvasH = 91;
    private static int CanvasY => 152 + Extra;
    private static int PropsY => 141 + Extra;
    private static int ToolsY => 130 + Extra;
    private const int ListX = 2, ListY = 13, ListW = 110;
    private static int ListH => 102 + Extra;
    private static int ListHeadY => 117 + Extra;
    private const int MapX = 121, MapY = 55, MapW = 256;
    private static int MapH => Util.Min(256, 188 + Extra);
    private const int PreviewX = 121, PreviewY = 13, PreviewH = 40;
    private static int PreviewW => W - 123;     // the preview takes the extra width of a wider screen
    private const int WindowNone = 0, WindowName = 1, WindowOpen = 2, WindowConfirm = 3;
    private const int NameNew = 0, NameSaveAs = 1, NameImport = 2;
    private const int PendingNew = 1, PendingOpen = 2, PendingPath = 3, PendingImport = 4;
    private const int Slots = 256, FirstCustom = 128, Custom = 128;
    private const int MissingSlot = 63;     // '?': what the renderer draws for an unmapped character (interim policy)
    private const int MaxUndo = 30;
    private const int MaxSample = 2000;   // characters of preview text

    // The printable ASCII characters, slot 32 first (the UI font draws them).
    private const string Ascii = " !\"#$%&'()*+,-./0123456789:;<=>?@ABCDEFGHIJKLMNOPQRSTUVWXYZ[\\]^_`abcdefghijklmnopqrstuvwxyz{|}~";

    private static readonly string[] ToolNames = { "NEW", "OPEN", "SAVE", "SAVE AS", "IMPORT", "EXPORT" };
    private static readonly string[] ToolTips =
    {
        "A NEW FONT IN THIS PROJECT, STARTING FROM THE BUILT-IN 8X8 ASCII GLYPHS (CTRL+N)",
        "OPEN A FONT OF A PROJECT (CTRL+O)",
        "SAVE THE FONT AND ITS TILEMAP (CTRL+S)",
        "SAVE THE FONT UNDER A NEW NAME, WITH ITS GLYPH SIZE (SAME TILEMAP)",
        "A NEW FONT FROM A PNG GLYPH SHEET: ASCII 32-126 IN GLYPH CELLS FROM THE TOP LEFT",
        "EXPORT THE TILEMAP AS A PNG",
    };

    // Standard ZTX16 colours (R G B, 0..7), used when the project has no palette to save the tilemap with.
    private static readonly int[] StandardPalette =
    {
        0, 0, 1, 0, 0, 0, 2, 2, 2, 4, 4, 4, 6, 6, 6, 7, 7, 7, 4, 0, 0, 7, 0, 0, 7, 4, 4, 7, 3, 0, 4, 2, 0, 7, 7, 0,
        7, 7, 4, 0, 3, 0, 0, 6, 0, 4, 7, 2, 0, 3, 3, 0, 7, 7, 0, 0, 4, 0, 2, 7, 3, 5, 7, 3, 0, 4, 6, 0, 6, 7, 4, 7,
        5, 4, 3, 3, 2, 1, 1, 2, 3, 2, 4, 5, 5, 6, 7, 6, 5, 2, 2, 1, 0, 1, 1, 1,
    };

    private readonly Ui _ui = new();

    // The font.
    private string _project = "", _fontPath = "", _tilemap = "";
    private int _gw = 2, _gh = 2, _line = 9;
    private readonly int[] _tiles = new int[Slots];
    private readonly int[] _adv = new int[Slots];
    private readonly int[] _uni = new int[Custom];
    private readonly byte[] _pixels = new byte[256 * 256];
    private readonly byte[] _mono = new byte[256 * 256];      // _pixels as the renderer sees them: one ink colour
    private bool _dirty;

    // Selection and view.
    private int[] _entries = new int[0];
    private int _slot = 65;
    private int _listScroll;
    private int _mapScroll;
    private bool _typing;               // the preview takes the keyboard
    private bool _assigning;            // the next typed character becomes the slot's Unicode character
    private bool _choosing;             // CHOOSE GLYPH: a typed glyph number or a click on the tilemap gives the slot a glyph
    private string _chooseText = "";
    private string _sample = "The quick brown fox jumps over the lazy dog. SPHINX OF BLACK QUARTZ JUDGE MY VOW. 0123456789";
    private int _caret = 100000;        // text index of the preview caret (clamped to the text)
    private int _caretLine, _caretX;    // where the caret is laid out (line, pixels)
    private int _sampleTop;             // the first preview line shown
    private int _sampleLines = 1;
    private bool _followCaret = true;   // scroll the preview to the caret
    private int _previewScale = 1;

    // Undo.
    private readonly List<byte[]> _undoPixels = new();
    private readonly List<int[]> _undoData = new();
    private readonly List<byte[]> _redoPixels = new();
    private readonly List<int[]> _redoData = new();

    // Status and windows.
    private string _status = "";
    private int _statusTicks;
    private int _blink;
    private int _dialog;                // 1 import, 2 export
    private int _window;
    private int _namePurpose;
    private int _newGw = 2, _newGh = 2;      // the glyph size chosen in the name window
    private byte[]? _sheet;                  // the PNG being imported as a new font
    private int _sheetW, _sheetH;
    private string _name = "";
    private int _pending;
    private string _pendingPath = "";
    private readonly List<string> _choices = new();
    private int _choiceScroll;

    public void Initialize()
    {
        Graphics.UsePalette("default");
        BuildEntries();
        Blank();
        string project = FirstProject();
        if (project.Length == 0)
        {
            Status("No project: make one in the Console (F2) with NEW name");
            return;
        }

        _project = project;
        List<string> fonts = FontsOf(project);
        if (fonts.Count > 0)
        {
            Load(fonts[0]);
        }
        else
        {
            Status("No fonts in " + Util.FileName(project) + " yet: NEW makes one");
        }
    }

    public void Tick()
    {
        string request = Apps.Request();
        if (request.Length > 0)
        {
            Ask(PendingPath, request);
        }

        _blink++;
        if (_statusTicks > 0)
        {
            _statusTicks--;
        }

        PollDialog();
        string typed = Input.GetText();
        if (_window == WindowName)
        {
            NameKeys(typed);
        }
        else if (_window == WindowKeys)
        {
            KeysWindowKeys();
        }
        else if (_window == WindowNone)
        {
            if (_assigning)
            {
                AssignKeys(typed);
            }
            else if (_choosing)
            {
                ChooseKeys(typed);
            }
            else if (_typing)
            {
                PreviewKeys(typed);
            }
            else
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
        Toolbar();
        if (_fontPath.Length > 0)
        {
            CanvasPanel();
            PropsRow();
            ToolsRow();
            ListPanel();
            MapPanel();
            PreviewPanel();
        }
        else
        {
            _ui.Label("NO FONT OPEN", 150 + ((W - 384) / 2), 140 + (Extra / 2), Ui.Soft);
            _ui.Label("NEW MAKES ONE, OPEN CHOOSES ONE", 114 + ((W - 384) / 2), 128 + (Extra / 2), Ui.Soft);
        }

        StatusBar();
        _ui.Blocked = false;
        if (modal)
        {
            WindowFrame();
        }
    }

    // ---- keys -----------------------------------------------------------------------------------------------

    private void Keys()
    {
        bool ctrl = Input.IsKeyDown(Key.LeftControl) || Input.IsKeyDown(Key.RightControl);
        if (ctrl)
        {
            if (Input.WasKeyPressed(Key.S)) Save();
            if (Input.WasKeyPressed(Key.N)) Ask(PendingNew, "");
            if (Input.WasKeyPressed(Key.O)) Ask(PendingOpen, "");
            if (_fontPath.Length == 0) return;
            if (Input.WasKeyTyped(Key.Z)) Undo(false);
            if (Input.WasKeyTyped(Key.Y)) Undo(true);
            if (Input.WasKeyPressed(Key.C)) CopyGlyph();
            if (Input.WasKeyPressed(Key.V)) PasteGlyph();
            return;
        }

        if (Input.WasKeyPressed(Key.Escape))
        {
            if (_selW > 0) _selW = 0;
            else Apps.Back();
        }

        if (_fontPath.Length == 0) return;
        if (Input.WasKeyPressed(Key.B)) _tool = ToolBrush;
        if (Input.WasKeyPressed(Key.E)) _tool = ToolEraser;
        if (Input.WasKeyPressed(Key.F)) _tool = ToolFill;
        if (Input.WasKeyPressed(Key.I)) _tool = ToolPick;
        if (Input.WasKeyPressed(Key.S)) _tool = ToolSelect;
        if (Input.WasKeyPressed(Key.H)) Flip(true);
        if (Input.WasKeyPressed(Key.V)) Flip(false);
        if (Input.WasKeyPressed(Key.Delete)) ClearArea();
        if (Input.WasKeyTyped(Key.Up)) Step(-1);
        if (Input.WasKeyTyped(Key.Down)) Step(1);
        if (Input.WasKeyTyped(Key.PageUp)) Step(-8);
        if (Input.WasKeyTyped(Key.PageDown)) Step(8);
        if (Input.WasKeyPressed(Key.Home)) Step(-1000);
        if (Input.WasKeyPressed(Key.End)) Step(1000);
    }

    // Moves the selection through the list.
    private void Step(int by)
    {
        int at = EntryIndex(_slot);
        SelectSlot(_entries[Util.Clamp(at + by, 0, _entries.Length - 1)]);
    }

    private void SelectSlot(int slot)
    {
        _slot = slot;
        _choosing = false;
        _selW = 0;
        _assigning = false;
        int at = EntryIndex(slot), visible = ListH / RowH();
        if (at < _listScroll) _listScroll = at;
        if (at >= _listScroll + visible) _listScroll = at - visible + 1;
    }

    private int EntryIndex(int slot)
    {
        for (int i = 0; i < _entries.Length; i++)
        {
            if (_entries[i] == slot)
            {
                return i;
            }
        }

        return 0;
    }

    // The list: Tab, printable ASCII, then the custom slots.
    private void BuildEntries()
    {
        _entries = new int[1 + 95 + Custom];
        _entries[0] = 9;
        for (int i = 0; i < 95; i++)
        {
            _entries[1 + i] = 32 + i;
        }

        for (int i = 0; i < Custom; i++)
        {
            _entries[96 + i] = FirstCustom + i;
        }
    }

    // ---- toolbar and status -----------------------------------------------------------------------------------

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

        string name = _fontPath.Length > 0 ? (_dirty ? "*" : "") + Util.Stem(_fontPath) : "";
        _ui.Label(name, x + 2, ToolbarY + 2, Ui.Light, 60);
        if (_fontPath.Length == 0)
        {
            return;
        }

        // Font-wide settings: glyph size in tiles and line height in pixels.
        x = 244;
        // The glyph size is chosen when a font is made (NEW, IMPORT, SAVE AS); here it is only shown.
        int lineNow = _line;
        string size = SizeText(_gw, _gh);
        _ui.Label("SIZE " + size, x + 4, ToolbarY + 2, Ui.Back);
        if (_ui.Over(x, ToolbarY, 70, 11))
        {
            _ui.Tip = "GLYPH SIZE IN PIXELS. IT IS CHOSEN WITH NEW, IMPORT OR SAVE AS";
        }

        _ui.Label("LINE", x + 74, ToolbarY + 2, Ui.Back);
        int line = _ui.Stepper(x + 92, ToolbarY + 1, 30, lineNow.ToString(), lineNow, 1, 255, "LINE HEIGHT IN PIXELS: HOW FAR THE NEXT LINE OF TEXT GOES DOWN");
        if (line != _line)
        {
            PushUndo();
            _line = line;
            _dirty = true;
        }
    }

    private static string SizeText(int gw, int gh)
    {
        int w = gw * 4, h = gh * 4;
        return w.ToString() + "X" + h.ToString();
    }

    private void Command(int i)
    {
        if (i == 0) Ask(PendingNew, "");
        else if (i == 1) Ask(PendingOpen, "");
        else if (i == 2) Save();
        else if (i == 3) StartName(NameSaveAs);
        else if (i == 4) Import();
        else Export();
    }

    private void StatusBar()
    {
        _ui.Rect(0, 0, W, StatusH, Ui.Dark);
        string text = _ui.Tip.Length > 0 ? _ui.Tip : _statusTicks > 0 ? _status : Hint();
        _ui.Label(text, 3, 2, _ui.Tip.Length > 0 ? Ui.Light : _statusTicks > 0 ? Ui.Accent : Ui.Soft, W - 4);
    }

    private string Hint()
    {
        if (_fontPath.Length == 0) return _status;
        if (_typing) return "TYPE TO TRY THE FONT. BACKSPACE DELETE: ERASE. ARROWS HOME END: CARET. ENTER: NEW LINE. ESC: DONE";
        if (_assigning) return "TYPE THE CHARACTER THIS SLOT DRAWS. DELETE: UNMAP. ESC: CANCEL";
        if (_choosing) return "TYPE A GLYPH NUMBER AND ENTER, OR CLICK A GLYPH ON THE TILEMAP. ESC: CANCEL";
        return "B E F I S: TOOLS  H V: FLIP  CTRL+C V  CTRL+Z Y  UP DOWN: GLYPH  L.ALT+SHIFT: LAYOUT";
    }

    private void Status(string text)
    {
        _status = text;
        _statusTicks = 240;
    }

    // ---- font data ----------------------------------------------------------------------------------------------

    // An empty font: no glyphs, unmapped custom slots, a clear tilemap.
    private void Blank()
    {
        _gw = 2;
        _gh = 2;
        _line = 9;
        for (int i = 0; i < Slots; i++)
        {
            _tiles[i] = -1;
            _adv[i] = 8;
        }

        for (int i = 0; i < Custom; i++)
        {
            _uni[i] = 0;
        }

        ClearLayout();

        for (int i = 0; i < _pixels.Length; i++)
        {
            _pixels[i] = 0;
            _mono[i] = 0;
        }
    }

    private int[] FontData()
    {
        int[] data = new int[3 + Slots + Slots + Custom];
        data[0] = _gw;
        data[1] = _gh;
        data[2] = _line;
        for (int i = 0; i < Slots; i++)
        {
            data[3 + i] = _tiles[i];
            data[3 + Slots + i] = _adv[i];
        }

        for (int i = 0; i < Custom; i++)
        {
            data[3 + Slots + Slots + i] = _uni[i];
        }

        return data;
    }

    private void UseFontData(int[] data)
    {
        _gw = data[0];
        _gh = data[1];
        _line = data[2];
        for (int i = 0; i < Slots; i++)
        {
            _tiles[i] = data[3 + i];
            _adv[i] = data[3 + Slots + i];
        }

        for (int i = 0; i < Custom; i++)
        {
            _uni[i] = data[3 + Slots + Slots + i];
        }
    }

    private void RebuildMono()
    {
        for (int i = 0; i < _pixels.Length; i++)
        {
            _mono[i] = _pixels[i] != 0 ? (byte)_ink : (byte)0;
        }
    }

    /// <summary>The slot that draws a code point: ASCII itself, others through the font's table (-1: unmapped).</summary>
    private int SlotOf(int point)
    {
        if (point >= 0 && point < FirstCustom)
        {
            return point;
        }

        for (int i = 0; i < Custom; i++)
        {
            if (_uni[i] == point)
            {
                return FirstCustom + i;
            }
        }

        return -1;
    }

    private bool Resize(int gw, int gh)
    {
        for (int s = 0; s < Slots; s++)
        {
            int tile = _tiles[s];
            if (tile >= 0 && ((tile % 64) + gw > 64 || (tile / 64) + gh > 64))
            {
                int slot = s;
                Status("Slot " + slot.ToString() + "'s glyph would not fit on the tilemap at that size");
                return false;
            }
        }

        PushUndo();
        _gw = gw;
        _gh = gh;
        _selW = 0;
        _dirty = true;
        return true;
    }

    // ---- undo -------------------------------------------------------------------------------------------------

    private void PushUndo()
    {
        _undoPixels.Add(CopyBytes(_pixels));
        _undoData.Add(Snapshot());
        if (_undoPixels.Count > MaxUndo)
        {
            _undoPixels.RemoveAt(0);
            _undoData.RemoveAt(0);
        }

        _redoPixels.Clear();
        _redoData.Clear();
    }

    private void Undo(bool redo)
    {
        List<byte[]> fromPixels = redo ? _redoPixels : _undoPixels, toPixels = redo ? _undoPixels : _redoPixels;
        List<int[]> fromData = redo ? _redoData : _undoData, toData = redo ? _undoData : _redoData;
        if (fromPixels.Count == 0)
        {
            Status(redo ? "Nothing to redo" : "Nothing to undo");
            return;
        }

        toPixels.Add(CopyBytes(_pixels));
        toData.Add(Snapshot());
        int last = fromPixels.Count - 1;
        byte[] pixels = fromPixels[last];
        for (int i = 0; i < _pixels.Length; i++)
        {
            _pixels[i] = pixels[i];
        }

        UseSnapshot(fromData[last]);
        fromPixels.RemoveAt(last);
        fromData.RemoveAt(last);
        RebuildMono();
        _selW = 0;
        _dirty = true;
        Status(redo ? "Redone" : "Undone");
    }

    private void ClearHistory()
    {
        _undoPixels.Clear();
        _undoData.Clear();
        _redoPixels.Clear();
        _redoData.Clear();
    }

    private static byte[] CopyBytes(byte[] source)
    {
        byte[] copy = new byte[source.Length];
        for (int i = 0; i < source.Length; i++)
        {
            copy[i] = source[i];
        }

        return copy;
    }
}
