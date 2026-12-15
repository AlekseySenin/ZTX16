using ZTX16;
using ZTX16.Authoring;
using ZTX16.Collections;

namespace ZTX16Help;

/// <summary>
/// The ZTX16 help app (F1): guides (a new project step by step, the tools, the standard assets), then the API reference of everything a cartridge can use — the SDK and the core library —
/// generated from their documentation. Types on the left, the selected type's members on the right; typing filters
/// by type or member name.
/// </summary>
/// <remarks>Keys: type to search, Backspace edits it, Up/Down choose a type, PgUp/PgDn or the wheel scroll (Shift+wheel sideways), Esc clears the search or goes back. FONT switches standard / big text, WRAP word wrap; the scroll bars can be dragged.</remarks>
public sealed class Help : ICartridge
{
    private const int Layer = 0;
    private const string Font = "small";
    private static int Width => Graphics.ScreenWidth;      // the editor screen size of the settings (F8)
    private static int Height => Graphics.ScreenHeight;
    private const int CharWidth = 4;      // the top bar always uses the small font
    private const int TopBar = 11;
    private const int ScrollBar = 5;
    private const int MinThumb = 6;
    private const int FontButtonX = 90, WrapButtonX = 135, ButtonWidth = 41;

    // Colours of the default palette.
    private const int Back = 31, Bar = 26, Ink = 4, Dim = 3, Title = 15, Accent = 11, Type = 17, Select = 18, Search = 5;

    // The reference: per type its name, kind, summary and its members' range.
    private readonly List<string> _typeName = new();
    private readonly List<string> _typeKind = new();
    private readonly List<string> _typeSummary = new();
    private readonly List<int> _memberStart = new();
    private readonly List<int> _memberEnd = new();
    private readonly List<string> _signature = new();
    private readonly List<string> _summary = new();

    // Current view.
    private readonly List<int> _visible = new();         // filtered type indices
    private readonly List<string> _paneLines = new();
    private readonly List<int> _paneColors = new();
    private string _query = "";
    private int _selected;                               // index into _visible
    private int _listScroll;
    private int _paneScroll;
    private int _paneLeft;                               // first column shown when lines are not wrapped
    private int _paneWidest;                             // longest pane line
    private bool _big;                                   // big font (the built-in 8x8) for the list and the pane
    private int _activations = -1;
    private bool _wrap = true;                           // word-wrap the pane to its width
    private int _drag;                                   // dragged scroll bar: 0 none, 1 list, 2 pane, 3 pane sideways

    // Metrics of the list and the pane: the standard 4x7 font or the big 8x8 one.
    private string TextFont => _big ? "" : Font;

    private int Cw => _big ? 8 : 4;

    private int Lh => _big ? 9 : 7;

    private int ListWidth => _big ? 150 : 100;

    private int PaneX => ListWidth + 3;

    private int PaneColumns => (Width - PaneX - ScrollBar - 2) / Cw;

    private int ContentTop => Height - TopBar - 2;

    private int ListRows => ContentTop / Lh;

    private int PaneRows => (ContentTop - ScrollBar) / Lh;

    public void Initialize()
    {
        byte[]? settings = Storage.Read("session", "view");
        if (settings != null && settings.Length >= 2)
        {
            _wrap = settings[1] == 1;
        }

        Load(Guide.Text + Reference.Text());          // the guides first, then the API
        Filter();
    }

    private void Load(string text)
    {
        List<string> lines = Strings.Split(text, '\n');
        for (int i = 0; i < lines.Count; i++)
        {
            List<string> f = Strings.Split(lines[i], '\t');
            if (f.Count >= 4 && f[0] == "T")
            {
                if (_typeName.Count > 0)
                {
                    _memberEnd.Add(_signature.Count);
                }

                _typeName.Add(f[1]);
                _typeKind.Add(f[2]);
                _typeSummary.Add(f[3]);
                _memberStart.Add(_signature.Count);
            }
            else if (f.Count >= 3 && f[0] == "M" && _typeName.Count > 0)
            {
                _signature.Add(f[1]);
                _summary.Add(f[2]);
            }
        }

        if (_typeName.Count > 0)
        {
            _memberEnd.Add(_signature.Count);
        }
    }

    public void Tick()
    {
        // The text font is shared with the code editor and the settings app (F8).
        int activations = Apps.Activations();
        if (activations != _activations)
        {
            _activations = activations;
            bool big = SettingsFile.Get("bigFont", "0") == "1";
            if (big != _big)
            {
                _big = big;
                BuildPane();
            }
        }

        string typed = Input.GetText();
        if (typed.Length > 0)
        {
            _query += typed;
            Filter();
        }

        if (Input.WasKeyTyped(Key.Backspace) && _query.Length > 0)
        {
            _query = Strings.Sub(_query, 0, _query.Length - 1);
            Filter();
        }

        if (Input.WasKeyPressed(Key.Escape))
        {
            if (_query.Length > 0)
            {
                _query = "";
                Filter();
            }
            else
            {
                Apps.Back();
            }
        }

        if (Input.WasKeyTyped(Key.Down) && _selected < _visible.Count - 1)
        {
            _selected++;
            BuildPane();
        }

        if (Input.WasKeyTyped(Key.Up) && _selected > 0)
        {
            _selected--;
            BuildPane();
        }

        int paneRows = PaneRows;
        if (Input.WasKeyTyped(Key.PageDown)) _paneScroll += paneRows - 2;
        if (Input.WasKeyTyped(Key.PageUp)) _paneScroll -= paneRows - 2;
        if (Input.WasKeyPressed(Key.Home))
        {
            _paneScroll = 0;
            _paneLeft = 0;
        }

        int mx = Input.MouseX, my = Input.MouseY;
        int wheel = Input.MouseWheel;
        if (wheel != 0)
        {
            if (mx < ListWidth)
            {
                _listScroll -= wheel * 3;
            }
            else if (Input.IsKeyDown(Key.LeftShift) || Input.IsKeyDown(Key.RightShift))
            {
                _paneLeft -= wheel * 4;
            }
            else
            {
                _paneScroll -= wheel * 3;
            }
        }

        bool pressed = Input.WasMouseButtonPressed(MouseButton.Left);
        if (!Input.IsMouseButtonDown(MouseButton.Left))
        {
            _drag = 0;
        }

        if (pressed && my >= Height - TopBar)
        {
            if (mx >= FontButtonX && mx < FontButtonX + ButtonWidth)
            {
                _big = !_big;
                SettingsFile.Set("bigFont", _big ? "1" : "0");
                BuildPane();
            }
            else if (mx >= WrapButtonX && mx < WrapButtonX + ButtonWidth)
            {
                _wrap = !_wrap;
                SaveView();
                BuildPane();
            }
        }
        else if (pressed && my < ContentTop)
        {
            if (mx >= ListWidth - ScrollBar && mx < ListWidth)
            {
                _drag = 1;
            }
            else if (mx >= Width - ScrollBar && my >= ScrollBar)
            {
                _drag = 2;
            }
            else if (mx >= PaneX && my < ScrollBar)
            {
                _drag = 3;
            }
            else if (mx < ListWidth)
            {
                int row = (ContentTop - my) / Lh;
                int index = _listScroll + row;
                if (row >= 0 && index < _visible.Count)
                {
                    _selected = index;
                    BuildPane();
                }
            }
        }

        int listRows = ListRows;
        int listMax = Max(0, _visible.Count - listRows);
        int paneMax = Max(0, _paneLines.Count - paneRows);
        int leftMax = Max(0, _paneWidest + 1 - PaneColumns);
        if (_drag == 1)
        {
            int track = ContentTop;
            int thumb = Thumb(track, listRows, _visible.Count);
            _listScroll = ValueAt(ContentTop - my - (thumb / 2), track, thumb, listMax);
        }
        else if (_drag == 2)
        {
            int track = ContentTop - ScrollBar;
            int thumb = Thumb(track, paneRows, _paneLines.Count);
            _paneScroll = ValueAt(ContentTop - my - (thumb / 2), track, thumb, paneMax);
        }
        else if (_drag == 3)
        {
            int track = Width - ScrollBar - PaneX;
            int thumb = Thumb(track, PaneColumns, _paneWidest + 1);
            _paneLeft = ValueAt(mx - PaneX - (thumb / 2), track, thumb, leftMax);
        }

        _listScroll = Clamp(_listScroll, 0, listMax);
        if (_drag != 1)
        {
            // Keyboard selection keeps the selected type in view; dragging the list's bar looks elsewhere.
            if (_selected < _listScroll) _listScroll = _selected;
            if (_selected >= _listScroll + listRows) _listScroll = _selected - listRows + 1;
        }

        _paneScroll = Clamp(_paneScroll, 0, paneMax);
        _paneLeft = Clamp(_paneLeft, 0, leftMax);
    }

    // Font and wrap choices are kept for the next start.
    private void SaveView()
    {
        Storage.Write("session", "view", new byte[] { _big ? (byte)1 : (byte)0, _wrap ? (byte)1 : (byte)0 });
    }

    private static int Thumb(int track, int visible, int total) => Min(track, Max(MinThumb, (track * visible) / Max(1, Max(visible, total))));

    private static int ThumbOffset(int track, int thumb, int value, int max) => max <= 0 ? 0 : ((track - thumb) * value) / max;

    private static int ValueAt(int offset, int track, int thumb, int max) => track <= thumb ? 0 : Clamp((offset * max) / (track - thumb), 0, max);

    // Types whose name, or one of whose members, contains the query (case-insensitive).
    private void Filter()
    {
        string query = Strings.ToLower(_query);
        _visible.Clear();
        for (int t = 0; t < _typeName.Count; t++)
        {
            if (query.Length == 0 || Strings.Contains(Strings.ToLower(_typeName[t]), query) || MemberMatches(t, query))
            {
                _visible.Add(t);
            }
        }

        _selected = 0;
        _listScroll = 0;
        BuildPane();
    }

    private bool MemberMatches(int type, string query)
    {
        for (int m = _memberStart[type]; m < _memberEnd[type]; m++)
        {
            if (Strings.Contains(Strings.ToLower(MemberName(_signature[m])), query))
            {
                return true;
            }
        }

        return false;
    }

    // The name in a signature: the word before '(' (methods) or the last word before '=' / '{' (others).
    private static string MemberName(string signature)
    {
        int end = Strings.IndexOf(signature, '(');
        if (end < 0)
        {
            end = Strings.IndexOf(signature, " {");
        }

        if (end < 0)
        {
            end = Strings.IndexOf(signature, " =");
        }

        if (end < 0)
        {
            end = signature.Length;
        }

        int start = end;
        while (start > 0 && signature[start - 1] != ' ')
        {
            start--;
        }

        return Strings.Sub(signature, start, end - start);
    }

    // The right pane: the selected type and its members (only matching ones while searching), word-wrapped.
    private void BuildPane()
    {
        _paneLines.Clear();
        _paneColors.Clear();
        _paneScroll = 0;
        _paneLeft = 0;
        _paneWidest = 0;
        if (_visible.Count == 0)
        {
            Add("Nothing matches \"" + _query + "\".", Dim);
            return;
        }

        int t = _visible[_selected];
        Add(_typeKind[t] == "guide" ? _typeName[t] : _typeKind[t] + " " + _typeName[t], Title);
        Wrap(_typeSummary[t], Ink, "");
        Add("", Ink);
        string query = Strings.ToLower(_query);
        bool typeMatches = query.Length == 0 || Strings.Contains(Strings.ToLower(_typeName[t]), query);
        for (int m = _memberStart[t]; m < _memberEnd[t]; m++)
        {
            if (!typeMatches && !Strings.Contains(Strings.ToLower(MemberName(_signature[m])), query))
            {
                continue;
            }

            Wrap(_signature[m], Type, "");
            if (_summary[m].Length > 0)
            {
                Wrap(_summary[m], Dim, "  ");
            }
        }

        _paneWidest = 0;
        for (int i = 0; i < _paneLines.Count; i++)
        {
            _paneWidest = Max(_paneWidest, _paneLines[i].Length);
        }
    }

    private void Add(string line, int color)
    {
        _paneLines.Add(line);
        _paneColors.Add(color);
    }

    // Word wrap to the pane width; continuation lines get 'indent' (plus two spaces).
    private void Wrap(string text, int color, string indent)
    {
        if (!_wrap)
        {
            Add(indent + text, color);
            return;
        }

        int width = PaneColumns - indent.Length;
        string rest = text;
        bool first = true;
        while (rest.Length > 0)
        {
            int room = first ? width : width - 2;
            string prefix = first ? indent : indent + "  ";
            if (rest.Length <= room)
            {
                Add(prefix + rest, color);
                return;
            }

            int cut = room;
            while (cut > 0 && rest[cut] != ' ' && rest[cut] != ',' && rest[cut] != '(')
            {
                cut--;
            }

            if (cut <= room / 3)
            {
                cut = room;                      // no good break: split the word
            }
            else if (rest[cut] != ' ')
            {
                cut++;                           // keep ',' or '(' on this line
            }

            Add(prefix + Strings.Sub(rest, 0, cut), color);
            rest = Strings.Trim(Strings.Sub(rest, cut));
            first = false;
        }
    }

    public void Render()
    {
        Graphics.Clear(Layer);
        Graphics.FillRect(Layer, 0, 0, Width, Height, Back);
        int mx = Input.MouseX, my = Input.MouseY;

        // Top bar: title, the FONT and WRAP buttons, and the search.
        Graphics.FillRect(Layer, 0, Height - TopBar, Width, TopBar, Bar);
        Text.Draw(Layer, "ZTX16 HELP", 3, Height - TopBar + 2, Title, Font);
        DrawButton(FontButtonX, _big ? "FONT: BIG" : "FONT: STD", mx, my);
        DrawButton(WrapButtonX, _wrap ? "WRAP: ON" : "WRAP: OFF", mx, my);
        string search = _query.Length > 0 ? "search: " + _query : "type to search";
        Text.Draw(Layer, search, Width - (search.Length * CharWidth) - 4, Height - TopBar + 2, _query.Length > 0 ? Search : Dim, Font);

        // Type list.
        int lh = Lh, cw = Cw, listWidth = ListWidth;
        Graphics.FillRect(Layer, listWidth, 0, 1, Height - TopBar, Bar);
        int listRows = ListRows;
        int nameRoom = (listWidth - ScrollBar - 3) / cw;
        for (int r = 0; r < listRows; r++)
        {
            int index = _listScroll + r;
            if (index >= _visible.Count)
            {
                break;
            }

            int y = ContentTop - ((r + 1) * lh);
            if (index == _selected)
            {
                Graphics.FillRect(Layer, 0, y, listWidth - ScrollBar, lh, Select);
            }

            string name = ShortName(_typeName[_visible[index]]);
            if (name.Length > nameRoom)
            {
                name = Strings.Sub(name, 0, nameRoom - 1) + ".";
            }

            Text.Draw(Layer, name, 2, y + 1, index == _selected ? Accent : Ink, TextFont);
        }

        VBar(listWidth - ScrollBar, 0, ContentTop, _listScroll, listRows, _visible.Count, _drag == 1);

        // The selected type, from column _paneLeft.
        int paneRows = PaneRows;
        int columns = PaneColumns;
        for (int r = 0; r < paneRows; r++)
        {
            int index = _paneScroll + r;
            if (index >= _paneLines.Count)
            {
                break;
            }

            string line = _paneLines[index];
            if (_paneLeft >= line.Length)
            {
                continue;
            }

            string shown = Strings.Sub(line, _paneLeft, Min(columns, line.Length - _paneLeft));
            int y = ContentTop - ((r + 1) * lh);
            Text.Draw(Layer, shown, PaneX, y + 1, _paneColors[index], TextFont);
        }

        VBar(Width - ScrollBar, ScrollBar, ContentTop, _paneScroll, paneRows, _paneLines.Count, _drag == 2);

        // Sideways bar under the pane (it fills its track while the lines fit).
        int track = Width - ScrollBar - PaneX;
        int total = _paneWidest + 1;
        int thumb = Thumb(track, columns, total);
        int offset = ThumbOffset(track, thumb, _paneLeft, Max(0, total - columns));
        Graphics.FillRect(Layer, PaneX, 0, track, ScrollBar, Back);
        Graphics.FillRect(Layer, PaneX, ScrollBar - 1, track + ScrollBar, 1, Bar);
        Graphics.FillRect(Layer, PaneX + offset, 1, thumb, ScrollBar - 3, _drag == 3 ? Accent : Dim);
    }

    // A vertical scroll bar from 'bottom' up to 'top' at x; 'value' is the first row shown.
    private void VBar(int x, int bottom, int top, int value, int visible, int total, bool dragged)
    {
        int track = top - bottom;
        int thumb = Thumb(track, visible, total);
        int offset = ThumbOffset(track, thumb, value, Max(0, total - visible));
        Graphics.FillRect(Layer, x, bottom, ScrollBar, track, Back);
        Graphics.FillRect(Layer, x, bottom, 1, track, Bar);
        Graphics.FillRect(Layer, x + 2, top - offset - thumb, ScrollBar - 3, thumb, dragged ? Accent : Dim);
    }

    private void DrawButton(int x, string label, int mx, int my)
    {
        bool hover = my >= Height - TopBar && mx >= x && mx < x + ButtonWidth;
        Graphics.FillRect(Layer, x, Height - TopBar + 1, ButtonWidth, TopBar - 2, hover ? Select : Back);
        Text.Draw(Layer, label, x + 3, Height - TopBar + 2, Ink, Font);
    }
    // "ZTX16.Collections.List<T>" → "List<T>"; types of other namespaces keep a short prefix.
    private static string ShortName(string name)
    {
        if (Strings.StartsWith(name, "ZTX16.Authoring."))
        {
            return "Auth." + Strings.Sub(name, 16);
        }

        if (Strings.StartsWith(name, "ZTX16.Collections."))
        {
            return Strings.Sub(name, 18);
        }

        return Strings.StartsWith(name, "ZTX16.") ? Strings.Sub(name, 6) : name;
    }

    private static int Clamp(int v, int min, int max) => v < min ? min : v > max ? max : v;

    private static int Max(int a, int b) => a > b ? a : b;

    private static int Min(int a, int b) => a < b ? a : b;
}
