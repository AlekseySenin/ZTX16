using ZTX16;
using ZTX16.Authoring;
using ZTX16.Collections;

namespace ZTX16Assistant;

/// <summary>
/// The ZTX16 AI app (F10): a chat with Claude Code, which works in the current project's folder and may read and edit
/// its files. Enter sends the prompt (Shift+Enter starts a new line, Ctrl+V pastes), the answer and the agent's actions
/// appear above; the wheel or the bar on the right scrolls. STOP ends a running answer, NEW starts a new chat.
/// The text is drawn with a chain of fonts: "latin" (ASCII) falls back to "cyrillic" for Ukrainian letters; another
/// alphabet is one more font at the end of the chain.
/// </summary>
public sealed class App : ICartridge
{
    private const int Layer = 0;
    private const string Font = "small";          // the app's own labels
    private const string ChatFont = "latin";      // the chat: latin -> cyrillic (-> more alphabets)
    private const int CharWidth = 4;
    private const int ChatChar = 8;
    private const int LineH = 10;
    private const int TopBar = 11;
    private const int InputLines = 3;
    private const char Separator = (char)30;

    // Colours of the default palette.
    private const int Back = 31, Bar = 26, Ink = 4, Dim = 3, Title = 15, Accent = 11, Hover = 19, Box = 27, Note = 17, Field = 1, Error = 7;

    // Kinds of chat entries.
    private const char You = 'U', Answer = 'T', Action = 'A', Failure = 'E', Done = 'D', Info = 'I';

    private const int ActSend = 1, ActNew = 2;

    private readonly List<char> _kinds = new();
    private readonly List<string> _texts = new();
    private readonly List<string> _lines = new();
    private readonly List<int> _lineColours = new();
    private int _wrappedFor = -1;              // the entry count and width the lines were made for
    private int _wrappedWidth = -1;
    private int _scroll;                       // lines scrolled up from the bottom
    private string _input = "";
    private bool _busy;
    private int _blink;
    private int _activations = -1;
    private string _problem = "";
    private string _status = "";
    private bool _dragging;

    private readonly List<int> _hitX = new();
    private readonly List<int> _hitY = new();
    private readonly List<int> _hitW = new();
    private readonly List<int> _hitH = new();
    private readonly List<int> _hitId = new();

    private static int W => Graphics.ScreenWidth;

    private static int H => Graphics.ScreenHeight;

    private static int InputBottom => 19;

    private static int InputHeight => (InputLines * LineH) + 4;

    private static int ChatBottom => InputBottom + InputHeight + 4;

    private static int ChatTop => H - TopBar - 3;

    private static int VisibleLines => (ChatTop - ChatBottom) / LineH;

    private static int Columns => (W - 16) / ChatChar;

    public void Initialize()
    {
        Add(Info, "Ask Claude about your project, in Ukrainian or English. It works in the folder of the current project (F8) and may read and edit its files. Enter sends, Shift+Enter starts a new line, Ctrl+V pastes. NEW starts a new chat.");
    }

    // ---- input --------------------------------------------------------------------------------------------

    public void Tick()
    {
        _blink++;
        int activations = Apps.Activations();
        if (activations != _activations)
        {
            _activations = activations;
            string problem = Assistant.Check();
            if (problem.Length > 0 && problem != _problem)
            {
                Add(Failure, problem);
            }

            _problem = problem;
        }

        Receive();
        Type();
        Scroll();

        if (!Input.WasMouseButtonPressed(MouseButton.Left))
        {
            return;
        }

        int mx = Input.MouseX, my = Input.MouseY;
        for (int i = 0; i < _hitId.Count; i++)
        {
            if (mx >= _hitX[i] && mx < _hitX[i] + _hitW[i] && my >= _hitY[i] && my < _hitY[i] + _hitH[i])
            {
                Act(_hitId[i]);
                return;
            }
        }
    }

    // The events of the running turn.
    private void Receive()
    {
        string events = Assistant.Poll();
        if (events.Length > 0)
        {
            List<string> list = Strings.Split(events, Separator);
            for (int i = 0; i < list.Count; i++)
            {
                string e = list[i];
                if (e.Length == 0)
                {
                    continue;
                }

                char kind = e[0];
                string text = Strings.Sub(e, 1);
                if (kind == Done)
                {
                    _status = "Done in " + text + ".";
                }
                else
                {
                    Add(kind, text);
                    if (kind == Failure)
                    {
                        _status = "";
                    }
                }
            }
        }

        _busy = Assistant.Busy();
    }

    private void Type()
    {
        bool ctrl = Input.IsKeyDown(Key.LeftControl) || Input.IsKeyDown(Key.RightControl);
        bool shift = Input.IsKeyDown(Key.LeftShift) || Input.IsKeyDown(Key.RightShift);
        string typed = Input.GetText();
        for (int i = 0; i < typed.Length; i++)
        {
            char c = typed[i];
            if (c >= ' ' && c != (char)127 && _input.Length < 2000)
            {
                _input = _input + Strings.Sub(typed, i, 1);
            }
        }

        if (ctrl && Input.WasKeyPressed(Key.V))
        {
            string pasted = Strings.Replace(Apps.GetClipboard(), "" + (char)13, "");
            _input = _input + pasted;
        }

        if (Input.WasKeyTyped(Key.Backspace) && _input.Length > 0)
        {
            _input = Strings.Sub(_input, 0, _input.Length - 1);
        }

        if (Input.WasKeyPressed(Key.Enter) || Input.WasKeyPressed(Key.KeypadEnter))
        {
            if (shift)
            {
                _input = _input + (char)10;
            }
            else
            {
                Send();
            }
        }
        else if (Input.WasKeyPressed(Key.Escape))
        {
            Apps.Back();
        }
    }

    private void Scroll()
    {
        int wheel = Input.MouseWheel;
        if (wheel != 0)
        {
            _scroll = _scroll + (wheel * 3);
        }

        int bar = W - 7;
        if (Input.WasMouseButtonPressed(MouseButton.Left) && Input.MouseX >= bar && Input.MouseY >= ChatBottom && Input.MouseY < ChatTop)
        {
            _dragging = true;
        }

        if (!Input.IsMouseButtonDown(MouseButton.Left))
        {
            _dragging = false;
        }

        if (_dragging)
        {
            int hidden = _lines.Count - VisibleLines;
            if (hidden > 0)
            {
                // The bar's bottom is the end of the chat, its top the beginning.
                _scroll = ((Input.MouseY - ChatBottom) * hidden) / (ChatTop - ChatBottom);
            }
        }

        int most = _lines.Count - VisibleLines;
        _scroll = _scroll > most ? most : _scroll;
        _scroll = _scroll < 0 ? 0 : _scroll;
    }

    private void Act(int id)
    {
        if (id == ActSend)
        {
            if (_busy)
            {
                Assistant.Stop();
                _status = "";
            }
            else
            {
                Send();
            }
        }
        else if (id == ActNew)
        {
            Assistant.Reset();
            _kinds.Clear();
            _texts.Clear();
            _scroll = 0;
            _status = "";
            Add(Info, "A new chat.");
        }
    }

    private void Send()
    {
        string prompt = Strings.Trim(_input);
        if (prompt.Length == 0 || _busy)
        {
            return;
        }

        Add(You, prompt);
        string error = Assistant.Send(prompt);
        if (error.Length > 0)
        {
            Add(Failure, error);
            return;
        }

        _input = "";
        _busy = true;
        _scroll = 0;
        _status = "";
    }

    private void Add(char kind, string text)
    {
        _kinds.Add(kind);
        _texts.Add(text);
    }

    // ---- layout -------------------------------------------------------------------------------------------

    // The chat as screen lines, wrapped at word boundaries; rebuilt when an entry is added or the width changes.
    private void Wrap()
    {
        if (_wrappedFor == _texts.Count && _wrappedWidth == W)
        {
            return;
        }

        int before = _lines.Count;
        _lines.Clear();
        _lineColours.Clear();
        for (int i = 0; i < _texts.Count; i++)
        {
            char kind = _kinds[i];
            string prefix = kind == You ? "> " : kind == Action ? "  * " : "";
            if (i > 0 && (kind == You || (kind == Answer && _kinds[i - 1] != Answer)))
            {
                AddLine("", Ink);       // a gap before a new prompt and before an answer
            }

            WrapText(prefix + _texts[i], Colour(kind), prefix.Length);
        }

        if (_scroll > 0)
        {
            _scroll = _scroll + (_lines.Count - before);     // keep the reader's place when lines arrive
        }

        _wrappedFor = _texts.Count;
        _wrappedWidth = W;
    }

    private static int Colour(char kind)
    {
        if (kind == You)
        {
            return Accent;
        }

        if (kind == Action)
        {
            return Dim;
        }

        if (kind == Failure)
        {
            return Error;
        }

        if (kind == Info)
        {
            return Note;
        }

        return Ink;
    }

    // Splits a text into lines of at most Columns characters, breaking at spaces; continuation lines are indented.
    private void WrapText(string text, int colour, int indent)
    {
        List<string> paragraphs = Strings.Split(text, (char)10);
        int columns = Columns;
        for (int p = 0; p < paragraphs.Count; p++)
        {
            string rest = paragraphs[p];
            if (rest.Length == 0)
            {
                AddLine("", colour);
                continue;
            }

            bool first = p == 0;
            while (rest.Length > 0)
            {
                string lead = first ? "" : Strings.Repeat(' ', indent);
                int room = columns - lead.Length;
                if (rest.Length <= room)
                {
                    AddLine(lead + rest, colour);
                    break;
                }

                int cut = room;
                while (cut > 0 && rest[cut] != ' ')
                {
                    cut--;
                }

                if (cut == 0)
                {
                    cut = room;                 // one long word: break it
                }

                AddLine(lead + Strings.Sub(rest, 0, cut), colour);
                rest = Strings.Sub(rest, cut);
                while (rest.Length > 0 && rest[0] == ' ')
                {
                    rest = Strings.Sub(rest, 1);
                }

                first = false;
            }
        }
    }

    private void AddLine(string text, int colour)
    {
        _lines.Add(text);
        _lineColours.Add(colour);
    }

    // ---- render -------------------------------------------------------------------------------------------

    public void Render()
    {
        Wrap();
        _hitX.Clear();
        _hitY.Clear();
        _hitW.Clear();
        _hitH.Clear();
        _hitId.Clear();
        Graphics.Clear(Layer);
        Graphics.FillRect(Layer, 0, 0, W, H, Back);
        Graphics.FillRect(Layer, 0, H - TopBar, W, TopBar, Bar);
        Text.Draw(Layer, "ZTX16 AI - CLAUDE CODE", 3, H - TopBar + 2, Title, Font);
        string project = Apps.Project();
        string where = project.Length > 0 ? project : "(no project: the workspace)";
        Text.Draw(Layer, where, W - (where.Length * CharWidth) - 4, H - TopBar + 2, Accent, Font);

        DrawChat();
        DrawInput();

        Button(W - 50, 3, _busy ? "STOP" : "SEND", ActSend, _busy || Strings.Trim(_input).Length > 0);
        Button(W - 98, 3, "NEW", ActNew, true);
        string status = _status;
        if (_busy)
        {
            int dots = (_blink / 15) % 4;
            status = "Claude is working" + Strings.Repeat('.', dots);
        }

        Text.Draw(Layer, status, 6, 7, _busy ? Accent : Note, Font);
    }

    private void DrawChat()
    {
        int visible = VisibleLines;
        int last = _lines.Count - 1 - _scroll;           // the line at the bottom of the view
        for (int row = 0; row < visible; row++)
        {
            int index = last - row;
            if (index < 0)
            {
                break;
            }

            Text.Draw(Layer, _lines[index], 6, ChatBottom + (row * LineH) + 1, _lineColours[index], ChatFont);
        }

        // The scroll bar.
        int barX = W - 6, barH = ChatTop - ChatBottom;
        Graphics.FillRect(Layer, barX, ChatBottom, 3, barH, Box);
        if (_lines.Count > visible)
        {
            int thumb = (barH * visible) / _lines.Count;
            thumb = thumb < 6 ? 6 : thumb;
            int hidden = _lines.Count - visible;
            int y = ChatBottom + (((barH - thumb) * _scroll) / hidden);
            Graphics.FillRect(Layer, barX, y, 3, thumb, Hover);
        }
    }

    private void DrawInput()
    {
        Graphics.FillRect(Layer, 4, InputBottom, W - 8, InputHeight, Field);
        // The end of the prompt, wrapped like the chat; a blinking cursor after it.
        List<string> lines = new();
        List<string> paragraphs = Strings.Split(_input, (char)10);
        int columns = (W - 16) / ChatChar;
        for (int p = 0; p < paragraphs.Count; p++)
        {
            string rest = paragraphs[p];
            while (rest.Length > columns)
            {
                lines.Add(Strings.Sub(rest, 0, columns));
                rest = Strings.Sub(rest, columns);
            }

            lines.Add(rest);
        }

        bool cursor = (_blink / 20) % 2 == 0;
        int first = lines.Count > InputLines ? lines.Count - InputLines : 0;
        for (int i = first; i < lines.Count; i++)
        {
            int row = i - first;
            string text = lines[i];
            if (i == lines.Count - 1 && cursor && !_busy)
            {
                text = text + "_";
            }

            Text.Draw(Layer, text, 8, InputBottom + InputHeight - 2 - ((row + 1) * LineH) + 1, Ink, ChatFont);
        }

        if (_input.Length == 0 && !cursor)
        {
            Text.Draw(Layer, _busy ? "" : "Type a prompt...", 8, InputBottom + InputHeight - 2 - LineH + 1, Dim, ChatFont);
        }
    }

    private void Button(int x, int y, string label, int id, bool enabled)
    {
        Graphics.FillRect(Layer, x, y, 44, 13, enabled && Over(x, y, 44, 13) ? Hover : Box);
        Text.Draw(Layer, label, x + ((44 - (label.Length * CharWidth)) / 2), y + 3, enabled ? Title : Dim, Font);
        Hit(x, y, 44, 13, id);
    }

    private void Hit(int x, int y, int w, int h, int id)
    {
        _hitX.Add(x);
        _hitY.Add(y);
        _hitW.Add(w);
        _hitH.Add(h);
        _hitId.Add(id);
    }

    private static bool Over(int x, int y, int w, int h)
    {
        int mx = Input.MouseX, my = Input.MouseY;
        return mx >= x && mx < x + w && my >= y && my < y + h;
    }
}
